import AppKit

/// Un tema son dos colores: el principal y el que lo acompaña en los degradados. Los fondos y los textos salen de ellos.
struct Theme { let id, name, a, b: String; var tint = 1.0 }

struct Tone { let id, name: String; let page, lift: Double; var vivid = 1.0 }

struct Rgb {
    var r = 0.0, g = 0.0, b = 0.0
    init(_ r: Double, _ g: Double, _ b: Double) { self.r = r; self.g = g; self.b = b }
    init?(_ s: String) {
        guard s.count == 7, s.hasPrefix("#"), let n = Int(s.dropFirst(), radix: 16) else { return nil }
        self.init(Double(n >> 16) / 255, Double(n >> 8 & 255) / 255, Double(n & 255) / 255)
    }
    var hex: String { String(format: "#%02X%02X%02X", Int((r * 255).rounded()), Int((g * 255).rounded()), Int((b * 255).rounded())) }
    var ns: NSColor { NSColor(srgbRed: r, green: g, blue: b, alpha: 1) }
}

@MainActor enum Themes {
    static let all: [Theme] = [
        .init(id: "zarpa", name: "Zarpa", a: "#FF7A3D", b: "#F0358C"), .init(id: "ambar", name: "Ámbar", a: "#F5B041", b: "#E8642C"), .init(id: "limon", name: "Limón", a: "#E3DD3B", b: "#7CC836"),
        .init(id: "selva", name: "Selva", a: "#5FD068", b: "#12A594"), .init(id: "menta", name: "Menta", a: "#4FE0C0", b: "#2A9BE0"), .init(id: "oceano", name: "Océano", a: "#37B6F6", b: "#4666F0"),
        .init(id: "anil", name: "Añil", a: "#7C8CFF", b: "#B45CF5"), .init(id: "uva", name: "Uva", a: "#B987FF", b: "#F055C8"), .init(id: "chicle", name: "Chicle", a: "#FF7AC6", b: "#FF6B6B"),
        .init(id: "cereza", name: "Cereza", a: "#FF5C6C", b: "#C22BD0"), .init(id: "acero", name: "Acero", a: "#A9BCD0", b: "#5E7FA8", tint: 0.5), .init(id: "tinta", name: "Tinta", a: "#E8E8E8", b: "#8A8A8A", tint: 0),
        .init(id: "fuego", name: "Fuego", a: "#FF5630", b: "#FFC02E", tint: 1.3), .init(id: "fucsia", name: "Fucsia", a: "#FF4FCB", b: "#7A3DFF", tint: 1.3), .init(id: "neon", name: "Neón", a: "#3DF08A", b: "#00BFFF", tint: 1.3),
        .init(id: "electrico", name: "Eléctrico", a: "#4A8CFF", b: "#00E0FF", tint: 1.3), .init(id: "coral", name: "Coral", a: "#FF7A6B", b: "#FFB347", tint: 1.3), .init(id: "tropical", name: "Tropical", a: "#00DCCB", b: "#FF5FA2", tint: 1.3),
    ]
    private(set) static var current = all[0]
    private(set) static var css = ""
    private static var tones: [String: NSColor] = [:]
    /// Los mismos nombres que en las páginas: fondo, suave, alto, toque, linea, texto, tenue, color, color2, sobre.
    static func c(_ name: String) -> NSColor { tones[name] ?? .systemPink }

    private static func pick() -> Theme {
        let s = Store.s
        if s.ThemeDaily { return all[Int(Calendar.current.startOfDay(for: Date()).timeIntervalSinceReferenceDate / 86400 + 0.5) % all.count] }
        if let c = Rgb(s.Theme) {
            let (l, k, h) = lch(c), light = min(max(l, 0.7), 0.86) // sobre fondo negro, un color más oscuro no se leería
            return Theme(id: "propio", name: "Tu color", a: rgb(light, k, h).hex, b: rgb(light - 0.1, min(k * 1.1, 0.24), h + 38).hex, tint: min(1, k / 0.1))
        }
        return all.first { $0.id == s.Theme } ?? all[0]
    }

    static let toneNames: [Tone] = [.init(id: "negro", name: "Negro", page: 0, lift: 0), .init(id: "oscuro", name: "Oscuro", page: 0.19, lift: 0.06), .init(id: "suave", name: "Suave", page: 0.275, lift: 0.135),
        .init(id: "vivo", name: "Vivo", page: 0.33, lift: 0.2, vivid: 3.4), .init(id: "claro", name: "Claro", page: 0.965, lift: 0)]
    private(set) static var tone = toneNames[1]
    static var light: Bool { tone.id == "claro" }

    static func apply() {
        current = pick()
        tone = toneNames.first { $0.id == Store.s.Tone } ?? toneNames[1]
        let list = mix(current, tone)
        tones = Dictionary(uniqueKeysWithValues: list.map { ($0.0, $0.1.ns) })
        css = ":root{" + vars(list) + "color-scheme:" + (light ? "only light" : "dark") + "}" + (Store.s.Motion ? "" : ":root{--quieto:1}*,::before,::after{animation:none!important;transition:none!important}")
    }
    static func preview(_ t: Tone) -> String { vars(mix(current, t)) }
    private static func vars(_ l: [(String, Rgb)]) -> String { l.map { "--\($0.0):\($0.1.hex);" }.joined() }

    private static func mix(_ t: Theme, _ tone: Tone) -> [(String, Rgb)] {
        let a = Rgb(t.a)!, b = Rgb(t.b)!, h = lch(b).h, u = tone.lift, v = tone.vivid
        func m(_ l: Double, _ c: Double) -> Rgb { rgb(l, c * t.tint * (l > 0.7 ? 1 : v), h) }
        func deep(_ c: Rgb) -> Rgb { let x = lch(c); return rgb(min(x.l, 0.56), x.c, x.h) }
        if tone.id == "claro" {
            return [("pag", m(tone.page, 0.012)), ("fondo", m(0.992, 0.004)), ("suave", m(0.955, 0.018)), ("alto", m(0.935, 0.024)), ("toque", m(0.89, 0.034)), ("linea", m(0.8, 0.04)),
                ("texto", m(0.25, 0.04)), ("tenue", m(0.46, 0.045)), ("color", deep(a)), ("color2", deep(b)), ("sobre", m(0.99, 0.004))]
        }
        return [("pag", tone.page == 0 ? Rgb(0, 0, 0) : m(tone.page, 0.03)), ("fondo", m(0.17 + u, 0.032)), ("suave", m(0.215 + u, 0.042)), ("alto", m(0.255 + u, 0.05)), ("toque", m(0.325 + u, 0.058)), ("linea", m(0.41 + u, 0.06 / v.squareRoot())),
            ("texto", m(0.93 + u / 3, 0.018)), ("tenue", m(0.74 + u / 2, 0.036)), ("color", a), ("color2", b), ("sobre", m(0.18, 0.04))]
    }

    // ── OKLCH: a igual luminosidad, todos los tonos se ven igual de claros ──
    private static func line(_ x: Double) -> Double { x <= 0.04045 ? x / 12.92 : pow((x + 0.055) / 1.055, 2.4) }
    private static func lch(_ c: Rgb) -> (l: Double, c: Double, h: Double) {
        let r = line(c.r), g = line(c.g), b = line(c.b)
        let l = cbrt(0.4122214708 * r + 0.5363325363 * g + 0.0514459929 * b)
        let m = cbrt(0.2119034982 * r + 0.6806995451 * g + 0.1073969566 * b)
        let s = cbrt(0.0883024619 * r + 0.2817188376 * g + 0.6299787005 * b)
        let A = 1.9779984951 * l - 2.428592205 * m + 0.4505937099 * s
        let B = 0.0259040371 * l + 0.7827717662 * m - 0.808675766 * s
        return (0.2104542553 * l + 0.793617785 * m - 0.0040720468 * s, (A * A + B * B).squareRoot(), atan2(B, A) * 180 / .pi)
    }
    private static func rgb(_ l: Double, _ c0: Double, _ h: Double) -> Rgb {
        var c = c0
        while true { // si la pantalla no puede dar un color tan vivo, se apaga hasta que pueda
            let A = c * cos(h * .pi / 180), B = c * sin(h * .pi / 180)
            let x = pow(l + 0.3963377774 * A + 0.2158037573 * B, 3), y = pow(l - 0.1055613458 * A - 0.0638541728 * B, 3), z = pow(l - 0.0894841775 * A - 1.291485548 * B, 3)
            let r = 4.0767416621 * x - 3.3077115913 * y + 0.2309699292 * z
            let g = -1.2684380046 * x + 2.6097574011 * y - 0.3413193965 * z
            let b = -0.0041960863 * x - 0.7034186147 * y + 1.707614701 * z
            if c > 0.002, [r, g, b].contains(where: { $0 < -0.0005 || $0 > 1.0005 }) { c *= 0.92; continue }
            func t(_ q0: Double) -> Double { let q = min(max(q0, 0), 1); return q <= 0.0031308 ? 12.92 * q : 1.055 * pow(q, 1 / 2.4) - 0.055 }
            return Rgb(t(r), t(g), t(b))
        }
    }
}

/// El fondo de la página de inicio.
@MainActor enum Wallpaper {
    static let all = [("hogar", "Hogar"), ("colinas", "Colinas"), ("caramelo", "Caramelo"), ("tropico", "Trópico"), ("laguna", "Laguna"), ("papel", "Papel"), ("vivo", "Tus colores"),
        ("aurora", "Aurora"), ("ondas", "Ondas"), ("ocaso", "Ocaso"), ("estrellas", "Estrellas"), ("rayas", "Zarpazos"), ("negro", "Negro")]
    static var file: URL { Store.dir.appendingPathComponent("fondo.jpg") }

    /// Guarda una copia del tamaño de la pantalla y de pie: una foto de móvil ocuparía cientos de megas en memoria.
    static func use(_ from: URL) -> Bool {
        guard let s = CGImageSourceCreateWithURL(from as CFURL, nil),
              let i = CGImageSourceCreateThumbnailAtIndex(s, 0, [kCGImageSourceCreateThumbnailFromImageAlways: true, kCGImageSourceCreateThumbnailWithTransform: true, kCGImageSourceThumbnailMaxPixelSize: 2560] as CFDictionary),
              let d = NSBitmapImageRep(cgImage: i).representation(using: .jpeg, properties: [.compressionFactor: 0.88]) else { return false }
        return (try? d.write(to: file, options: .atomic)) != nil
    }

    static var data: [String: Any] {
        let when = (try? FileManager.default.attributesOfItem(atPath: file.path)[.modificationDate] as? Date)??.timeIntervalSince1970 ?? 0
        return ["id": Store.s.Wallpaper == "propio" && when == 0 ? "hogar" : Store.s.Wallpaper, "oscuro": Store.s.WallpaperDim, "liso": Store.s.WallColor, "url": "zarpa://propia/fondo.jpg?\(Int(when))"]
    }
}
