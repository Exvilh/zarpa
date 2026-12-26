import Foundation

struct Page: Codable { var Url: String; var Title: String; var When: Date }

/// Los mismos nombres que en Windows, para que las páginas propias sirvan en los dos.
struct Settings: Codable {
    var DarkOn = true
    var AdsBlocked = true
    var SafeBrowsing = false            // avisos de webs fraudulentas
    var HidePrint = true                // huella digital
    var ClearOnExit = false
    var KeepKeys = true                 // ofrecer guardar y rellenar contraseñas
    var SaveMemory: Bool?               // nil: lo decide la memoria del equipo
    var Theme = "zarpa"
    var ThemeDaily = false
    var Tone = "oscuro"
    var Motion = true
    var Wallpaper = "hogar"
    var WallColor = "#3B2A4A"
    var ShowClock = true
    var ShowApps = true
    var ShowUsed = true
    var Apps: [Page]?
    var AppsHidden: [String] = []
    var Widgets = "[]"
    var SelfDark: [String] = []         // webs que ya vienen oscuras: se recuerdan para que no parpadeen
    var WallpaperDim = 35
    var UpdateNotice = true
    var UpdateChecked = Date.distantPast
    var ListsChecked = Date.distantPast
    var PrintKey = 0
    var DarkOff: [String] = []
    var AdsAllowed: [String] = []
    var Glow = 45
    var GlowByHour = true
    var Session: [Page] = []
    var SessionIndex = 0
    var Frame = ""

    init() {}
    /// Un ajuste que falte, porque el archivo es de otra versión, se queda con su valor de serie.
    init(from d: Decoder) throws {
        let c = try d.container(keyedBy: CodingKeys.self)
        func get<T: Decodable>(_ k: CodingKeys, _ v: inout T) { if let x = try? c.decodeIfPresent(T.self, forKey: k) { v = x } }
        get(.DarkOn, &DarkOn); get(.AdsBlocked, &AdsBlocked); get(.SafeBrowsing, &SafeBrowsing); get(.HidePrint, &HidePrint); get(.ClearOnExit, &ClearOnExit); get(.KeepKeys, &KeepKeys)
        SaveMemory = try? c.decodeIfPresent(Bool.self, forKey: .SaveMemory)
        get(.Theme, &Theme); get(.ThemeDaily, &ThemeDaily); get(.Wallpaper, &Wallpaper); get(.WallpaperDim, &WallpaperDim)
        get(.UpdateNotice, &UpdateNotice); get(.UpdateChecked, &UpdateChecked); get(.ListsChecked, &ListsChecked); get(.PrintKey, &PrintKey)
        get(.DarkOff, &DarkOff); get(.AdsAllowed, &AdsAllowed); get(.Glow, &Glow); get(.GlowByHour, &GlowByHour)
        get(.Tone, &Tone); get(.Motion, &Motion); get(.WallColor, &WallColor); get(.ShowClock, &ShowClock); get(.ShowApps, &ShowApps); get(.ShowUsed, &ShowUsed)
        Apps = try? c.decodeIfPresent([Page].self, forKey: .Apps)
        get(.AppsHidden, &AppsHidden); get(.Widgets, &Widgets); get(.SelfDark, &SelfDark)
        get(.Session, &Session); get(.SessionIndex, &SessionIndex); get(.Frame, &Frame)
    }
}

/// Cuánto se usa una web. La cuenta se reduce a la mitad cada dos semanas.
struct Use: Codable { var Score: Double; var Last: Date; var now: Double { Score * pow(2, Last.timeIntervalSinceNow / 1_209_600) } }

@MainActor enum Store {
    static var dir = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0].appendingPathComponent("Zarpa")
    static var s = Settings()
    static var favorites: [Page] = []
    static var history: [Page] = []
    static var uses: [String: Use] = [:]
    private static var historyDirty = false
    private static var saved: [String: Data] = [:]
    private static let queue = DispatchQueue(label: "zarpa.guardar")

    static func load() {
        try? FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
        s = read("ajustes.json") ?? Settings()
        favorites = read("favoritos.json") ?? []
        history = read("historial.json") ?? []
        uses = read("usos.json") ?? [:]
        if s.Apps == nil { s.Apps = Array(favorites.prefix(8)) }
        if s.PrintKey == 0 { s.PrintKey = Int.random(in: 1...Int(Int32.max)) }
    }

    private static func read<T: Decodable>(_ name: String) -> T? {
        let f = dir.appendingPathComponent(name)
        guard let d = try? Data(contentsOf: f) else { return nil }
        let j = JSONDecoder(); j.dateDecodingStrategy = .iso8601
        if let v = try? j.decode(T.self, from: d) { return v }
        let bad = f.appendingPathExtension("danado") // estropeado: se aparta, no se borra
        try? FileManager.default.removeItem(at: bad)
        try? FileManager.default.moveItem(at: f, to: bad)
        return nil
    }

    private static func write<T: Encodable>(_ name: String, _ v: T, wait: Bool = false) {
        let j = JSONEncoder(); j.dateEncodingStrategy = .iso8601; j.outputFormatting = .sortedKeys
        guard let d = try? j.encode(v), saved[name] != d else { return }
        saved[name] = d
        let f = dir.appendingPathComponent(name)
        if wait { queue.sync { try? d.write(to: f, options: .atomic) } } else { queue.async { try? d.write(to: f, options: .atomic) } }
    }

    static func saveSettings(wait: Bool = false) { write("ajustes.json", s, wait: wait); Account.soon() }
    static func saveFavorites() { write("favoritos.json", favorites); Account.soon() }
    static func saveHistory(wait: Bool = false) { if historyDirty { historyDirty = false; write("historial.json", history, wait: wait); write("usos.json", uses, wait: wait) } }

    static func visit(_ url: String, _ title: String, arriving: Bool) {
        if arriving, let h = URL(string: url)?.host {
            uses[h] = Use(Score: (uses[h]?.now ?? 0) + 1, Last: Date())
            if uses.count > 300 { for (k, _) in uses.sorted(by: { $0.value.now > $1.value.now }).dropFirst(200) { uses[k] = nil } }
        }
        history.removeAll { $0.Url == url }
        history.insert(Page(Url: url, Title: title, When: Date()), at: 0)
        if history.count > 5000 { history.removeLast(history.count - 5000) }
        historyDirty = true
    }
    static func clearHistory() { history = []; uses = [:]; historyDirty = true; saveHistory(wait: true) }
}

/// Hasta 8 GB: el sistema y dos o tres webs ya los llenan.
@MainActor enum Memory {
    static var pretend: Double?
    static var gb: Double { pretend ?? Double(ProcessInfo.processInfo.physicalMemory) / 1_073_741_824 }
    static var saving: Bool { Store.s.SaveMemory ?? (gb < 8.5) }
}

func json(_ v: Any) -> String { String(data: (try? JSONSerialization.data(withJSONObject: v, options: [.fragmentsAllowed, .withoutEscapingSlashes])) ?? Data("null".utf8), encoding: .utf8)! }
