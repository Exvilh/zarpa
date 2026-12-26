import AppKit
import WebKit
// Sonda de desarrollo: qué sabe hacer WebKit en este Mac.
let app = NSApplication.shared
app.setActivationPolicy(.regular)
app.appearance = NSAppearance(named: .darkAqua)
let dir = CommandLine.arguments[1], out = CommandLine.arguments[2]
setbuf(stdout, nil)
print("macOS", ProcessInfo.processInfo.operatingSystemVersionString)
let cfg = WKWebViewConfiguration()
let web = WKWebView(frame: NSRect(x: 0, y: 0, width: 900, height: 600), configuration: cfg)
let win = NSWindow(contentRect: web.frame, styleMask: [.titled], backing: .buffered, defer: false)
win.contentView = web
win.makeKeyAndOrderFront(nil)
let set = NSSelectorFromString("_setColorFilterEnabled:")
print("colorFilter privado:", cfg.preferences.responds(to: set))
let f = Bundle(for: WKPreferences.self)
if let c = NSClassFromString("WKPreferences") as? NSObject.Type {
    let sel = NSSelectorFromString("_internalDebugFeatures")
    for name in ["_features", "_experimentalFeatures", "_internalDebugFeatures"] where c.responds(to: NSSelectorFromString(name)) {
        let l = c.perform(NSSelectorFromString(name))?.takeUnretainedValue() as? [NSObject] ?? []
        print(name, l.count, l.compactMap { $0.value(forKey: "key") as? String }.filter { $0.range(of: "color|dark|idle|adopted|invert", options: [.regularExpression, .caseInsensitive]) != nil })
        for x in l where (x.value(forKey: "key") as? String ?? "").contains("ColorFilter") {
            let s = NSSelectorFromString("_setEnabled:forFeature:")
            if web.configuration.preferences.responds(to: s) {
                typealias F = @convention(c) (NSObject, Selector, Bool, NSObject) -> Void
                unsafeBitCast(web.configuration.preferences.method(for: s), to: F.self)(web.configuration.preferences, s, true, x); print("  encendido", x.value(forKey: "key") ?? "")
            }
        }
        _ = sel
    }
}
func snap(_ name: String) async {
    let c = WKSnapshotConfiguration()
    if let i = try? await web.takeSnapshot(configuration: c), let t = i.tiffRepresentation, let b = NSBitmapImageRep(data: t) { try? b.representation(using: .png, properties: [:])!.write(to: URL(fileURLWithPath: "\(out)/\(name).png")) }
}
let html = """
<!doctype html><title>x</title><style>body{font:18px system-ui;margin:20px}.n{background:#fff;padding:14px;margin:8px 0}.r{background:#c00;color:#fff}.f{background:linear-gradient(#fff,#ddd)}.k{background:#000}.az{color:#00f}</style>
<h1>Texto negro sobre blanco</h1><div class=n>blanco</div><div class="n r">rojo</div><div class="n f">degradado</div><div class="n k">negro</div><a class=az>enlace</a>
<img src="data:image/svg+xml,<svg xmlns='http://www.w3.org/2000/svg' width='90' height='60'><rect width='90' height='60' fill='orange'/></svg>"> <svg width=60 height=60><circle cx=30 cy=30 r=25 /></svg> <input value="campo"> <button>botón</button>
"""
Task { @MainActor in
    for (n, css) in [("0-normal", ""), ("1-filtro", "html{-apple-color-filter:apple-invert-lightness()}"), ("2-negro", "html{-apple-color-filter:apple-invert-lightness()}body,.n:not(.r,.f,.k){background:#000!important}"), ("3-invert", "html{filter:invert(1) hue-rotate(180deg);background:#fff}")] {
        web.loadHTMLString(html + "<style>\(css)</style>", baseURL: URL(string: "https://ejemplo.com"))
        try? await Task.sleep(nanoseconds: 1_500_000_000)
        print(n, (try? await web.evaluateJavaScript("[CSS.supports('-apple-color-filter','apple-invert-lightness()'),getComputedStyle(document.documentElement).getPropertyValue('-apple-color-filter'),typeof requestIdleCallback,'adoptedStyleSheets' in document,matchMedia('(prefers-color-scheme:dark)').matches,navigator.userAgent,navigator.hardwareConcurrency].join(' | ')")) ?? "?")
        await snap(n)
    }
    for x in (try? FileManager.default.contentsOfDirectory(atPath: dir))?.sorted() ?? [] where x.hasSuffix(".json") {
        let t = Date(), s = try! String(contentsOfFile: "\(dir)/\(x)", encoding: .utf8)
        do { let l = try await WKContentRuleListStore.default().compileContentRuleList(forIdentifier: x, encodedContentRuleList: s); print(x, l == nil ? "nada" : "bien", String(format: "%.1f s", -t.timeIntervalSinceNow)) }
        catch { print(x, "ERROR", (error as NSError).userInfo) }
    }
    exit(0)
}
app.run()
