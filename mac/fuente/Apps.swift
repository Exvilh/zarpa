import AppKit
import WebKit

/// Las webs con icono de la página de inicio, y los iconos de las pestañas.
@MainActor enum Apps {
    private static let fill = 11, enough = 1.6
    private static var dir: URL { Store.dir.appendingPathComponent("iconos") }
    private static var tried: [String: Date] = [:]
    private static var images: [String: NSImage] = [:]
    private static func file(_ host: String) -> URL { dir.appendingPathComponent(host.lowercased().replacingOccurrences(of: "[^a-z0-9.-]", with: "_", options: .regularExpression) + ".ico") }
    private static func host(_ u: String) -> String? { guard let x = URL(string: u), x.scheme?.hasPrefix("http") == true, let h = x.host, !h.isEmpty else { return nil }; return h }

    static func list() -> [Page] {
        var l = Store.s.Apps ?? []
        if !Store.s.ShowUsed || l.count >= fill { return l }
        var have = Set(l.compactMap { host($0.Url)?.noWww } + Store.s.AppsHidden)
        for (h, u) in Store.uses.sorted(by: { $0.value.now > $1.value.now }) {
            if l.count >= fill || u.now < enough { break }
            if h.range(of: #"^(www\.)?google\.[a-z.]+$|^accounts\.|^[\d.]+$|^[^.]+$"#, options: .regularExpression) != nil || !have.insert(h.noWww).inserted { continue }
            l.append(Page(Url: "https://\(h)/", Title: "", When: .distantPast))
        }
        return l
    }

    static var data: [[String: Any]] {
        list().map { p in
            var icon = ""
            if let h = host(p.Url), let d = try? FileManager.default.attributesOfItem(atPath: file(h).path)[.modificationDate] as? Date { icon = "\(Pages.root)icono/\(h)?\(Int(d.timeIntervalSince1970))" }
            return ["Url": p.Url, "Title": p.Title, "Icon": icon]
        }
    }
    static func icon(_ host: String) -> Data? { try? Data(contentsOf: file(host)) }

    static func order(_ m: [String: Any]) {
        var apps = Store.s.Apps ?? []
        let url = m["url"] as? String ?? ""
        switch m["op"] as? String {
        case "poner":
            guard let h = host(url) else { return }
            let was = m["antes"] as? String ?? "", page = Page(Url: url, Title: m["title"] as? String ?? "", When: Date())
            if let i = apps.firstIndex(where: { $0.Url == (was.isEmpty ? url : was) }) { apps[i] = page } else { apps.append(page) }
            if let w = host(was), w.noWww != h.noWww { hide(w) }
            Store.s.AppsHidden.removeAll { $0 == h.noWww }
        case "quitar":
            let n = apps.count
            apps.removeAll { $0.Url == url }
            if let h = host(url), apps.count == n || Store.uses.keys.contains(where: { $0.noWww == h.noWww }) { hide(h) }
        case "orden":
            let all = list()
            apps = (m["urls"] as? [String] ?? []).compactMap { u in all.first { $0.Url == u } }
        default: return
        }
        Store.s.Apps = apps
        Store.saveSettings()
    }
    private static func hide(_ h: String) { if !Store.s.AppsHidden.contains(h.noWww) { Store.s.AppsHidden.append(h.noWww) } }

    // ───────── Iconos ─────────

    private static let net: URLSession = {
        let c = URLSessionConfiguration.ephemeral
        c.httpShouldSetCookies = false; c.httpCookieAcceptPolicy = .never; c.timeoutIntervalForRequest = 12
        c.httpAdditionalHeaders = ["User-Agent": "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 (KHTML, like Gecko) " + Browser.agent]
        return URLSession(configuration: c)
    }()
    private static func load(_ u: String, _ max: Int) async -> Data? {
        guard let url = URL(string: u), url.scheme == "https" || url.scheme == "http", let (d, r) = try? await net.data(from: url), (r as? HTTPURLResponse)?.statusCode == 200, d.count < max else { return nil }
        return d
    }

    /// El icono para la pestaña. Se guarda en el disco solo si es de una web del inicio.
    static func tabIcon(_ web: WKWebView) async -> NSImage? {
        guard let u = web.url?.absoluteString, let h = host(u) else { return nil }
        if let i = images[h] { return i }
        if let d = icon(h), let i = NSImage(data: d) { images[h] = i; return i }
        let js = "JSON.stringify([...document.querySelectorAll('link[rel~=icon i],link[rel^=apple-touch-icon i]')].map(l=>[l.href,l.rel.toLowerCase(),l.sizes+'']))"
        let s = (try? await web.evaluateJavaScript(js, in: nil, contentWorld: Shield.world)) as? String ?? "[]"
        guard let d = await best((try? JSONDecoder().decode([[String]].self, from: Data(s.utf8))) ?? [], h), let i = NSImage(data: d) else { return nil }
        if images.count > 200 { images.removeAll() }
        images[h] = i
        return i
    }

    /// True: hay un icono nuevo en el inicio.
    static func grab(_ url: String, from web: WKWebView? = nil) async -> Bool {
        guard let h = host(url), !FileManager.default.fileExists(atPath: file(h).path), list().contains(where: { host($0.Url) == h }) else { return false }
        if web == nil, let t = tried[h], t.timeIntervalSinceNow > -43200 { return false }
        tried[h] = Date()
        var got: Data?
        if let web, let i = await tabIcon(web), let t = i.tiffRepresentation, let b = NSBitmapImageRep(data: t) { got = b.representation(using: .png, properties: [:]) }
        if got == nil, let page = await load(url, 3_000_000), let html = String(data: page.prefix(600_000), encoding: .utf8) ?? String(data: page.prefix(600_000), encoding: .isoLatin1) {
            var links: [[String]] = []
            let rx = try! NSRegularExpression(pattern: "<link\\b[^>]*>", options: .caseInsensitive)
            for m in rx.matches(in: html, range: NSRange(html.startIndex..., in: html)) {
                let l = String(html[Range(m.range, in: html)!])
                func a(_ n: String) -> String {
                    guard let r = l.range(of: "\\b\(n)\\s*=\\s*(\"[^\"]*\"|'[^']*'|[^\\s>]+)", options: [.regularExpression, .caseInsensitive]) else { return "" }
                    return l[r].drop { $0 != "=" }.dropFirst().trimmingCharacters(in: CharacterSet(charactersIn: " \"'")).replacingOccurrences(of: "&amp;", with: "&")
                }
                if a("rel").lowercased().contains("icon"), let u = URL(string: a("href"), relativeTo: URL(string: url)) { links.append([u.absoluteString, a("rel").lowercased(), a("sizes")]) }
            }
            got = await best(links + [["https://\(h)/apple-touch-icon.png", "apple-touch-icon", ""]], h)
        }
        guard let d = got else { return false }
        try? FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
        return (try? d.write(to: file(h), options: .atomic)) != nil
    }

    private static func best(_ links: [[String]], _ h: String) async -> Data? {
        func rank(_ l: [String]) -> Int {
            if l[1].contains("mask") { return -1 }
            let n = Int(l[2].prefix { $0.isNumber }) ?? (l[1].hasPrefix("apple") ? 180 : l[0].hasSuffix(".svg") ? 90 : 32)
            return n > 256 ? 80 : n
        }
        for l in links.filter({ $0.count == 3 && $0[0].hasPrefix("http") }).sorted(by: { rank($0) > rank($1) }).prefix(3) + [["https://\(h)/favicon.ico", "", ""]] {
            if let d = await load(l[0], 300_000), Pages.type(d) != nil, NSImage(data: d) != nil { return d }
        }
        return nil
    }

    static func clear() {
        let keep = Set((Store.s.Apps ?? []).compactMap { host($0.Url) }.map { file($0).lastPathComponent })
        for f in (try? FileManager.default.contentsOfDirectory(atPath: dir.path)) ?? [] where !keep.contains(f) { try? FileManager.default.removeItem(at: dir.appendingPathComponent(f)) }
        tried = [:]; images = [:]
    }
}
