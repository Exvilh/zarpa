import CommonCrypto
import CryptoKit
import Foundation

/// Una cosa sincronizada: cuándo cambió y qué vale. Sin valor, es que se quitó.
struct Thing: Codable, Equatable { var t: Int; var d: String? }
typealias Things = [String: Thing]

/// La cuenta. Hace lo mismo que Account.cs en Windows: lo que cambie en uno, hay que cambiarlo en el otro.
@MainActor enum Account {
    private struct State: Codable { var user: String, token: String, key: Data, version: Int, dirty: Bool, doc: Things }
    private struct Box: Codable { var f = 1; var cosas: Things }
    private struct Answer: Decodable { var llave: String?, version: Int?, caja: String?, error: String? }

    static var server = ""
    static var user: String? { s?.user }
    static var ready: Bool { !server.isEmpty }
    private(set) static var lastSync: Date?, lastTry = Date.distantPast, problem = ""
    static var arrived: () -> Void = {}, changed: () -> Void = {}

    private static var s: State?, waiting = false, busy: Task<Void, Never>?
    private static var file: URL { Store.dir.appendingPathComponent("cuenta.json") }
    private static let net: URLSession = { let c = URLSessionConfiguration.ephemeral; c.timeoutIntervalForRequest = 25; return URLSession(configuration: c) }()

    static func load(_ given: String?) {
        let own = Bundle.main.url(forResource: "cuentas", withExtension: "txt").flatMap { try? String(contentsOf: $0, encoding: .utf8) }
        server = (given ?? own ?? "").trimmingCharacters(in: CharacterSet(charactersIn: "/ \r\n"))
        if !server.hasPrefix("https://"), !server.hasPrefix("http://127.0.0.1:") { server = "" }
        if ready, let d = try? Data(contentsOf: file) { s = try? JSONDecoder().decode(State.self, from: d) }
    }
    private static func save() {
        guard let s, let d = try? JSONEncoder().encode(s) else { try? FileManager.default.removeItem(at: file); return }
        // Solo lo puede leer el usuario del Mac. El Llavero pediría permiso tras cada actualización, porque Zarpa no va firmada por Apple.
        if !FileManager.default.fileExists(atPath: file.path) { FileManager.default.createFile(atPath: file.path, contents: nil, attributes: [.posixPermissions: 0o600]) }
        if let h = try? FileHandle(forWritingTo: file) { try? h.truncate(atOffset: 0); try? h.write(contentsOf: d); try? h.close() }
    }

    // ───────── Claves ─────────

    nonisolated static func b64(_ d: some Sequence<UInt8>) -> String { Data(d).base64EncodedString().replacingOccurrences(of: "+", with: "-").replacingOccurrences(of: "/", with: "_").replacingOccurrences(of: "=", with: "") }
    nonisolated static func sha(_ t: String) -> Data { Data(SHA256.hash(data: Data(t.utf8))) }
    static func id(_ user: String) -> String { b64(sha("zarpa-cuenta:" + user)) }

    nonisolated static func keys(_ user: String, _ password: String) -> (enter: String, read: Data) {
        let p = Array(password.precomposedStringWithCanonicalMapping.utf8).map { Int8(bitPattern: $0) }, salt = [UInt8](sha("zarpa-sal:" + user)); var m = [UInt8](repeating: 0, count: 32)
        CCKeyDerivationPBKDF(CCPBKDFAlgorithm(kCCPBKDF2), p, p.count, salt, salt.count, CCPseudoRandomAlgorithm(kCCPRFHmacAlgSHA256), 600_000, &m, m.count)
        let h = { (t: String) in Data(HMAC<SHA256>.authenticationCode(for: Data(t.utf8), using: SymmetricKey(data: m))) }
        return (b64(h("entrar")), h("leer"))
    }
    static func seal(_ key: Data, _ id: String, _ plain: Data) throws -> String { try AES.GCM.seal(plain, using: SymmetricKey(data: key), authenticating: Data(id.utf8)).combined!.base64EncodedString() }
    static func open(_ key: Data, _ id: String, _ box: String) throws -> Data {
        guard let d = Data(base64Encoded: box) else { throw Oops("formato") }
        return try AES.GCM.open(AES.GCM.SealedBox(combined: d), using: SymmetricKey(data: key), authenticating: Data(id.utf8))
    }

    // ───────── Entrar y salir ─────────

    /// Devuelve qué ha fallado, o nada si ha ido bien.
    static func enter(_ name: String, _ password: String, create: Bool) async -> String {
        let u = name.trimmingCharacters(in: .whitespacesAndNewlines).precomposedStringWithCanonicalMapping.lowercased()
        if u.utf16.count < 3 || u.utf16.count > 60 { return "El nombre debe tener entre 3 y 60 letras." }
        if create && password.utf16.count < 10 { return "La contraseña debe tener al menos 10 letras. Una frase corta es fácil de recordar." }
        if password.isEmpty { return "Escribe la contraseña." }
        if create && password.lowercased().contains(u) { return "La contraseña no puede contener el nombre." }
        await busy?.value
        do {
            let k = await Task.detached { keys(u, password) }.value
            let (code, a) = try await ask("POST", create ? "/cuenta" : "/entrar", id(u), nil, ["clave": k.enter])
            guard code == 200, let t = a?.llave else {
                switch code { case 409: return "Ese nombre ya está cogido. Prueba con otro."; case 403: return "El nombre o la contraseña no son correctos."; case 429: return "Demasiados intentos. Prueba dentro de un cuarto de hora."; default: return "El servidor no responde bien. Prueba más tarde." }
            }
            s = State(user: u, token: t, key: k.read, version: -1, dirty: false, doc: [:]); problem = ""; save()
        } catch { return "No se pudo conectar. Comprueba tu conexión." }
        await sync()
        return ""
    }
    /// Lo que hay en este equipo se queda; solo deja de sincronizarse.
    static func leave(delete: Bool) async {
        await busy?.value
        defer { changed() }
        guard let c = s else { return }
        let r = try? await ask(delete ? "DELETE" : "POST", delete ? "/cuenta" : "/salir", id(c.user), c.token, delete ? nil : [:])
        if delete && r?.0 != 200 { problem = r == nil ? "No se pudo borrar la cuenta: no hay conexión." : "No se pudo borrar la cuenta. Prueba más tarde."; return }
        s = nil; problem = ""; save()
    }
    private static func ask(_ method: String, _ path: String, _ id: String, _ token: String?, _ body: [String: Any]?, seen: Int = -1) async throws -> (Int, Answer?) {
        var q = URLRequest(url: URL(string: server + path)!, cachePolicy: .reloadIgnoringLocalCacheData)
        q.httpMethod = method; q.setValue(id, forHTTPHeaderField: "Zarpa-Cuenta")
        if let token { q.setValue("Bearer " + token, forHTTPHeaderField: "Authorization") }
        if seen >= 0 { q.setValue("\"\(seen)\"", forHTTPHeaderField: "If-None-Match") }
        if let body { q.httpBody = try JSONSerialization.data(withJSONObject: body); q.setValue("application/json", forHTTPHeaderField: "Content-Type") }
        let (d, r) = try await net.data(for: q)
        return ((r as? HTTPURLResponse)?.statusCode ?? 0, try? JSONDecoder().decode(Answer.self, from: d))
    }

    // ───────── Qué se sincroniza ─────────

    private static let words: [String: WritableKeyPath<Settings, String>] = ["Theme": \.Theme, "Tone": \.Tone, "WallColor": \.WallColor, "Widgets": \.Widgets]
    private static let bits: [String: WritableKeyPath<Settings, Bool>] = ["ThemeDaily": \.ThemeDaily, "ShowClock": \.ShowClock, "ShowApps": \.ShowApps, "ShowUsed": \.ShowUsed, "DarkOn": \.DarkOn, "GlowByHour": \.GlowByHour, "AdsBlocked": \.AdsBlocked]

    static func current() -> [String: String] {
        var o: [String: String] = [:]
        func pages(_ kind: String, _ l: [Page]) { var n = 0; for p in l where o["\(kind):\(p.Url)"] == nil { o["\(kind):\(p.Url)"] = "\(n)\n" + p.Title.components(separatedBy: .newlines).joined(separator: " "); n += 1 } }
        for (k, f) in words { o["aj:" + k] = Store.s[keyPath: f] }
        for (k, f) in bits { o["aj:" + k] = Store.s[keyPath: f] ? "1" : "0" }
        o["aj:Glow"] = String(Store.s.Glow)
        if Store.s.Wallpaper != "propio" { o["aj:Wallpaper"] = Store.s.Wallpaper } // una imagen tuya se queda en su equipo
        pages("fav", Store.favorites); pages("web", Store.s.Apps ?? [])
        for (kind, l) in [("oculta", Store.s.AppsHidden), ("claro", Store.s.DarkOff), ("anuncios", Store.s.AdsAllowed)] { for h in l { o["\(kind):\(h)"] = "" } }
        return o
    }
    static func apply(_ doc: Things) {
        for (k, f) in words { if let v = doc["aj:" + k]?.d { Store.s[keyPath: f] = v } }
        for (k, f) in bits { if let v = doc["aj:" + k]?.d { Store.s[keyPath: f] = v == "1" } }
        if let v = doc["aj:Glow"]?.d { Store.s.Glow = min(100, max(0, Int(v) ?? 45)) }
        if Store.s.Wallpaper != "propio", let v = doc["aj:Wallpaper"]?.d { Store.s.Wallpaper = v }
        func pages(_ kind: String, _ old: [Page]) -> [Page] {
            doc.compactMap { k, x -> (Int, Page)? in
                guard let d = x.d, k.hasPrefix(kind + ":http") else { return nil }
                let p = d.split(separator: "\n", maxSplits: 1, omittingEmptySubsequences: false), u = String(k.dropFirst(kind.count + 1))
                return (Int(p[0]) ?? 999, Page(Url: u, Title: String(p.last!), When: old.first { $0.Url == u }?.When ?? Date()))
            }.sorted { ($0.0, $0.1.Url) < ($1.0, $1.1.Url) }.map(\.1)
        }
        func sites(_ kind: String) -> [String] { doc.filter { $0.value.d != nil && $0.key.hasPrefix(kind + ":") }.map { String($0.key.dropFirst(kind.count + 1)) }.sorted() }
        Store.favorites = pages("fav", Store.favorites); Store.s.Apps = pages("web", Store.s.Apps ?? [])
        Store.s.AppsHidden = sites("oculta"); Store.s.DarkOff = sites("claro"); Store.s.AdsAllowed = sites("anuncios")
        Store.saveSettings(); Store.saveFavorites()
    }

    // ───────── Mezclar ─────────

    /// Apunta en el documento lo que ha cambiado aquí desde la última vez.
    static func note(_ doc: Things, _ now: [String: String], first: Bool, _ time: Int) -> Things {
        var o = doc
        for (k, v) in now { if let old = doc[k] { if old.d != v { o[k] = Thing(t: max(time, old.t + 1), d: v) } } else { o[k] = Thing(t: first ? 1 : time, d: v) } }
        for (k, old) in doc where old.d != nil && now[k] == nil && known(k) { o[k] = Thing(t: max(time, old.t + 1), d: nil) }
        return o
    }
    /// Lo que solo entiende otra versión de Zarpa se conserva como está.
    private static func known(_ k: String) -> Bool { ["fav:", "web:", "oculta:", "claro:", "anuncios:"].contains { k.hasPrefix($0) } }
    /// Gana lo último que se cambió, cosa por cosa.
    static func merge(_ a: Things, _ b: Things) -> Things {
        a.merging(b) { (x: Thing, y: Thing) -> Thing in
            if x.t != y.t { return y.t > x.t ? y : x }
            let p: String = x.d ?? "", q: String = y.d ?? ""
            return p.utf16.lexicographicallyPrecedes(q.utf16) ? y : x
        }
    }
    private static var now: Int { Int(Date().timeIntervalSince1970 * 1000) }

    /// Tras un cambio: a los pocos segundos, sincroniza si de verdad hay algo nuevo.
    static func soon() {
        guard s != nil, !waiting else { return }
        waiting = true
        Task {
            try? await Task.sleep(nanoseconds: 4_000_000_000); waiting = false
            if let c = s, c.dirty || note(c.doc, current(), first: false, now) != c.doc { await sync() }
        }
    }
    static func sync() async {
        while let b = busy { await b.value; if busy == b { busy = nil } }
        guard s != nil else { return }
        let t = Task { await round() }
        busy = t; await t.value; if busy == t { busy = nil }
        changed()
    }
    private static func round() async {
        lastTry = Date()
        do {
            for _ in 0..<5 {
                guard var c = s else { return }
                let i = id(c.user)
                var (code, a) = try await ask("GET", "/datos", i, c.token, nil, seen: c.version)
                if code == 401 { s = nil; save(); problem = "Este equipo ha dejado de estar conectado a la cuenta. Vuelve a entrar."; return }
                guard code == 200 || code == 304 else { problem = "El servidor no responde bien. Se volverá a intentar."; return }
                var there: Things? // nada: no ha cambiado desde la última vez
                if code == 200 {
                    if let box = a?.caja { there = try JSONDecoder().decode(Box.self, from: try open(c.key, i, box)).cosas } else { there = [:] }
                }
                let first: Bool = c.version < 0, empty: Bool = there?.isEmpty ?? true, here = current(), time = now
                var mine: Things = note(c.doc, here, first: first && !empty, time)
                // Lo que se quitó hace tiempo en otro equipo no borra lo que este trae al entrar.
                if first, let there { for (k, v) in there where v.d == nil { if let d = here[k] { mine[k] = Thing(t: max(time, v.t + 1), d: d) } } }
                var all: Things = mine
                if let there { all = merge(mine, there) }
                let old = time - 180 * 86_400_000
                for (k, v) in all where v.d == nil && v.t < old { all[k] = nil }
                var version = c.version, dirty = c.dirty || all != c.doc
                if let there { version = a?.version ?? 0; dirty = all != there }
                if all != mine { apply(all); all = note(all, current(), first: false, time); arrived() }
                c.doc = all; c.version = version; c.dirty = dirty; s = c; save()
                if dirty {
                    let box: String = try seal(c.key, i, try JSONEncoder().encode(Box(cosas: all)))
                    (code, a) = try await ask("PUT", "/datos", i, c.token, ["version": version, "caja": box])
                    if code == 409 { continue } // otro equipo ha guardado entre medias: se mezcla otra vez
                    if code == 413 { problem = "Hay demasiados favoritos para sincronizarlos."; return }
                    guard code == 200 else { problem = "El servidor no responde bien. Se volverá a intentar."; return }
                    c.version = a?.version ?? 0; c.dirty = false; s = c; save()
                }
                problem = ""; lastSync = Date(); return
            }
        } catch is URLError { problem = "Sin conexión con la cuenta. Se volverá a intentar." } catch { problem = "Lo guardado en la cuenta no se puede abrir con esta contraseña." }
    }
    /// Solo para las pruebas: este mismo programa hace de segundo equipo.
    static func forget() { s = nil; save() }
}
