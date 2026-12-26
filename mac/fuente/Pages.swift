import WebKit

/// Las páginas propias: las mismas que en Windows, servidas en zarpa://propia/
@MainActor final class Pages: NSObject, WKURLSchemeHandler {
    static let root = "zarpa://propia/", start = root + "inicio.html", settings = root + "ajustes.html", history = root + "historial.html"

    func webView(_ w: WKWebView, start t: WKURLSchemeTask) {
        let u = t.request.url!, path = String(u.path.dropFirst())
        // Solo las páginas propias: una web no debe poder saber qué imagen tienes puesta ni qué webs usas.
        guard w.url == nil || w.url?.scheme == "zarpa" || t.request.mainDocumentURL?.scheme == "zarpa" else { t.didFailWithError(URLError(.noPermissionsToReadFile)); return }
        var data: Data?, type = "text/html; charset=utf-8", keep = false
        if path == "fondo.jpg" { data = try? Data(contentsOf: Wallpaper.file); type = "image/jpeg"; keep = true }
        else if path.hasPrefix("icono/") { data = Apps.icon(String(path.dropFirst(6))); type = data.flatMap(Self.type) ?? "image/png"; keep = true }
        else if ["inicio.html", "ajustes.html", "historial.html"].contains(path) { data = Data(Self.fill(path).utf8) }
        let h = ["Content-Type": type, "Content-Length": String(data?.count ?? 0), "Cache-Control": keep ? "private, max-age=31536000" : "no-store", "X-Content-Type-Options": "nosniff"]
        t.didReceive(HTTPURLResponse(url: u, statusCode: data == nil ? 404 : 200, httpVersion: "HTTP/1.1", headerFields: h)!)
        if let data { t.didReceive(data) }
        t.didFinish()
    }
    func webView(_ w: WKWebView, stop t: WKURLSchemeTask) {}

    private static func fill(_ name: String) -> String {
        var s = Shield.asset(name).replacingOccurrences(of: "/*BASE*/", with: Shield.asset("base.css")).replacingOccurrences(of: "/*FONDOS*/", with: Shield.asset("fondos.css")).replacingOccurrences(of: "/*TEMA*/", with: Themes.css)
        if name == "inicio.html" { s = s.replacingOccurrences(of: "/*WIDGETS*/", with: Shield.asset("widgets.js")).replacingOccurrences(of: "/*INICIO*/0", with: json(startData).replacingOccurrences(of: "<", with: "\\u003c")) }
        // El mismo puente que tienen en Windows.
        return s.replacingOccurrences(of: "<script>", with: "<script>{const l=[];window.chrome={webview:{postMessage:m=>document.dispatchEvent(new CustomEvent('zarpa-pide',{detail:JSON.stringify(m)})),addEventListener:(t,f)=>l.push(f)}};window.zarpaDice=d=>l.forEach(f=>f({data:d}))}</script><script>", options: [], range: s.range(of: "<script>"))
    }

    static var startData: [String: Any] {
        ["fondo": Wallpaper.data, "reloj": Store.s.ShowClock, "accesos": Store.s.ShowApps, "webs": Store.s.ShowApps ? Apps.data : [], "widgets": Store.s.Widgets, "fondos": Wallpaper.all.map { ["Id": $0.0, "Name": $0.1] }, "mac": true]
    }

    nonisolated static func type(_ b: Data) -> String? {
        if b.count < 60 { return nil }
        let x = [UInt8](b.prefix(12))
        if x[0] == 0x89, x[1] == 0x50 { return "image/png" }
        if x[0] == 0xFF, x[1] == 0xD8 { return "image/jpeg" }
        if x[0] == 0x47, x[1] == 0x49 { return "image/gif" }
        if x[0] == 0, x[1] == 0, x[2] == 1 { return "image/x-icon" }
        if x[0] == 0x52, x[8] == 0x57 { return "image/webp" }
        let t = String(decoding: b.prefix(1000), as: UTF8.self).trimmingCharacters(in: .whitespacesAndNewlines)
        return t.hasPrefix("<svg") || (t.hasPrefix("<?xml") || t.hasPrefix("<!")) && t.contains("<svg") ? "image/svg+xml" : nil
    }
}
