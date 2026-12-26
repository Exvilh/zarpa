import AppKit
import CryptoKit
import LocalAuthentication
import Security

/// Una contraseña guardada. Site es el origen exacto: https://ejemplo.com, con el puerto si no es el normal.
struct Login: Codable, Equatable { var Site: String, User: String, Pass: String, Used: Date }

/// Las contraseñas de las webs. Van cifradas en un archivo, y la clave de ese archivo la guarda el Llavero. No salen del Mac.
/// Hace lo mismo que Keys.cs en Windows: lo que cambie en uno, hay que cambiarlo en el otro.
@MainActor enum Keys {
    private struct Box: Codable { var F = 1; var Claves: [Login] = []; var Nunca: [String] = [] }
    private static var box: Box?, key: SymmetricKey?, opening: Task<Bool, Never>?
    private(set) static var denied = false // la persona, o el sistema, no ha dejado leer el Llavero

    private static var file: URL { Store.dir.appendingPathComponent("claves.bin") }
    static var all: [Login] { box?.Claves ?? [] }
    static var never: [String] { box?.Nunca ?? [] }

    // ── Abrir y guardar ──

    /// Hasta que hace falta no se toca el Llavero. Si macOS pregunta, lo hace sin congelar el programa.
    static func open(again: Bool = false) async -> Bool {
        if box != nil { return true }
        if denied && !again { return false }
        if let o = opening { return await o.value }
        let o = Task { () -> Bool in
            guard let d = try? Data(contentsOf: file) else { box = Box(); return true }
            let who = account, (status, data) = await Task.detached { read(who) }.value
            if status != errSecSuccess && status != errSecItemNotFound { denied = true; return false }
            denied = false
            let j = JSONDecoder(); j.dateDecodingStrategy = .iso8601
            if let data, let s = try? AES.GCM.SealedBox(combined: d), let p = try? AES.GCM.open(s, using: SymmetricKey(data: data)), let b = try? j.decode(Box.self, from: p) { (key, box) = (SymmetricKey(data: data), b); return true }
            // Es de otro Mac o está dañado: se aparta en vez de pisarlo.
            let bad = file.appendingPathExtension("danado"); try? FileManager.default.removeItem(at: bad); try? FileManager.default.moveItem(at: file, to: bad)
            box = Box(); return true
        }
        opening = o; let r = await o.value; opening = nil; return r
    }

    /// Guarda. Si no se puede, lo que hay en memoria vuelve a como estaba.
    private static func save(_ b: Box) async -> Bool {
        if key == nil {
            let who = account; guard let d = await Task.detached(operation: { ensure(who) }).value else { denied = true; return false }
            key = SymmetricKey(data: d); denied = false
        }
        let j = JSONEncoder(); j.dateEncodingStrategy = .iso8601
        guard let k = key, let p = try? j.encode(b), let s = try? AES.GCM.seal(p, using: k).combined, (try? s.write(to: file, options: .atomic)) != nil else { return false }
        try? FileManager.default.setAttributes([.posixPermissions: 0o600], ofItemAtPath: file.path)
        box = b; return true
    }

    // El Llavero de siempre: el moderno solo admite programas firmados con una cuenta de Apple.
    private static var account: String { Options.privateStore ? Store.dir.path : "clave" }
    nonisolated private static func item(_ who: String) -> [String: Any] { [kSecClass as String: kSecClassGenericPassword, kSecAttrService as String: "Contraseñas de Zarpa", kSecAttrAccount as String: who] }
    nonisolated private static func read(_ who: String) -> (OSStatus, Data?) {
        var q = item(who), r: CFTypeRef?; q[kSecReturnData as String] = true; q[kSecMatchLimit as String] = kSecMatchLimitOne
        let s = SecItemCopyMatching(q as CFDictionary, &r); return (s, r as? Data)
    }
    nonisolated private static func ensure(_ who: String) -> Data? {
        let (s, had) = read(who); if s == errSecSuccess { return had }; if s != errSecItemNotFound { return nil }
        let new = SymmetricKey(size: .bits256).withUnsafeBytes { Data($0) }
        var q = item(who); q[kSecValueData as String] = new
        return SecItemAdd(q as CFDictionary, nil) == errSecSuccess ? new : nil
    }
    /// Para las pruebas: olvidar lo leído, y borrar la clave del Llavero.
    static func forget() { (box, key, denied) = (nil, nil, false) }
    static func wipe() { SecItemDelete(item(account) as CFDictionary); forget() }

    // ── Buscar ──

    /// El origen de una página en la que se pueden usar contraseñas, o nada: solo conexiones cifradas y el propio equipo.
    nonisolated static func site(_ u: URL?) -> String? {
        guard let u, let s = u.scheme?.lowercased(), let h = u.host?.lowercased(), !h.isEmpty, u.user == nil, s == "https" || s == "http" && (h == "localhost" || h == "127.0.0.1") else { return nil }
        let normal = s == "https" ? 443 : 80
        return "\(s)://\(h)" + (u.port == nil || u.port == normal ? "" : ":\(u.port!)")
    }
    /// Lo que se enseña: sin https:// ni www.
    nonisolated static func name(_ site: String) -> String { let s = site.components(separatedBy: "://").last ?? site; return s.hasPrefix("www.") ? String(s.dropFirst(4)) : s }
    nonisolated private static func same(_ a: String, _ b: String) -> Bool { a == b || a.hasPrefix("https://") && b.hasPrefix("https://") && name(a) == name(b) }

    static func matching(_ site: String) -> [Login] { all.filter { same($0.Site, site) }.sorted { $0.Used > $1.Used } }
    static func find(_ site: String, _ user: String) -> Login? { all.first { same($0.Site, site) && $0.User == user } }
    static func isNever(_ site: String) -> Bool { never.contains { same($0, site) } }

    // ── Cambiar ──

    private static func put(_ n: Login, in b: inout Box) {
        if let i = b.Claves.firstIndex(where: { same($0.Site, n.Site) && $0.User == n.User }) { b.Claves[i].Pass = n.Pass; b.Claves[i].Used = n.Used } else { b.Claves.append(n) }
    }
    private static func change(_ f: (inout Box) -> Void) async -> Bool { guard await open(again: true), var b = box else { return false }; f(&b); return await save(b) }
    @discardableResult static func set(_ site: String, _ user: String, _ pass: String) async -> Bool { await change { put(Login(Site: site, User: user, Pass: pass, Used: Date()), in: &$0) } }
    static func remove(_ site: String, _ user: String) async -> Bool { await change { $0.Claves.removeAll { $0.Site == site && $0.User == user } } }
    @discardableResult static func setNever(_ site: String, _ on: Bool) async -> Bool { await change { $0.Nunca.removeAll { same($0, site) }; if on { $0.Nunca.append(site) } } }

    /// Tres grupos de seis con mayúsculas, minúsculas y cifras: fácil de copiar a mano y aceptada casi en todas partes.
    static func invent(_ most: Int) -> String {
        let low = Array("abcdefghijkmnpqrstuvwxyz"), up = Array("ABCDEFGHJKLMNPQRSTUVWXYZ"), num = Array("23456789"), n = most > 0 && most < 20 ? most : 18
        while true {
            let s = (0..<n).map { _ in (low + up + num).randomElement()! } // el azar de Swift en el Mac es el del sistema, apto para esto
            if n >= 3 && !(s.contains(where: low.contains) && s.contains(where: up.contains) && s.contains(where: num.contains)) { continue }
            return n == 18 && (most == 0 || most >= 20) ? [s[0..<6], s[6..<12], s[12..<18]].map { String($0) }.joined(separator: "-") : String(s)
        }
    }

    // ── Traer y llevar ──

    /// Lee el CSV que exportan Chrome, Edge, Firefox, Safari y Bitwarden. Cuántas había y cuántas son nuevas o distintas; nada si no se ha podido guardar.
    static func bring(_ csv: String) async -> (read: Int, new: Int)? {
        let t = rows(csv); guard let first = t.first else { return (0, 0) }
        let head = first.map { $0.trimmingCharacters(in: CharacterSet(charactersIn: "\u{FEFF} ")).lowercased() }
        func col(_ n: [String]) -> Int? { head.firstIndex { n.contains($0) } }
        guard let u = col(["url", "login_uri", "website"]), let p = col(["password", "login_password"]) else { return (0, 0) }
        let w = col(["username", "login_username", "user"])
        var read = 0, new = 0
        let ok = await change { b in
            for r in t.dropFirst() {
                func at(_ i: Int?) -> String { i.map { $0 < r.count ? r[$0] : "" } ?? "" }
                guard let s = site(URL(string: at(u))), !at(p).isEmpty else { continue }
                read += 1
                if b.Claves.contains(where: { same($0.Site, s) && $0.User == at(w) && $0.Pass == at(p) }) { continue }
                put(Login(Site: s, User: at(w), Pass: at(p), Used: Date()), in: &b); new += 1
            }
        }
        return ok ? (read, new) : nil
    }
    nonisolated private static func rows(_ text: String) -> [[String]] {
        var all: [[String]] = [], row: [String] = [], c = String.UnicodeScalarView(), inside = false, i = 0
        let s = Array(text.unicodeScalars) // por letras no: para Swift, «\r\n» es una sola
        func cell() { row.append(String(c)); c = String.UnicodeScalarView() }
        func line() { cell(); if row.count > 1 || row[0] != "" { all.append(row) }; row = [] }
        while i < s.count {
            if inside { if s[i] != "\"" { c.append(s[i]) } else if i + 1 < s.count, s[i + 1] == "\"" { c.append("\""); i += 1 } else { inside = false } }
            else if s[i] == "\"" { inside = true } else if s[i] == "," { cell() } else if s[i] == "\n" { line() } else if s[i] != "\r" { c.append(s[i]) }
            i += 1
        }
        if !c.isEmpty || !row.isEmpty { line() }
        return all
    }
    static func export() -> String {
        let q = { (s: String) in "\"" + s.replacingOccurrences(of: "\"", with: "\"\"") + "\"" }
        return "name,url,username,password\r\n" + all.sorted { name($0.Site) < name($1.Site) }.map { "\(q(name($0.Site))),\(q($0.Site + "/")),\(q($0.User)),\(q($0.Pass))\r\n" }.joined()
    }

    /// Huella, Apple Watch o la contraseña del Mac.
    static func isYou(_ why: String) async -> Bool {
        let c = LAContext(); var e: NSError?
        guard c.canEvaluatePolicy(.deviceOwnerAuthentication, error: &e) else { return (e as? LAError)?.code == .passcodeNotSet } // un Mac sin contraseña no tiene nada que preguntar
        return (try? await c.evaluatePolicy(.deviceOwnerAuthentication, localizedReason: why)) == true
    }
}
