using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Web.WebView2.Core;

namespace Candil;

public record ExtensionInfo(string Id, string Name, string Version, string Description, string Icon, bool Enabled, bool HasPopup, bool HasOptions, bool FromStore);

/// Lo que se enseña antes de instalar.
public record Candidate(string Folder, string Slug, string Name, string Version, List<string> Can, bool Replaces);

/// Las extensiones que añada el usuario, desde la tienda de Chrome o desde un archivo.
public class Extensions(Func<CoreWebView2Profile> current)
{
    CoreWebView2Profile profile => current();
    static string Root => Path.Combine(Store.Dir, "extensiones");
    static string UserRoot => Path.Combine(Root, "mias");
    static string TempRoot => Path.Combine(Root, "temporal");
    // ───────── Extensiones del usuario ─────────

    public async Task<List<ExtensionInfo>> ListAsync()
    {
        var list = new List<ExtensionInfo>();
        foreach (var x in await profile.GetBrowserExtensionsAsync())
        {
            var dir = Store.S.UserExtensions.TryGetValue(x.Id, out var f) ? Path.Combine(UserRoot, f) : null;
            if (dir is null || !File.Exists(Path.Combine(dir, "manifest.json"))) continue; // el escudo y las internas del motor no se enseñan
            using var d = ReadManifest(dir);
            var m = d.RootElement;
            list.Add(new ExtensionInfo(x.Id, x.Name, Text(m, "version"), Localize(dir, m, Text(m, "description")), IconOf(dir, m), x.IsEnabled, PopupOf(m) != null, OptionsOf(m) != null, x.Id == f));
        }
        return list.OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// Copia la extensión a una carpeta temporal y lee qué permisos pide. No instala nada todavía.
    public static Candidate Inspect(string path) => Inspect(path, null);

    public static void Discard() { if (Directory.Exists(TempRoot)) Directory.Delete(TempRoot, true); }

    static Candidate Inspect(string path, StoreKey? key)
    {
        Discard();
        var tmp = Path.Combine(TempRoot, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmp);
        if (Directory.Exists(path)) CopyDir(path, tmp);
        else
        {
            using var zip = new ZipArchive(new MemoryStream(StripCrxHeader(File.ReadAllBytes(path))));
            zip.ExtractToDirectory(tmp);
        }
        var manifest = Directory.EnumerateFiles(tmp, "manifest.json", SearchOption.AllDirectories).MinBy(f => f.Count(c => c == '\\'))
            ?? throw new InvalidDataException("no es una extensión: falta el archivo manifest.json");
        var dir = Path.GetDirectoryName(manifest)!;
        var meta = Path.Combine(dir, "_metadata"); // firma de la tienda: el motor rechaza la carpeta por empezar por «_»
        if (Directory.Exists(meta)) Directory.Delete(meta, true);

        if (key != null) // con la clave de su autor, el motor le da el mismo identificador que en la tienda
        {
            var o = (JsonObject)JsonNode.Parse(File.ReadAllText(manifest), null, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true })!;
            o["key"] = key.Public;
            File.WriteAllText(manifest, o.ToJsonString());
        }
        using var d = ReadManifest(dir);
        var m = d.RootElement;
        if (m.TryGetProperty("theme", out _)) throw new InvalidDataException("es un tema de colores para Chrome, no una extensión");
        if (!m.TryGetProperty("manifest_version", out var mv) || mv.GetInt32() < 3)
            throw new InvalidDataException("es una extensión antigua (Manifest V2) y el motor ya no las admite. Busca una versión más nueva");
        var name = Localize(dir, m, Text(m, "name"));
        var slug = key?.Id ?? Slug(name);
        return new Candidate(dir, slug, name, Text(m, "version"), Permissions(m), Directory.Exists(Path.Combine(UserRoot, slug)));
    }

    public async Task AddAsync(Candidate c)
    {
        var slug = c.Slug;
        var dir = Path.Combine(UserRoot, slug); // mismo nombre, misma ruta, mismo ID: así una versión nueva conserva sus ajustes
        Directory.CreateDirectory(UserRoot);
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
        Directory.Move(c.Folder, dir);
        try
        {
            var x = await profile.AddBrowserExtensionAsync(dir);
            Store.S.UserExtensions[x.Id] = slug;
            Store.SaveSettings();
            Discard();
        }
        catch { if (!Store.S.UserExtensions.ContainsValue(slug)) Directory.Delete(dir, true); throw; }
    }

    async Task<CoreWebView2BrowserExtension> Find(string id) => (await profile.GetBrowserExtensionsAsync()).First(x => x.Id == id);

    public async Task EnableAsync(string id, bool on) => await (await Find(id)).EnableAsync(on);

    public async Task RemoveAsync(string id)
    {
        if (!Store.S.UserExtensions.TryGetValue(id, out var slug)) return;
        await (await Find(id)).RemoveAsync();
        Store.S.UserExtensions.Remove(id);
        Store.SaveSettings();
        var dir = Path.Combine(UserRoot, slug);
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
    }

    public string? PageOf(string id, bool options)
    {
        var dir = Store.S.UserExtensions.TryGetValue(id, out var f) ? Path.Combine(UserRoot, f) : null;
        if (dir is null) return null;
        using var d = ReadManifest(dir);
        var page = options ? OptionsOf(d.RootElement) : PopupOf(d.RootElement);
        return page is null ? null : $"chrome-extension://{id}/{page.TrimStart('/')}";
    }

    // ───────── Tienda de Chrome ─────────

    public const string StoreHome = "https://chromewebstore.google.com/";
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(3) };

    record StoreKey(string Id, string Public);
    record Offer(string Version, string Url, string Hash);

    /// El identificador de la extensión si la dirección es su ficha en la tienda.
    public static string? StoreId(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Host == "chromewebstore.google.com"
        && Regex.Match(u.AbsolutePath, @"^/detail/(?:[^/]+/)?([a-p]{32})(?:/|$)") is { Success: true } m ? m.Groups[1].Value : null;

    static async Task<Offer> AskStoreAsync(string id, string engine)
    {
        var xml = System.Xml.Linq.XDocument.Parse(await Http.GetStringAsync($"https://clients2.google.com/service/update2/crx?response=updatecheck&prodversion={engine}&acceptformat=crx3&x=id%3D{id}%26uc"));
        var x = xml.Descendants().FirstOrDefault(e => e.Name.LocalName == "updatecheck" && (string?)e.Attribute("status") == "ok");
        string At(string n) => (string?)x?.Attribute(n) ?? throw new InvalidDataException("la tienda no la ofrece para este motor");
        var url = At("codebase");
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || u.Scheme != "https" || !(u.Host.EndsWith(".googleusercontent.com") || u.Host.EndsWith(".google.com"))) throw new InvalidDataException("la tienda ha dado una dirección que no es suya");
        return new Offer(At("version"), url, At("hash_sha256"));
    }

    static async Task<Candidate> FetchAsync(string id, Offer o)
    {
        var data = await Http.GetByteArrayAsync(o.Url);
        return await Task.Run(() =>
        {
            if (!Convert.ToHexStringLower(SHA256.HashData(data)).Equals(o.Hash, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("la descarga ha llegado dañada");
            var key = new StoreKey(id, VerifiedKey(data, id));
            var f = Path.Combine(Root, id + ".crx");
            try { File.WriteAllBytes(f, data); return Inspect(f, key); }
            finally { File.Delete(f); }
        });
    }

    /// Baja la extensión de la tienda y comprueba que es la auténtica. No instala nada todavía.
    public static async Task<Candidate> FromStoreAsync(string id, string engine) => await FetchAsync(id, await AskStoreAsync(id, engine));

    /// Pone al día las de la tienda. Las que piden permisos nuevos no se tocan: se devuelven sus nombres.
    public async Task<(List<string> Updated, List<string> Waiting)> UpdateAsync(string engine)
    {
        List<string> done = [], wait = [];
        foreach (var (id, slug) in Store.S.UserExtensions.Where(x => x.Key == x.Value).ToList())
        {
            try
            {
                var dir = Path.Combine(UserRoot, slug);
                List<string> had; Version now;
                using (var d = ReadManifest(dir)) { had = Permissions(d.RootElement); now = Version.Parse(Pad(Text(d.RootElement, "version"))); }
                var o = await AskStoreAsync(id, engine);
                if (Version.Parse(Pad(o.Version)) <= now) continue;
                var c = await FetchAsync(id, o);
                if (c.Can.Except(had).Any()) { wait.Add(c.Name); continue; }
                var on = (await Find(id)).IsEnabled;
                await AddAsync(c);
                if (!on) await EnableAsync(id, false);
                done.Add(c.Name);
            }
            catch (Exception ex) when (ex is HttpRequestException or InvalidDataException or IOException or OperationCanceledException or System.Xml.XmlException or InvalidOperationException) { } // retirada de la tienda o sin conexión: se queda como está
        }
        return (done, wait);
    }

    static string Pad(string v) => v.Contains('.') ? v : v + ".0";

    /// Comprueba la firma del .crx (formato CRX3) y devuelve la clave pública de su autor.
    static string VerifiedKey(byte[] b, string id)
    {
        var bad = new InvalidDataException("la firma no es la de esa extensión");
        if (b.Length < 12 || Encoding.ASCII.GetString(b, 0, 4) != "Cr24" || BitConverter.ToUInt32(b, 4) != 3) throw bad;
        var size = BitConverter.ToUInt32(b, 8);
        if (size > b.Length - 12) throw bad;
        var head = b.AsMemory(12, (int)size);
        var signed = Fields(head).FirstOrDefault(f => f.No == 10000).Data;
        var data = (byte[])[.. "CRX3 SignedData\0"u8, .. BitConverter.GetBytes(signed.Length), .. signed.Span, .. b.AsSpan(12 + (int)size)];
        foreach (var (no, proof) in Fields(head).Where(f => f.No == 2))
        {
            var p = Fields(proof);
            var key = p.FirstOrDefault(f => f.No == 1).Data.ToArray();
            if (string.Concat(SHA256.HashData(key).Take(16).SelectMany(x => new[] { (char)('a' + (x >> 4)), (char)('a' + (x & 15)) })) != id) continue;
            using var rsa = RSA.Create();
            rsa.ImportSubjectPublicKeyInfo(key, out _);
            if (rsa.VerifyData(data, p.FirstOrDefault(f => f.No == 2).Data.Span, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)) return Convert.ToBase64String(key);
        }
        throw bad;
    }

    /// Campos de un mensaje protobuf; aquí solo hacen falta los de tipo «bytes».
    static List<(int No, ReadOnlyMemory<byte> Data)> Fields(ReadOnlyMemory<byte> m)
    {
        var l = new List<(int, ReadOnlyMemory<byte>)>();
        var i = 0;
        ulong Varint() { ulong v = 0; for (var k = 0; k < 64; k += 7) { var x = m.Span[i++]; v |= (ulong)(x & 127) << k; if (x < 128) break; } return v; }
        while (i < m.Length)
        {
            var tag = Varint();
            if ((tag & 7) != 2) throw new InvalidDataException("cabecera desconocida");
            var n = (int)Varint();
            l.Add(((int)(tag >> 3), m.Slice(i, n)));
            i += n;
        }
        return l;
    }

    // ───────── Lectura del manifiesto ─────────

    static JsonDocument ReadManifest(string dir) => JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "manifest.json")),
        new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });

    static string Text(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
    static IEnumerable<string> Strings(JsonElement e, string k) =>
        e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Array ? v.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!) : [];

    static string? PopupOf(JsonElement m) => m.TryGetProperty("action", out var a) && Text(a, "default_popup") is { Length: > 0 } p ? p : null;
    static string? OptionsOf(JsonElement m) =>
        m.TryGetProperty("options_ui", out var o) && Text(o, "page") is { Length: > 0 } p ? p : Text(m, "options_page") is { Length: > 0 } q ? q : null;

    static string Localize(string dir, JsonElement m, string s)
    {
        var k = Regex.Match(s, "^__MSG_(.+)__$");
        if (!k.Success) return s;
        foreach (var lang in new[] { "es", "es_ES", "es_419", Text(m, "default_locale"), "en" })
        {
            var f = Path.Combine(dir, "_locales", lang, "messages.json");
            if (lang == "" || !File.Exists(f)) continue;
            using var d = JsonDocument.Parse(File.ReadAllText(f), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            foreach (var p in d.RootElement.EnumerateObject())
                if (p.Name.Equals(k.Groups[1].Value, StringComparison.OrdinalIgnoreCase)) return Text(p.Value, "message");
        }
        return s;
    }

    static string IconOf(string dir, JsonElement m)
    {
        var set = m.TryGetProperty("icons", out var i) ? i : m.TryGetProperty("action", out var a) && a.TryGetProperty("default_icon", out var di) ? di : default;
        var rel = set.ValueKind == JsonValueKind.String ? set.GetString()
            : set.ValueKind == JsonValueKind.Object ? set.EnumerateObject().MaxBy(p => int.TryParse(p.Name, out var n) && n <= 128 ? n : 0).Value.GetString() : null;
        if (rel is null) return "";
        var f = Path.GetFullPath(Path.Combine(dir, rel.TrimStart('/')));
        if (!f.StartsWith(dir) || !File.Exists(f) || new FileInfo(f).Length > 200_000) return "";
        return $"data:image/{(f.EndsWith(".svg") ? "svg+xml" : "png")};base64,{Convert.ToBase64String(File.ReadAllBytes(f))}";
    }

    static List<string> Permissions(JsonElement m)
    {
        var perms = Strings(m, "permissions").ToHashSet();
        var hosts = Strings(m, "host_permissions").Concat(perms.Where(p => p.Contains("://") || p == "<all_urls>")).ToList();
        if (m.TryGetProperty("content_scripts", out var cs))
            foreach (var c in cs.EnumerateArray()) hosts.AddRange(Strings(c, "matches"));
        var can = new List<string>();
        if (hosts.Any(h => h == "<all_urls>" || Regex.IsMatch(h, @"^(\*|https?)://\*/"))) can.Add("Leer y cambiar todo lo que ves en todas las webs");
        else if (hosts.Count > 0)
        {
            var names = hosts.Select(h => Regex.Replace(h, @"^[^:]+://(\*\.)?|/.*$", "")).Distinct().ToList();
            can.Add("Leer y cambiar lo que ves en: " + string.Join(", ", names.Take(6)) + (names.Count > 6 ? $" y {names.Count - 6} más" : ""));
        }
        foreach (var (p, t) in new[]
        {
            ("cookies", "Leer tus cookies"), ("history", "Leer tu historial"), ("tabs", "Ver qué pestañas tienes abiertas"), ("downloads", "Gestionar tus descargas"),
            ("clipboardRead", "Leer lo que copias al portapapeles"), ("nativeMessaging", "Hablar con programas de tu PC"), ("proxy", "Desviar tu conexión"),
            ("webRequest", "Ver las conexiones de las webs"), ("debugger", "Controlar las páginas por completo"), ("management", "Gestionar otras extensiones"), ("geolocation", "Saber dónde estás"),
        }) if (perms.Contains(p)) can.Add(t);
        return can;
    }

    // ───────── Archivos ─────────

    /// Un .crx es un .zip con una cabecera delante.
    static byte[] StripCrxHeader(byte[] b)
    {
        if (b.Length < 16 || Encoding.ASCII.GetString(b, 0, 4) != "Cr24") return b;
        long start = BitConverter.ToUInt32(b, 4) == 2 ? 16L + BitConverter.ToUInt32(b, 8) + BitConverter.ToUInt32(b, 12) : 12L + BitConverter.ToUInt32(b, 8);
        if (start >= b.Length) throw new InvalidDataException("el archivo .crx está dañado");
        return b[(int)start..];
    }

    static string Slug(string name)
    {
        var s = Regex.Replace(name.ToLowerInvariant(), @"[^a-z0-9]+", "-").Trim('-');
        return (s.Length > 40 ? s[..40] : s) + "-" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(name)))[..6];
    }

    static void CopyDir(string from, string to)
    {
        foreach (var f in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(from, f);
            if (rel.StartsWith(".git\\") || rel.StartsWith("node_modules\\")) continue;
            var dest = Path.Combine(to, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.Copy(f, dest);
        }
    }
}
