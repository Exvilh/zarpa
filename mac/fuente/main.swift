import AppKit
import WebKit

/// Uso: Zarpa [url] [--datos=carpeta] [--memoria=GB] [--cuentas=servidor] [--prueba=carpeta de resultados]
@MainActor enum Options {
    static func value(_ n: String) -> String? { CommandLine.arguments.first { $0.hasPrefix("--\(n)=") }.map { String($0.dropFirst(n.count + 3)) } }
    static let test = value("prueba").map { URL(fileURLWithPath: $0) }
    static var testing: Bool { test != nil }
    static var privateStore: Bool { value("datos") != nil }
    static var downloads: URL? { test }
}

@MainActor final class AppDelegate: NSObject, NSApplicationDelegate {
    var browser: Browser?
    private var wanted: [String] = []

    func applicationDidFinishLaunching(_ n: Notification) {
        if let d = Options.value("datos") { Store.dir = URL(fileURLWithPath: d) }
        if let g = Options.value("memoria") { Memory.pretend = Double(g) }
        Store.load(); Account.load(Options.value("cuentas")); Themes.apply(); menus()
        let first = CommandLine.arguments.dropFirst().first { !$0.hasPrefix("-") && $0.contains(".") }
        browser = Browser(first: wanted.first ?? first.map(Browser.resolve))
        for u in wanted.dropFirst() { browser?.open(u) }
        NSApp.activate(ignoringOtherApps: true)
        if let t = Options.test { Task { await Trial.run(browser!, t) } }
    }
    func application(_ a: NSApplication, open urls: [URL]) { for u in urls { if let b = browser { b.open(u.absoluteString) } else { wanted.append(u.absoluteString) } } }
    func applicationSupportsSecureRestorableState(_ a: NSApplication) -> Bool { true }
    func applicationShouldTerminate(_ a: NSApplication) -> NSApplication.TerminateReply {
        guard let b = browser else { return .terminateNow }
        b.save(wait: true)
        guard Store.s.ClearOnExit else { return .terminateNow }
        Task { await b.clear(ask: false); Store.saveSettings(wait: true); a.reply(toApplicationShouldTerminate: true) }
        return .terminateLater
    }

    @objc func newTab() { browser?.open(Pages.start) }
    @objc func closeTab() { if let b = browser, let t = b.cur { b.close(t) } }
    @objc func reopen() { browser?.reopen() }
    @objc func address() { browser?.focusAddress() }
    @objc func reloadPage() { browser?.doReload() }
    @objc func goBack() { browser?.cur?.web?.goBack() }
    @objc func goForward() { browser?.cur?.web?.goForward() }
    @objc func favorite() { browser?.toggleFavorite() }
    @objc func history() { browser?.open(Pages.history) }
    @objc func settings() { browser?.open(Pages.settings) }
    @objc func downloads() { NSWorkspace.shared.open(FileManager.default.urls(for: .downloadsDirectory, in: .userDomainMask)[0]) }
    @objc func fillKey() { browser?.fillFirstKey() }
    @objc func find() { browser?.find() }
    @objc func printPage() { browser?.printPage() }
    @objc func lists() { browser?.updateLists() }
    @objc func clear() { Task { await browser?.clear(ask: true) } }
    @objc func zoomIn() { browser?.zoom(0.1) }
    @objc func zoomOut() { browser?.zoom(-0.1) }
    @objc func zoomNone() { browser?.zoom(0) }
    @objc func nextTab() { step(1) }
    @objc func previousTab() { step(-1) }
    private func step(_ d: Int) { guard let b = browser, let i = b.tabs.firstIndex(where: { $0 === b.cur }) else { return }; b.select(b.tabs[(i + d + b.tabs.count) % b.tabs.count]) }
    @objc func number(_ m: NSMenuItem) { guard let b = browser else { return }; let n = m.tag == 9 ? b.tabs.count : m.tag; if n <= b.tabs.count { b.select(b.tabs[n - 1]) } }

    private func menus() {
        let main = NSMenu()
        func menu(_ title: String, _ items: [(String, Selector?, String, NSEvent.ModifierFlags)]) {
            let m = NSMenu(title: title)
            for (t, a, k, f) in items { if t.isEmpty { m.addItem(.separator()) } else { let i = m.addItem(withTitle: t, action: a, keyEquivalent: k); i.keyEquivalentModifierMask = f } }
            let i = NSMenuItem(); i.submenu = m; main.addItem(i)
        }
        let c = NSEvent.ModifierFlags.command, s: (Selector) -> Selector? = { $0 }
        menu("Zarpa", [("Acerca de Zarpa", s(#selector(NSApplication.orderFrontStandardAboutPanel(_:))), "", c), ("", nil, "", c), ("Ajustes…", s(#selector(settings)), ",", c), ("", nil, "", c), ("Ocultar Zarpa", s(#selector(NSApplication.hide(_:))), "h", c), ("Ocultar otros", s(#selector(NSApplication.hideOtherApplications(_:))), "h", [.command, .option]), ("", nil, "", c), ("Salir de Zarpa", s(#selector(NSApplication.terminate(_:))), "q", c)])
        menu("Archivo", [("Nueva pestaña", s(#selector(newTab)), "t", c), ("Reabrir pestaña cerrada", s(#selector(reopen)), "t", [.command, .shift]), ("Abrir dirección", s(#selector(address)), "l", c), ("", nil, "", c), ("Cerrar pestaña", s(#selector(closeTab)), "w", c), ("Imprimir…", s(#selector(printPage)), "p", c)])
        menu("Edición", [("Deshacer", Selector(("undo:")), "z", c), ("Rehacer", Selector(("redo:")), "z", [.command, .shift]), ("", nil, "", c), ("Cortar", s(#selector(NSText.cut(_:))), "x", c), ("Copiar", s(#selector(NSText.copy(_:))), "c", c), ("Pegar", s(#selector(NSText.paste(_:))), "v", c), ("Seleccionar todo", s(#selector(NSText.selectAll(_:))), "a", c), ("", nil, "", c), ("Rellenar contraseña", s(#selector(fillKey)), "l", [.command, .shift]), ("", nil, "", c), ("Buscar en la página", s(#selector(find)), "f", c)])
        menu("Visualización", [("Recargar", s(#selector(reloadPage)), "r", c), ("", nil, "", c), ("Ampliar", s(#selector(zoomIn)), "+", c), ("Reducir", s(#selector(zoomOut)), "-", c), ("Tamaño real", s(#selector(zoomNone)), "0", c), ("", nil, "", c), ("Pantalla completa", s(#selector(NSWindow.toggleFullScreen(_:))), "f", [.command, .control])])
        menu("Historial", [("Atrás", s(#selector(goBack)), "[", c), ("Adelante", s(#selector(goForward)), "]", c), ("Mostrar historial", s(#selector(history)), "y", c), ("", nil, "", c), ("Guardar en favoritos", s(#selector(favorite)), "d", c), ("Descargas", s(#selector(downloads)), "j", [.command, .shift])])
        menu("Ventana", [("Minimizar", s(#selector(NSWindow.performMiniaturize(_:))), "m", c), ("Pestaña siguiente", s(#selector(nextTab)), "\t", .control), ("Pestaña anterior", s(#selector(previousTab)), "\t", [.control, .shift])])
        let w = main.items.last!.submenu!
        for n in 1...9 { let i = w.addItem(withTitle: n == 9 ? "Última pestaña" : "Pestaña \(n)", action: #selector(number(_:)), keyEquivalent: String(n)); i.tag = n }
        NSApp.mainMenu = main; NSApp.windowsMenu = w
    }
}

let app = NSApplication.shared
let delegate = MainActor.assumeIsolated { AppDelegate() }
app.delegate = delegate
app.setActivationPolicy(.regular)
app.run()
