using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Zarpa;

/// Convierte las listas públicas de filtros en reglas que el motor aplica por su cuenta, sin código en segundo plano.
public class Filters
{
    /// «Fiable»: puede usar trampas que reescriben respuestas o código de una web.
    public static readonly (string Name, string Url, bool Trusted)[] Lists =
    [
        ("easylist", "https://easylist.to/easylist/easylist.txt", false),
        ("easyprivacy", "https://easylist.to/easylist/easyprivacy.txt", false),
        ("espanol", "https://easylist-downloads.adblockplus.org/easylistspanish.txt", false),
        ("ubo-filters", "https://ublockorigin.github.io/uAssets/filters/filters.txt", true),
        ("ubo-privacy", "https://ublockorigin.github.io/uAssets/filters/privacy.txt", true),
        ("ubo-badware", "https://ublockorigin.github.io/uAssets/filters/badware.txt", true),
        ("ubo-unbreak", "https://ublockorigin.github.io/uAssets/filters/unbreak.txt", true),
        ("ubo-quick", "https://ublockorigin.github.io/uAssets/filters/quick-fixes.txt", true),
    ];

    // «google.*» no existe para el motor: se expande a las terminaciones habituales.
    static readonly string[] Tlds = ["com", "es", "net", "org", "io", "co", "tv", "me", "to", "cc", "info", "app", "link", "site", "online", "xyz", "lol", "fun", "live",
        "com.mx", "com.ar", "com.co", "com.br", "cl", "pe", "co.uk", "de", "fr", "it", "pt", "nl", "pl", "ru", "eu", "us", "ca", "in"];

    // Parámetros de seguimiento que se quitan de cualquier enlace.
    static readonly string[] Trackers = ["fbclid", "gclid", "gclsrc", "gbraid", "wbraid", "dclid", "msclkid", "yclid", "twclid", "ttclid", "li_fat_id", "igshid", "igsh",
        "mc_eid", "mc_cid", "_hsenc", "_hsmi", "mkt_tok", "vero_id", "oly_anon_id", "oly_enc_id", "rb_clickid", "s_cid", "ml_subscriber", "ml_subscriber_hash", "wickedid",
        "utm_source", "utm_medium", "utm_campaign", "utm_term", "utm_content", "utm_id", "utm_name", "utm_reader", "utm_referrer", "utm_social", "utm_social-type", "_openstat", "srsltid"];

    static readonly Dictionary<string, string> Types = new()
    {
        ["script"] = "script", ["image"] = "image", ["stylesheet"] = "stylesheet", ["css"] = "stylesheet", ["subdocument"] = "sub_frame", ["frame"] = "sub_frame",
        ["xmlhttprequest"] = "xmlhttprequest", ["xhr"] = "xmlhttprequest", ["media"] = "media", ["font"] = "font", ["object"] = "object", ["ping"] = "ping", ["beacon"] = "ping",
        ["websocket"] = "websocket", ["other"] = "other", ["document"] = "main_frame", ["doc"] = "main_frame",
    };
    static readonly string[] AllTypes = ["main_frame", "sub_frame", "stylesheet", "script", "image", "font", "object", "xmlhttprequest", "ping", "media", "websocket", "other"];

    static readonly Dictionary<string, string> Stubs = new()
    {
        ["noopjs"] = "vacio.js", ["noop.js"] = "vacio.js", ["1x1.gif"] = "punto.gif", ["1x1-transparent.gif"] = "punto.gif", ["2x2.png"] = "punto.gif", ["32x32.png"] = "punto.gif", ["3x2.png"] = "punto.gif",
        ["nooptext"] = "vacio.txt", ["noop.txt"] = "vacio.txt", ["empty"] = "vacio.txt", ["noopframe"] = "vacio.html", ["noop.html"] = "vacio.html", ["noopcss"] = "vacio.css", ["noop.css"] = "vacio.css",
        ["noopjson"] = "vacio.json", ["noop.json"] = "vacio.json", ["google-ima.js"] = "ima.js", ["googletagservices_gpt.js"] = "gpt.js", ["googletagservices.com/gpt.js"] = "gpt.js",
        ["googletagmanager_gtm.js"] = "gtm.js", ["googletagmanager.com/gtm.js"] = "gtm.js", ["google-analytics.com/analytics.js"] = "ga.js", ["google-analytics_analytics.js"] = "ga.js",
        ["google-analytics.com/ga.js"] = "ga.js", ["google-analytics_ga.js"] = "ga.js", ["googlesyndication_adsbygoogle.js"] = "adsense.js", ["googlesyndication.com/adsbygoogle.js"] = "adsense.js",
        ["amazon_apstag.js"] = "apstag.js", ["fingerprint2.js"] = "huella.js", ["fingerprint3.js"] = "huella.js",
    };

    class Net
    {
        public string Action = "block", Value = "";
        public string? Pattern, Party;
        public bool IsRegex, Case, Important;
        public SortedSet<string> Types = [], NotTypes = [], From = [], NotFrom = [], To = [], NotTo = [], Methods = [], NotMethods = [];
        static string J(IEnumerable<string> s) => string.Join('|', s);
        public string Rest => string.Join('\t', Action, Action == "params" ? "" : Value, Party, Case, Important, J(Types), J(NotTypes), J(NotFrom), J(NotTo), J(Methods), J(NotMethods));
        public string Full => string.Join('\t', Rest, IsRegex, Pattern, J(From), J(To), Value);
    }

    readonly List<Net> _net = [];
    readonly HashSet<string> _bad = [];
    readonly HashSet<string> _paramsAllowed = [];
    readonly SortedSet<string> _noGeneric = [];              // sitios sin ocultación genérica
    readonly List<string> _popups = [];                       // «[@]patrón \t desde \t noDesde»
    readonly HashSet<string> _generic = [], _genericOff = [];
    readonly Dictionary<string, HashSet<string>> _hide = [];  // sitio → entradas: h selector, c css, p procedimental, x excepción
    readonly Dictionary<string, HashSet<string>> _traps = []; // sitio → trampa y argumentos
    readonly Dictionary<string, int> _skipped = [];
    public readonly SortedDictionary<string, int> Stats = [];
    void Skip(string why) => _skipped[why] = _skipped.GetValueOrDefault(why) + 1;

    public static async Task<Filters> CompileAsync(Dictionary<string, string> texts, string dir, Func<List<string>, Task<bool[]>> valid)
    {
        var f = new Filters();
        await Task.Run(() =>
        {
            var lines = Lists.Where(l => texts.ContainsKey(l.Name)).Select(l => (l.Trusted, Lines: Conditional(texts[l.Name]).ToList()))
                .Append((Trusted: true, Lines: Conditional(Asset("propias.txt")).ToList())).ToList();
            foreach (var l in lines) foreach (var s in l.Lines) if (s.Contains("badfilter")) f.Cancel(s);
            foreach (var l in lines) foreach (var s in l.Lines) f.Line(s, l.Trusted);
        });
        await f.DropInvalidAsync(valid);
        await Task.Run(() => f.Write(dir));
        return f;
    }

    /// Resuelve los !#if de las listas según lo que este motor sabe hacer.
    static IEnumerable<string> Conditional(string text)
    {
        string[] on = ["env_chromium", "env_mv3", "ext_ubol", "cap_user_stylesheet"];
        var stack = new Stack<bool>();
        foreach (var raw in text.Split('\n'))
        {
            var s = raw.Trim();
            if (s.StartsWith("!#if "))
            {
                var e = s[5..].Trim();
                stack.Push(e.Split("||").Any(o => o.Split("&&").All(a => { a = a.Trim(' ', '(', ')'); return a.StartsWith('!') ? !on.Contains(a[1..]) : on.Contains(a); })));
            }
            else if (s == "!#else" && stack.Count > 0) stack.Push(!stack.Pop());
            else if (s == "!#endif" && stack.Count > 0) stack.Pop();
            else if (s.Length > 1 && s[0] is not ('!' or '[') && stack.All(x => x)) yield return s;
        }
    }

    // ───────── Lectura ─────────

    static readonly Regex Cosmetic = new(@"^([^\s#]*?)(#@?\??#)(.+)$", RegexOptions.Compiled);

    void Line(string s, bool trusted)
    {
        if (s.StartsWith("# ") || s.StartsWith("####")) return;
        if (Cosmetic.Match(s) is { Success: true } m) Hide(m.Groups[1].Value, m.Groups[2].Value.Contains('@'), m.Groups[3].Value.Trim(), trusted);
        else Network(s);
    }

    static (string Pattern, string[] Options) Cut(string s)
    {
        // Las opciones van tras el último «$» que no pertenezca a una expresión regular.
        var i = s.Length;
        while ((i = i > 0 ? s.LastIndexOf('$', i - 1) : -1) >= 0)
        {
            if (s[0] == '/' && s.LastIndexOf('/') > i && !Regex.IsMatch(s[(i + 1)..], "^~?[a-z0-9_-]+([=,]|$)")) continue;
            if (Regex.IsMatch(s[(i + 1)..], "^~?[a-z0-9_-]+([=,]|$)")) return (s[..i], Regex.Split(s[(i + 1)..], @"(?<!\\),"));
        }
        return (s, []);
    }

    static string Canon(string p, IEnumerable<string> o) => p + "$" + string.Join(',', o.Where(x => x != "badfilter").Order(StringComparer.Ordinal));
    void Cancel(string s) { var (p, o) = Cut(s); if (o.Contains("badfilter")) _bad.Add(Canon(p, o)); }

    static string? Host(string h)
    {
        h = h.Trim().TrimEnd('.').ToLowerInvariant();
        if (h.Length == 0) return null;
        if (h.Any(c => c > 127)) try { h = new IdnMapping().GetAscii(h); } catch (ArgumentException) { return null; }
        return Regex.IsMatch(h, @"^[a-z0-9_-]+(\.[a-z0-9_-]+)*$") ? h : null;
    }
    static IEnumerable<string> Expand(string h) =>
        h.EndsWith(".*") ? Host(h[..^2]) is { } b ? Tlds.Select(t => b + "." + t) : [] : Host(h) is { } x ? [x] : [];

    void Network(string line)
    {
        var allow = line.StartsWith("@@");
        var (p, opts) = Cut(line);
        if (opts.Contains("badfilter") || (_bad.Count > 0 && _bad.Contains(Canon(p, opts)))) return;
        if (allow) p = p[2..];
        var r = new Net { Action = allow ? "allow" : "block" };
        bool popup = false, network = opts.Length == 0, ghide = false;
        foreach (var raw in opts)
        {
            var not = raw.StartsWith('~');
            var o = not ? raw[1..] : raw;
            var eq = o.IndexOf('=');
            var v = eq < 0 ? "" : o[(eq + 1)..];
            var k = eq < 0 ? o : o[..eq];
            if (Types.TryGetValue(k, out var t)) { (not ? r.NotTypes : r.Types).Add(t); network = true; continue; }
            switch (k)
            {
                case "third-party" or "3p" or "strict3p": r.Party = not ? "firstParty" : "thirdParty"; break;
                case "first-party" or "1p" or "strict1p": r.Party = not ? "thirdParty" : "firstParty"; break;
                case "popup" or "popunder": if (not) break; popup = true; break;
                case "all": r.Types.UnionWith(AllTypes); popup = network = true; break;
                case "important": r.Important = true; break;
                case "match-case": r.Case = true; break;
                case "domain" or "from":
                    foreach (var d in v.Split('|')) { if (d.StartsWith('/')) { Skip("dominio con expresión"); return; } if (d.StartsWith('~')) r.NotFrom.UnionWith(Expand(d[1..])); else r.From.UnionWith(Expand(d)); }
                    if (r.From.Count == 0 && v.Split('|').Any(d => !d.StartsWith('~'))) return;
                    break;
                case "to":
                    foreach (var d in v.Split('|')) if (d.StartsWith('~')) r.NotTo.UnionWith(Expand(d[1..])); else r.To.UnionWith(Expand(d));
                    if (r.To.Count == 0 && r.NotTo.Count == 0) return;
                    break;
                case "denyallow": foreach (var d in v.Split('|')) r.NotTo.UnionWith(Expand(d)); break;
                case "method": foreach (var d in v.Split('|')) (d.StartsWith('~') ? r.NotMethods : r.Methods).Add(d.TrimStart('~').ToLowerInvariant()); break;
                case "ghide" or "generichide": ghide = true; break;
                case "ehide" or "elemhide" or "shide" or "specifichide": Skip("excepción de ocultación"); return;
                case "redirect" or "rewrite":
                    if (allow) return;
                    v = v.Replace("abp-resource:", "").Split(':')[0];
                    if (Stubs.TryGetValue(v, out var file)) { r.Action = "redirect"; r.Value = file; }
                    network = true;
                    break;
                case "removeparam" or "queryprune":
                    if (allow) { if (HostOnly(p) is { } ph) _paramsAllowed.Add(ph); _paramsAllowed.UnionWith(r.From); return; }
                    if (v.StartsWith('/') || v.StartsWith('~') || v.Contains('|')) { Skip("parámetro con expresión"); return; }
                    r.Action = "params"; r.Value = v; network = true;
                    break;
                case "csp" or "permissions":
                    if (allow || v == "") return;
                    r.Action = k; r.Value = v.Replace("\\,", ",").Replace('|', k == "csp" ? ';' : ','); network = true;
                    break;
                case "reason": case "_": break;
                default:
                    if (k.All(c => c == '_')) break;
                    Skip("opción " + k); return; // redirect-rule, replace, urlskip, header, ipaddress…
            }
        }
        if (popup) AddPopup(p, allow, r);
        if (ghide) { if (allow) AddNoGeneric(p, r); return; }
        if (popup && !network) return;
        if (!SetPattern(r, p)) return;
        if (r.Pattern is null && r.To.Count == 0 && r.From.Count == 0) { Skip("demasiado amplia"); return; }
        if (r.Action == "allow" && r.Types.SetEquals(["main_frame"])) { r.Action = "allowAllRequests"; r.Types.Add("sub_frame"); }
        if (r.Action is "csp" or "permissions" && r.Types.Count == 0) r.Types.UnionWith(["main_frame", "sub_frame"]);
        if (r.Action == "params" && r.Types.Count == 0 && r.NotTypes.Count == 0) r.Types.UnionWith(["main_frame", "sub_frame"]);
        if (r.Types.Count > 0) { r.Types.ExceptWith(r.NotTypes); r.NotTypes.Clear(); if (r.Types.Count == 0) return; }
        else if (r.NotTypes.Count > 0) r.NotTypes.Add("main_frame");
        _net.Add(r);
    }

    static string? HostOnly(string p) => Regex.Match(p, @"^\|\|([^/^*|:]+)\^?\|?$") is { Success: true } m ? Host(m.Groups[1].Value) : null;

    static bool SetPattern(Net r, string p)
    {
        if (p.Length > 2 && p[0] == '/' && p[^1] == '/')
        {
            r.Pattern = p[1..^1]; r.IsRegex = true;
            return !Regex.IsMatch(r.Pattern, @"\(\?[=!<]|\\[1-9]") && r.Pattern.All(c => c < 128); // el motor no admite miradas ni referencias
        }
        if (Regex.Match(p, @"^\|\|([^/^*|:?=&]+)\^\|?$") is { Success: true } m && r.To.Count == 0)
        {
            var h = m.Groups[1].Value;
            if (IPAddress.TryParse(h, out _)) { r.Pattern = p; return true; }
            if (Host(h) is not { } host) return false;
            r.To.Add(host);
            return true;
        }
        if (p.StartsWith("||") && p.Contains(".*^")) // «||anuncios.*^»
        {
            var x = Regex.Match(p, @"^\|\|([a-z0-9.-]+)\.\*\^$");
            if (x.Success && r.To.Count == 0) { r.To.UnionWith(Expand(x.Groups[1].Value + ".*")); return true; }
        }
        p = p.TrimEnd('*');
        if (!p.StartsWith("||*")) p = p.TrimStart('*'); else p = p[3..];
        if (p.Any(c => c > 127 || c == ' ')) return false;
        r.Pattern = p is "" or "|" or "||" or "^" ? null : p;
        return true;
    }

    void AddPopup(string p, bool allow, Net r) => _popups.Add((allow ? "@" : "") + (p.Trim('*') is "" ? "*" : p) + "\t" + string.Join(',', r.From) + "\t" + string.Join(',', r.NotFrom));

    void AddNoGeneric(string p, Net r)
    {
        if (r.From.Count > 0) { foreach (var h in r.From) { _noGeneric.Add($"*://*.{h}/*"); } return; }
        var m = Regex.Match(p, @"^\|\|([a-z0-9.*-]+)(?:\^|(/[^\s^|]*))?[\^|]*$");
        if (!m.Success || m.Groups[1].Value.TrimEnd('*', '.').Contains('*')) return;
        foreach (var h in Expand(m.Groups[1].Value)) if (!IPAddress.TryParse(h, out _)) _noGeneric.Add($"*://*.{h}{(m.Groups[2].Success ? m.Groups[2].Value.TrimEnd('*') + "*" : "/*")}");
    }

    static readonly Regex Procedural = new(@":(has-text|upward|remove|matches-css|matches-css-before|matches-css-after|matches-path|xpath|min-text-length|matches-attr|remove-attr|remove-class|-abp-contains|-abp-has|matches-media)\(", RegexOptions.Compiled);

    void Hide(string domains, bool allow, string sel, bool trusted)
    {
        var sites = new List<string>(); var except = new List<string>();
        foreach (var d in domains.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            if (d.Contains('/')) { Skip("dominio con expresión"); continue; }
            var x = d.TrimStart('~');
            var h = x.EndsWith(".*") ? Host(x[..^2]) is { } b ? b + ".*" : null : Host(x);
            if (h != null) (d[0] == '~' ? except : sites).Add(h);
        }
        if (domains != "" && sites.Count + except.Count == 0) return;
        void Put(Dictionary<string, HashSet<string>> to, string site, string entry) { if (!to.TryGetValue(site, out var set)) to[site] = set = []; set.Add(entry); }

        if (sel.StartsWith("+js("))
        {
            var a = Arguments(sel[4..^1]);
            if (a.Count == 0) { if (allow) foreach (var h in sites) Put(_traps, h, "x"); return; }
            if (!allow && !trusted && a[0].StartsWith("trusted-")) return;
            var entry = (allow ? "x" : "t") + string.Join('\u0002', a);
            foreach (var h in sites.Count > 0 ? sites : ["*"]) Put(_traps, h, entry);
            if (!allow) foreach (var h in except) Put(_traps, h, "x" + entry[1..]);
            return;
        }
        if (sel[0] == '^') { Skip("filtro de código HTML"); return; }
        string e;
        if (Regex.Match(sel, @"^(.+?):style\((.+)\)$") is { Success: true } st)
        {
            if (Procedural.IsMatch(st.Groups[1].Value) || Regex.IsMatch(st.Groups[2].Value, @"url\(|[{}\\]")) { Skip("estilo procedimental"); return; }
            e = "c" + st.Groups[1].Value + "{" + st.Groups[2].Value + "}";
        }
        else if (Regex.IsMatch(sel, @":(others|shadow|watch-attr|-abp-properties)\(")) { Skip("operador raro"); return; }
        else e = (Procedural.IsMatch(sel) ? "p" : "h") + sel;

        if (allow)
        {
            if (sites.Count == 0) { _genericOff.Add(e); return; }
            foreach (var h in sites) Put(_hide, h, "x" + e);
            return;
        }
        if (sites.Count == 0)
        {
            if (e[0] == 'h' && except.Count == 0) _generic.Add(sel);
            else Put(_hide, "*", e);
        }
        foreach (var h in sites) Put(_hide, h, e);
        foreach (var h in except) Put(_hide, h, "x" + e);
    }

    /// Separa los argumentos por comas, respetando comillas y «\,».
    static List<string> Arguments(string s)
    {
        var list = new List<string>();
        var i = 0;
        while (i <= s.Length)
        {
            while (i < s.Length && s[i] == ' ') i++;
            var b = new StringBuilder();
            if (i < s.Length && s[i] is '\'' or '"' or '`')
            {
                var q = s[i];
                var end = i + 1;
                while (end < s.Length && !(s[end] == q && s[end - 1] != '\\')) end++;
                var after = end + 1;
                while (after < s.Length && s[after] == ' ') after++;
                if (end < s.Length && (after >= s.Length || s[after] == ',')) { list.Add(s[(i + 1)..end].Replace("\\" + q, q.ToString())); i = after + 1; continue; }
            }
            while (i < s.Length && s[i] != ',') { if (s[i] == '\\' && i + 1 < s.Length && s[i + 1] == ',') i++; b.Append(s[i++]); }
            list.Add(b.ToString().Trim());
            i++;
        }
        while (list.Count > 0 && list[^1] == "") list.RemoveAt(list.Count - 1);
        return list;
    }

    // ───────── Selectores: un solo error anularía la regla entera, así que los comprueba el propio motor ─────────

    async Task DropInvalidAsync(Func<List<string>, Task<bool[]>> valid)
    {
        static string Sel(string e) => e[0] == 'c' ? e[1..e.IndexOf('{')] : e[1..];
        var all = _generic.Concat(_hide.Values.SelectMany(x => x).Where(e => e[0] is 'h' or 'c').Select(Sel)).Distinct().ToList();
        var bad = new HashSet<string>();
        for (var i = 0; i < all.Count; i += 5000)
        {
            var part = all.GetRange(i, Math.Min(5000, all.Count - i));
            var ok = await valid(part);
            for (var j = 0; j < part.Count; j++) if (!ok[j]) bad.Add(part[j]);
        }
        Stats["selectores no válidos"] = bad.Count;
        _generic.ExceptWith(bad);
        foreach (var set in _hide.Values) set.RemoveWhere(e => e[0] is 'h' or 'c' && bad.Contains(Sel(e)));
    }

    // ───────── Escritura ─────────

    void Write(string dir)
    {
        Directory.CreateDirectory(dir);
        WriteNetwork(Path.Combine(dir, "red.json"));

        // Un selector genérico con excepciones en alguna web no puede ir en la hoja fija: lo decide el código en cada página.
        _generic.RemoveWhere(s => _genericOff.Contains("h" + s));
        var disputed = _hide.Values.SelectMany(v => v).Where(e => e.StartsWith("xh")).Select(e => e[2..]).ToHashSet();
        disputed.IntersectWith(_generic);
        _generic.ExceptWith(disputed);
        if (!_hide.TryGetValue("*", out var star)) _hide["*"] = star = [];
        star.UnionWith(disputed.Select(s => "h" + s));
        foreach (var v in _hide.Values) v.RemoveWhere(e => _genericOff.Contains(e));

        // «algo ~ *» obliga a recalcular la página entera a cada cambio, en todas las webs, por un anuncio de una.
        Stats["generales descartadas"] = _generic.RemoveWhere(s => Regex.IsMatch(s, @"[\s>+~]\*$"));
        // Las que miran a dónde apunta un enlace son cientos y obligarían a comprobarlas todas en cada enlace y en cada cambio.
        var slow = _generic.Where(IsSlow).Order(StringComparer.Ordinal).ToList();
        _generic.ExceptWith(slow);
        Stats["generales por enlace"] = slow.Count;
        File.WriteAllText(Path.Combine(dir, "lento.js"), Asset("lento.js").Replace("/*LENTOS*/[]", Narrow(JsonSerializer.Serialize(slow, Relaxed))));
        var css = new StringBuilder();
        foreach (var part in _generic.Order(StringComparer.Ordinal).Chunk(60)) css.Append(string.Join(',', part)).Append("{display:none!important}\n");
        File.WriteAllText(Path.Combine(dir, "generico.css"), css.ToString());
        File.WriteAllText(Path.Combine(dir, "cosmetica.js"), Fill("cosmetica.js", _hide));
        File.WriteAllText(Path.Combine(dir, "trampas.js"), Fill("trampas.js", _traps));
        File.WriteAllLines(Path.Combine(dir, "emergentes.txt"), _popups.Distinct());
        File.WriteAllLines(Path.Combine(dir, "singenerico.txt"), _noGeneric);

        Stats["genéricos"] = _generic.Count; Stats["sitios con ocultación"] = _hide.Count; Stats["sitios con trampas"] = _traps.Count; Stats["emergentes"] = _popups.Count;
        foreach (var (k, n) in _skipped) Stats["omitido: " + k] = n;
    }

    public static string Asset(string name) { using var r = new StreamReader(typeof(Filters).Assembly.GetManifestResourceStream(name)!); return r.ReadToEnd(); }

    /// ¿Depende de a dónde apunta el propio enlace? «a[href^="https://…"]», pero no «[href=…] > img».
    static bool IsSlow(string s) => Regex.IsMatch(s, @"^(?:a)?\[href[*^$]?=(?:""[^""]*""|'[^']*')\](?:\[[^\]\s]+\])*$");

    static readonly JsonSerializerOptions Relaxed = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// Un solo carácter fuera de Latin-1 hace que el motor guarde todo el texto con el doble de memoria, y va en cada página.
    static string Narrow(string json) => Regex.Replace(json, @"[^\x00-\xff]", m => $"\\u{(int)m.Value[0]:x4}");

    /// Mete los datos en el script como dos textos planos: índice «sitio:posiciones» y entradas. Consultarlos no exige trocear nada.
    static string Fill(string asset, Dictionary<string, HashSet<string>> data)
    {
        var text = new StringBuilder(); var at = new Dictionary<string, string>(); var index = new StringBuilder("\n");
        // Las entradas que siempre van juntas se guardan una sola vez.
        var owners = new Dictionary<string, List<string>>();
        foreach (var (site, set) in data) foreach (var e in set) { if (!owners.TryGetValue(e, out var l)) owners[e] = l = []; l.Add(site); }
        foreach (var g in owners.GroupBy(o => string.Join(',', o.Value.Order(StringComparer.Ordinal)), o => o.Key))
        {
            var pos = ToBase36(text.Length);
            text.Append(string.Join('\u0001', g.Order(StringComparer.Ordinal))).Append('\n');
            foreach (var site in g.Key.Split(',')) at[site] = at.TryGetValue(site, out var p) ? p + "," + pos : pos;
        }
        foreach (var (site, p) in at.OrderBy(x => x.Key, StringComparer.Ordinal)) index.Append(site).Append(':').Append(p).Append('\n');
        return Asset(asset).Replace("/*INDICE*/''", Narrow(JsonSerializer.Serialize(index.ToString(), Relaxed))).Replace("/*ENTRADAS*/''", Narrow(JsonSerializer.Serialize(text.ToString(), Relaxed)));
    }

    static string ToBase36(int n)
    {
        var s = "";
        do { s = "0123456789abcdefghijklmnopqrstuvwxyz"[n % 36] + s; n /= 36; } while (n > 0);
        return s;
    }

    void WriteNetwork(string path)
    {
        foreach (var t in Trackers) _net.Add(new Net { Action = "params", Value = t, Types = ["main_frame", "sub_frame"] });
        var rules = _net.DistinctBy(r => r.Full).ToList();

        // Primero se juntan los que solo cambian en el servidor de destino; luego, los que solo cambian en la web de origen.
        var merged = new List<Net>();
        foreach (var g in rules.Where(r => r.Action != "params").GroupBy(r => r.Pattern is null && r.To.Count > 0 ? r.Rest + "\t>" + string.Join('|', r.From) : r.Full))
        {
            var f = g.First();
            foreach (var o in g.Skip(1)) f.To.UnionWith(o.To);
            Prune(f.To);
            merged.Add(f);
        }
        var final = new List<Net>();
        foreach (var g in merged.GroupBy(r => r.From.Count > 0 ? string.Join('\t', r.Rest, r.IsRegex, r.Pattern, string.Join('|', r.To)) : r.Full))
        {
            var f = g.First();
            foreach (var o in g.Skip(1)) f.From.UnionWith(o.From);
            Prune(f.From);
            final.Add(f);
        }
        foreach (var g in rules.Where(r => r.Action == "params").GroupBy(r => string.Join('\t', r.Rest, r.IsRegex, r.Pattern, string.Join('|', r.From), string.Join('|', r.To))))
        {
            var f = g.First();
            f.NotTo.UnionWith(_paramsAllowed);
            f.Value = string.Join('|', g.Any(x => x.Value == "") ? [] : g.Select(x => x.Value).Distinct());
            final.Add(f);
        }

        var regexes = 0;
        using var s = File.Create(path);
        using var w = new Utf8JsonWriter(s, new JsonWriterOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        w.WriteStartArray();
        var id = 0;
        foreach (var r in final)
        {
            if (r.IsRegex && ++regexes > 950) { Skip("demasiadas expresiones"); continue; } // el motor admite 1000
            void Arr(string k, IEnumerable<string> v) { if (!v.Any()) return; w.WriteStartArray(k); foreach (var x in v) w.WriteStringValue(x); w.WriteEndArray(); }
            w.WriteStartObject();
            w.WriteNumber("id", ++id);
            w.WriteNumber("priority", (r.Action switch { "params" => 5, "redirect" => 11, "csp" or "permissions" => 15, "allow" or "allowAllRequests" => 20, _ => 10 }) + (r.Important && (r.Action is "block" or "redirect") ? 20 : 0));
            w.WriteStartObject("action");
            w.WriteString("type", r.Action switch { "params" => "redirect", "csp" or "permissions" => "modifyHeaders", _ => r.Action });
            if (r.Action == "redirect") { w.WriteStartObject("redirect"); w.WriteString("extensionPath", "/r/" + r.Value); w.WriteEndObject(); }
            else if (r.Action == "params")
            {
                w.WriteStartObject("redirect"); w.WriteStartObject("transform");
                if (r.Value == "") w.WriteString("query", ""); else { w.WriteStartObject("queryTransform"); Arr("removeParams", r.Value.Split('|')); w.WriteEndObject(); }
                w.WriteEndObject(); w.WriteEndObject();
            }
            else if (r.Action is "csp" or "permissions")
            {
                w.WriteStartArray("responseHeaders"); w.WriteStartObject();
                w.WriteString("header", r.Action == "csp" ? "content-security-policy" : "permissions-policy"); w.WriteString("operation", "append"); w.WriteString("value", r.Value);
                w.WriteEndObject(); w.WriteEndArray();
            }
            w.WriteEndObject();
            w.WriteStartObject("condition");
            if (r.Pattern != null) { w.WriteString(r.IsRegex ? "regexFilter" : "urlFilter", r.Pattern); if (r.Case) w.WriteBoolean("isUrlFilterCaseSensitive", true); }
            if (r.Party != null) w.WriteString("domainType", r.Party);
            Arr("resourceTypes", r.Types); Arr("excludedResourceTypes", r.NotTypes);
            Arr("initiatorDomains", r.From); Arr("excludedInitiatorDomains", r.NotFrom);
            Arr("requestDomains", r.To); Arr("excludedRequestDomains", r.NotTo);
            Arr("requestMethods", r.Methods); Arr("excludedRequestMethods", r.NotMethods);
            w.WriteEndObject(); w.WriteEndObject();
        }
        w.WriteEndArray();
        Stats["reglas de red"] = id; Stats["filtros de red leídos"] = _net.Count; Stats["servidores"] = final.Sum(r => r.To.Count);
    }

    /// Si está «anuncios.com», sobra «x.anuncios.com».
    static void Prune(SortedSet<string> set)
    {
        if (set.Count < 2) return;
        set.RemoveWhere(h => { for (var i = h.IndexOf('.'); i > 0; i = h.IndexOf('.', i + 1)) if (set.Contains(h[(i + 1)..])) return true; return false; });
    }
}
