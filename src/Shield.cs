using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Web.WebView2.Core;

namespace Zarpa;

/// El bloqueador de Zarpa. Vive en una carpeta de reglas que el motor aplica solo: no tiene proceso propio.
public static class Shield
{
    static string Root => Path.Combine(Store.Dir, "extensiones");
    static string Dir => Path.Combine(Root, "escudo"); // ruta fija: de ella sale el identificador
    public static string Staged => Path.Combine(Root, "escudo.nuevo");
    static string Pack => Path.Combine(AppContext.BaseDirectory, "escudo.zip");
    const string Stamp = "fecha.txt", FormatFile = "formato.txt", Name = "Zarpa escudo";

    public static DateTime ListsDate => DateOf(Dir);
    /// Cambia cuando el programa deja de entender las carpetas compiladas por versiones anteriores.
    const string Format = "2";
    static bool Fits(string dir) => File.Exists(Path.Combine(dir, FormatFile)) && File.ReadAllText(Path.Combine(dir, FormatFile)) == Format;
    static DateTime DateOf(string dir) => Fits(dir) && File.Exists(Path.Combine(dir, Stamp)) ? ReadStamp(File.ReadAllText(Path.Combine(dir, Stamp))) : default;
    static DateTime ReadStamp(string s) => DateTime.Parse(s.Trim(), null, System.Globalization.DateTimeStyles.RoundtripKind);

    // ───────── Antes de arrancar el motor ─────────

    /// Deja la carpeta lista. Devuelve si ha cambiado algo y hay que volver a cargarla.
    public static bool Prepare()
    {
        Directory.CreateDirectory(Root);
        var changed = false;
        if (DateOf(Staged) > ListsDate) { Replace(() => Directory.Move(Staged, Dir)); changed = true; }
        else if (Directory.Exists(Staged)) Directory.Delete(Staged, true);
        if (File.Exists(Pack))
        {
            using var z = ZipFile.OpenRead(Pack);
            using var r = new StreamReader(z.GetEntry(Stamp)!.Open());
            if (ReadStamp(r.ReadToEnd()) > ListsDate) { Replace(() => z.ExtractToDirectory(Dir)); changed = true; }
        }
        if (changed || Store.S.PrintKey == 0) { Store.S.PrintKey = RandomNumberGenerator.GetInt32(1, int.MaxValue); Store.SaveSettings(); }
        return Configure() || changed;
    }

    static void Replace(Action put) { if (Directory.Exists(Dir)) Directory.Delete(Dir, true); put(); }

    /// Escribe lo que depende de los ajustes: sitios sin bloqueador y protección contra huella.
    static bool Configure()
    {
        static bool Put(string name, string text)
        {
            var p = Path.Combine(Dir, name);
            if (File.Exists(p) && File.ReadAllText(p) == text) return false;
            File.WriteAllText(p, text);
            return true;
        }
        var off = Store.S.AdsAllowed;
        var except = off.SelectMany(h => System.Net.IPAddress.TryParse(h.Trim('[', ']'), out _) || !h.Contains('.') ? new[] { $"*://{h}/*" } : [$"*://{h}/*", $"*://*.{h}/*"]).ToArray();
        var noGeneric = File.ReadAllLines(Path.Combine(Dir, "singenerico.txt"));
        var scripts = Store.S.HidePrint ? new[] { "trampas.js", "guardia.js" } : ["trampas.js"];
        var manifest = JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["manifest_version"] = 3, ["name"] = Name, ["version"] = "1.0",
            ["permissions"] = new[] { "declarativeNetRequest" }, ["host_permissions"] = new[] { "<all_urls>" },
            ["declarative_net_request"] = new { rule_resources = new[] { new { id = "red", enabled = true, path = "red.json" }, new { id = "sitios", enabled = true, path = "sitios.json" } } },
            ["content_scripts"] = new object[]
            {
                new { matches = new[] { "*://www.youtube.com/*" }, exclude_matches = except, js = new[] { "youtube.js" }, world = "MAIN", run_at = "document_start" },
                new { matches = new[] { "<all_urls>" }, exclude_matches = except, js = scripts, world = "MAIN", run_at = "document_start", all_frames = true, match_origin_as_fallback = true },
                new { matches = new[] { "<all_urls>" }, exclude_matches = except.Concat(noGeneric).ToArray(), css = new[] { "generico.css" }, js = new[] { "lento.js" }, run_at = "document_start" },
                new { matches = new[] { "<all_urls>" }, exclude_matches = except, js = new[] { "cosmetica.js" }, run_at = "document_start" },
            },
            ["web_accessible_resources"] = new[] { new { resources = new[] { "r/*" }, matches = new[] { "<all_urls>" }, use_dynamic_url = true } },
        });
        var rules = new JsonArray(new JsonObject
        {
            ["id"] = 1, ["priority"] = 1,
            ["action"] = new JsonObject { ["type"] = "modifyHeaders", ["requestHeaders"] = new JsonArray(new JsonObject { ["header"] = "Sec-GPC", ["operation"] = "set", ["value"] = "1" }) },
            ["condition"] = new JsonObject { ["resourceTypes"] = new JsonArray("main_frame", "sub_frame", "script", "image", "xmlhttprequest", "ping", "stylesheet", "media", "font", "other") },
        });
        if (off.Count > 0) rules.Add(new JsonObject
        {
            ["id"] = 2, ["priority"] = 100, ["action"] = new JsonObject { ["type"] = "allowAllRequests" },
            ["condition"] = new JsonObject { ["requestDomains"] = new JsonArray(off.Select(h => (JsonNode)h).ToArray()), ["resourceTypes"] = new JsonArray("main_frame") },
        });
        // Sin atajo: todos los archivos se comprueban siempre.
        return Put("manifest.json", manifest) | Put("sitios.json", rules.ToJsonString()) | Put("youtube.js", Filters.Asset("youtube.js")) | Put("guardia.js", Filters.Asset("guardia.js").Replace("/*CLAVE*/1", Store.S.PrintKey.ToString()));
    }

    // ───────── Con el motor en marcha ─────────

    public static async Task InstallAsync(CoreWebView2Profile profile, bool changed)
    {
        var all = await profile.GetBrowserExtensionsAsync();
        // Versiones anteriores de Zarpa traían uBlock Origin Lite de serie.
        if (all.FirstOrDefault(x => x.Name.StartsWith("uBlock") && !Store.S.UserExtensions.ContainsKey(x.Id)) is { } old) await old.RemoveAsync();
        if (Path.Combine(Root, "ubol") is var u && Directory.Exists(u)) Directory.Delete(u, true);
        var ext = all.FirstOrDefault(x => x.Name == Name);
        if (ext is null || changed) ext = await profile.AddBrowserExtensionAsync(Dir);
        if (ext.IsEnabled != Store.S.AdsBlocked) await ext.EnableAsync(Store.S.AdsBlocked);
    }

    public static async Task ApplyAsync(CoreWebView2Profile profile) => await InstallAsync(profile, await Task.Run(Configure));

    // ───────── Ventanas emergentes ─────────

    record Rule(Regex? Match, string[] From, string[] NotFrom);
    static HashSet<string>? _popHosts;
    static readonly List<Rule> _pops = [], _popsAllowed = [];

    static bool In(string host, IEnumerable<string> domains) => domains.Any(d => host == d || host.EndsWith("." + d));

    /// ¿La ventana que quiere abrir esta web es publicidad?
    public static bool IsAdPopup(string url, string opener)
    {
        if (!Store.S.AdsBlocked || !Uri.TryCreate(url, UriKind.Absolute, out var u) || !u.Scheme.StartsWith("http")) return false;
        var from = Uri.TryCreate(opener, UriKind.Absolute, out var o) ? o.Host : "";
        if (In(from, Store.S.AdsAllowed)) return false;
        if (_popHosts is null) LoadPopups();
        bool Hit(Rule r) => (r.From.Length == 0 || In(from, r.From)) && !In(from, r.NotFrom) && (r.Match is null || r.Match.IsMatch(url));
        var h = u.Host;
        var hit = false;
        for (var d = h; !hit && d.Contains('.'); d = d[(d.IndexOf('.') + 1)..]) hit = _popHosts!.Contains(d);
        return (hit || _pops.Any(Hit)) && !_popsAllowed.Any(Hit);
    }

    static void LoadPopups()
    {
        _popHosts = [];
        foreach (var line in File.ReadLines(Path.Combine(Dir, "emergentes.txt")))
        {
            var c = line.Split('\t');
            var allow = c[0].StartsWith('@');
            var p = allow ? c[0][1..] : c[0];
            var from = c[1].Split(',', StringSplitOptions.RemoveEmptyEntries); var not = c[2].Split(',', StringSplitOptions.RemoveEmptyEntries);
            if (!allow && from.Length + not.Length == 0 && Regex.Match(p, @"^\|\|([a-z0-9.-]+)\^$") is { Success: true } m) { _popHosts.Add(m.Groups[1].Value); continue; }
            try { (allow ? _popsAllowed : _pops).Add(new Rule(p == "*" ? null : ToRegex(p), from, not)); }
            catch (ArgumentException) { } // expresión que .NET no entiende
        }
    }

    static Regex ToRegex(string p)
    {
        const RegexOptions O = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
        if (p.Length > 2 && p[0] == '/' && p[^1] == '/') return new Regex(p[1..^1], O);
        var s = Regex.Escape(p).Replace(@"\*", ".*").Replace(@"\^", @"(?:[^\w.%-]|$)");
        if (s.StartsWith(@"\|\|")) s = @"^[a-z]+://(?:[^/?#]*\.)?" + s[4..]; else if (s.StartsWith(@"\|")) s = "^" + s[2..];
        if (s.EndsWith(@"\|")) s = s[..^2] + "$";
        return new Regex(s, O);
    }

    // ───────── Puesta al día ─────────

    /// Baja las listas y las compila; se estrenan al volver a abrir Zarpa.
    public static async Task UpdateAsync(Func<List<string>, Task<bool[]>> valid)
    {
        using var http = new HttpClient(new SocketsHttpHandler { AutomaticDecompression = System.Net.DecompressionMethods.All }) { Timeout = TimeSpan.FromSeconds(60) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("filter-list-updater");
        var texts = await Task.WhenAll(Filters.Lists.Select(async l => (l.Name, Text: await http.GetStringAsync(l.Url))));
        foreach (var (n, t) in texts)
            if (t.Length < 20_000 || t[0] is not ('!' or '[')) throw new InvalidDataException($"la lista «{n}» ha llegado incompleta");
        await CompileAsync(texts.ToDictionary(x => x.Name, x => x.Text), valid);
    }

    public static async Task<Filters> CompileAsync(Dictionary<string, string> texts, Func<List<string>, Task<bool[]>> valid)
    {
        if (Directory.Exists(Staged)) Directory.Delete(Staged, true);
        var f = await Filters.CompileAsync(texts, Staged, valid);
        Directory.CreateDirectory(Path.Combine(Staged, "r"));
        var asm = typeof(Shield).Assembly;
        foreach (var n in asm.GetManifestResourceNames().Where(n => n.StartsWith("r/")))
        {
            using var s = asm.GetManifestResourceStream(n)!; using var o = File.Create(Path.Combine(Staged, n));
            s.CopyTo(o);
        }
        File.WriteAllText(Path.Combine(Staged, FormatFile), Format);
        File.WriteAllText(Path.Combine(Staged, Stamp), DateTime.UtcNow.ToString("O")); // lo último: sin fecha, la carpeta no se usa
        return f;
    }
}

/// Privacidad que depende del motor y se decide antes de arrancarlo.
public static class Privacy
{
    // Servidores de medición de Microsoft a los que el motor llama por su cuenta. No sirven para navegar.
    static readonly string[] Silenced = ["config.edge.skype.com", "ecs.nel.measure.office.net", "telem-edge.smartscreen.microsoft.com", "*.events.data.microsoft.com", "browser.pipe.aria.microsoft.com"];

    public static string Arguments(string? debugPort)
    {
        var s = Store.S;
        var off = new List<string>();
        if (!s.SafeBrowsing) off.Add("msSmartScreenProtection");
        if (debugPort != null) off.Add("CalculateNativeWinOcclusion");
        return string.Join(' ', new[]
        {
            // El motor invierte los colores al pintar: sin destellos blancos y también dentro de los marcos.
            // Y guarda las últimas páginas tal como estaban: volver atrás es instantáneo.
            // Cada página guardada ocupa unos 150 MB: se guardan pocas y durante poco rato, que es cuando se vuelve atrás.
            "--enable-features=WebContentsForceDark" + (Memory.Tight ? "" : $",BackForwardCache:TimeToLiveInBackForwardCacheInSeconds/{(Memory.Saving ? 60 : 180)},BackForwardCacheSize:cache_size/{(Memory.Saving ? 1 : 2)}/foreground_cache_size/{(Memory.Saving ? 1 : 2)}"),
            off.Count > 0 ? "--disable-features=" + string.Join(',', off) : "",
            // En una videollamada, las webs no ven las direcciones de tu red ni se saltan la VPN.
            "--webrtc-ip-handling-policy=default_public_interface_only",
            s.BlockThirdParty ? "--test-third-party-cookie-phaseout" : "",
            "--no-pings --disable-domain-reliability",
            Memory.Saving ? "--enable-low-end-device-mode" : "", // cachés más pequeñas y sin procesos de reserva
            $"--host-resolver-rules=\"{string.Join(',', Silenced.Select(h => $"MAP {h} ~NOTFOUND"))}\"",
            debugPort is null ? "" : "--remote-debugging-port=" + int.Parse(debugPort),
        }.Where(x => x != ""));
    }

    /// Quien resuelve los nombres. Los dos bloquean webs con virus y dicen no guardar tu dirección.
    static string DnsServer => Store.S.DnsProvider == "quad9" ? "https://dns.quad9.net/dns-query" : "https://security.cloudflare-dns.com/dns-query";

    /// El DNS cifrado solo se puede elegir en el archivo de estado del motor, y con el motor parado.
    public static void PrepareDns()
    {
        var p = Path.Combine(Store.Dir, "perfil", "EBWebView", "Local State");
        JsonObject o;
        try { o = File.Exists(p) ? JsonNode.Parse(File.ReadAllText(p)) as JsonObject ?? [] : []; }
        catch (JsonException) { return; } // el motor sabe rehacer su archivo; aquí no se toca
        var want = Store.S.SecureDns ? new JsonObject { ["mode"] = "secure", ["templates"] = DnsServer } : new JsonObject { ["mode"] = "automatic", ["templates"] = "" };
        if (JsonNode.DeepEquals(o["dns_over_https"], want)) return;
        o["dns_over_https"] = want;
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        File.WriteAllText(p + ".tmp", o.ToJsonString());
        File.Move(p + ".tmp", p, true);
    }
}
