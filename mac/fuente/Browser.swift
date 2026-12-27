import AppKit
import WebKit

@MainActor final class Tab {
    var title = "Nueva pestaña", url = "", icon: NSImage?, web: WKWebView?, state: Any?
    var selected = false, loading = false, fresh = false, opener: URL?, equipped = "", host = "", seen = Date(), downloads = 0, filled = false
    var watch: [NSKeyValueObservation] = []
    weak var from: Tab? // la que la abrió: al cerrarse se vuelve a ella
    var who: (site: String, user: String, when: Date)? // el nombre escrito en una página que aún no pide la contraseña
    var entering: Login? // lo que se acaba de enviar, hasta saber si ha valido
    init(_ u: String) { url = u }
}

@MainActor final class Browser: NSObject, NSWindowDelegate, WKNavigationDelegate, WKUIDelegate, WKScriptMessageHandler, WKDownloadDelegate, NSTextFieldDelegate {
    static let agent: String = {
        let v = Bundle(path: "/Applications/Safari.app")?.infoDictionary?["CFBundleShortVersionString"] as? String ?? "18.5"
        return "Version/\(v) Safari/605.1.15" // el de Safari, que usa este mismo motor: con otro, muchas webs se niegan a abrir
    }()
    var tabs: [Tab] = []
    private(set) var cur: Tab?
    let window: NSWindow
    let views = Box("pag"), keyBox = Box("alto", radius: 14)
    var keyTurn: UUID?, keyOut: Task<Void, Never>?, keyMax = 0, keyQuiet = Date.distantPast, keyTrust = Date.distantPast // recién rellenado no se vuelve a ofrecer; confirmada la identidad, vale dos minutos
    private let root = Box("fondo"), bar = Box("alto"), favs = Box("alto"), info = Box("toque"), wick = Wick(), suggest = Box("alto", radius: 14), addrBox = Box("fondo", radius: 16)
    private var strip: TabStrip!
    private var back: IconButton!, fwd: IconButton!, reload: IconButton!, star: IconButton!, ads: IconButton!, dark: IconButton!, menu: IconButton!, infoClose: IconButton!
    private let addr = AddressField(), lock = NSImageView(), infoText = NSTextField(labelWithString: ""), infoAct = NSButton(title: "", target: nil, action: nil), infoNo = NSButton(title: "", target: nil, action: nil), findField = NSSearchField()
    private var infoRun: (() -> Void)?, infoOther: (() -> Void)?, options: [Page] = [], pick = -1, typing = false, closed: [String] = [], full = false, timer: Timer?, glow = -1.0
    private let pages = Pages(), store: WKWebsiteDataStore
    private var updateText = "", updateState = ""

    init(first: String?) {
        window = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 1280, height: 820), styleMask: [.titled, .closable, .miniaturizable, .resizable, .fullSizeContentView], backing: .buffered, defer: false)
        store = Options.privateStore ? .nonPersistent() : .default()
        super.init()
        window.titlebarAppearsTransparent = true; window.titleVisibility = .hidden; window.isReleasedWhenClosed = false; window.minSize = NSSize(width: 560, height: 380); window.title = "Zarpa"
        window.delegate = self; window.contentView = root; window.tabbingMode = .disallowed
        if Store.s.Frame.isEmpty { window.center() } else { window.setFrame(NSRectFromString(Store.s.Frame), display: false) }
        build(); paint()
        glow = glowNow()
        for p in Store.s.Session { let t = Tab(p.Url); t.title = p.Title.isEmpty ? p.Url : p.Title; tabs.append(t) }
        if first != nil || tabs.isEmpty { tabs.append(Tab(first ?? Pages.start)) }
        select(first != nil ? tabs.last! : tabs[min(max(0, Store.s.SessionIndex), tabs.count - 1)])
        window.makeKeyAndOrderFront(nil)
        Shield.swapped = { [weak self] in guard let s = self else { return }; for t in s.tabs { t.equipped = ""; if let u = t.web?.url, u.scheme != "zarpa" { s.equip(t, u) } } }
        Task { await Shield.load { [weak self] in self?.say("Preparando el bloqueador: tardará unos segundos en quitar todos los anuncios. Solo pasa la primera vez.") }; if infoText.stringValue.hasPrefix("Preparando") { hideInfo() } }
        timer = Timer.scheduledTimer(withTimeInterval: 60, repeats: true) { [weak self] _ in Task { @MainActor in self?.minute() } }
        timer?.tolerance = 10
        Account.changed = { [weak self] in self?.tellSettings() }
        Account.arrived = { [weak self] in guard let s = self else { return }; s.applyTheme(); s.tellStart(); s.applyDark(); s.layout() }
        Task { await Account.sync() }
    }

    // ───────── Ventana ─────────

    private func build() {
        strip = TabStrip(self)
        back = IconButton("chevron.left", "Atrás (⌘[)") { [weak self] in self?.cur?.web?.goBack() }
        fwd = IconButton("chevron.right", "Adelante (⌘])") { [weak self] in self?.cur?.web?.goForward() }
        reload = IconButton("arrow.clockwise", "Recargar (⌘R)") { [weak self] in self?.doReload() }
        star = IconButton("star", "Guardar en favoritos (⌘D)") { [weak self] in self?.toggleFavorite() }
        ads = IconButton("shield.lefthalf.filled", "Bloqueador de anuncios") { [weak self] in self?.showAds() }
        dark = IconButton("moon.fill", "Modo oscuro y luz cálida") { [weak self] in self?.showDark() }
        menu = IconButton("ellipsis", "Menú") { [weak self] in self?.showMenu() }
        infoClose = IconButton("xmark", "Cerrar aviso", size: 10) { [weak self] in self?.hideInfo() }
        addr.isBordered = false; addr.drawsBackground = false; addr.focusRingType = .none; addr.font = .systemFont(ofSize: 14); addr.delegate = self; addr.cell?.isScrollable = true; addr.cell?.wraps = false; addr.lineBreakMode = .byTruncatingTail
        addr.setAccessibilityLabel("Dirección o búsqueda")
        addr.focused = { [weak self] on in guard let s = self else { return }; Motion.run(0.18) { s.addrBox.layer?.borderColor = (on ? Themes.c("color") : .clear).cgColor }; if !on { s.typing = false; s.hideSuggest(); s.refreshBar() } }
        addrBox.layer?.borderWidth = 1.5; addrBox.layer?.borderColor = .clear
        infoAct.isBordered = false; infoAct.target = self; infoAct.action = #selector(infoHit); infoNo.isBordered = false; infoNo.isHidden = true; infoNo.target = self; infoNo.action = #selector(infoNoHit); infoText.lineBreakMode = .byTruncatingTail
        findField.placeholderString = "Buscar en la página"; findField.target = self; findField.action = #selector(findHit); findField.isHidden = true
        for v in [lock, addr, star!] as [NSView] { addrBox.addSubview(v) }
        for v in [back!, fwd!, reload!, addrBox, ads!, dark!, menu!] as [NSView] { bar.addSubview(v) }
        for v in [infoText, infoAct, infoNo, infoClose!, findField] as [NSView] { info.addSubview(v) }
        for v in [views, strip!, bar, favs, info, wick, keyBox, suggest] as [NSView] { root.addSubview(v) }
        info.isHidden = true; suggest.isHidden = true; suggest.layer?.borderWidth = 1; keyBox.isHidden = true; keyBox.layer?.borderWidth = 1
        refreshFavorites()
        root.postsFrameChangedNotifications = true
        NotificationCenter.default.addObserver(self, selector: #selector(resized), name: NSView.frameDidChangeNotification, object: root)
        layout()
    }
    @objc private func resized() { layout() }

    private func layout() {
        let W = root.bounds.width, H = root.bounds.height; var y: CGFloat = 0
        func row(_ v: NSView, _ h: CGFloat) { v.isHidden = h == 0; v.frame = NSRect(x: 0, y: y, width: W, height: h); y += h }
        let left: CGFloat = window.styleMask.contains(.fullScreen) ? 8 : 80
        strip.isHidden = full; if !full { strip.frame = NSRect(x: left, y: 0, width: W - left - 6, height: 40); y = 40 }
        row(bar, full ? 0 : 42)
        wick.frame = NSRect(x: 0, y: y - 2, width: W, height: 2)
        row(favs, full || Store.favorites.isEmpty ? 0 : 32)
        row(info, info.isHidden ? 0 : 34)
        views.frame = NSRect(x: 0, y: y, width: W, height: max(0, H - y)); if let w = cur?.web, !w.filling { w.frame = views.bounds }
        for (n, b) in [back!, fwd!, reload!].enumerated() { b.frame = NSRect(x: 8 + CGFloat(n) * 36, y: 5, width: 34, height: 32) }
        for (n, b) in [menu!, dark!, ads!].enumerated() { b.frame = NSRect(x: W - 42 - CGFloat(n) * 36, y: 5, width: 34, height: 32) }
        addrBox.frame = NSRect(x: 122, y: 5, width: max(80, W - 122 - 122), height: 32)
        lock.frame = NSRect(x: 12, y: 8, width: 16, height: 16); addr.frame = NSRect(x: 36, y: 7, width: addrBox.frame.width - 76, height: 19); star.frame = NSRect(x: addrBox.frame.width - 34, y: 2, width: 30, height: 28)
        infoAct.sizeToFit(); infoNo.sizeToFit(); infoClose.frame = NSRect(x: W - 36, y: 4, width: 26, height: 26); let no: CGFloat = infoNo.isHidden ? 0 : infoNo.frame.width + 14; infoNo.frame = NSRect(x: W - 48 - infoNo.frame.width, y: 7, width: infoNo.frame.width, height: 20); infoAct.frame = NSRect(x: W - 48 - no - infoAct.frame.width, y: 7, width: infoAct.frame.width, height: 20)
        infoText.frame = NSRect(x: 16, y: 8, width: max(0, infoAct.frame.minX - 30), height: 18); findField.frame = NSRect(x: 12, y: 5, width: 280, height: 24)
        placeSuggest(); hideKeys()
    }

    func paint() {
        window.appearance = NSAppearance(named: Themes.light ? .aqua : .darkAqua)
        window.backgroundColor = Themes.c("fondo")
        for b in [root, bar, favs, info, views, suggest, addrBox] { b.paint() }
        suggest.layer?.borderColor = Themes.c("linea").cgColor
        for b in [back!, fwd!, reload!, menu!, infoClose!] { b.paint() }
        addr.textColor = Themes.c("texto"); lock.contentTintColor = Themes.c("tenue"); infoText.textColor = Themes.c("texto"); infoAct.contentTintColor = Themes.c("color"); infoNo.contentTintColor = Themes.c("tenue")
        addr.placeholderAttributedString = NSAttributedString(string: "Busca en Google o escribe una dirección", attributes: [.foregroundColor: Themes.c("tenue"), .font: NSFont.systemFont(ofSize: 14)])
        strip.refresh(); refreshFavorites(); refreshBar()
        for t in tabs { t.web?.underPageBackgroundColor = backOf(t.url) }
    }

    func windowWillClose(_ n: Notification) { NSApp.terminate(nil) }
    func windowDidBecomeKey(_ n: Notification) { if Account.ready, Account.lastTry.timeIntervalSinceNow < -180 { Task { await Account.sync() } } }
    func windowDidEnterFullScreen(_ n: Notification) { layout() }
    func windowDidExitFullScreen(_ n: Notification) { layout() }
    func save(wait: Bool = false) {
        Store.s.Session = Store.s.ClearOnExit ? [] : tabs.map { Page(Url: $0.url, Title: $0.title, When: .distantPast) }
        Store.s.SessionIndex = tabs.firstIndex { $0 === cur } ?? 0
        if !window.styleMask.contains(.fullScreen) { Store.s.Frame = NSStringFromRect(window.frame) }
        Store.saveSettings(wait: wait); Store.saveHistory(wait: wait)
    }

    private var day = Calendar.current.startOfDay(for: Date()), nextLists = Date().addingTimeInterval(60)
    private func minute() {
        save()
        let g = glowNow(); if g != glow { applyDark() }
        let d = Calendar.current.startOfDay(for: Date()); if d != day { day = d; if Store.s.ThemeDaily { applyTheme() } }
        unload()
        if Account.ready, Account.lastTry.timeIntervalSinceNow < -900 { Task { await Account.sync() } }
        guard Date() > nextLists, !Options.testing else { return }
        nextLists = Date().addingTimeInterval(3600)
        Task {
            if Shield.date.timeIntervalSinceNow < -4 * 86400 { try? await Shield.update() }
            if Store.s.UpdateNotice, Store.s.UpdateChecked.timeIntervalSinceNow < -86400, let r = try? await Updater.check() { say("Ha salido Zarpa \(r.version).", "Actualizar") { [weak self] in self?.open(Pages.settings + "?actualiza") } ; Store.s.UpdateChecked = Date() }
        }
    }

    /// Con poca memoria, las pestañas más olvidadas se descargan; al pulsarlas vuelven donde estaban.
    func unload() {
        guard Memory.saving else { return }
        var alive = tabs.filter { $0.web != nil }.count
        for t in tabs.sorted(by: { $0.seen < $1.seen }) where t !== cur && t.web?.filling == false && !t.loading && !t.fresh && t.downloads == 0 {
            if alive <= 4 && t.seen.timeIntervalSinceNow > -600 { break }
            guard let w = t.web, w.cameraCaptureState == .none, w.microphoneCaptureState == .none else { continue }
            alive -= 1
            Task {
                // Con algo a medio escribir o sonando, se queda.
                let busy = "[...document.querySelectorAll('textarea,input:not([type]),input[type=text],input[type=email],[contenteditable=true]')].some(e=>!/search|combobox/.test(e.getAttribute('role')||'')&&(e.value??e.textContent).trim()&&e.getClientRects().length)||[...document.querySelectorAll('video,audio')].some(v=>!v.paused&&!v.muted)"
                guard (try? await w.evaluateJavaScript(busy, in: nil, contentWorld: Shield.world)) as? Bool == false, t !== cur, t.web === w else { return }
                t.state = w.interactionState; drop(t)
            }
        }
    }
    /// Quitar una página mientras ocupa la pantalla rompe WebKit: primero que vuelva a la ventana.
    private func unfill(_ w: WKWebView, _ then: @escaping @MainActor (WKWebView) -> Void) {
        guard w.filling else { then(w); return }
        Task {
            for _ in 0..<40 where w.fullscreenState == .enteringFullscreen { try? await Task.sleep(nanoseconds: 50_000_000) } // a medio entrar, se quedaría en blanco
            await w.closeAllMediaPresentations()
            for _ in 0..<100 where w.filling { try? await Task.sleep(nanoseconds: 50_000_000) }
            then(w)
        }
    }
    private func drop(_ t: Tab) { t.watch = []; t.web?.navigationDelegate = nil; t.web?.uiDelegate = nil; t.web?.configuration.userContentController.removeAllScriptMessageHandlers(); if let w = t.web { let v = ProcessInfo.processInfo.environment["VARIANTE"] ?? "A", f = t.filled; unfill(w) { w in
            if !f || v == "A" { w.removeFromSuperview(); return }
            if v == "B" { w.removeFromSuperview() } else { w.isHidden = true }
            Task { try? await Task.sleep(nanoseconds: 30_000_000_000); w.removeFromSuperview(); print("   soltada", v) }
        } }; t.filled = false; t.web = nil; t.equipped = ""; t.loading = false }

    // ───────── Pestañas ─────────

    @discardableResult func open(_ url: String, background: Bool = false) -> Tab {
        let t = Tab(url)
        tabs.insert(t, at: (tabs.firstIndex { $0 === cur } ?? tabs.count - 1) + 1)
        if background { t.title = "Cargando…"; create(t); strip.sync() } else { select(t) }
        return t
    }

    func select(_ t: Tab) {
        cur?.seen = Date(); cur = t; t.seen = Date()
        for x in tabs { x.selected = x === t; if x !== t, let w = x.web { unfill(w) { [weak self] w in if self?.cur?.web !== w { w.isHidden = true } } } }
        if t.web == nil { create(t) }
        if let w = t.web { if !w.filling { w.frame = views.bounds }; w.isHidden = false }
        typing = false; strip.sync(); refreshBar(); hideSuggest(); hideKeys()
        if t.url.hasPrefix(Pages.start) { window.makeFirstResponder(addr) } else { window.makeFirstResponder(t.web) }
    }

    private func create(_ t: Tab, with given: WKWebViewConfiguration? = nil) {
        let c = given ?? WKWebViewConfiguration()
        if given == nil { c.websiteDataStore = store; c.setURLSchemeHandler(pages, forURLScheme: "zarpa"); c.applicationNameForUserAgent = Self.agent; c.defaultWebpagePreferences.preferredContentMode = .desktop }
        c.userContentController = WKUserContentController()
        c.userContentController.add(self, contentWorld: Shield.world, name: "zarpa")
        let p = c.preferences
        p.isElementFullscreenEnabled = true; p.javaScriptCanOpenWindowsAutomatically = false; p.isFraudulentWebsiteWarningEnabled = Store.s.SafeBrowsing
        Engine.prepare(p)
        c.mediaTypesRequiringUserActionForPlayback = []
        let w = WKWebView(frame: views.bounds, configuration: c)
        w.autoresizingMask = [.width, .height]; w.navigationDelegate = self; w.uiDelegate = self; w.allowsBackForwardNavigationGestures = true; w.allowsMagnification = true
        w.underPageBackgroundColor = backOf(t.url)
        if #available(macOS 13.3, *) { w.isInspectable = true }
        t.web = w; views.addSubview(w); w.isHidden = t !== cur
        t.watch = [
            w.observe(\.title) { [weak self, weak t] w, _ in MainActor.assumeIsolated { guard let t else { return }; if let s = w.title, !s.isEmpty { t.title = s }; self?.strip.refresh(t); if t === self?.cur { self?.window.title = t.title } } },
            w.observe(\.url) { [weak self, weak t] w, _ in MainActor.assumeIsolated { guard let t, let u = w.url else { return }; t.url = u.absoluteString; if t === self?.cur { self?.refreshBar() } } },
            w.observe(\.canGoBack) { [weak self, weak t] _, _ in MainActor.assumeIsolated { if let s = self, t === s.cur { s.refreshBar() } } },
            w.observe(\.canGoForward) { [weak self, weak t] _, _ in MainActor.assumeIsolated { if let s = self, t === s.cur { s.refreshBar() } } },
            w.observe(\.isLoading) { [weak self, weak t] w, _ in MainActor.assumeIsolated { guard let t else { return }; t.loading = w.isLoading; self?.strip.refresh(t); if t === self?.cur { self?.refreshBar() } } },
            w.observe(\.fullscreenState) { [weak self] w, _ in MainActor.assumeIsolated { self?.fullscreen(w) } },
        ]
        guard given == nil else { return }
        if let s = t.state { t.state = nil; w.interactionState = s; if w.url != nil { return } }
        if let u = URL(string: t.url) ?? URL(string: Pages.start) { w.load(URLRequest(url: u)) }
    }
    /// A pantalla completa, WebKit saca la página de la ventana y luego la devuelve. Si macOS falla a medias, no la devuelve: se le deja un momento y se recoge.
    private func fullscreen(_ w: WKWebView) {
        print("   estado", w.fullscreenState.rawValue); if w.filling { tab(w)?.filled = true }
        guard !w.filling else { return }
        layout()
        Task { [weak self] in try? await Task.sleep(nanoseconds: 1_000_000_000); self?.recover(w) }
    }
    private func recover(_ w: WKWebView) {
        guard let t = tab(w), !w.filling, w.superview !== views else { return }
        w.removeFromSuperview(); views.addSubview(w); w.frame = views.bounds; w.isHidden = t !== cur
        // Lo que WebKit dejó guardándole el sitio taparía las demás pestañas.
        if !tabs.contains(where: { $0.web?.filling == true }) { for v in views.subviews where !(v is WKWebView) { v.removeFromSuperview() } }
        if t === cur, !typing { window.makeFirstResponder(w) }
    }

    func close(_ t: Tab) {
        guard let i = tabs.firstIndex(where: { $0 === t }) else { return }
        if !t.url.hasPrefix(Pages.root), !t.url.isEmpty, !t.fresh { closed.append(t.url) }
        tabs.remove(at: i); drop(t)
        if tabs.isEmpty { cur = nil; open(Pages.start) } else if t === cur { cur = nil; select(tabs.first { $0 === t.from } ?? tabs[min(i, tabs.count - 1)]) } else { strip.sync() }
    }

    private func tab(_ w: WKWebView) -> Tab? { tabs.first { $0.web === w } }

    // ───────── Navegación ─────────

    static func resolve(_ text: String) -> String {
        let s = text.trimmingCharacters(in: .whitespacesAndNewlines)
        if s.range(of: "^(https?|file|about):", options: [.regularExpression, .caseInsensitive]) != nil { return s }
        if !s.contains(" "), let u = URL(string: "http://" + s), let h = u.host {
            if h == "localhost" || h.range(of: #"^\d+\.\d+\.\d+\.\d+$"#, options: .regularExpression) != nil { return "http://" + s }
            let p = h.split(separator: "."); if p.count > 1, p.last!.count > 1, !p.last!.last!.isNumber, !h.hasSuffix(".") { return "https://" + s }
        }
        return search(s)
    }
    static func search(_ s: String) -> String { var a = CharacterSet.alphanumerics; a.insert(charactersIn: "-._~"); return "https://www.google.com/search?q=" + (s.addingPercentEncoding(withAllowedCharacters: a) ?? "") }

    func go(_ text: String) {
        guard !text.trimmingCharacters(in: .whitespaces).isEmpty else { return }
        typing = false; hideSuggest()
        let u = URL(string: Self.resolve(text)) ?? URL(string: Self.search(text))!
        guard let w = cur?.web else { open(u.absoluteString); return }
        window.makeFirstResponder(w)
        if u.isFileURL { w.loadFileURL(u, allowingReadAccessTo: u) } else { w.load(URLRequest(url: u)) }
    }
    func doReload() { guard let w = cur?.web else { return }; if w.isLoading { w.stopLoading() } else { Motion.pop(reload, from: 0.6); if w.url == nil, let u = URL(string: cur!.url) { w.load(URLRequest(url: u)) } else { w.reload() } } }

    func webView(_ w: WKWebView, decidePolicyFor a: WKNavigationAction, preferences p: WKWebpagePreferences, decisionHandler done: @escaping @MainActor @Sendable (WKNavigationActionPolicy, WKWebpagePreferences) -> Void) {
        guard let t = tab(w), let u = a.request.url else { done(.cancel, p); return }
        let s = u.scheme?.lowercased() ?? "", main = a.targetFrame?.isMainFrame ?? false
        // Una web no puede abrir las páginas propias, ni dentro de ella ni por encima.
        if s == "zarpa", !main || (a.sourceFrame.securityOrigin.protocol != "zarpa" && a.navigationType == .linkActivated) || (a.navigationType == .other && t.host != "" && a.sourceFrame.securityOrigin.protocol.hasPrefix("http")) { done(.cancel, p); return }
        if a.shouldPerformDownload { done(.download, p); return }
        if a.navigationType == .linkActivated, a.modifierFlags.contains(.command) || a.buttonNumber == 4 || a.buttonNumber == 2, s.hasPrefix("http") { open(u.absoluteString, background: !a.modifierFlags.contains(.shift)); done(.cancel, p); return }
        if !["http", "https", "zarpa", "about", "blob", "data", "file", "javascript"].contains(s) {
            done(.cancel, p)
            if a.navigationType == .linkActivated, let app = NSWorkspace.shared.urlForApplication(toOpen: u) { say("Esta web quiere abrir \(FileManager.default.displayName(atPath: app.path)).", "Abrir") { NSWorkspace.shared.open(u) } }
            return
        }
        guard main else { done(.allow, p); return }
        if t.fresh, Shield.isAdPopup(u, opener: t.opener) { done(.cancel, p); close(t); return }
        if a.request.httpMethod == "GET", let c = Shield.clean(u) { done(.cancel, p); w.load(URLRequest(url: c)); return }
        Task {
            if s != "zarpa" { await Shield.whenReady() }
            equip(t, u); done(.allow, p)
        }
    }
    private func equip(_ t: Tab, _ u: URL) {
        guard let w = t.web else { return }
        t.equipped = Shield.equip(w.configuration.userContentController, host: u.host?.noWww, mine: u.scheme == "zarpa", glow: glow, had: t.equipped)
        w.underPageBackgroundColor = backOf(u.absoluteString)
    }
    private func backOf(_ u: String) -> NSColor { u.hasPrefix(Pages.root) ? Themes.c("pag") : Shield.darkOff(URL(string: u)?.host?.noWww) ? .white : .black }

    func webView(_ w: WKWebView, decidePolicyFor r: WKNavigationResponse) async -> WKNavigationResponsePolicy {
        let h = (r.response as? HTTPURLResponse)?.value(forHTTPHeaderField: "Content-Disposition") ?? ""
        return !r.canShowMIMEType || h.lowercased().hasPrefix("attachment") ? .download : .allow
    }
    func webView(_ w: WKWebView, didCommit n: WKNavigation!) {
        if w === cur?.web { hideKeys(); keyQuiet = .distantPast }
        guard let t = tab(w), let u = w.url, u.scheme?.hasPrefix("http") == true else { return }
        // Un vídeo o una imagen sueltos no traen título ni avisan de que han terminado: llevan el nombre del archivo.
        Task { try? await Task.sleep(nanoseconds: 1_500_000_000)
            guard w.url == u, (w.title ?? "").isEmpty else { return }
            t.title = u.lastPathComponent.count > 1 ? u.lastPathComponent : u.host ?? u.absoluteString; strip.refresh(t); if t === cur { window.title = t.title } }
    }
    func webView(_ w: WKWebView, didFinish n: WKNavigation!) {
        guard let t = tab(w), let u = w.url, u.scheme?.hasPrefix("http") == true else { return }
        t.fresh = false; afterEntering(t)
        let h = u.host ?? ""
        Store.visit(u.absoluteString, w.title ?? "", arriving: h != t.host); if h != t.host { t.icon = nil }; t.host = h
        Task {
            t.icon = await Apps.tabIcon(w); strip.refresh(t)
            if Store.s.ShowApps, await Apps.grab(u.absoluteString, from: w) { tellStart() }
        }
    }
    func webView(_ w: WKWebView, didFailProvisionalNavigation n: WKNavigation!, withError e: Error) {
        let x = e as NSError
        if x.code == NSURLErrorCancelled || x.domain == "WebKitErrorDomain" && [102, 104, 204].contains(x.code) { return }
        let to = (x.userInfo[NSURLErrorFailingURLErrorKey] as? URL)?.absoluteString ?? tab(w)?.url ?? ""
        let esc = { (s: String) in s.replacingOccurrences(of: "&", with: "&amp;").replacingOccurrences(of: "<", with: "&lt;").replacingOccurrences(of: "\"", with: "&quot;") }
        w.loadSimulatedRequest(URLRequest(url: URL(string: to) ?? URL(string: "about:blank")!), responseHTML: "<!DOCTYPE html><meta charset=utf-8><meta name=color-scheme content=dark><title>No se puede abrir</title><style>\(Themes.css)body{background:var(--pag);color:var(--texto);font:16px/1.5 system-ui;display:grid;place-content:center;min-height:90vh;max-width:52ch;margin:auto;padding:24px}h1{font-size:26px;margin:0 0 8px}p{color:var(--tenue);margin:0 0 22px}a{color:var(--color)}</style><h1>No se puede abrir esta página</h1><p>\(esc(x.localizedDescription))</p><a href=\"\(esc(to))\">Volver a intentarlo</a>")
    }
    func webViewWebContentProcessDidTerminate(_ w: WKWebView) { if let t = tab(w) { say("La pestaña «\(t.title)» se ha cerrado inesperadamente.", "Recargar") { w.reload() } } }
    func webView(_ w: WKWebView, respondTo c: URLAuthenticationChallenge) async -> (URLSession.AuthChallengeDisposition, URLCredential?) {
        guard [NSURLAuthenticationMethodHTTPBasic, NSURLAuthenticationMethodHTTPDigest].contains(c.protectionSpace.authenticationMethod), c.previousFailureCount < 3 else { return (.performDefaultHandling, nil) }
        let a = NSAlert(), u = NSTextField(frame: NSRect(x: 0, y: 30, width: 260, height: 24)), p = NSSecureTextField(frame: NSRect(x: 0, y: 0, width: 260, height: 24)), v = NSView(frame: NSRect(x: 0, y: 0, width: 260, height: 54))
        a.messageText = "\(c.protectionSpace.host) pide usuario y contraseña"; u.placeholderString = "Usuario"; p.placeholderString = "Contraseña"; v.addSubview(u); v.addSubview(p); a.accessoryView = v; a.addButton(withTitle: "Entrar"); a.addButton(withTitle: "Cancelar")
        return await a.beginSheetModal(for: window) == .alertFirstButtonReturn ? (.useCredential, URLCredential(user: u.stringValue, password: p.stringValue, persistence: .forSession)) : (.cancelAuthenticationChallenge, nil)
    }

    // ───────── Ventanas que abren las webs ─────────

    func webView(_ w: WKWebView, createWebViewWith c: WKWebViewConfiguration, for a: WKNavigationAction, windowFeatures f: WKWindowFeatures) -> WKWebView? {
        let from = tab(w), u = a.request.url
        if let u, Shield.isAdPopup(u, opener: w.url) { return nil }
        let t = Tab(u?.absoluteString ?? "about:blank")
        t.title = "Cargando…"; t.fresh = true; t.opener = w.url; t.from = from
        tabs.insert(t, at: (tabs.firstIndex { $0 === from } ?? tabs.count - 1) + 1)
        create(t, with: c) // la misma configuración conserva window.opener: lo necesitan los inicios de sesión emergentes
        if let u { equip(t, u) }
        if a.modifierFlags.contains(.command) { strip.sync() } else { select(t) }
        return t.web
    }
    func webViewDidClose(_ w: WKWebView) { if let t = tab(w) { offerKey(t); close(t) } }
    private func alert(_ w: WKWebView, _ text: String, cancel: Bool, field: NSTextField? = nil) async -> Bool {
        let a = NSAlert(); a.messageText = w.url?.host ?? "Esta página"; a.informativeText = String(text.prefix(2000)); a.addButton(withTitle: "Aceptar"); if cancel { a.addButton(withTitle: "Cancelar") }; a.accessoryView = field
        return await a.beginSheetModal(for: window) == .alertFirstButtonReturn
    }
    func webView(_ w: WKWebView, runJavaScriptAlertPanelWithMessage m: String, initiatedByFrame f: WKFrameInfo) async { _ = await alert(w, m, cancel: false) }
    func webView(_ w: WKWebView, runJavaScriptConfirmPanelWithMessage m: String, initiatedByFrame f: WKFrameInfo) async -> Bool { await alert(w, m, cancel: true) }
    func webView(_ w: WKWebView, runJavaScriptTextInputPanelWithPrompt m: String, defaultText d: String?, initiatedByFrame f: WKFrameInfo) async -> String? {
        let i = NSTextField(frame: NSRect(x: 0, y: 0, width: 280, height: 24)); i.stringValue = d ?? ""
        return await alert(w, m, cancel: true, field: i) ? i.stringValue : nil
    }
    func webView(_ w: WKWebView, runOpenPanelWith p: WKOpenPanelParameters, initiatedByFrame f: WKFrameInfo) async -> [URL]? {
        let o = NSOpenPanel(); o.allowsMultipleSelection = p.allowsMultipleSelection; o.canChooseDirectories = p.allowsDirectories; o.canChooseFiles = true
        return await o.beginSheetModal(for: window) == .OK ? o.urls : nil
    }

    // ───────── Descargas ─────────

    private var files: [ObjectIdentifier: (URL, Tab?)] = [:]
    func webView(_ w: WKWebView, navigationAction a: WKNavigationAction, didBecome d: WKDownload) { begin(d, w) }
    func webView(_ w: WKWebView, navigationResponse r: WKNavigationResponse, didBecome d: WKDownload) { begin(d, w) }
    private func begin(_ d: WKDownload, _ w: WKWebView) { d.delegate = self; let t = tab(w); t?.downloads += 1; files[ObjectIdentifier(d)] = (URL(fileURLWithPath: "/"), t); if let t, t.fresh, w.url == nil { t.downloads = 0; close(t) } }
    func download(_ d: WKDownload, decideDestinationUsing r: URLResponse, suggestedFilename n: String) async -> URL? {
        let dir = Options.downloads ?? FileManager.default.urls(for: .downloadsDirectory, in: .userDomainMask)[0]
        let name = n.replacingOccurrences(of: "/", with: "_"), base = (name as NSString).deletingPathExtension, ext = (name as NSString).pathExtension
        var u = dir.appendingPathComponent(name), k = 1
        while FileManager.default.fileExists(atPath: u.path) { u = dir.appendingPathComponent("\(base) (\(k))" + (ext.isEmpty ? "" : "." + ext)); k += 1 }
        files[ObjectIdentifier(d)]?.0 = u
        say("Descargando \(u.lastPathComponent)…")
        return u
    }
    func downloadDidFinish(_ d: WKDownload) {
        guard let (u, t) = files.removeValue(forKey: ObjectIdentifier(d)) else { return }
        t?.downloads -= 1
        // Como hace cualquier navegador: macOS comprobará el archivo antes de abrirlo.
        var x = u; var v = URLResourceValues(); v.quarantineProperties = [kLSQuarantineAgentNameKey as String: "Zarpa", kLSQuarantineTypeKey as String: kLSQuarantineTypeWebDownload]; try? x.setResourceValues(v)
        say("Descargado: \(u.lastPathComponent)", "Mostrar en Finder") { NSWorkspace.shared.activateFileViewerSelecting([u]) }
    }
    func download(_ d: WKDownload, didFailWithError e: Error, resumeData: Data?) { if let (u, t) = files.removeValue(forKey: ObjectIdentifier(d)) { t?.downloads -= 1; say("No se pudo descargar \(u.lastPathComponent): \(e.localizedDescription)") } }

    // ───────── Barra ─────────

    func refreshBar() {
        let u = cur?.url ?? "", own = u.hasPrefix(Pages.root)
        if !typing { addr.stringValue = own ? "" : u }
        back.isEnabled = cur?.web?.canGoBack ?? false; fwd.isEnabled = cur?.web?.canGoForward ?? false
        wick.on = cur?.loading == true; reload.set(cur?.loading == true ? "xmark" : "arrow.clockwise")
        lock.image = NSImage(systemSymbolName: own || u.isEmpty ? "magnifyingglass" : u.hasPrefix("https:") ? "lock.fill" : "exclamationmark.triangle", accessibilityDescription: nil)
        let fav = Store.favorites.contains { $0.Url == u }
        star.set(fav ? "star.fill" : "star"); star.tint = fav ? "color" : "tenue"; star.isEnabled = u.hasPrefix("http")
        let h = host
        ads.tint = Shield.adsOff(h) ? "tenue" : "color"; dark.tint = Shield.darkOff(h) ? "tenue" : "color"
    }
    var host: String? { guard let u = URL(string: cur?.url ?? ""), u.scheme?.hasPrefix("http") == true else { return nil }; return u.host?.noWww }
    func focusAddress() { window.makeFirstResponder(addr) }

    func controlTextDidChange(_ n: Notification) {
        guard n.object as? NSTextField === addr else { return }
        typing = true; pick = -1
        let q = addr.stringValue.trimmingCharacters(in: .whitespaces)
        var seen = Set<String>()
        options = q.isEmpty ? [] : Array((Store.favorites + Store.history).lazy.filter { ($0.Url.localizedCaseInsensitiveContains(q) || $0.Title.localizedCaseInsensitiveContains(q)) && seen.insert($0.Url).inserted }.prefix(7))
        showSuggest()
    }
    func control(_ c: NSControl, textView v: NSTextView, doCommandBy s: Selector) -> Bool {
        guard c === addr else { return false }
        switch s {
        case #selector(NSResponder.insertNewline(_:)): go(pick >= 0 && pick < options.count ? options[pick].Url : addr.stringValue); return true
        case #selector(NSResponder.cancelOperation(_:)): if !suggest.isHidden { hideSuggest() } else { typing = false; refreshBar(); v.selectAll(nil) }; return true
        case #selector(NSResponder.moveDown(_:)): if options.isEmpty { return false }; pick = min(pick + 1, options.count - 1); showSuggest(); return true
        case #selector(NSResponder.moveUp(_:)): if options.isEmpty { return false }; pick = max(pick - 1, -1); showSuggest(); return true
        default: return false
        }
    }
    private func placeSuggest() { let f = bar.convert(addrBox.frame, to: root); suggest.frame = NSRect(x: f.minX, y: f.maxY + 5, width: f.width, height: CGFloat(options.count) * 34 + 12); for v in suggest.subviews { v.frame.size.width = f.width - 12 } }
    private func showSuggest() {
        let was = suggest.isHidden
        suggest.subviews.forEach { $0.removeFromSuperview() }
        for (n, p) in options.enumerated() {
            let b = RowButton { [weak self] in self?.go(p.Url) }
            let s = NSMutableAttributedString(string: "  " + (p.Title.isEmpty ? p.Url : p.Title), attributes: [.foregroundColor: Themes.c("texto"), .font: NSFont.systemFont(ofSize: 13)])
            s.append(NSAttributedString(string: "   " + p.Url, attributes: [.foregroundColor: Themes.c("tenue"), .font: NSFont.systemFont(ofSize: 12)]))
            b.attributedTitle = s; b.frame = NSRect(x: 6, y: 6 + CGFloat(n) * 34, width: 100, height: 34); b.chosen = n == pick; suggest.addSubview(b)
        }
        suggest.isHidden = options.isEmpty; placeSuggest()
        if was && !options.isEmpty { suggest.alphaValue = 0; Motion.run(0.16) { suggest.animator().alphaValue = 1 } }
    }
    private func hideSuggest() { options = []; pick = -1; suggest.isHidden = true }

    func toggleFavorite() {
        guard let t = cur, t.url.hasPrefix("http") else { return }
        if let i = Store.favorites.firstIndex(where: { $0.Url == t.url }) { Store.favorites.remove(at: i) } else { Store.favorites.append(Page(Url: t.url, Title: t.title, When: Date())) }
        Store.saveFavorites(); refreshFavorites(); refreshBar(); layout(); Motion.pop(star, from: 0.5)
    }
    private func refreshFavorites() {
        favs.subviews.forEach { $0.removeFromSuperview() }
        var x: CGFloat = 8
        for p in Store.favorites {
            let b = RowButton { [weak self] in self?.go(p.Url) }
            b.attributedTitle = NSAttributedString(string: String(p.Title.prefix(28)), attributes: [.foregroundColor: Themes.c("texto"), .font: NSFont.systemFont(ofSize: 12)])
            b.toolTip = p.Url; b.alignment = .center; b.sizeToFit(); b.frame = NSRect(x: x, y: 2, width: b.frame.width + 18, height: 26); x = b.frame.maxX + 2
            let m = NSMenu(), i = m.addItem(withTitle: "Quitar de favoritos", action: #selector(removeFavorite(_:)), keyEquivalent: ""); i.target = self; i.representedObject = p.Url; b.menu = m
            favs.addSubview(b)
        }
    }
    @objc private func removeFavorite(_ i: NSMenuItem) { Store.favorites.removeAll { $0.Url == i.representedObject as? String }; Store.saveFavorites(); refreshFavorites(); refreshBar(); layout() }

    func say(_ text: String, _ action: String? = nil, _ run: (() -> Void)? = nil, _ other: String? = nil, _ runOther: (() -> Void)? = nil) {
        findField.isHidden = true; infoText.isHidden = false; infoText.stringValue = text; infoAct.title = action ?? ""; infoAct.isHidden = action == nil; infoRun = run; infoNo.title = other ?? ""; infoNo.isHidden = other == nil; infoOther = runOther
        let was = info.isHidden; info.isHidden = false; layout()
        if was { info.alphaValue = 0; Motion.run(0.2) { info.animator().alphaValue = 1 } }
    }
    var notice: String { info.isHidden ? "" : infoText.stringValue } // para las pruebas
    func answer() { infoHit() }
    func hideInfo() { info.isHidden = true; layout(); if !findField.isHidden { findField.isHidden = true; window.makeFirstResponder(cur?.web) } }
    @objc private func infoNoHit() { let r = infoOther; hideInfo(); r?() }
    @objc private func infoHit() { let r = infoRun; hideInfo(); r?() }
    func find() { say(""); infoText.isHidden = true; findField.isHidden = false; window.makeFirstResponder(findField) }
    @objc private func findHit() { let q = findField.stringValue; guard !q.isEmpty, let w = cur?.web else { return }; Task { let c = WKFindConfiguration(); c.wraps = true; let r = try? await w.find(q, configuration: c); findField.textColor = r?.matchFound == true ? nil : .systemRed } }

    // ───────── Menús ─────────

    private var pop: NSPopover?
    private func popover(_ from: NSView, _ rows: [NSView]) {
        pop?.close()
        let s = NSStackView(views: rows); s.orientation = .vertical; s.alignment = .leading; s.spacing = 12; s.edgeInsets = NSEdgeInsets(top: 16, left: 18, bottom: 16, right: 18)
        for r in rows { r.translatesAutoresizingMaskIntoConstraints = false; r.widthAnchor.constraint(equalToConstant: 264).isActive = true }
        let c = NSViewController(); c.view = s
        let p = NSPopover(); p.contentViewController = c; p.behavior = .transient; p.animates = Motion.on; p.show(relativeTo: from.bounds, of: from, preferredEdge: .maxY); pop = p
    }
    private func note(_ t: String) -> NSView { let l = NSTextField(wrappingLabelWithString: t); l.font = .systemFont(ofSize: 11.5); l.textColor = .secondaryLabelColor; l.preferredMaxLayoutWidth = 264; return l }
    private func showAds() {
        let h = host
        popover(ads, [SwitchRow("Bloquear anuncios y rastreo", Store.s.AdsBlocked) { [weak self] on in Store.s.AdsBlocked = on; self?.applyAds(); self?.pop?.close() },
            SwitchRow(h.map { "En " + $0 } ?? "En esta página", !Shield.adsOff(h) && h != nil, enabled: h != nil && Store.s.AdsBlocked) { [weak self] on in Store.s.AdsAllowed.removeAll { h!.isCovered(by: $0) }; if !on { Store.s.AdsAllowed.append(h!) }; self?.applyAds(); self?.pop?.close() },
            note("Si una página no carga bien, apágalo solo en ella.")])
    }
    private func showDark() {
        let h = host, s = NSSlider(value: Double(Store.s.Glow), minValue: 0, maxValue: 100, target: self, action: #selector(slide(_:))), l = NSTextField(labelWithString: "Luz cálida")
        popover(dark, [SwitchRow("Oscurecer todas las páginas", Store.s.DarkOn) { [weak self] on in Store.s.DarkOn = on; self?.applyDark(); self?.pop?.close() },
            SwitchRow(h.map { "En " + $0 } ?? "En esta página", !Shield.darkOff(h) && h != nil, enabled: h != nil && Store.s.DarkOn) { [weak self] on in Store.s.DarkOff.removeAll { h!.isCovered(by: $0) }; if !on { Store.s.DarkOff.append(h!) }; self?.applyDark() },
            note("Si una página se ve mal en oscuro, apágalo solo en ella."), l, s, SwitchRow("Solo al anochecer", Store.s.GlowByHour) { [weak self] on in Store.s.GlowByHour = on; self?.applyDark() }])
    }
    @objc private func slide(_ s: NSSlider) { Store.s.Glow = Int(s.doubleValue); applyDark() }
    private func showMenu() {
        let m = NSMenu()
        for (t, a) in [("Historial", #selector(AppDelegate.history)), ("Descargas", #selector(AppDelegate.downloads)), ("Ajustes", #selector(AppDelegate.settings)), ("Reabrir pestaña cerrada", #selector(AppDelegate.reopen)), ("Buscar en la página", #selector(AppDelegate.find)), ("Imprimir…", #selector(AppDelegate.printPage)), ("", nil), ("Actualizar bloqueador", #selector(AppDelegate.lists)), ("Borrar historial, cookies y caché…", #selector(AppDelegate.clear))] as [(String, Selector?)] {
            if let a { m.addItem(withTitle: t, action: a, keyEquivalent: "") } else { m.addItem(.separator()) }
        }
        m.popUp(positioning: nil, at: NSPoint(x: menu.bounds.maxX - m.size.width, y: menu.bounds.maxY + 6), in: menu)
    }
    func reopen() { if let u = closed.popLast() { open(u) } }
    func printPage() { guard let w = cur?.web else { return }; let o = w.printOperation(with: .shared); o.view?.frame = w.bounds; o.runModal(for: window, delegate: nil, didRun: nil, contextInfo: nil) }
    func zoom(_ d: Double) { guard let w = cur?.web else { return }; w.pageZoom = d == 0 ? 1 : min(4, max(0.4, w.pageZoom + d)) }

    // ───────── Cambios ─────────

    func applyTheme() { Themes.apply(); Store.saveSettings(); paint(); tell(Pages.root, ["tema": Themes.css]); tellSettings() }
    private func applyWall() { Store.saveSettings(); tellStart(); tellSettings() }
    private func applyAds() { Store.saveSettings(); refreshBar(); tellSettings(); guard let t = cur, let w = t.web, let u = w.url, u.scheme != "zarpa" else { return }; equip(t, u); w.reload() }
    private func glowNow() -> Double {
        if !Store.s.DarkOn { return 0 }
        let c = Calendar.current.dateComponents([.hour, .minute], from: Date()), h = Double(c.hour!) + Double(c.minute!) / 60
        let night = !Store.s.GlowByHour ? 1 : h >= 23 || h < 6 ? 1 : h >= 18 ? (h - 18) / 5 : h < 8 ? (8 - h) / 2 : 0
        return (Double(Store.s.Glow) * night).rounded() / 100
    }
    func warm() { applyDark() }
    private func applyDark() {
        glow = glowNow(); Store.saveSettings(); refreshBar(); tellSettings()
        for t in tabs {
            guard let w = t.web, let u = w.url, u.scheme != "zarpa" else { continue }
            equip(t, u)
            let d = json(json(["luz": glow, "oscuro": !Shield.darkOff(u.host?.noWww)] as [String: Any]))
            w.evaluateJavaScript("document.dispatchEvent(new CustomEvent('zarpa',{detail:\(d)}));0", in: nil, in: Shield.world)
        }
    }
    func updateLists() { say("Bajando las listas de anuncios y rastreadores…"); Task { do { try await Shield.update(); say("Listas al día."); tellSettings() } catch { say("No se pudo actualizar: \(error.localizedDescription).") } } }
    func clear(ask: Bool) async {
        if ask {
            let a = NSAlert(); a.messageText = "Borrar datos de navegación"; a.informativeText = "Se borrarán el historial, las cookies y la caché. Se cerrará tu sesión en todas las webs. No se puede deshacer.\n\nLos favoritos se mantienen."; a.addButton(withTitle: "Borrar"); a.addButton(withTitle: "Cancelar")
            guard await a.beginSheetModal(for: window) == .alertFirstButtonReturn else { return }
        }
        await store.removeData(ofTypes: WKWebsiteDataStore.allWebsiteDataTypes(), modifiedSince: .distantPast)
        Store.clearHistory(); Apps.clear(); Store.s.SelfDark = []; if ask { say("Datos de navegación borrados."); tellStart() }
    }
    private func updateApp() {
        if ["ocupado", "lista"].contains(updateState) { return }
        func say(_ s: String, _ t: String) { (updateState, updateText) = (s, t); tellSettings() }
        say("ocupado", "Buscando una versión nueva…")
        Task {
            do {
                let r = try await Updater.check(); Store.s.UpdateChecked = Date()
                guard let r else { say("", "Tienes la última versión."); return }
                say("ocupado", "Bajando Zarpa \(r.version)…"); try await Updater.install(r)
                say("lista", "Zarpa \(r.version) está lista. Se estrena al reiniciar; tus pestañas vuelven solas.")
            } catch is URLError { say("", "No se pudo conectar con GitHub. Prueba dentro de un rato.") } catch { say("", "No se pudo actualizar: \(error.localizedDescription).") }
        }
    }

    // ───────── Páginas propias ─────────

    func tell(_ page: String, _ d: [String: Any]) { let s = json(d); for t in tabs where t.url.hasPrefix(page) { t.web?.evaluateJavaScript("window.zarpaDice?.(\(s));0") } }
    func tellStart() { tell(Pages.start, Pages.startData) }
    private func tellSettings() {
        let s = Store.s, f = DateFormatter(); f.locale = Locale(identifier: "es"); f.dateFormat = "d 'de' MMMM 'de' yyyy"
        var c: Any = NSNull()
        if Account.ready {
            var x: [String: Any] = ["texto": accountText.isEmpty ? Account.problem : accountText, "mal": !accountText.isEmpty, "ocupado": accountBusy, "hace": -1]
            if let u = Account.user { x["user"] = u }
            if let l = Account.lastSync { x["hace"] = Int(-l.timeIntervalSinceNow / 60) }
            c = x
        }
        tell(Pages.settings, ["Cuenta": c, "Mac": true, "SafeBrowsing": s.SafeBrowsing, "HidePrint": s.HidePrint, "KeepKeys": s.KeepKeys, "ClearOnExit": s.ClearOnExit, "ThemeDaily": s.ThemeDaily, "UpdateNotice": s.UpdateNotice, "Motion": s.Motion, "ShowClock": s.ShowClock, "ShowApps": s.ShowApps, "ShowUsed": s.ShowUsed, "DarkOn": s.DarkOn, "GlowByHour": s.GlowByHour, "AdsBlocked": s.AdsBlocked, "SaveMemory": Memory.saving,
            "DarkOff": s.DarkOff, "AdsAllowed": s.AdsAllowed, "Glow": s.Glow, "Hidden": s.AppsHidden.count, "Tone": Themes.tone.id, "Tones": Themes.toneNames.map { ["Id": $0.id, "Name": $0.name, "Css": Themes.preview($0)] },
            "Theme": Themes.current.id, "Color": Themes.current.a, "Themes": Themes.all.map { ["Id": $0.id, "Name": $0.name, "A": $0.a, "B": $0.b] }, "Wall": Wallpaper.data, "Walls": Wallpaper.all.map { ["Id": $0.0, "Name": $0.1] },
            "Version": Updater.current, "Update": updateText, "State": updateState, "Lists": f.string(from: Shield.date)])
    }

    func userContentController(_ c: WKUserContentController, didReceive x: WKScriptMessage) {
        guard let w = x.webView, let t = tab(w), let s = x.body as? String, s.utf8.count < 400_000, let m = (try? JSONSerialization.jsonObject(with: Data(s.utf8))) as? [String: Any] else { return }
        let own = x.frameInfo.isMainFrame && x.frameInfo.securityOrigin.protocol == "zarpa"
        if m["t"] as? String == "oscura" {
            guard x.frameInfo.isMainFrame, let h = URL(string: t.url)?.host?.noWww else { return }
            Store.s.SelfDark.removeAll { $0 == h }; if m["si"] as? Bool == true { Store.s.SelfDark.append(h); if Store.s.SelfDark.count > 500 { Store.s.SelfDark.removeFirst(100) } }
            return
        }
        if m["t"] as? String == "clave" { onKey(t, x.frameInfo, m); return }
        guard own else { return }
        switch m["t"] as? String {
        case "datos":
            let f = ISO8601DateFormatter()
            if t.url.hasPrefix(Pages.history) { w.evaluateJavaScript("zarpaDice(\(json(Store.history.prefix(1000).map { ["Url": $0.Url, "Title": $0.Title, "When": f.string(from: $0.When)] })));0") }
        case "buscar": if t === cur { go(m["q"] as? String ?? "") }
        case "acceso":
            Apps.order(m); tellStart(); tellSettings()
            if m["op"] as? String == "poner", let u = m["url"] as? String { Task { if await Apps.grab(u) { tellStart() } } }
        case "widgets": Store.s.Widgets = m["v"] as? String ?? "[]"; Store.saveSettings(); for x in tabs where x !== t && x.url.hasPrefix(Pages.start) { x.web?.evaluateJavaScript("zarpaDice(\(json(Pages.startData)));0") }
        case "fondo": Store.s.Wallpaper = m["v"] as? String ?? "hogar"; applyWall()
        case "ajustes": open(Pages.settings + "#inicio")
        case "priv": if t.url.hasPrefix(Pages.settings) { order(m) }
        default: break
        }
    }
    private var accountText = "", accountBusy = false
    private func account(_ op: String, _ m: [String: Any]) {
        if accountBusy { return }
        (accountBusy, accountText) = (true, ""); tellSettings()
        Task {
            if op == "entrar" { accountText = await Account.enter(m["v"] as? String ?? "", m["clave"] as? String ?? "", create: m["nueva"] as? Bool ?? false) }
            else if op == "sincronizar" { await Account.sync() } else { await Account.leave(delete: op == "borrarcuenta") }
            accountBusy = false; tellSettings()
        }
    }
    private func order(_ m: [String: Any]) {
        let v = m["v"] as? String ?? "", n = m["v"] as? Int ?? 0
        if let op = m["op"] as? String {
            switch op {
            case "tema": Store.s.Theme = v; Store.s.ThemeDaily = false; applyTheme()
            case "tono": Store.s.Tone = v; applyTheme()
            case "fondo": Store.s.Wallpaper = v; applyWall()
            case "liso": if Rgb(v) != nil { Store.s.WallColor = v; Store.s.Wallpaper = "liso"; applyWall() }
            case "oscuro": Store.s.WallpaperDim = min(85, max(0, n)); applyWall()
            case "imagen":
                let o = NSOpenPanel(); o.allowedContentTypes = [.image]; o.message = "Elige una imagen"
                o.beginSheetModal(for: window) { [weak self] r in MainActor.assumeIsolated { guard r == .OK, let u = o.url else { return }; if Wallpaper.use(u) { Store.s.Wallpaper = "propio" } else { self?.say("Esa imagen no se puede abrir. Prueba con un .jpg o un .png.") }; self?.applyWall() } }
            case "luz": Store.s.Glow = min(100, max(0, n)); applyDark()
            case "listas": updateLists()
            case "limpiar": Task { await clear(ask: true) }
            case "recuperar": Store.s.AppsHidden = []; Store.saveSettings(); tellStart(); tellSettings()
            case "sitio": if m["l"] as? String == "AdsAllowed" { Store.s.AdsAllowed.removeAll { $0 == v }; Store.saveSettings(); refreshBar(); tellSettings() } else { Store.s.DarkOff.removeAll { $0 == v }; applyDark() }
            case "abrir": if let u = ["historial": Pages.history, "inicio": Pages.start, "codigo": "https://github.com/Exvilh/zarpa"][v] { open(u) }
            case "actualizar": updateApp()
            case _ where op.hasSuffix("clave") || op.hasSuffix("claves"): keyOrder(op, m); return
            case "entrar", "salir", "borrarcuenta", "sincronizar": account(op, m)
            case "reiniciar": save(wait: true); Updater.restart()
            default: break
            }
            return
        }
        if let k = m["k"] as? String, let on = m["on"] as? Bool {
            switch k {
            case "ThemeDaily": Store.s.ThemeDaily = on; applyTheme(); return
            case "Motion": Store.s.Motion = on; applyTheme(); return
            case "ShowClock": Store.s.ShowClock = on; tellStart()
            case "ShowApps": Store.s.ShowApps = on; tellStart()
            case "ShowUsed": Store.s.ShowUsed = on; tellStart()
            case "DarkOn": Store.s.DarkOn = on; applyDark()
            case "GlowByHour": Store.s.GlowByHour = on; applyDark()
            case "AdsBlocked": Store.s.AdsBlocked = on; refreshBar()
            case "UpdateNotice": Store.s.UpdateNotice = on
            case "KeepKeys": Store.s.KeepKeys = on
            case "ClearOnExit": Store.s.ClearOnExit = on
            case "SaveMemory": Store.s.SaveMemory = on
            case "HidePrint": Store.s.HidePrint = on
            case "SafeBrowsing": Store.s.SafeBrowsing = on; for t in tabs { t.web?.configuration.preferences.isFraudulentWebsiteWarningEnabled = on }
            default: return
            }
            Store.saveSettings()
        }
        tellSettings()
    }
}

extension String { func isCovered(by d: String) -> Bool { d.covers(self) } }

/// Una fila que se pulsa: sugerencias y favoritos.
final class RowButton: NSButton {
    var chosen = false { didSet { paint() } }
    private var over = false, run: () -> Void
    init(_ r: @escaping () -> Void) { run = r; super.init(frame: .zero); isBordered = false; wantsLayer = true; layer?.cornerRadius = 9; alignment = .left; lineBreakMode = .byTruncatingTail; target = self; action = #selector(hit); focusRingType = .none }
    required init?(coder: NSCoder) { fatalError() }
    @objc private func hit() { run() }
    private func paint() { layer?.backgroundColor = (chosen || over ? Themes.c("toque") : .clear).cgColor }
    override func updateTrackingAreas() { super.updateTrackingAreas(); trackingAreas.forEach(removeTrackingArea); addTrackingArea(NSTrackingArea(rect: .zero, options: [.mouseEnteredAndExited, .activeInKeyWindow, .inVisibleRect], owner: self)) }
    override func mouseEntered(with e: NSEvent) { over = true; Motion.run(0.12) { paint() } }
    override func mouseExited(with e: NSEvent) { over = false; Motion.run(0.18) { paint() } }
    // La lista se cierra al perder el cursor la barra: hay que actuar al pulsar, no al soltar.
    override func mouseDown(with e: NSEvent) { run() }
}

final class SwitchRow: NSStackView {
    private var run: (Bool) -> Void = { _ in }
    private let s = NSSwitch()
    convenience init(_ text: String, _ on: Bool, enabled: Bool = true, _ r: @escaping (Bool) -> Void) {
        self.init(frame: .zero); run = r
        let l = NSTextField(labelWithString: text); l.lineBreakMode = .byTruncatingTail; l.setContentCompressionResistancePriority(.defaultLow, for: .horizontal); l.setContentHuggingPriority(.defaultLow, for: .horizontal)
        s.state = on ? .on : .off; s.isEnabled = enabled; s.target = self; s.action = #selector(hit); s.setAccessibilityLabel(text)
        orientation = .horizontal; addArrangedSubview(l); addArrangedSubview(s)
    }
    @objc private func hit() { run(s.state == .on) }
}

/// Funciones que WebKit trae pero no enciende solo. Si una versión de macOS no las tiene, no pasa nada.
@MainActor enum Engine {
    static func prepare(_ p: WKPreferences) {
        let c = WKPreferences.self as AnyObject, set = NSSelectorFromString("_setEnabled:forFeature:")
        if p.responds(to: NSSelectorFromString("_setColorFilterEnabled:")) { p.setValue(true, forKey: "colorFilterEnabled") }
        guard p.responds(to: set) else { return }
        typealias F = @convention(c) (NSObject, Selector, Bool, NSObject) -> Void
        let f = unsafeBitCast(p.method(for: set), to: F.self)
        for n in ["_features", "_internalDebugFeatures"] where c.responds(to: NSSelectorFromString(n)) {
            for x in c.perform(NSSelectorFromString(n))?.takeUnretainedValue() as? [NSObject] ?? [] where x.value(forKey: "key") as? String == "ColorFilterEnabled" { f(p, set, true, x); return }
        }
    }
}

extension WKWebView { var filling: Bool { fullscreenState != .notInFullscreen } }
