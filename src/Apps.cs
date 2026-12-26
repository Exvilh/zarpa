using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Web.WebView2.Core;

namespace Zarpa;

/// Las webs con icono de la página de inicio: las que pone el usuario y, detrás, las que más visita.
public static class Apps
{
    const int Fill = 11;          // hasta cuántas se completa con las más visitadas; la última casilla es la de añadir
    const double Enough = 1.6;    // más de una visita reciente
    const int MaxIcon = 300_000;

    static string Dir => Path.Combine(Store.Dir, "iconos");
    static string? HostOf(string url) => Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme is "http" or "https" && Uri.TryCreate(url, UriKind.Absolute, out u) ? u.IdnHost : null;
    static string FileOf(string host) => Path.Combine(Dir, Regex.Replace(host.ToLowerInvariant(), "[^a-z0-9.-]", "_") + ".ico");
    static string Bare(string h) => h.StartsWith("www.") ? h[4..] : h;

    public static List<Page> List()
    {
        var l = Store.S.Apps!.ToList();
        if (!Store.S.ShowUsed || l.Count >= Fill) return l;
        var have = l.Select(p => Bare(HostOf(p.Url) ?? "")).Concat(Store.S.AppsHidden).ToHashSet();
        foreach (var (h, u) in Store.Uses.OrderByDescending(x => x.Value.Now))
        {
            if (l.Count >= Fill || u.Now < Enough) break;
            // El buscador ya está en la página, y una red local no se visita como una web.
            if (Regex.IsMatch(h, @"^(www\.)?google\.[a-z.]+$|^accounts\.|^[\d.]+$|^[^.]+$") || !have.Add(Bare(h))) continue;
            l.Add(new Page("https://" + h + "/", "", default));
        }
        return l;
    }

    public static object Data => List().Select(p => new { p.Url, p.Title, Icon = HostOf(p.Url) is { } h && new FileInfo(FileOf(h)) is { Exists: true } f ? $"{MainWindow.Internal}icono/{h}?{f.LastWriteTimeUtc.Ticks / 10_000_000}" : "" });

    /// El archivo del icono de esa web, si se tiene.
    public static byte[]? Icon(string host) { try { return File.ReadAllBytes(FileOf(host)); } catch (IOException) { return null; } }

    public static void Order(JsonElement m)
    {
        var apps = Store.S.Apps!;
        string S(string k) => m.TryGetProperty(k, out var v) ? v.GetString() ?? "" : "";
        var url = S("url");
        switch (S("op"))
        {
            case "poner":
                if (HostOf(url) is not { } h) return;
                var was = S("antes");
                var i = apps.FindIndex(p => p.Url == (was == "" ? url : was));
                var page = new Page(url, S("title"), DateTime.UtcNow);
                if (i >= 0) apps[i] = page; else apps.Add(page);
                if (was != "" && HostOf(was) is { } w && Bare(w) != Bare(h)) Hide(w);
                Store.S.AppsHidden.Remove(Bare(h));
                break;
            case "quitar":
                if (apps.RemoveAll(p => p.Url == url) == 0 || Store.Uses.Keys.Any(k => Bare(k) == Bare(HostOf(url) ?? ""))) Hide(HostOf(url));
                break;
            case "orden":
                // Al colocarlas a mano, se quedan todas fijas en ese orden.
                var all = List();
                Store.S.Apps = m.GetProperty("urls").EnumerateArray().Select(u => all.FirstOrDefault(p => p.Url == u.GetString())).OfType<Page>().ToList();
                break;
        }
        Store.SaveSettings();
    }
    static void Hide(string? h) { if (h != null && !Store.S.AppsHidden.Contains(Bare(h))) Store.S.AppsHidden.Add(Bare(h)); }

    // ───────── Iconos ─────────

    static readonly Dictionary<string, DateTime> _tried = [];

    static bool Wants(string host)
    {
        if (_tried.GetValueOrDefault(host) > DateTime.UtcNow.AddHours(-12) || Store.S.ClearOnExit && Store.S.Apps!.All(p => HostOf(p.Url) != host)) return false;
        var f = new FileInfo(FileOf(host));
        return (!f.Exists || f.LastWriteTimeUtc < DateTime.UtcNow.AddDays(-30)) && List().Any(p => HostOf(p.Url) == host);
    }

    const string LinksJs = """JSON.stringify([...document.querySelectorAll('link[rel~=icon i],link[rel^=apple-touch-icon i]')].map(l=>[l.href,l.rel.toLowerCase(),l.sizes+'']))""";

    /// Recoge el icono de la web que se está viendo. True: hay uno nuevo.
    public static async Task<bool> GrabAsync(CoreWebView2 c)
    {
        if (HostOf(c.Source) is not { } host || !Wants(host)) return false;
        _tried[host] = DateTime.UtcNow;
        var links = JsonSerializer.Deserialize<string[][]>(JsonSerializer.Deserialize<string>(await c.ExecuteScriptAsync(LinksJs)) ?? "[]")!;
        if (await FromAsync(c, host, links)) return true;
        using var s = await c.GetFaviconAsync(CoreWebView2FaviconImageFormat.Png);
        var m = new MemoryStream();
        if (s != null) await s.CopyToAsync(m);
        return Save(host, m.ToArray());
    }

    /// El icono de una web recién añadida que aún no se ha visitado.
    public static async Task<bool> FetchAsync(CoreWebView2 c, string url)
    {
        if (HostOf(url) is not { } host || !Wants(host)) return false;
        _tried[host] = DateTime.UtcNow;
        List<string[]> links = [];
        if (await LoadAsync(c, url, 600_000) is { } b)
            foreach (Match l in Regex.Matches(System.Text.Encoding.UTF8.GetString(b), "<link\\b[^>]*>", RegexOptions.IgnoreCase))
            {
                string A(string n) => Regex.Match(l.Value, $"\\b{n}\\s*=\\s*(?:\"([^\"]*)\"|'([^']*)'|([^\\s>]+))", RegexOptions.IgnoreCase) is { Success: true } x ? System.Net.WebUtility.HtmlDecode(x.Groups[1].Value + x.Groups[2].Value + x.Groups[3].Value) : "";
                if (A("rel").Contains("icon", StringComparison.OrdinalIgnoreCase) && Uri.TryCreate(new Uri(url), A("href"), out var u)) links.Add([u.AbsoluteUri, A("rel").ToLowerInvariant(), A("sizes")]);
            }
        links.Add([$"https://{host}/apple-touch-icon.png", "apple-touch-icon", ""]);
        return await FromAsync(c, host, links);
    }

    static async Task<bool> FromAsync(CoreWebView2 c, string host, IEnumerable<string[]> links)
    {
        // Lo mejor es algo entre 96 y 256 puntos: nítido y sin ocupar de más.
        static int Rank(string[] l)
        {
            if (l[1].Contains("mask")) return -1;
            var n = Regex.Match(l[2], @"^(\d+)x") is { Success: true } m ? int.Parse(m.Groups[1].Value) : l[1].StartsWith("apple") ? 180 : l[0].EndsWith(".svg") ? 90 : 32;
            return n > 256 ? 80 : n;
        }
        foreach (var l in links.Where(l => l[0].StartsWith("http")).OrderByDescending(Rank).Take(3).Append([$"https://{host}/favicon.ico", "", ""]))
            if (await LoadAsync(c, l[0], MaxIcon) is { } b && Save(host, b)) return true;
        return false;
    }

    /// Lo descarga el motor, con su DNS y su bloqueador, sin cookies.
    static async Task<byte[]?> LoadAsync(CoreWebView2 c, string url, int max)
    {
        try
        {
            using var tree = JsonDocument.Parse(await c.CallDevToolsProtocolMethodAsync("Page.getFrameTree", "{}"));
            var frame = tree.RootElement.GetProperty("frameTree").GetProperty("frame").GetProperty("id").GetString();
            using var r = JsonDocument.Parse(await c.CallDevToolsProtocolMethodAsync("Network.loadNetworkResource", JsonSerializer.Serialize(new { frameId = frame, url, options = new { disableCache = false, includeCredentials = false } })).WaitAsync(TimeSpan.FromSeconds(12)));
            var res = r.RootElement.GetProperty("resource");
            if (!res.GetProperty("success").GetBoolean() || !res.TryGetProperty("stream", out var h)) return null;
            var o = new MemoryStream();
            var id = JsonSerializer.Serialize(new { handle = h.GetString() });
            while (o.Length < max)
            {
                using var p = JsonDocument.Parse(await c.CallDevToolsProtocolMethodAsync("IO.read", id));
                var data = p.RootElement.GetProperty("data").GetString()!;
                o.Write(p.RootElement.TryGetProperty("base64Encoded", out var e) && e.GetBoolean() ? Convert.FromBase64String(data) : System.Text.Encoding.UTF8.GetBytes(data));
                if (p.RootElement.GetProperty("eof").GetBoolean()) break;
            }
            _ = c.CallDevToolsProtocolMethodAsync("IO.close", id);
            return o.ToArray();
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or InvalidOperationException or TimeoutException or ArgumentException or KeyNotFoundException or JsonException) { return null; } // página cerrada, o esa web no contesta
    }

    public static string? TypeOf(byte[] b)
    {
        if (b.Length < 60) return null;
        if (b[0] == 0x89 && b[1] == 'P') return "image/png";
        if (b[0] == 0xFF && b[1] == 0xD8) return "image/jpeg";
        if (b[0] == 'G' && b[1] == 'I') return "image/gif";
        if (b[0] == 0 && b[1] == 0 && b[2] == 1) return "image/x-icon";
        if (b[0] == 'R' && b[8] == 'W') return "image/webp";
        var t = System.Text.Encoding.UTF8.GetString(b, 0, Math.Min(b.Length, 1000)).TrimStart('\uFEFF', ' ', '\r', '\n', '\t');
        return t.StartsWith("<svg") || (t.StartsWith("<?xml") || t.StartsWith("<!")) && t.Contains("<svg") ? "image/svg+xml" : null;
    }

    static bool Save(string host, byte[] b)
    {
        if (b.Length >= MaxIcon || TypeOf(b) is null) return false;
        Directory.CreateDirectory(Dir);
        File.WriteAllBytes(FileOf(host), b);
        return true;
    }

    public static void Clear()
    {
        // Las que ha puesto el usuario conservan su icono; las demás dirían por dónde ha navegado.
        if (!Directory.Exists(Dir)) return;
        var keep = Store.S.Apps!.Select(p => HostOf(p.Url)).OfType<string>().Select(FileOf).ToHashSet();
        foreach (var f in Directory.GetFiles(Dir)) if (!keep.Contains(f)) File.Delete(f);
        _tried.Clear();
    }
}
