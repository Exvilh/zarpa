import AppKit
import UniformTypeIdentifiers
import WebKit

/// Contraseñas: el desplegable bajo los campos, la pregunta de guardar y las órdenes de Ajustes.
extension Browser {
    static let keysJs = Shield.asset("claves.js").replacingOccurrences(of: "/*ENVIA*/null", with: "m => webkit.messageHandlers.zarpa.postMessage(JSON.stringify(m))")
    private func run(_ t: Tab, _ order: [String: Any]) async -> Bool {
        guard let w = t.web else { return false }
        return (try? await w.evaluateJavaScript(Shield.asset("claves.js").replacingOccurrences(of: "/*ORDEN*/null", with: json(order)), in: nil, contentWorld: Shield.world)) as? Bool == true
    }

    /// Lo que cuenta una web. Solo se le cree su origen, que lo dice el motor: el resto son datos suyos.
    func onKey(_ t: Tab, _ f: WKFrameInfo, _ m: [String: Any]) {
        let o = f.securityOrigin
        guard Store.s.KeepKeys, f.isMainFrame, let site = Keys.site(URL(string: "\(o.protocol)://\(o.host)" + (o.port == 0 ? "" : ":\(o.port)"))) else { return }
        func str(_ k: String) -> String { let s = m[k] as? String ?? ""; return s.count <= 500 ? s : "" }
        func num(_ k: String) -> CGFloat { let d = m[k] as? Double ?? 0; return d.isFinite ? CGFloat(d) : 0 }
        switch m["op"] as? String {
        case "foco":
            guard t === cur, Date() > keyQuiet else { return }
            keyOut?.cancel(); let turn = UUID(); keyTurn = turn
            let r = NSRect(x: num("x"), y: num("y"), width: max(0, num("w")), height: max(0, num("h"))), kind = str("tipo"); keyMax = Int(min(1000, max(0, num("max"))))
            Task { _ = await Keys.open(); if keyTurn == turn, t === cur { showKeys(t, site, kind, r) } }
        case "fuera": keyTurn = nil; keyOut?.cancel(); keyOut = Task { try? await Task.sleep(nanoseconds: 160_000_000); if !Task.isCancelled { hideKeys() } }
        case "usuario": if !str("usuario").isEmpty { t.who = (site, str("usuario"), Date()) }
        case "envio":
            let p = str("valor"); guard !p.isEmpty else { return }
            var u = str("usuario")
            if u.isEmpty, let w = t.who, w.site == site, w.when.timeIntervalSinceNow > -600 { u = w.user } // la web pidió el nombre en la página anterior
            t.entering = Login(Site: site, User: u, Pass: p, Used: Date())
        case "dentro": offerKey(t)
        default: break
        }
    }

    func hideKeys() { keyTurn = nil; keyBox.isHidden = true }

    private func showKeys(_ t: Tab, _ site: String, _ kind: String, _ r: NSRect) {
        let have = Keys.matching(site)
        guard let w = t.web, !have.isEmpty || kind == "nueva" else { hideKeys(); return }
        keyBox.subviews.forEach { $0.removeFromSuperview() }
        let z = w.pageZoom, W = min(420, max(260, r.width * z)); var y: CGFloat = 6
        func row(_ title: String, _ under: String?, _ run: @escaping () -> Void) {
            let b = RowButton { [weak self] in self?.hideKeys(); run() }, h: CGFloat = under == nil ? 32 : 44
            let p = NSMutableParagraphStyle(); p.firstLineHeadIndent = 10; p.headIndent = 10; p.lineBreakMode = .byTruncatingTail
            let s = NSMutableAttributedString(string: title, attributes: [.foregroundColor: Themes.c("texto"), .font: NSFont.systemFont(ofSize: 13), .paragraphStyle: p])
            if let under { s.append(NSAttributedString(string: "\n" + under, attributes: [.foregroundColor: Themes.c("tenue"), .font: NSFont.systemFont(ofSize: 11), .paragraphStyle: p])); b.cell?.wraps = true }
            b.attributedTitle = s; b.setAccessibilityLabel(title); b.frame = NSRect(x: 6, y: y, width: W - 12, height: h); y += h; keyBox.addSubview(b)
        }
        if kind == "nueva" { row("Usar una contraseña segura", "Zarpa la inventa y la recuerda por ti") { [weak self] in Task { await self?.inventKey(t, site) } } }
        for l in have.prefix(6) { row(l.User.isEmpty ? "Sin nombre de usuario" : l.User, "••••••••") { [weak self] in Task { await self?.fillKey(t, l) } } }
        let line = NSView(frame: NSRect(x: 10, y: y + 4, width: W - 20, height: 1)); line.wantsLayer = true; line.layer?.backgroundColor = Themes.c("linea").cgColor; keyBox.addSubview(line); y += 9
        row("Contraseñas guardadas", nil) { [weak self] in self?.open(Pages.settings + "#/claves") }
        let v = views.frame, x = min(max(0, r.minX * z), max(0, v.width - W)), top = min(max(0, r.maxY * z + 4), max(0, v.height - y - 6))
        keyBox.frame = NSRect(x: v.minX + x, y: v.minY + top, width: W, height: y + 6); keyBox.paint(); keyBox.layer?.borderColor = Themes.c("linea").cgColor
        if keyBox.isHidden { keyBox.isHidden = false; keyBox.alphaValue = 0; Motion.run(0.16) { keyBox.animator().alphaValue = 1 } }
    }

    private func fillKey(_ t: Tab, _ l: Login) async {
        // El origen va dentro de la orden y se comprueba en la propia página: si ha cambiado entre medias, no se escribe nada.
        guard let w = t.web, let now = Keys.site(w.url), Keys.matching(now).contains(l) else { return }
        keyQuiet = Date().addingTimeInterval(0.7); window.makeFirstResponder(w); t.who = (now, l.User, Date())
        if await run(t, ["op": "rellena", "origen": now, "usuario": l.User, "clave": l.Pass]) { await Keys.set(l.Site, l.User, l.Pass) }
    }
    private func inventKey(_ t: Tab, _ site: String) async {
        guard let w = t.web, Keys.site(w.url) == site else { return }
        let p = Keys.invent(keyMax); keyQuiet = Date().addingTimeInterval(0.7); window.makeFirstResponder(w)
        if await run(t, ["op": "rellena", "origen": site, "clave": p, "nueva": true]) { t.entering = Login(Site: site, User: t.who?.site == site ? t.who!.user : "", Pass: p, Used: Date()) }
    }
    /// ⌘⇧L: rellena la última que se usó en esta web.
    func fillFirstKey() {
        guard let t = cur, let site = Keys.site(t.web?.url) else { return }
        Task { _ = await Keys.open(again: true); if let l = Keys.matching(site).first { await fillKey(t, l) } else { say(Keys.denied ? Self.locked : "No hay ninguna contraseña guardada para esta web.") } }
    }

    /// Tras enviar un formulario se carga otra página. Si en ella ya no se pide la contraseña, es que ha valido.
    func afterEntering(_ t: Tab) {
        guard let p = t.entering else { return }
        Task {
            try? await Task.sleep(nanoseconds: 900_000_000)
            guard t.entering == p else { return }
            if p.Used.timeIntervalSinceNow < -300 { t.entering = nil; return }
            if await !run(t, ["op": "mira"]) { offerKey(t) }
        }
    }
    static let locked = "El Llavero no ha dado permiso para leer las contraseñas. Inténtalo otra vez y pulsa «Permitir siempre»."

    func offerKey(_ t: Tab) {
        guard let p = t.entering else { return }
        t.entering = nil
        Task {
            _ = await Keys.open()
            if Keys.isNever(p.Site) { return }
            let had = Keys.find(p.Site, p.User)
            if had?.Pass == p.Pass { await Keys.set(p.Site, p.User, p.Pass); return }
            if p.User.isEmpty, Keys.matching(p.Site).contains(where: { $0.Pass == p.Pass }) { return }
            let who = p.User.isEmpty ? "" : " de \(p.User)"
            let keep = { [weak self] in _ = Task { if await Keys.set(p.Site, p.User, p.Pass) { self?.tellKeys() } else { self?.say(Self.locked) } } }
            if had != nil { say("¿Cambiar la contraseña guardada\(who) en \(Keys.name(p.Site))?", "Cambiar", keep) }
            else { say("¿Guardar la contraseña\(who) en \(Keys.name(p.Site))?", "Guardar", keep, "Nunca en esta web") { [weak self] in Task { await Keys.setNever(p.Site, true); self?.tellKeys() } } }
        }
    }

    // ───────── Ajustes ─────────

    func tellKeys() {
        let l = Keys.all.sorted { (Keys.name($0.Site), $0.User) < (Keys.name($1.Site), $1.User) }
        tell(Pages.settings, ["claves": ["lista": l.map { ["s": $0.Site, "n": Keys.name($0.Site), "u": $0.User] }, "nunca": Keys.never.map { ["s": $0, "n": Keys.name($0)] }, "antiguas": false, "cerrado": Keys.denied]])
    }
    private func isYou(_ why: String) async -> Bool {
        if keyTrust > Date() { return true }
        guard await Keys.isYou(why) else { return false }
        keyTrust = Date().addingTimeInterval(120); return true
    }
    func keyOrder(_ op: String, _ m: [String: Any]) {
        let v = m["v"] as? String ?? "", u = m["u"] as? String ?? ""
        Task {
            _ = await Keys.open(again: true)
            let l = Keys.all.first { $0.Site == v && $0.User == u }
            switch op {
            case "verclave": if let l, await isYou("ver tus contraseñas") { tell(Pages.settings, ["clave": ["s": l.Site, "u": l.User, "p": l.Pass]]) }; return
            case "copiaclave": if let l, await isYou("copiar tus contraseñas") { copySecret(l.Pass) }; return
            case "quitaclave": if await !Keys.remove(v, u) { say(Self.locked) }
            case "nuncaclave": await Keys.setNever(v, false)
            case "importaclaves":
                let p = NSOpenPanel(); p.allowedContentTypes = [.commaSeparatedText]; p.message = "Elige el archivo de contraseñas"
                guard await p.beginSheetModal(for: window) == .OK, let f = p.url else { return }
                guard let d = try? Data(contentsOf: f), d.count < 20_000_000 else { say("No se pudo leer el archivo."); return }
                guard let r = await Keys.bring(String(decoding: d, as: UTF8.self)) else { say(Self.locked); return }
                say(r.read == 0 ? "Ese archivo no tiene contraseñas que Zarpa sepa leer. Vale el .csv que exportan Chrome, Edge, Firefox y Safari." : "\(r.new == 1 ? "Una contraseña añadida" : "\(r.new) contraseñas añadidas") de \(r.read). Borra el archivo .csv: cualquiera que lo abra puede leerlas.")
            case "exportaclaves":
                guard !Keys.all.isEmpty, await isYou("exportar tus contraseñas") else { return }
                let p = NSSavePanel(); p.allowedContentTypes = [.commaSeparatedText]; p.nameFieldStringValue = "contraseñas de Zarpa.csv"; p.message = "El archivo no va cifrado: cualquiera que lo abra podrá leer todas tus contraseñas. Bórralo en cuanto lo hayas usado."
                guard await p.beginSheetModal(for: window) == .OK, let f = p.url else { return }
                do { try Data(Keys.export().utf8).write(to: f, options: .atomic); say("Contraseñas exportadas. Borra el archivo cuando no lo necesites.") } catch { say("No se pudo guardar el archivo: \(error.localizedDescription)") }
                return
            default: break
            }
            tellKeys()
        }
    }
    /// Al portapapeles, marcada como secreta para que los historiales no la guarden, y solo durante un minuto.
    private func copySecret(_ s: String) {
        let p = NSPasteboard.general; p.clearContents(); p.setString(s, forType: .string); p.setString("", forType: NSPasteboard.PasteboardType("org.nspasteboard.ConcealedType"))
        let n = p.changeCount; say("Contraseña copiada. Se borra del portapapeles en un minuto.")
        Task { try? await Task.sleep(nanoseconds: 60_000_000_000); if p.changeCount == n { p.clearContents() } }
    }
}
