import AppKit
import WebKit

/// --prueba=carpeta: usa el navegador solo, comprueba lo importante y deja capturas. Lo ejecuta GitHub en un Mac de verdad.
@MainActor enum Trial {
    private static var bad = 0
    private static func check(_ n: String, _ ok: Bool, _ more: String = "") { print(ok ? "bien" : "MAL ", n, more); if !ok { bad += 1 } }
    private static func wait(_ s: Double, _ until: () async -> Bool = { false }) async { let e = Date().addingTimeInterval(s); while Date() < e { if await until() { return }; try? await Task.sleep(nanoseconds: 150_000_000) } }
    private static func js(_ t: Tab, _ s: String) async -> Any? { do { return try await t.web?.evaluateJavaScript(s) } catch { print("  ", (error as NSError).userInfo["WKJavaScriptExceptionMessage"] ?? error); return nil } }
    private static func asyncJs(_ t: Tab, _ s: String) async -> Any? { do { return try await t.web?.callAsyncJavaScript(s, contentWorld: .page) } catch { print("  ", (error as NSError).userInfo["WKJavaScriptExceptionMessage"] ?? error); return nil } }
    private static func loaded(_ t: Tab, _ s: Double = 25) async { await wait(0.6); await wait(s) { !(t.web?.isLoading ?? true) }; await wait(1.2) }

    static func run(_ b: Browser, _ out: URL) async {
        setbuf(stdout, nil)
        func photo(_ n: String) async {
            await wait(0.5); b.window.displayIfNeeded()
            let p = Process(); p.executableURL = URL(fileURLWithPath: "/usr/sbin/screencapture"); p.arguments = ["-x", "-o", "-l\(b.window.windowNumber)", out.appendingPathComponent(n + ".png").path]; try? p.run()
            await wait(8) { !p.isRunning }; if p.isRunning { p.terminate() }
            if !FileManager.default.fileExists(atPath: out.appendingPathComponent(n + ".png").path), let i = try? await b.cur?.web?.takeSnapshot(configuration: nil), let t = i.tiffRepresentation { try? NSBitmapImageRep(data: t)?.representation(using: .png, properties: [:])?.write(to: out.appendingPathComponent(n + "-web.png")) }
        }
        func light() async -> Double {
            guard let i = try? await b.cur?.web?.takeSnapshot(configuration: nil), let t = i.tiffRepresentation, let r = NSBitmapImageRep(data: t) else { return -1 }
            var s = 0.0, n = 0.0
            for x in stride(from: 5, to: r.pixelsWide - 5, by: 23) { for y in stride(from: 5, to: r.pixelsHigh - 5, by: 23) { if let c = r.colorAt(x: x, y: y)?.usingColorSpace(.sRGB) { s += 0.3 * c.redComponent + 0.59 * c.greenComponent + 0.11 * c.blueComponent; n += 1 } } }
            return s / max(1, n)
        }
        print("macOS", ProcessInfo.processInfo.operatingSystemVersionString, Browser.agent)
        let t0 = Date(); await Shield.whenReady(); check("se puede navegar enseguida", t0.timeIntervalSinceNow > -3, String(format: "%.1f s", -t0.timeIntervalSinceNow)); await wait(75) { Shield.lists.count == 4 }
        check("listas compiladas", Shield.lists.count == 4, "\(Shield.lists.count) en \(Int(-t0.timeIntervalSinceNow)) s")

        let yt = b.open("https://www.youtube.com/watch?v=aqz-KE-bpKQ"); await loaded(yt); await wait(5); print("   YouTube:", await js(yt, "(()=>{const v=document.querySelector('video');return v?v.currentTime+' s, '+v.videoWidth+'x'+v.videoHeight:'sin vídeo'})()") ?? "?"); await photo("7-youtube")
        // En algunos Mac de GitHub macOS no termina de entrar, ni con un programa vacío: entonces solo se mira que Zarpa salga bien de esa.
        func fill(_ t: Tab, _ w: WKWebView, _ s: String) async -> Bool {
            _ = await js(t, s); await wait(12) { w.fullscreenState == .inFullscreen }
            if w.fullscreenState != .inFullscreen { print("   SIN COMPROBAR la pantalla completa: este Mac se queda en el estado", w.fullscreenState.rawValue) }
            return w.fullscreenState == .inFullscreen
        }
        if let w = yt.web {
            let before = w.frame, n = b.tabs.count, press = "(document.querySelector('.ytp-fullscreen-button')?.click(),0)"
            if await fill(yt, w, press) {
                await wait(1); check("pantalla completa", w.frame.height >= (NSScreen.main?.frame.height ?? 9999) - 40, "\(w.frame.size)")
                _ = await js(yt, press); await wait(12) { !w.filling }
            } else { await w.closeAllMediaPresentations(); await wait(12) { !w.filling } }
            await wait(4) { w.superview === b.views }; await wait(1); check("y vuelve a su sitio", !w.filling && w.superview === b.views && w.frame == before && b.tabs.count == n && b.cur === yt, "\(w.fullscreenState.rawValue) \(w.frame) \(before) en \(w.superview.map { "\(type(of: $0))" } ?? "ningún sitio"), \(b.tabs.count) de \(n) pestañas, delante: \(b.cur === yt)"); await photo("7b-tras-pantalla")
        }
        for close in [false, true, false, true] {
            let big = b.open("https://example.com/"); await loaded(big); guard let w = big.web else { continue }
            _ = await fill(big, w, "(document.documentElement.requestFullscreen(),0)")
            if close { b.close(big); await wait(15) { w.superview == nil }; check("cerrar una pestaña a pantalla completa", !w.filling && w.superview == nil && b.cur?.web?.isHidden == false, "\(w.fullscreenState.rawValue)") }
            else { b.select(yt); await wait(15) { !w.filling && w.isHidden }; check("pasar a otra pestaña la quita", !w.filling && w.isHidden && yt.web?.isHidden == false, "\(w.fullscreenState.rawValue)"); b.close(big); await wait(0.5) }
        }
        await wait(32)
        print(bad == 0 ? "TODO BIEN" : "\(bad) MAL"); exit(bad == 0 ? 0 : 1)
    }
}
