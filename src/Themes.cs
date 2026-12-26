using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace Zarpa;

/// Un tema son dos colores: el principal y el que lo acompaña en los degradados. Los fondos y los textos salen de ellos.
public record Theme(string Id, string Name, string A, string B, double Tint = 1);

/// Lo claro que es el fondo de todo el navegador. Lift: cuánto sube la luz de cada superficie respecto al negro.
public record Tone(string Id, string Name, double Page, double Lift, double Vivid = 1);

public static class Themes
{
    public static readonly Tone[] Tones = [new("negro", "Negro", 0, 0), new("oscuro", "Oscuro", .19, .06), new("suave", "Suave", .275, .135), new("vivo", "Vivo", .33, .2, 3.4), new("claro", "Claro", .965, 0)];
    public static Tone Tone { get; private set; } = Tones[1];
    public static Color Page { get; private set; }
    /// El de las webs oscurecidas: si el tono es vivo, más calmado, porque ahí se lee.
    public static Color WebPage { get; private set; }
    public static readonly Theme[] All =
    [
        new("zarpa", "Zarpa", "#FF7A3D", "#F0358C"), new("ambar", "Ámbar", "#F5B041", "#E8642C"), new("limon", "Limón", "#E3DD3B", "#7CC836"),
        new("selva", "Selva", "#5FD068", "#12A594"), new("menta", "Menta", "#4FE0C0", "#2A9BE0"), new("oceano", "Océano", "#37B6F6", "#4666F0"),
        new("anil", "Añil", "#7C8CFF", "#B45CF5"), new("uva", "Uva", "#B987FF", "#F055C8"), new("chicle", "Chicle", "#FF7AC6", "#FF6B6B"),
        new("cereza", "Cereza", "#FF5C6C", "#C22BD0"), new("acero", "Acero", "#A9BCD0", "#5E7FA8", .5), new("tinta", "Tinta", "#E8E8E8", "#8A8A8A", 0),
        new("fuego", "Fuego", "#FF5630", "#FFC02E", 1.3), new("fucsia", "Fucsia", "#FF4FCB", "#7A3DFF", 1.3), new("neon", "Neón", "#3DF08A", "#00BFFF", 1.3),
        new("electrico", "Eléctrico", "#4A8CFF", "#00E0FF", 1.3), new("coral", "Coral", "#FF7A6B", "#FFB347", 1.3), new("tropical", "Tropical", "#00DCCB", "#FF5FA2", 1.3),
    ];

    public static Theme Current { get; private set; } = All[0];

    /// Los nombres con los que las páginas propias piden cada color.
    public static string Css { get; private set; } = "";

    static Theme Pick()
    {
        var s = Store.S;
        // Uno distinto cada día, sin repetir hasta haberlos visto todos.
        if (s.ThemeDaily) return All[(int)(DateTime.Today.Ticks / TimeSpan.TicksPerDay % All.Length)];
        if (s.Theme.StartsWith('#') && Parse(s.Theme) is { } c)
        {
            var (l, k, h) = ToLch(c);
            var light = Math.Clamp(l, .7, .86); // sobre fondo negro, un color más oscuro no se leería
            return new("propio", "Tu color", Hex(Lch(light, k, h)), Hex(Lch(light - .1, Math.Min(k * 1.1, .24), h + 38)), Math.Min(1, k / .1));
        }
        return All.FirstOrDefault(t => t.Id == s.Theme) ?? All[0];
    }

    public static void Apply()
    {
        var t = Current = Pick();
        Tone = Tones.FirstOrDefault(x => x.Id == Store.S.Tone) ?? Tones[1];
        var tones = Mix(t, Tone);
        var r = Application.Current.Resources;
        foreach (var (key, _, c) in tones)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            r[key] = b;
        }
        r["AccentColor"] = tones[^3].C;
        r["Accent2Color"] = tones[^2].C;
        Page = tones[0].C;
        WebPage = Tone.Id switch { "claro" => Colors.Black, "vivo" => Mix(t, Tones[2])[0].C, _ => Page };
        Css = ":root{" + Vars(tones) + "color-scheme:" + (Tone.Id == "claro" ? "only light" : "dark") + "}"
            + (Store.S.Motion ? "" : ":root{--quieto:1}*,::before,::after{animation:none!important;transition:none!important}");
    }

    /// Los mismos colores en otro tono, para enseñarlo en los ajustes.
    public static string Preview(Tone x) => Vars(Mix(Current, x));
    static string Vars((string Key, string Css, Color C)[] l) => string.Concat(l.Select(x => $"--{x.Css}:{Hex(x.C)};"));

    static (string Key, string Css, Color C)[] Mix(Theme t, Tone tone)
    {
        Color a = Parse(t.A)!.Value, b = Parse(t.B)!.Value;
        var h = ToLch(b).H; // las superficies toman el matiz del segundo color: con el del naranja saldrían marrones
        Color M(double l, double c) => Lch(l, c * t.Tint * (l > .7 ? 1 : tone.Vivid), h);
        // Sobre fondo claro, el color del tema se oscurece hasta que se lea.
        Color Deep(Color c, double max) { var (l, k, hue) = ToLch(c); return Lch(Math.Min(l, max), k, hue); }
        if (tone.Id == "claro")
            return [("Page", "pag", M(tone.Page, .012)), ("Bg", "fondo", M(.992, .004)), ("Soft", "suave", M(.955, .018)), ("Raised", "alto", M(.935, .024)), ("Hover", "toque", M(.89, .034)), ("Line", "linea", M(.8, .04)),
                ("Ink", "texto", M(.25, .04)), ("Dim", "tenue", M(.46, .045)), ("Accent", "color", Deep(a, .56)), ("Accent2", "color2", Deep(b, .56)), ("OnAccent", "sobre", M(.99, .004))];
        var u = tone.Lift;
        return [("Page", "pag", tone.Page == 0 ? Colors.Black : M(tone.Page, .03)), ("Bg", "fondo", M(.17 + u, .032)), ("Soft", "suave", M(.215 + u, .042)), ("Raised", "alto", M(.255 + u, .05)), ("Hover", "toque", M(.325 + u, .058)), ("Line", "linea", M(.41 + u, .06 / Math.Sqrt(tone.Vivid))),
            ("Ink", "texto", M(.93 + u / 3, .018)), ("Dim", "tenue", M(.74 + u / 2, .036)), ("Accent", "color", a), ("Accent2", "color2", b), ("OnAccent", "sobre", M(.18, .04))];
    }

    public static Color? Parse(string s) =>
        s.Length == 7 && s[0] == '#' && int.TryParse(s.AsSpan(1), NumberStyles.HexNumber, null, out var n) ? Color.FromRgb((byte)(n >> 16), (byte)(n >> 8), (byte)n) : null;
    public static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    // ── OKLCH: a igual luminosidad, todos los tonos se ven igual de claros. Así cualquier tema queda legible. ──

    static double Line(byte v) { var x = v / 255.0; return x <= .04045 ? x / 12.92 : Math.Pow((x + .055) / 1.055, 2.4); }

    static (double L, double C, double H) ToLch(Color c)
    {
        double r = Line(c.R), g = Line(c.G), b = Line(c.B);
        double l = Math.Cbrt(.4122214708 * r + .5363325363 * g + .0514459929 * b), m = Math.Cbrt(.2119034982 * r + .6806995451 * g + .1073969566 * b), s = Math.Cbrt(.0883024619 * r + .2817188376 * g + .6299787005 * b);
        double A = 1.9779984951 * l - 2.428592205 * m + .4505937099 * s, B = .0259040371 * l + .7827717662 * m - .808675766 * s;
        return (.2104542553 * l + .793617785 * m - .0040720468 * s, Math.Sqrt(A * A + B * B), Math.Atan2(B, A) * 180 / Math.PI);
    }

    static Color Lch(double l, double c, double h)
    {
        for (; ; c *= .92) // si la pantalla no puede dar un color tan vivo, se apaga hasta que pueda
        {
            double A = c * Math.Cos(h * Math.PI / 180), B = c * Math.Sin(h * Math.PI / 180);
            double x = Math.Pow(l + .3963377774 * A + .2158037573 * B, 3), y = Math.Pow(l - .1055613458 * A - .0638541728 * B, 3), z = Math.Pow(l - .0894841775 * A - 1.291485548 * B, 3);
            double[] v = [4.0767416621 * x - 3.3077115913 * y + .2309699292 * z, -1.2684380046 * x + 2.6097574011 * y - .3413193965 * z, -.0041960863 * x - .7034186147 * y + 1.707614701 * z];
            if (c > .002 && v.Any(q => q is < -.0005 or > 1.0005)) continue;
            byte T(double q) { q = Math.Clamp(q, 0, 1); return (byte)Math.Round(255 * (q <= .0031308 ? 12.92 * q : 1.055 * Math.Pow(q, 1 / 2.4) - .055)); }
            return Color.FromRgb(T(v[0]), T(v[1]), T(v[2]));
        }
    }
}
