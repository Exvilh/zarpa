import AppKit
import WebKit

/// El bloqueador. Las reglas las aplica WebKit por su cuenta; las páginas llevan además los mismos guiones que en Windows.
@MainActor enum Shield {
    static let format = "m1"
    private(set) static var lists: [WKContentRuleList] = []
    private(set) static var date = Date.distantPast
    private static var texts: [String: String] = [:]
    private static var params = Set<String>(), paramsOff: [String] = []
    private static var ready = false, waiting: [CheckedContinuation<Void, Never>] = []
    static let world = WKContentWorld.world(name: "zarpa") // aparte del código de la web: ni se ve ni se toca

    static var own: URL { Store.dir.appendingPathComponent("listas") }
    static var bundled: URL { Bundle.main.resourceURL!.appendingPathComponent("listas") }

    static func asset(_ name: String) -> String {
        if let t = texts[name] { return t }
        let t = (try? String(contentsOf: Bundle.main.resourceURL!.appendingPathComponent("ui/\(name)"), encoding: .utf8)) ?? ""
        texts[name] = t
        return t
    }

    private static func stamp(_ dir: URL) -> Date {
        guard let f = try? String(contentsOf: dir.appendingPathComponent("formato.txt"), encoding: .utf8), f == format,
              let t = try? String(contentsOf: dir.appendingPathComponent("fecha.txt"), encoding: .utf8) else { return .distantPast }
        return ISO8601DateFormatter().date(from: t.trimmingCharacters(in: .whitespacesAndNewlines)) ?? .distantPast
    }

    /// Carga las listas más nuevas: las que trae el programa o las que se bajaron después.
    /// Compilarlas lleva un rato la primera vez; luego WebKit las recuerda. Mientras, las webs se abren igual,
    /// con las listas anteriores si las hay, y `swapped` avisa cuando están las nuevas.
    static func load(first: @escaping () -> Void = {}) async {
        let dir = stamp(own) > stamp(bundled) ? own : bundled
        let when = stamp(dir), tag = "zarpa-\(Int(when.timeIntervalSince1970))-"
        let files = ((try? FileManager.default.contentsOfDirectory(atPath: dir.path)) ?? []).filter { $0.hasSuffix(".json") }.sorted()
        let store = WKContentRuleListStore.default()!
        for n in ["trampas.js", "cosmetica.js", "lento.js", "emergentes.txt"] { texts[n] = (try? String(contentsOf: dir.appendingPathComponent(n), encoding: .utf8)) ?? "" }
        let p = ((try? String(contentsOf: dir.appendingPathComponent("parametros.txt"), encoding: .utf8)) ?? "").split(separator: "\n").map(String.init)
        params = Set(p.filter { !$0.hasPrefix("@") }); paramsOff = p.filter { $0.hasPrefix("@") }.map { String($0.dropFirst()) }
        (date, pops) = (when, nil)

        let there = (await store.availableIdentifiers() ?? []).filter { $0.hasPrefix("zarpa-") }, missing = files.filter { !there.contains(tag + $0) }
        func get(_ ids: [String]) async -> [WKContentRuleList] { var o: [WKContentRuleList] = []; for i in ids { if let l = try? await store.contentRuleList(forIdentifier: i) { o.append(l) } }; return o }
        if missing.isEmpty { lists = await get(files.map { tag + $0 }); open(); return }
        if lists.isEmpty { lists = await get(there) }
        open(); first()
        for f in missing {
            guard let text = try? await Task.detached(operation: { try String(contentsOf: dir.appendingPathComponent(f), encoding: .utf8) }).value else { continue }
            do { _ = try await store.compileContentRuleList(forIdentifier: tag + f, encodedContentRuleList: text) } catch { NSLog("zarpa: %@ no compila: %@", f, "\(error)") }
        }
        let new = await get(files.map { tag + $0 })
        guard !new.isEmpty else { return }
        lists = new; swapped()
        for i in there where !i.hasPrefix(tag) { try? await store.removeContentRuleList(forIdentifier: i) }
    }
    static var swapped: () -> Void = {}
    private static func open() { ready = true; for w in waiting { w.resume() }; waiting = [] }

    /// Espera a que el escudo sepa con qué cuenta: menos de un segundo.
    static func whenReady() async { if !ready { await withCheckedContinuation { waiting.append($0) } } }

    /// Baja las listas y las traduce, con el mismo compilador que en Windows.
    static func update() async throws {
        let tool = Bundle.main.bundleURL.appendingPathComponent("Contents/Helpers/zarpa-listas"), new = Store.dir.appendingPathComponent("listas.nueva"), own = own
        try await Task.detached {
            let p = Process()
            p.executableURL = tool; p.arguments = [new.path]
            p.standardOutput = FileHandle.nullDevice; p.standardError = FileHandle.nullDevice
            p.qualityOfService = .utility
            try p.run(); p.waitUntilExit()
            guard p.terminationStatus == 0 else { throw Oops("no se han podido bajar las listas") }
            try? FileManager.default.removeItem(at: own)
            try FileManager.default.moveItem(at: new, to: own)
        }.value
        await load()
    }

    // ───────── Lo que lleva cada pestaña ─────────

    static func adsOff(_ host: String?) -> Bool { !Store.s.AdsBlocked || Store.s.AdsAllowed.contains { host.map($0.covers) ?? false } }
    static func darkOff(_ host: String?) -> Bool { !Store.s.DarkOn || Store.s.DarkOff.contains { host.map($0.covers) ?? false } }

    /// Pone en la pestaña las reglas y guiones que tocan en esa web. Devuelve la clave de lo puesto, para no repetirlo.
    static func equip(_ c: WKUserContentController, host: String?, mine: Bool, glow: Double, had: String) -> String {
        if mine {
            if had == "propia" { return had }
            c.removeAllContentRuleLists(); c.removeAllUserScripts()
            c.addUserScript(WKUserScript(source: prelude, injectionTime: .atDocumentStart, forMainFrameOnly: true, in: world))
            return "propia"
        }
        let ads = !adsOff(host), dark = !darkOff(host)
        let own = Store.s.SelfDark.contains(host ?? "")
        let key = "\(own) \(ads) \(dark) \(glow) \(Store.s.HidePrint) \(date.timeIntervalSince1970) \(ready)"
        if key == had { return key }
        c.removeAllContentRuleLists(); c.removeAllUserScripts()
        func add(_ js: String, page: Bool, all: Bool) { c.addUserScript(WKUserScript(source: js, injectionTime: .atDocumentStart, forMainFrameOnly: !all, in: page ? .page : world)) }
        add(prelude, page: false, all: true)
        add(Browser.keysJs, page: false, all: false)
        if ads {
            for l in lists { c.add(l) }
            let web = "if(/^(https?|about|blob|data):$/.test(location.protocol)){"
            add(web + "if(location.hostname==='www.youtube.com'){" + asset("youtube.js") + "\n}}", page: true, all: false)
            add(web + (texts["trampas.js"] ?? "") + "\n}", page: true, all: true)
            if Store.s.HidePrint { add(web + asset("guardia.js").replacingOccurrences(of: "/*CLAVE*/1", with: String(Store.s.PrintKey)).replacingOccurrences(of: "Google Inc. (NVIDIA)", with: "Apple Inc.").replacingOccurrences(of: "ANGLE (NVIDIA, NVIDIA GeForce RTX 3060 (0x00002504) Direct3D11 vs_5_0 ps_5_0, D3D11)", with: "Apple GPU") + "\n}", page: true, all: true) }
            add((texts["lento.js"] ?? "") + "\n" + (texts["cosmetica.js"] ?? ""), page: false, all: false)
        }
        add(asset("noche.js").replacingOccurrences(of: "/*LUZ*/0", with: String(glow)).replacingOccurrences(of: "/*OSCURO*/false", with: String(dark)).replacingOccurrences(of: "/*PROPIA*/false", with: String(own)), page: false, all: true)
        return key
    }

    /// Lo que WebKit no trae, y el puente de las páginas propias con el programa.
    private static let prelude = """
    self.requestIdleCallback ??= f => setTimeout(() => { const t = performance.now() + 10; f({ didTimeout: false, timeRemaining: () => Math.max(0, t - performance.now()) }); }, 16);
    if (location.protocol === 'zarpa:') document.addEventListener('zarpa-pide', e => webkit.messageHandlers.zarpa.postMessage(String(e.detail)));
    """

    // ───────── Enlaces y ventanas emergentes ─────────

    /// La misma dirección sin los códigos de seguimiento, o nil si no llevaba.
    static func clean(_ u: URL) -> URL? {
        guard let h = u.host, u.query != nil, !paramsOff.contains(where: h.covered), var c = URLComponents(url: u, resolvingAgainstBaseURL: false), let q = c.percentEncodedQueryItems else { return nil }
        let left = q.filter { !params.contains($0.name.lowercased()) }
        if left.count == q.count { return nil }
        c.percentEncodedQueryItems = left.isEmpty ? nil : left
        return c.url
    }

    private struct Pop { let match: NSRegularExpression?; let from, not: [String]; let allow: Bool }
    private static var pops: (hosts: Set<String>, rules: [Pop])?

    static func isAdPopup(_ url: URL, opener: URL?) -> Bool {
        guard let h = url.host, url.scheme?.hasPrefix("http") == true, !adsOff(opener?.host) else { return false }
        let from = opener?.host ?? ""
        if pops == nil { pops = readPops() }
        let s = url.absoluteString, all = NSRange(s.startIndex..., in: s)
        func hit(_ r: Pop) -> Bool { (r.from.isEmpty || r.from.contains(where: from.covered)) && !r.not.contains(where: from.covered) && (r.match == nil || r.match!.firstMatch(in: s, range: all) != nil) }
        var d = Substring(h), ad = false
        while d.contains(".") { if pops!.hosts.contains(String(d)) { ad = true; break }; d = d[d.index(after: d.firstIndex(of: ".")!)...] }
        return (ad || pops!.rules.contains { !$0.allow && hit($0) }) && !pops!.rules.contains { $0.allow && hit($0) }
    }

    private static func readPops() -> (Set<String>, [Pop]) {
        var hosts = Set<String>(), rules: [Pop] = []
        for l in (texts["emergentes.txt"] ?? "").split(whereSeparator: \.isNewline) {
            let c = l.split(separator: "\t", omittingEmptySubsequences: false).map(String.init)
            guard c.count == 3 else { continue }
            let allow = c[0].hasPrefix("@"), p = allow ? String(c[0].dropFirst()) : c[0]
            let from = c[1].split(separator: ",").map(String.init), not = c[2].split(separator: ",").map(String.init)
            if !allow, from.isEmpty, not.isEmpty, p.range(of: #"^\|\|[a-z0-9.-]+\^$"#, options: .regularExpression) != nil { hosts.insert(String(p.dropFirst(2).dropLast())); continue }
            if p == "*" { rules.append(Pop(match: nil, from: from, not: not, allow: allow)); continue }
            if let r = try? NSRegularExpression(pattern: regex(p), options: .caseInsensitive) { rules.append(Pop(match: r, from: from, not: not, allow: allow)) }
        }
        return (hosts, rules)
    }
    private static func regex(_ p: String) -> String {
        if p.count > 2, p.hasPrefix("/"), p.hasSuffix("/") { return String(p.dropFirst().dropLast()) }
        var s = NSRegularExpression.escapedPattern(for: p).replacingOccurrences(of: "\\*", with: ".*").replacingOccurrences(of: "\\^", with: "(?:[^\\w.%-]|$)")
        if s.hasPrefix("\\|\\|") { s = "^[a-z]+://(?:[^/?#]*\\.)?" + s.dropFirst(4) } else if s.hasPrefix("\\|") { s = "^" + s.dropFirst(2) }
        if s.hasSuffix("\\|") { s = s.dropLast(2) + "$" }
        return s
    }
}

struct Oops: LocalizedError { let errorDescription: String?; init(_ s: String) { errorDescription = s } }

extension String {
    /// «ejemplo.com» cubre a «a.ejemplo.com».
    func covers(_ host: String) -> Bool { host == self || host.hasSuffix("." + self) }
    func covered(by d: String) -> Bool { d.covers(self) }
    var covered: (String) -> Bool { { d in d.covers(self) } }
    var noWww: String { hasPrefix("www.") ? String(dropFirst(4)) : self }
}
