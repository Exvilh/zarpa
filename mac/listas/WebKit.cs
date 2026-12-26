using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Zarpa;

/// Traduce las reglas de Chromium a las de WebKit. WebKit no compara prioridades: aplica las reglas en orden,
/// y una excepción anula lo que tiene delante. Tampoco entiende «|», «\d» ni «{n}» en sus expresiones.
public static class WebKit
{
    const int PerList = 45_000; // el máximo es 150.000, pero en trozos se compilan a la vez y ninguno agota la memoria

    record Trigger(string Filter, bool Case, string[] Types, string[] Context, string? Load, string[] If, string[] Unless);

    static readonly Dictionary<string, string> Types = new()
    {
        ["script"] = "script", ["image"] = "image", ["stylesheet"] = "style-sheet", ["font"] = "font", ["media"] = "media", ["xmlhttprequest"] = "fetch",
        ["ping"] = "ping", ["websocket"] = "websocket", ["other"] = "other", ["object"] = "other",
    };
    const string Any = "^[^:]+://([^/]*\\.)?", Sep = "[^a-zA-Z0-9_.%-]", Never = "^zarpa-nada:";

    public static void Convert(string dir, IDictionary<string, int> stats)
    {
        using var d = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "red.json")));
        List<Trigger> narrow = [], block = [], important = [], page = [];
        List<(Trigger T, bool Exception)> first = [];
        var allow = new List<Trigger>();
        var parameters = new SortedSet<string>(StringComparer.Ordinal);
        int lost = 0;
        foreach (var r in d.RootElement.EnumerateArray())
        {
            var a = r.GetProperty("action").GetProperty("type").GetString();
            var c = r.GetProperty("condition");
            var strong = r.GetProperty("priority").GetInt32() is 30 or 31;
            if (a is "modifyHeaders" || (a == "redirect" && r.GetProperty("action").GetProperty("redirect").TryGetProperty("transform", out _)))
            {
                // Los parámetros de seguimiento generales los quita el programa al navegar.
                if (a == "redirect" && !c.TryGetProperty("urlFilter", out _) && !c.TryGetProperty("regexFilter", out _) && !c.TryGetProperty("requestDomains", out _) && !c.TryGetProperty("initiatorDomains", out _)
                    && r.GetProperty("action").GetProperty("redirect").GetProperty("transform").TryGetProperty("queryTransform", out var qt))
                {
                    parameters.UnionWith(qt.GetProperty("removeParams").EnumerateArray().Select(x => x.GetString()!.ToLowerInvariant()));
                    if (c.TryGetProperty("excludedRequestDomains", out var ex)) parameters.UnionWith(ex.EnumerateArray().Select(x => "@" + x.GetString()));
                }
                continue;
            }
            string[] L(string k) => c.TryGetProperty(k, out var v) ? v.EnumerateArray().Select(x => x.GetString()!).ToArray() : [];
            var filters = Filters(c);
            string[] from = L("initiatorDomains"), notFrom = L("excludedInitiatorDomains"), notTo = L("excludedRequestDomains"), types = L("resourceTypes"), notTypes = L("excludedResourceTypes");
            // WebKit no admite a la vez «solo en» y «salvo en».
            if (filters.Count == 0 || (from.Length > 0 && notFrom.Length > 0 && a == "block") || L("requestMethods").Length + L("excludedRequestMethods").Length > 0) { lost++; continue; }
            if (from.Length > 0) notFrom = [];
            var load = c.TryGetProperty("domainType", out var dt) ? dt.GetString() == "thirdParty" ? "third-party" : "first-party" : null;
            var cs = c.TryGetProperty("isUrlFilterCaseSensitive", out var s) && s.GetBoolean();
            if (a == "allowAllRequests")
            {
                foreach (var h in L("requestDomains")) allow.Add(new(".*", false, [], [], null, ["*" + h], []));
                continue;
            }
            foreach (var (t, ctx, main) in Kinds(types, notTypes))
                foreach (var f in filters)
                {
                    var x = new Trigger(f, cs, t, ctx, load, Star(from), Star(notFrom));
                    if (a == "allow") allow.Add(x);
                    else if (main) page.Add(x);
                    else if (notTo.Length > 0)
                    {
                        first.Add((x, false));
                        foreach (var h in notTo) first.Add((x with { Filter = Any + Escape(h) + "[/:]", Case = false }, true));
                    }
                    else (strong ? important : block).Add(x);
                }
        }

        File.WriteAllLines(Path.Combine(dir, "parametros.txt"), parameters);

        // Excepciones y bloqueos tienen que ir en la misma lista: las excepciones se repiten en cada trozo.
        var parts = block.Distinct(new Same()).Chunk(PerList).ToList();
        allow = allow.Distinct(new Same()).ToList();
        var notMain = new Trigger(".*", false, ["document"], ["top-frame"], null, [], []);
        var n = 0; var total = 0;
        foreach (var part in parts)
        {
            Write(Path.Combine(dir, $"reglas{n}.json"), w =>
            {
                if (n == 0) foreach (var (t, e) in first) Rule(w, t, e ? "ignore-previous-rules" : "block");
                foreach (var t in part) Rule(w, t, "block");
                foreach (var t in allow) Rule(w, t, "ignore-previous-rules");
                if (n == 0) foreach (var t in important) Rule(w, t, "block");
                Rule(w, notMain, "ignore-previous-rules"); // una regla corriente no impide abrir una web
                if (n == 0) foreach (var t in page) Rule(w, t, "block");
            });
            total += part.Length + allow.Count + 1;
            n++;
        }
        // Lo que se oculta en todas las webs. En trozos cortos: si WebKit no entiende un selector, descarta su trozo.
        var hidden = File.ReadLines(Path.Combine(dir, "generico.css")).Select(l => l[..l.LastIndexOf('{')]).ToList();
        var except = File.ReadAllLines(Path.Combine(dir, "singenerico.txt"));
        Write(Path.Combine(dir, "ocultar.json"), w =>
        {
            foreach (var sel in hidden)
            {
                w.WriteStartObject();
                w.WriteStartObject("trigger"); w.WriteString("url-filter", ".*"); w.WriteEndObject();
                w.WriteStartObject("action"); w.WriteString("type", "css-display-none"); w.WriteString("selector", sel); w.WriteEndObject();
                w.WriteEndObject();
            }
            foreach (var e in except)
            {
                var m = Regex.Match(e, @"^\*://\*\.([^/]+)(/.*)$");
                if (m.Success) Rule(w, new(Any + Escape(m.Groups[1].Value) + Glob(m.Groups[2].Value.TrimEnd('*')), false, ["document"], [], null, [], []), "ignore-previous-rules");
            }
        });
        stats["WebKit: reglas"] = total; stats["WebKit: excepciones"] = allow.Count; stats["WebKit: trozos"] = n; stats["WebKit: sin traducción"] = lost;
    }

    class Same : IEqualityComparer<Trigger>
    {
        static string K(Trigger t) => string.Join('\t', t.Filter, t.Case, string.Join(',', t.Types), string.Join(',', t.Context), t.Load, string.Join(',', t.If), string.Join(',', t.Unless));
        public bool Equals(Trigger? a, Trigger? b) => K(a!) == K(b!);
        public int GetHashCode(Trigger t) => K(t).GetHashCode();
    }

    static string[] Star(string[] hosts) => hosts.Select(h => "*" + h).ToArray();

    /// WebKit llama «document» tanto a la página como a sus marcos: se distinguen por el sitio donde cargan.
    static IEnumerable<(string[] Types, string[] Context, bool Main)> Kinds(string[] types, string[] not)
    {
        if (types.Length == 0 && not.Length == 0) { yield return ([], [], false); yield break; }
        if (types.Length == 0) types = [.. Types.Keys.Append("sub_frame").Except(not)];
        var plain = types.Where(Types.ContainsKey).Select(t => Types[t]).Distinct().Order().ToArray();
        if (plain.Length > 0) yield return (plain, [], false);
        if (types.Contains("sub_frame")) yield return (["document"], ["child-frame"], false);
        if (types.Contains("main_frame")) yield return (["document"], ["top-frame"], true);
    }

    static List<string> Filters(JsonElement c)
    {
        if (c.TryGetProperty("urlFilter", out var u)) return FromPattern(u.GetString()!).Where(Fits).ToList();
        if (c.TryGetProperty("regexFilter", out var x)) return FromRegex(x.GetString()!).Where(Fits).ToList();
        if (c.TryGetProperty("requestDomains", out var to)) return to.EnumerateArray().Select(h => Any + Escape(h.GetString()!) + "[/:]").ToList();
        return [".*"];
    }
    static bool Fits(string f) => f.Length is > 0 and < 1000 && f.All(ch => ch is >= ' ' and < (char)127);

    static string Escape(string s) => Regex.Replace(s, @"[.*+?^${}()|\[\]\\]", @"\$0");
    static string Glob(string s) => Escape(s).Replace(@"\*", ".*").Replace(@"\^", Sep);

    static IEnumerable<string> FromPattern(string p)
    {
        var (pre, post) = ("", "");
        if (p.StartsWith("||")) { pre = Any; p = p[2..]; } else if (p.StartsWith('|')) { pre = "^"; p = p[1..]; }
        if (p.EndsWith('|')) { post = "$"; p = p[..^1]; }
        if (post == "" && p.EndsWith('^')) // el separador también vale por el final de la dirección
        {
            var b = pre + Glob(p[..^1]);
            yield return b + Sep;
            if (p.Contains('/')) yield return b + "$";
        }
        else yield return pre + Glob(p) + post;
    }

    // ───────── Expresiones regulares ─────────

    /// Las reescribe sin lo que WebKit no entiende. Las alternativas se convierten en varias reglas; si salen demasiadas, se descarta.
    static List<string> FromRegex(string s)
    {
        try { var i = 0; var r = Alt(s, ref i); return i == s.Length ? r : []; }
        catch (NotSupportedException) { return []; }
    }
    const int MaxAlt = 40;

    static List<string> Alt(string s, ref int i)
    {
        var all = new List<string>();
        while (true)
        {
            all.AddRange(Seq(s, ref i));
            if (all.Count > MaxAlt) throw new NotSupportedException();
            if (i < s.Length && s[i] == '|') { i++; continue; }
            return all;
        }
    }

    static List<string> Seq(string s, ref int i)
    {
        List<string> made = [""];
        while (i < s.Length && s[i] is not ('|' or ')'))
        {
            List<string> atom; var group = false;
            var ch = s[i++];
            switch (ch)
            {
                case '(':
                    if (i < s.Length && s[i] == '?') { if (s[i + 1] != ':') throw new NotSupportedException(); i += 2; }
                    atom = Alt(s, ref i); group = true;
                    if (i >= s.Length) throw new NotSupportedException();
                    i++;
                    break;
                case '[': atom = [Class(s, ref i)]; break;
                case '\\': atom = [Esc(s[i++], false)]; break;
                case '^': if (made is not [""]) throw new NotSupportedException(); atom = ["^"]; break;
                case '$': if (i < s.Length && s[i] is not ('|' or ')')) throw new NotSupportedException(); atom = ["$"]; break;
                case '*' or '+' or '?' or '{': throw new NotSupportedException();
                default: atom = [ch is '}' or ']' ? "\\" + ch : ch.ToString()]; break;
            }
            int min = 1, max = 1;
            if (i < s.Length)
            {
                if (s[i] is '*' or '+' or '?') { (min, max) = s[i] switch { '*' => (0, -1), '+' => (1, -1), _ => (0, 1) }; i++; }
                else if (s[i] == '{' && Regex.Match(s[i..], @"^\{(\d+)(,(\d*))?\}") is { Success: true } m)
                {
                    min = int.Parse(m.Groups[1].Value);
                    max = !m.Groups[2].Success ? min : m.Groups[3].Value == "" ? -1 : int.Parse(m.Groups[3].Value);
                    i += m.Length;
                }
                if ((min, max) != (1, 1) && i < s.Length && s[i] == '?') i++; // «lo mínimo posible»: para saber si coincide da igual
            }
            if ((min, max) != (1, 1))
            {
                if (atom.Count > 1 && !(min == 0 && max == 1)) throw new NotSupportedException();
                if (min > 40 || max > 40) throw new NotSupportedException();
                atom = atom.Select(a => Repeat(group ? "(" + a + ")" : a, min, max)).ToList();
                if (atom.Count > 1) atom = [.. atom.Select(a => a[..^1]), ""]; // (a|b)? → a, b o nada
            }
            else if (group) atom = atom.Select(a => a.Contains('^') || a.Contains('$') ? a : "(" + a + ")").ToList();
            if (made.Count * atom.Count > MaxAlt) throw new NotSupportedException();
            made = made.SelectMany(p => atom.Select(a => p + a)).ToList();
        }
        return made;
    }

    static string Repeat(string a, int min, int max)
    {
        if (min == 0 && max == 1) return a + "?";
        var b = new StringBuilder();
        for (var n = 0; n < min; n++) b.Append(a);
        if (max < 0) { if (min == 0) b.Append(a).Append('*'); else b.Append('+'); }
        else for (var n = min; n < max; n++) b.Append(a).Append('?');
        return b.ToString();
    }

    static string Esc(char c, bool inside) => c switch
    {
        'd' => inside ? "0-9" : "[0-9]", 'w' => inside ? "a-zA-Z0-9_" : "[a-zA-Z0-9_]", 'W' when !inside => "[^a-zA-Z0-9_]", 'D' when !inside => "[^0-9]",
        _ when char.IsLetterOrDigit(c) => throw new NotSupportedException(), // \b, \s, \1…
        '/' or '-' or ':' or '=' or '&' or '_' or '%' or '#' or ',' or '"' or '\'' or '!' or ';' or '@' or '~' or '<' or '>' or ' ' when !inside => c.ToString(),
        _ => "\\" + c,
    };

    static string Class(string s, ref int i)
    {
        var b = new StringBuilder("[");
        if (s[i] == '^') { b.Append('^'); i++; }
        while (i < s.Length && s[i] != ']') { var c = s[i++]; b.Append(c == '\\' ? Esc(s[i++], true) : c == '[' ? "\\[" : c.ToString()); }
        if (i++ >= s.Length) throw new NotSupportedException();
        return b.Append(']').ToString();
    }

    // ───────── Escritura ─────────

    static void Write(string path, Action<Utf8JsonWriter> fill)
    {
        using var s = File.Create(path);
        using var w = new Utf8JsonWriter(s, new JsonWriterOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        w.WriteStartArray(); fill(w); w.WriteEndArray();
    }

    static void Rule(Utf8JsonWriter w, Trigger t, string action)
    {
        void Arr(string k, string[] v) { if (v.Length == 0) return; w.WriteStartArray(k); foreach (var x in v) w.WriteStringValue(x); w.WriteEndArray(); }
        w.WriteStartObject();
        w.WriteStartObject("trigger");
        w.WriteString("url-filter", t.Filter);
        if (t.Case) w.WriteBoolean("url-filter-is-case-sensitive", true);
        Arr("resource-type", t.Types); Arr("load-context", t.Context); Arr("if-domain", t.If); Arr("unless-domain", t.Unless);
        if (t.Load != null) Arr("load-type", [t.Load]);
        w.WriteEndObject();
        w.WriteStartObject("action"); w.WriteString("type", action); w.WriteEndObject();
        w.WriteEndObject();
    }
}
