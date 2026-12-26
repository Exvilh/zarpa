using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;

namespace Zarpa;

public record Release(Version Version, string Notes, string Url, string Sha256, long Size);

/// Pone al día el programa con la última versión publicada en GitHub.
public static class Updater
{
    const string Api = "https://api.github.com/repos/Exvilh/zarpa/releases/latest", Package = "Zarpa.zip", Old = ".viejo";
    static string App => AppContext.BaseDirectory;
    static string Work => Path.Combine(Store.Dir, "actualizacion");

    public static Version Current { get; } = Trim(typeof(Updater).Assembly.GetName().Version!);
    static Version Trim(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build));

    static HttpClient Client()
    {
        var c = new HttpClient(new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.All }) { Timeout = TimeSpan.FromMinutes(5) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("zarpa-updater"); // GitHub lo exige; no dice nada de quien pregunta
        return c;
    }

    /// La versión publicada, si es más nueva que esta.
    public static async Task<Release?> CheckAsync()
    {
        using var http = Client();
        using var r = await http.GetAsync(Api);
        if (r.StatusCode == HttpStatusCode.NotFound) return null; // aún no hay ninguna
        r.EnsureSuccessStatusCode();
        using var d = JsonDocument.Parse(await r.Content.ReadAsStringAsync());
        var o = d.RootElement;
        if (!Version.TryParse(o.GetProperty("tag_name").GetString()!.TrimStart('v'), out var v) || Trim(v) <= Current) return null;
        foreach (var a in o.GetProperty("assets").EnumerateArray())
        {
            if (a.GetProperty("name").GetString() != Package) continue;
            var sum = a.TryGetProperty("digest", out var g) ? g.GetString() ?? "" : "";
            var url = a.GetProperty("browser_download_url").GetString()!;
            if (!sum.StartsWith("sha256:") || !url.StartsWith("https://github.com/")) return null;
            return new(Trim(v), o.GetProperty("body").GetString() ?? "", url, sum[7..], a.GetProperty("size").GetInt64());
        }
        return null;
    }

    /// Baja la versión nueva, comprueba que es la publicada y la deja puesta. Se estrena al volver a abrir.
    public static async Task InstallAsync(Release r, Action<int> progress)
    {
        var probe = Path.Combine(App, "prueba" + Old);
        try { File.WriteAllText(probe, ""); File.Delete(probe); }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        { throw new InvalidOperationException("Zarpa está en una carpeta donde no puede escribir. Muévela a otra, por ejemplo a Documentos"); }

        if (Directory.Exists(Work)) Directory.Delete(Work, true);
        Directory.CreateDirectory(Work);
        var zip = Path.Combine(Work, Package);
        using (var http = Client())
        using (var res = await http.GetAsync(r.Url, HttpCompletionOption.ResponseHeadersRead))
        {
            res.EnsureSuccessStatusCode();
            await using var from = await res.Content.ReadAsStreamAsync();
            await using var to = File.Create(zip);
            var buf = new byte[81920]; long done = 0; var last = -1;
            for (int n; (n = await from.ReadAsync(buf)) > 0;)
            {
                await to.WriteAsync(buf.AsMemory(0, n));
                var p = (int)Math.Min(99, (done += n) * 100 / Math.Max(1, r.Size));
                if (p != last) progress(last = p);
            }
        }
        await Task.Run(() =>
        {
            using (var f = File.OpenRead(zip))
                if (!Convert.ToHexString(SHA256.HashData(f)).Equals(r.Sha256, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("la descarga ha llegado dañada");
            ZipFile.ExtractToDirectory(zip, Path.Combine(Work, "nueva"));
            var root = Path.Combine(Work, "nueva", "Zarpa");
            if (!File.Exists(Path.Combine(root, "Zarpa.exe"))) throw new InvalidDataException("la descarga no contiene el programa");
            Swap(root);
            Directory.Delete(Work, true);
        });
        progress(100);
    }

    /// Windows no deja borrar un programa abierto, pero sí cambiarle el nombre. Si algo falla a medias, se deshace.
    static void Swap(string root)
    {
        var moved = new List<string>(); var added = new List<string>();
        try
        {
            foreach (var src in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
            {
                var dst = Path.Combine(App, Path.GetRelativePath(root, src));
                Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
                if (File.Exists(dst)) { File.Move(dst, dst + Old, true); moved.Add(dst); }
                added.Add(dst);
                File.Copy(src, dst);
            }
        }
        catch
        {
            foreach (var f in added) File.Delete(f);
            foreach (var f in moved) File.Move(f + Old, f, true);
            throw;
        }
    }

    /// Al arrancar: los archivos de la versión anterior ya no los usa nadie.
    public static void Clean()
    {
        try { foreach (var f in Directory.EnumerateFiles(App, "*" + Old, SearchOption.AllDirectories)) File.Delete(f); }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException) { } // aún en uso: la próxima vez
    }
}
