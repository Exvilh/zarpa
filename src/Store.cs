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
    public bool? SaveMemory { get; set; }             // null: lo decide la memoria del equipo
    public string Theme { get; set; } = "zarpa";      // nombre de un tema, o un color propio como #37B6F6
    public bool ThemeDaily { get; set; }
    public string Wallpaper { get; set; } = "negro";  // fondo de la página de inicio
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

public static class Store
{
    public static string Dir = "";
    public static Settings S = new();
    public static List<Page> Favorites = [];
    public static List<Page> History = [];
    static bool _historyDirty;
    static readonly JsonSerializerOptions Json = new();

    public static void Load()
    {
        S = Read<Settings>("ajustes.json") ?? new();
        Favorites = Read<List<Page>>("favoritos.json") ?? [];
        History = Read<List<Page>>("historial.json") ?? [];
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

    public static void SaveSettings() => Write("ajustes.json", S);
    public static void SaveFavorites() => Write("favoritos.json", Favorites);

    public static void SaveHistory()
    {
        _historyDirty = false;
        Write("historial.json", History);
    }

    /// Con miles de páginas, escribir el historial se notaría como un tirón: se copia aquí y se escribe aparte.
    public static void SaveHistoryLater()
    {
        if (!_historyDirty) return;
        _historyDirty = false;
        var copy = History.ToArray();
        _ = Task.Run(() => { try { Write("historial.json", copy); } catch (IOException) { _historyDirty = true; } });
    }

    public static void Visit(string url, string title)
    {
        History.RemoveAll(h => h.Url == url);
        History.Insert(0, new Page(url, title, DateTime.Now));
        if (History.Count > 5000) History.RemoveRange(5000, History.Count - 5000);
        _historyDirty = true;
    }

    public static void ClearHistory() { History.Clear(); _historyDirty = true; SaveHistory(); }
}
