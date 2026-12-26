import AppKit

/// Las animaciones de la ventana: responden a lo que se toca y terminan solas.
@MainActor enum Motion {
    static var on: Bool { Store.s.Motion && !NSWorkspace.shared.accessibilityDisplayShouldReduceMotion }
    static func run(_ time: Double, spring: Bool = false, _ f: () -> Void, done: (() -> Void)? = nil) {
        NSAnimationContext.runAnimationGroup({ c in
            c.duration = on ? time : 0
            c.allowsImplicitAnimation = on
            c.timingFunction = spring ? CAMediaTimingFunction(controlPoints: 0.2, 1.3, 0.35, 1) : CAMediaTimingFunction(controlPoints: 0.2, 0.8, 0.3, 1)
            f()
        }, completionHandler: done)
    }
    static func pop(_ v: NSView, from: CGFloat) {
        guard on, let l = v.layer else { return }
        l.anchorPoint = CGPoint(x: 0.5, y: 0.5); l.position = CGPoint(x: v.frame.midX, y: v.frame.midY)
        let a = CASpringAnimation(keyPath: "transform.scale"); a.fromValue = from; a.toValue = 1; a.damping = 11; a.stiffness = 320; a.duration = min(a.settlingDuration, 0.6)
        l.add(a, forKey: "salto")
    }
}

/// Un botón de icono con fondo que aparece al pasar por encima.
final class IconButton: NSButton {
    var tint = "texto" { didSet { paint() } }
    private var over = false
    private var run: () -> Void
    init(_ symbol: String, _ name: String, size: CGFloat = 14, _ run: @escaping () -> Void) {
        self.run = run
        super.init(frame: .zero)
        isBordered = false; title = ""; imagePosition = .imageOnly; wantsLayer = true; layer?.cornerRadius = 8
        toolTip = name; setAccessibilityLabel(name)
        symbolConfiguration = .init(pointSize: size, weight: .medium)
        target = self; action = #selector(hit); focusRingType = .none
        set(symbol)
    }
    required init?(coder: NSCoder) { fatalError() }
    func set(_ s: String) { image = NSImage(systemSymbolName: s, accessibilityDescription: nil) }
    @objc private func hit() { run() }
    func paint() { contentTintColor = Themes.c(tint); layer?.backgroundColor = (over && isEnabled ? Themes.c("toque") : .clear).cgColor }
    override func updateTrackingAreas() { super.updateTrackingAreas(); trackingAreas.forEach(removeTrackingArea); addTrackingArea(NSTrackingArea(rect: .zero, options: [.mouseEnteredAndExited, .activeInKeyWindow, .inVisibleRect], owner: self)) }
    override func mouseEntered(with e: NSEvent) { over = true; Motion.run(0.12) { paint() } }
    override func mouseExited(with e: NSEvent) { over = false; Motion.run(0.2) { paint() } }
    override func mouseDown(with e: NSEvent) { super.mouseDown(with: e); if isEnabled { Motion.pop(self, from: 0.84) } }
    override var mouseDownCanMoveWindow: Bool { false }
}

/// Una pestaña en la tira.
final class TabItem: NSView {
    let tab: Tab
    private let icon = NSImageView(), label = NSTextField(labelWithString: ""), spin = NSProgressIndicator()
    private var close: IconButton!
    private weak var strip: TabStrip?
    private var over = false
    init(_ t: Tab, _ s: TabStrip) {
        tab = t; strip = s
        super.init(frame: .zero)
        wantsLayer = true; layer?.cornerRadius = 11; layer?.maskedCorners = [.layerMinXMaxYCorner, .layerMaxXMaxYCorner]
        close = IconButton("xmark", "Cerrar pestaña", size: 9) { [weak self] in self.map { $0.strip?.browser?.close($0.tab) } }
        label.lineBreakMode = .byTruncatingTail; label.font = .systemFont(ofSize: 12.5)
        spin.style = .spinning; spin.controlSize = .small; spin.isDisplayedWhenStopped = false
        for v in [icon, spin, label, close!] as [NSView] { addSubview(v) }
        refresh()
    }
    required init?(coder: NSCoder) { fatalError() }
    override var isFlipped: Bool { true }
    override var mouseDownCanMoveWindow: Bool { false }
    override func layout() {
        super.layout()
        let m = bounds.midY
        icon.frame = NSRect(x: 11, y: m - 8, width: 16, height: 16); spin.frame = icon.frame
        close.frame = NSRect(x: bounds.width - 29, y: m - 11, width: 22, height: 22); close.isHidden = bounds.width < 60 && !tab.selected
        label.frame = NSRect(x: 35, y: m - 9, width: max(0, bounds.width - 68), height: 18)
    }
    func refresh() {
        label.stringValue = tab.title; toolTip = tab.title
        icon.image = tab.icon ?? NSImage(systemSymbolName: "globe", accessibilityDescription: nil)
        icon.contentTintColor = Themes.c("tenue"); icon.isHidden = tab.loading
        if tab.loading { spin.startAnimation(nil) } else { spin.stopAnimation(nil) }
        label.textColor = Themes.c(tab.selected ? "texto" : "tenue"); close.paint(); needsLayout = true
        Motion.run(0.15) { layer?.backgroundColor = (tab.selected ? Themes.c("alto") : over ? Themes.c("suave") : .clear).cgColor }
        setAccessibilityRole(.radioButton); setAccessibilityLabel(tab.title)
    }
    override func updateTrackingAreas() { super.updateTrackingAreas(); trackingAreas.forEach(removeTrackingArea); addTrackingArea(NSTrackingArea(rect: .zero, options: [.mouseEnteredAndExited, .activeInKeyWindow, .inVisibleRect], owner: self)) }
    override func mouseEntered(with e: NSEvent) { over = true; refresh() }
    override func mouseExited(with e: NSEvent) { over = false; refresh() }
    override func mouseDown(with e: NSEvent) { strip?.browser?.select(tab) }
    override func mouseDragged(with e: NSEvent) { strip?.drag(self, to: e.locationInWindow) }
    override func otherMouseUp(with e: NSEvent) { if e.buttonNumber == 2 { strip?.browser?.close(tab) } }
}

/// Reparte el ancho entre las pestañas. Las que cambian de sitio se deslizan; la nueva sube desde abajo.
final class TabStrip: NSView {
    weak var browser: Browser?
    private var items: [TabItem] = []
    private var plus: IconButton!
    init(_ b: Browser) { super.init(frame: .zero); browser = b; plus = IconButton("plus", "Nueva pestaña (⌘T)", size: 12) { [weak b] in b?.open(Pages.start) }; addSubview(plus) }
    required init?(coder: NSCoder) { fatalError() }
    override var isFlipped: Bool { true }
    override var mouseDownCanMoveWindow: Bool { true }
    private func rect(_ i: Int) -> NSRect { let w = min(220, max(40, (bounds.width - 44) / CGFloat(max(1, items.count)))); return NSRect(x: CGFloat(i) * w + 1, y: 5, width: w - 2, height: bounds.height - 5) }
    func sync() {
        guard let b = browser else { return }
        let old = items, first = old.isEmpty
        items = b.tabs.map { t in old.first { $0.tab === t } ?? TabItem(t, self) }
        for i in old where !items.contains(i) { i.removeFromSuperview() }
        for (n, i) in items.enumerated() where i.superview == nil { addSubview(i); i.frame = first ? rect(n) : rect(n).offsetBy(dx: 0, dy: 16); if !first { i.alphaValue = 0 } }
        Motion.run(0.22) { place(animated: true) }
        items.forEach { $0.refresh() }
    }
    private func place(animated: Bool) {
        for (n, i) in items.enumerated() { let v = animated && Motion.on ? i.animator() : i; v.frame = rect(n); v.alphaValue = 1 }
        let p = NSRect(x: rect(items.count).minX + 5, y: 9, width: 28, height: 26)
        if animated && Motion.on { plus.animator().frame = p } else { plus.frame = p }
    }
    override func setFrameSize(_ s: NSSize) { super.setFrameSize(s); place(animated: false) }
    func refresh(_ t: Tab? = nil) { for i in items where t == nil || i.tab === t { i.refresh() }; plus.paint() }
    func drag(_ i: TabItem, to p: NSPoint) {
        let x = convert(p, from: nil).x
        guard let b = browser, let from = items.firstIndex(of: i), let to = items.indices.first(where: { rect($0).minX <= x && x <= rect($0).maxX }), to != from else { return }
        b.tabs.insert(b.tabs.remove(at: from), at: to); sync()
    }
}

/// La barra de direcciones, con su caja redonda.
final class AddressField: NSTextField {
    var focused: (Bool) -> Void = { _ in }
    override func becomeFirstResponder() -> Bool { let r = super.becomeFirstResponder(); if r { focused(true); DispatchQueue.main.async { self.currentEditor()?.selectAll(nil) } }; return r }
    override func textDidEndEditing(_ n: Notification) { super.textDidEndEditing(n); focused(false) }
}

final class Box: NSView {
    var color = "pag", radius: CGFloat = 0
    init(_ c: String, radius r: CGFloat = 0) { super.init(frame: .zero); color = c; radius = r; wantsLayer = true; layer?.cornerRadius = r; paint() }
    required init?(coder: NSCoder) { fatalError() }
    override var isFlipped: Bool { true }
    func paint() { layer?.backgroundColor = Themes.c(color).cgColor }
}

/// La mecha que arde bajo la barra mientras carga la página.
final class Wick: NSView {
    private let g = CAGradientLayer()
    var on = false { didSet { if on != oldValue { change() } } }
    override init(frame: NSRect) { super.init(frame: frame); wantsLayer = true; layer?.masksToBounds = true; g.startPoint = CGPoint(x: 0, y: 0.5); g.endPoint = CGPoint(x: 1, y: 0.5); g.isHidden = true; layer?.addSublayer(g) }
    required init?(coder: NSCoder) { fatalError() }
    override func hitTest(_ p: NSPoint) -> NSView? { nil }
    private func change() {
        g.removeAllAnimations(); g.isHidden = !on
        guard on else { return }
        g.frame = NSRect(x: 0, y: 0, width: bounds.width * 0.45, height: bounds.height)
        g.colors = [NSColor.clear.cgColor, Themes.c("color2").cgColor, Themes.c("color").cgColor, NSColor.clear.cgColor]
        guard Motion.on else { g.frame.size.width = bounds.width; return }
        let a = CABasicAnimation(keyPath: "position.x"); a.fromValue = -bounds.width * 0.25; a.toValue = bounds.width * 1.25; a.duration = 1.3; a.repeatCount = .infinity
        g.add(a, forKey: "arde")
    }
}
