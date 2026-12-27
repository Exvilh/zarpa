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

        // Páginas propias
        let home = b.cur!; await loaded(home)
        check("inicio", await js(home, "$('fs').children.length") as? Int == Wallpaper.all.count)
        _ = await js(home, "chrome.webview.postMessage({t:'acceso',op:'poner',url:'https://es.wikipedia.org/',title:''});chrome.webview.postMessage({t:'acceso',op:'poner',url:'https://github.com/',title:''});0")
        await wait(15) { (await js(home, "datos.length===2&&datos.every(d=>d.Icon)") as? Bool) == true }
        check("webs del inicio con su icono", (await js(home, "datos.length===2&&datos.every(d=>d.Icon)") as? Bool) == true)
        _ = await js(home, "$('pe').click();document.querySelectorAll('#we input').forEach(i=>i.click());$('dl').click();0"); await wait(0.8)
        check("widgets", await js(home, "$('wi').children.length") as? Int == 5)
        _ = await js(home, "(()=>{const i=document.querySelector('.w-tiempo input');i.value='Sevilla';i.form.requestSubmit()})();0"); await wait(10) { (await js(home, "!!document.querySelector('.wt')") as? Bool) == true }
        check("el tiempo", (await js(home, "!!document.querySelector('.wt')") as? Bool) == true)
        await photo("1-inicio")
        let set = b.open(Pages.settings); await loaded(set)
        check("ajustes", await js(set, "document.querySelectorAll('nav a').length") as? Int == 9)
        await photo("2-ajustes")
        _ = await js(set, "pide('tono','vivo');pide('tema','electrico');0"); await wait(1); check("cambiar de tono", Themes.tone.id == "vivo" && Themes.current.id == "electrico"); await photo("3-vivo")
        _ = await js(set, "pide('tono','claro');0"); await wait(1); await photo("4-claro")
        _ = await js(set, "pide('tono','oscuro');pide('tema','zarpa');0"); await wait(0.5)

        // Navegar
        let web = b.open("https://example.com/?utm_source=x&a=1"); await loaded(web)
        check("quita los códigos de seguimiento", web.url == "https://example.com/?a=1", web.url)
        let shut = { (u: String) in "return await new Promise(r=>{const s=document.createElement('script');s.src='\(u)';s.onload=()=>r('entra');s.onerror=()=>r('fuera');document.head.append(s);setTimeout(()=>r('nada'),9000)})" }
        check("bloquea anuncios", await asyncJs(web, shut("https://pagead2.googlesyndication.com/pagead/js/adsbygoogle.js")) as? String == "fuera")
        check("bloquea rastreadores", await asyncJs(web, shut("https://www.google-analytics.com/analytics.js")) as? String == "fuera")
        check("deja pasar lo demás", await asyncJs(web, shut("https://cdn.jsdelivr.net/npm/vue@3/dist/vue.global.prod.js")) as? String == "entra")
        check("disfraz", await js(web, "navigator.globalPrivacyControl===true") as? Bool == true)
        check("no se ve el puente desde la web", await js(web, "typeof webkit==='undefined'||!webkit.messageHandlers||!webkit.messageHandlers.zarpa") as? Bool == true)
        _ = await js(web, "location.href='zarpa://propia/ajustes.html';0"); await wait(1.5); check("una web no abre las páginas propias", web.url.hasPrefix("https://example.com"), web.url)
        check("ventana de anuncios", Shield.isAdPopup(URL(string: "https://www.popads.net/x")!, opener: URL(string: "https://example.com")) && !Shield.isAdPopup(URL(string: "https://accounts.google.com/x")!, opener: URL(string: "https://example.com")))
        var l = await light(); check("oscurece una web blanca", l >= 0 && l < 0.35, String(format: "%.2f", l)); await photo("5-ejemplo")
        print("   motor de colores:", await js(web, "CSS.supports('-apple-color-filter','apple-invert-lightness()')") ?? "?")
        check("ajustes empieza arriba", await js(set, "scrollY") as? Int == 0)
        let wiki = b.open("https://es.wikipedia.org/wiki/Panthera_leo"); await loaded(wiki); await wait(1); l = await light(); check("oscurece Wikipedia", l >= 0 && l < 0.4, String(format: "%.2f", l)); await photo("6-wikipedia")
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
        for close in [false, true] {
            let big = b.open("https://example.com/"); await loaded(big); guard let w = big.web else { continue }
            _ = await fill(big, w, "(document.documentElement.requestFullscreen(),0)")
            if close { b.close(big); await wait(15) { w.superview == nil }; check("cerrar una pestaña a pantalla completa", !w.filling && w.superview == nil && b.cur?.web?.isHidden == false, "\(w.fullscreenState.rawValue)") }
            else { b.select(yt); await wait(15) { !w.filling && w.isHidden }; check("pasar a otra pestaña la quita", !w.filling && w.isHidden && yt.web?.isHidden == false, "\(w.fullscreenState.rawValue)"); b.close(big); await wait(0.5) }
        }
        b.open("https://github.com/Exvilh/zarpa"); await loaded(b.cur!); await photo("8-github")
        check("visitas contadas", Store.uses.keys.contains("es.wikipedia.org"))
        // Clics de verdad en la ventana, no llamadas al programa
        func click(_ x: CGFloat, _ y: CGFloat) async {
            let p = NSPoint(x: x, y: b.window.contentView!.bounds.height - y)
            for k in [NSEvent.EventType.leftMouseDown, .leftMouseUp] { if let e = NSEvent.mouseEvent(with: k, location: p, modifierFlags: [], timestamp: ProcessInfo.processInfo.systemUptime, windowNumber: b.window.windowNumber, context: nil, eventNumber: 0, clickCount: 1, pressure: 1) { NSApp.postEvent(e, atStart: false) } }
            await wait(0.6)
        }
        await click(140, 22); check("clic en la primera pestaña", b.cur === b.tabs.first)
        let c0 = b.tabs.count, w0 = min(220, (b.window.frame.width - 86 - 44) / CGFloat(c0)); await click(80 + w0 * CGFloat(c0) + 19, 22); check("clic en el más", b.tabs.count == c0 + 1)
        await click(80 + min(220, (b.window.frame.width - 86 - 44) / CGFloat(c0 + 1)) * 2 - 18, 22); check("clic en la equis", b.tabs.count == c0)
        b.go("https://www.w3schools.com/html/mov_bbb.mp4"); let v = b.cur!; await loaded(v); await wait(5) { v.title == "mov_bbb.mp4" }; check("un vídeo suelto lleva su nombre", v.title == "mov_bbb.mp4", v.title); await wait(1); _ = await js(v, "document.querySelector('video')?.play();0"); await wait(2)
        check("reproduce vídeo", (await js(v, "document.querySelector('video')?.currentTime") as? Double ?? 0) > 0.5)
        print("   DRM:", await asyncJs(web, "return await navigator.requestMediaKeySystemAccess('com.apple.fps',[{initDataTypes:['skd','sinf'],videoCapabilities:[{contentType:'video/mp4; codecs=\"avc1.42E01E\"'}]}]).then(a=>a.keySystem,e=>String(e))") ?? "?")
        let p0 = b.tabs.count; _ = await js(web, "setTimeout(()=>window.open('https://example.org/'),2500);0"); await wait(3.5); check("no se abren ventanas solas", b.tabs.count == p0)
        Memory.pretend = 4; for t in b.tabs where t !== b.cur { t.seen = .distantPast }
        let live = b.tabs.filter { $0.web != nil }.count; b.unload(); await wait(2.5); let left = b.tabs.filter { $0.web != nil }.count
        check("con poca memoria descarga las olvidadas", left < live && left <= 4, "\(live) → \(left)")
        b.select(wiki); await loaded(wiki); check("y vuelven al pulsarlas", wiki.web?.url?.host == "es.wikipedia.org"); Memory.pretend = nil
        Store.s.Glow = 100; Store.s.GlowByHour = false; b.select(web); await wait(0.3); b.warm(); await wait(1); await photo("9-calida"); Store.s.Glow = 0; b.warm()
        await wait(10)
        print(bad == 0 ? "TODO BIEN" : "\(bad) MAL"); exit(bad == 0 ? 0 : 1)
    }
}
