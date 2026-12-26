using System.IO;
using System.Text.Json;

namespace Zarpa;

public record Page(string Url, string Title, DateTime When);

public class Settings
{
    public bool DarkOn { get; set; } = true;
    public bool AdsBlocked { get; set; } = true;
    public bool SafeBrowsing { get; set; }            // SmartScreen
    public bool BlockThirdParty { get; set; } = true; // cookies de terceros
    public bool SecureDns { get; set; } = true;
    public string DnsProvider { get; set; } = "cloudflare"; // o quad9, más lento
    public bool HidePrint { get; set; } = true;       // huella digital
    public bool ClearOnExit { get; set; }
    public bool KeepKeys { get; set; } = true;        // ofrecer guardar y rellenar contraseñas
    public bool? OldKeys { get; set; }                // hasta la 2.2 las guardaba el motor, sin sitio donde verlas
    public bool? SaveMemory { get; set; }             // null: lo decide la memoria del equipo
    public string Theme { get; set; } = "zarpa";      // nombre de un tema, o un color propio como #37B6F6
    public bool ThemeDaily { get; set; }
    public string Tone { get; set; } = "";            // negro, oscuro, suave o claro; vacío: ajustes anteriores a la 2.1
    public bool ToneWebs { get; set; }                // el mismo tono en las webs oscurecidas, en vez de negro
    public bool Motion { get; set; } = true;          // animaciones
    public string Wallpaper { get; set; } = "hogar";  // fondo de la página de inicio
    public string WallColor { get; set; } = "#3B2A4A"; // el del fondo liso
    public bool ShowClock { get; set; } = true;
    public bool ShowApps { get; set; } = true;        // webs con icono en la página de inicio
    public bool ShowUsed { get; set; } = true;        // completar con las que más se visitan
    public List<Page>? Apps { get; set; }             // las que ha puesto el usuario
    public string Widgets { get; set; } = "[]";       // los de la página de inicio, tal como ella los escribe
    public List<string> AppsHidden { get; set; } = []; // las que ha quitado
    public int WallpaperDim { get; set; } = 35;       // cuánto se oscurece una imagen propia, de 0 a 85
    public bool UpdateNotice { get; set; } = true;
    public DateTime UpdateChecked { get; set; }
    public DateTime ExtensionsChecked { get; set; }
    public int PrintKey { get; set; }
    public List<string> DarkOff { get; set; } = [];   // sitios sin modo oscuro
    public List<string> AdsAllowed { get; set; } = []; // sitios sin bloqueador
    public int Glow { get; set; } = 45;               // luz cálida, de 0 a 100
    public bool GlowByHour { get; set; } = true;
    public Dictionary<string, string> UserExtensions { get; set; } = []; // ID → carpeta
    public List<Page> Session { get; set; } = [];
    public int SessionIndex { get; set; }
    public double Width { get; set; } = 1280;
    public double Height { get; set; } = 820;
    public bool Maximized { get; set; } = true;
}

/// Cuánto se usa una web. La cuenta se reduce a la mitad cada dos semanas: manda lo de ahora, no lo de hace meses.
public record Use(double Score, DateTime Last)
{
    public double Now => Score * Math.Pow(2, -(DateTime.UtcNow - Last).TotalDays / 14);
}

public static class Store
{
    public static string Dir = "";
    public static Settings S = new();
    public static List<Page> Favorites = [];
    public static List<Page> History = [];
    public static Dictionary<string, Use> Uses = [];
    static bool _historyDirty;
    static readonly JsonSerializerOptions Json = new();

    public static void Load()
    {
        var before = File.Exists(Path.Combine(Dir, "ajustes.json"));
        S = Read<Settings>("ajustes.json") ?? new();
        S.OldKeys ??= before;
        Favorites = Read<List<Page>>("favoritos.json") ?? [];
        History = Read<List<Page>>("historial.json") ?? [];
        Uses = Read<Dictionary<string, Use>>("usos.json") ?? [];
        if (S.Tone == "")
        {
            // Viene de una versión con el fondo siempre negro.
            S.Tone = "oscuro";
            if (S.Wallpaper == "negro") S.Wallpaper = "hogar";
            foreach (var p in Enumerable.Reverse(History)) Count(p.Url, p.When.ToUniversalTime());
        }
        S.Apps ??= Favorites.Where(f => f.Url.StartsWith("http")).Take(8).ToList();
    }

    static void Count(string url, DateTime when)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https") || u.Host == "") return;
        var old = Uses.GetValueOrDefault(u.Host);
        var score = old is null ? 0 : old.Score * Math.Pow(2, -Math.Max(0, (when - old.Last).TotalDays) / 14);
        Uses[u.Host] = new Use(score + 1, when);
        if (Uses.Count > 300) foreach (var k in Uses.OrderByDescending(x => x.Value.Now).Skip(200).Select(x => x.Key).ToList()) Uses.Remove(k);
    }

    static T? Read<T>(string name) where T : class
    {
        var p = Path.Combine(Dir, name);
        if (!File.Exists(p)) return null;
        try { return JsonSerializer.Deserialize<T>(File.ReadAllText(p)); }
        catch (JsonException) { File.Move(p, p + ".danado", true); return null; }
    }

    static readonly Dictionary<string, string> _saved = [];
    static readonly object _writing = new();

    /// Si no ha cambiado nada, no se toca el disco.
    static void Write(string name, object data)
    {
        var text = JsonSerializer.Serialize(data, Json);
        lock (_writing)
        {
            if (_saved.GetValueOrDefault(name) == text) return;
            var p = Path.Combine(Dir, name);
            File.WriteAllText(p + ".tmp", text);
            File.Move(p + ".tmp", p, true);
            _saved[name] = text;
        }
    }

    public static void SaveSettings() { Write("ajustes.json", S); Account.Soon(); }
    public static void SaveFavorites() { Write("favoritos.json", Favorites); Account.Soon(); }

    public static void SaveHistory()
    {
        _historyDirty = false;
        Write("historial.json", History);
        Write("usos.json", Uses);
    }

    /// Con miles de páginas, escribir el historial se notaría como un tirón: se copia aquí y se escribe aparte.
    public static void SaveHistoryLater()
    {
        if (!_historyDirty) return;
        _historyDirty = false;
        var copy = History.ToArray();
        var uses = Uses.ToDictionary();
        _ = Task.Run(() => { try { Write("historial.json", copy); Write("usos.json", uses); } catch (IOException) { _historyDirty = true; } });
    }

    /// arriving: se llega desde otra web; pasar de página dentro de la misma no cuenta como otro uso.
    public static void Visit(string url, string title, bool arriving)
    {
        if (arriving) Count(url, DateTime.UtcNow);
        History.RemoveAll(h => h.Url == url);
        History.Insert(0, new Page(url, title, DateTime.Now));
        if (History.Count > 5000) History.RemoveRange(5000, History.Count - 5000);
        _historyDirty = true;
    }

    public static void ClearHistory() { History.Clear(); Uses.Clear(); _historyDirty = true; SaveHistory(); }
}
