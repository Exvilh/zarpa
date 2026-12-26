using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Zarpa;

/// Una cosa sincronizada: cuándo cambió y qué vale. Sin valor, es que se quitó.
public record Thing(long T, string? D);

/// La cuenta: lleva a tus otros equipos los favoritos, las webs del inicio, los widgets y los ajustes.
/// Todo sale de aquí cifrado con una clave que se calcula con la contraseña. El servidor no la recibe, así que no puede leer nada.
public static class Account
{
    record State(string User, string Token, byte[] Key, long Version, bool Dirty, Dictionary<string, Thing> Doc);
    record Box(int F, Dictionary<string, Thing> Cosas);
    record Answer(string? Llave, long Version, string? Caja, string? Error);

    public static string Server = "";
    public static string? User => _s?.User;
    public static bool Ready => Server != "";
    public static DateTime LastSync { get; private set; }
    public static DateTime LastTry { get; private set; }
    public static string Problem { get; private set; } = "";
    /// Ha llegado algo de otro equipo y ya está puesto en Store.
    public static event Action? Arrived;
    /// Ha cambiado lo que se enseña en Ajustes.
    public static event Action? Changed;

    static State? _s;
    static readonly SemaphoreSlim _one = new(1);
    static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    static readonly HttpClient Http = new(new SocketsHttpHandler { PooledConnectionIdleTimeout = TimeSpan.FromSeconds(30) }) { Timeout = TimeSpan.FromSeconds(25) };
    static string File_ => Path.Combine(Store.Dir, "cuenta.bin");
    static bool _waiting;

    public static void Load(string? server)
    {
        using (var r = new StreamReader(typeof(Account).Assembly.GetManifestResourceStream("cuentas.txt")!)) Server = (server ?? r.ReadToEnd()).Trim().TrimEnd('/');
        if (Server != "" && !Server.StartsWith("https://") && !Server.StartsWith("http://127.0.0.1:")) Server = "";
        if (!Ready || !File.Exists(File_)) return;
        // Windows cifra este archivo con la sesión del usuario: copiado a otro equipo no sirve.
        try { _s = JsonSerializer.Deserialize<State>(ProtectedData.Unprotect(File.ReadAllBytes(File_), null, DataProtectionScope.CurrentUser)); }
        catch (Exception e) when (e is CryptographicException or JsonException or IOException) { }
    }

    static void Save()
    {
        if (_s is null) { File.Delete(File_); return; }
        File.WriteAllBytes(File_ + ".tmp", ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(_s), null, DataProtectionScope.CurrentUser));
        File.Move(File_ + ".tmp", File_, true);
    }

    // ── Claves ──

    static string B64(byte[] b) => Convert.ToBase64String(b).Replace('+', '-').Replace('/', '_').TrimEnd('=');
    static byte[] Sha(string s) => SHA256.HashData(Encoding.UTF8.GetBytes(s));
    static string IdOf(string user) => B64(Sha("zarpa-cuenta:" + user));
    static string Clean(string user) => user.Trim().Normalize().ToLowerInvariant();

    /// La contraseña da dos claves que no se pueden sacar una de otra: con una se entra y con la otra se lee.
    public static (string Enter, byte[] Read) Keys(string user, string password)
    {
        var master = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password.Normalize()), Sha("zarpa-sal:" + user), 600_000, HashAlgorithmName.SHA256, 32);
        return (B64(HMACSHA256.HashData(master, "entrar"u8)), HMACSHA256.HashData(master, "leer"u8));
    }

    public static string Seal(byte[] key, string id, byte[] plain)
    {
        var o = new byte[12 + plain.Length + 16];
        RandomNumberGenerator.Fill(o.AsSpan(0, 12));
        using var g = new AesGcm(key, 16);
        g.Encrypt(o.AsSpan(0, 12), plain, o.AsSpan(12, plain.Length), o.AsSpan(12 + plain.Length), Encoding.UTF8.GetBytes(id));
        return Convert.ToBase64String(o);
    }

    public static byte[] Open(byte[] key, string id, string box)
    {
        var o = Convert.FromBase64String(box); var plain = new byte[o.Length - 28];
        using var g = new AesGcm(key, 16);
        g.Decrypt(o.AsSpan(0, 12), o.AsSpan(12, plain.Length), o.AsSpan(12 + plain.Length), plain, Encoding.UTF8.GetBytes(id));
        return plain;
    }

    // ── Entrar y salir ──

    /// Devuelve qué ha fallado, o null si ha ido bien.
    public static async Task<string?> EnterAsync(string user, string password, bool create)
    {
        user = Clean(user);
        if (user.Length is < 3 or > 60) return "El nombre debe tener entre 3 y 60 letras.";
        if (create && password.Length < 10) return "La contraseña debe tener al menos 10 letras. Una frase corta es fácil de recordar.";
        if (password == "") return "Escribe la contraseña.";
        if (create && password.Contains(user, StringComparison.OrdinalIgnoreCase)) return "La contraseña no puede contener el nombre.";
        await _one.WaitAsync();
        try
        {
            var k = await Task.Run(() => Keys(user, password));
            var (code, a) = await AskAsync(HttpMethod.Post, create ? "/cuenta" : "/entrar", IdOf(user), null, new { clave = k.Enter });
            if (code != 200) return (code, a?.Error) switch
            {
                (409, _) => "Ese nombre ya está cogido. Prueba con otro.",
                (403, _) => "El nombre o la contraseña no son correctos.",
                (429, _) => "Demasiados intentos. Prueba dentro de un cuarto de hora.",
                _ => "El servidor no responde bien. Prueba más tarde."
            };
            _s = new(user, a!.Llave!, k.Read, -1, false, []); Problem = "";
            Save();
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException) { return "No se pudo conectar. Comprueba tu conexión."; }
        finally { _one.Release(); }
        await SyncAsync();
        return null;
    }

    /// Lo que hay en este equipo se queda; solo deja de sincronizarse.
    public static async Task LeaveAsync(bool delete)
    {
        await _one.WaitAsync();
        try
        {
            if (_s is null) return;
            try
            {
                var (code, _) = await AskAsync(delete ? HttpMethod.Delete : HttpMethod.Post, delete ? "/cuenta" : "/salir", IdOf(_s.User), _s.Token, delete ? null : new { });
                if (delete && code != 200) { Problem = "No se pudo borrar la cuenta. Prueba más tarde."; return; }
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException) { if (delete) { Problem = "No se pudo borrar la cuenta: no hay conexión."; return; } }
            _s = null; Problem = ""; Save();
        }
        finally { _one.Release(); Changed?.Invoke(); }
    }

    static async Task<(int, Answer?)> AskAsync(HttpMethod m, string path, string id, string? token, object? body, long seen = -1)
    {
        using var q = new HttpRequestMessage(m, Server + path);
        q.Headers.Add("Zarpa-Cuenta", id);
        if (token != null) q.Headers.Authorization = new("Bearer", token);
        if (seen >= 0) q.Headers.TryAddWithoutValidation("If-None-Match", $"\"{seen}\"");
        if (body != null) q.Content = new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(body, Web)) { Headers = { ContentType = new("application/json") } };
        using var r = await Http.SendAsync(q);
        var t = await r.Content.ReadAsStringAsync();
        return ((int)r.StatusCode, t.StartsWith('{') ? JsonSerializer.Deserialize<Answer>(t, Web) : null);
    }

    // ── Qué se sincroniza ──

    static readonly Dictionary<string, (Func<Settings, string> Get, Action<Settings, string> Set)> Fields = new()
    {
        ["Theme"] = (s => s.Theme, (s, v) => s.Theme = v), ["Tone"] = (s => s.Tone, (s, v) => s.Tone = v),
        ["WallColor"] = (s => s.WallColor, (s, v) => s.WallColor = v), ["Widgets"] = (s => s.Widgets, (s, v) => s.Widgets = v),
        ["Glow"] = (s => s.Glow.ToString(), (s, v) => s.Glow = Math.Clamp(int.TryParse(v, out var n) ? n : 45, 0, 100)),
        ["ThemeDaily"] = Bit(s => s.ThemeDaily, (s, v) => s.ThemeDaily = v), ["ShowClock"] = Bit(s => s.ShowClock, (s, v) => s.ShowClock = v),
        ["ShowApps"] = Bit(s => s.ShowApps, (s, v) => s.ShowApps = v), ["ShowUsed"] = Bit(s => s.ShowUsed, (s, v) => s.ShowUsed = v),
        ["DarkOn"] = Bit(s => s.DarkOn, (s, v) => s.DarkOn = v), ["GlowByHour"] = Bit(s => s.GlowByHour, (s, v) => s.GlowByHour = v),
        ["AdsBlocked"] = Bit(s => s.AdsBlocked, (s, v) => s.AdsBlocked = v),
    };
    static (Func<Settings, string>, Action<Settings, string>) Bit(Func<Settings, bool> g, Action<Settings, bool> p) => (s => g(s) ? "1" : "0", (s, v) => p(s, v == "1"));

    public static Dictionary<string, string> Current()
    {
        var o = new Dictionary<string, string>();
        void Pages(string kind, List<Page>? l) { var n = 0; foreach (var p in l ?? []) if (o.TryAdd($"{kind}:{p.Url}", $"{n}\n{p.Title.ReplaceLineEndings(" ")}")) n++; }
        void Sites(string kind, List<string> l) { foreach (var h in l) o[$"{kind}:{h}"] = ""; }
        foreach (var (k, f) in Fields) o["aj:" + k] = f.Get(Store.S);
        if (Store.S.Wallpaper != "propio") o["aj:Wallpaper"] = Store.S.Wallpaper; // una imagen tuya se queda en su equipo
        Pages("fav", Store.Favorites); Pages("web", Store.S.Apps);
        Sites("oculta", Store.S.AppsHidden); Sites("claro", Store.S.DarkOff); Sites("anuncios", Store.S.AdsAllowed);
        return o;
    }

    public static void Apply(Dictionary<string, Thing> doc)
    {
        foreach (var (k, f) in Fields) if (doc.GetValueOrDefault("aj:" + k)?.D is { } v) f.Set(Store.S, v);
        if (Store.S.Wallpaper != "propio" && doc.GetValueOrDefault("aj:Wallpaper")?.D is { } w) Store.S.Wallpaper = w;
        List<Page> Pages(string kind, List<Page> old) => [.. doc.Where(x => x.Value.D != null && x.Key.StartsWith(kind + ":http")).Select(x =>
        {
            var p = x.Value.D!.Split('\n', 2); var url = x.Key[(kind.Length + 1)..];
            return (N: int.TryParse(p[0], out var n) ? n : 999, P: old.Find(o => o.Url == url) is { } o ? o with { Title = p[^1] } : new Page(url, p[^1], DateTime.Now));
        }).OrderBy(x => x.N).ThenBy(x => x.P.Url, StringComparer.Ordinal).Select(x => x.P)];
        List<string> Sites(string kind) => [.. doc.Where(x => x.Value.D != null && x.Key.StartsWith(kind + ":")).Select(x => x.Key[(kind.Length + 1)..]).Order(StringComparer.Ordinal)];
        Store.Favorites = Pages("fav", Store.Favorites); Store.S.Apps = Pages("web", Store.S.Apps ?? []);
        Store.S.AppsHidden = Sites("oculta"); Store.S.DarkOff = Sites("claro"); Store.S.AdsAllowed = Sites("anuncios");
        Store.SaveSettings(); Store.SaveFavorites();
    }

    // ── Mezclar ──

    // Lo demás no se quita nunca: puede ser de una versión más nueva de Zarpa, y se conserva como está.
    static readonly string[] Kinds = ["fav:", "web:", "oculta:", "claro:", "anuncios:"];

    /// Apunta en el documento lo que ha cambiado aquí desde la última vez.
    public static Dictionary<string, Thing> Note(Dictionary<string, Thing> doc, Dictionary<string, string> now, bool first, long time)
    {
        var o = new Dictionary<string, Thing>(doc);
        foreach (var (k, v) in now)
        {
            var old = doc.GetValueOrDefault(k);
            if (old is null) o[k] = new(first ? 1 : time, v); // al entrar por primera vez manda lo que ya hubiera en la cuenta
            else if (old.D != v) o[k] = new(Math.Max(time, old.T + 1), v);
        }
        foreach (var (k, old) in doc) if (old.D != null && !now.ContainsKey(k) && Kinds.Any(k.StartsWith)) o[k] = new(Math.Max(time, old.T + 1), null);
        return o;
    }

    /// Gana lo último que se cambió, cosa por cosa: dos equipos pueden añadir favoritos distintos sin perder ninguno.
    public static Dictionary<string, Thing> Merge(Dictionary<string, Thing> a, Dictionary<string, Thing> b)
    {
        var o = new Dictionary<string, Thing>(a);
        foreach (var (k, y) in b)
            if (!o.TryGetValue(k, out var x) || y.T > x.T || y.T == x.T && string.CompareOrdinal(y.D ?? "", x.D ?? "") > 0) o[k] = y;
        return o;
    }

    static bool Same(Dictionary<string, Thing> a, Dictionary<string, Thing> b) => a.Count == b.Count && a.All(x => b.TryGetValue(x.Key, out var y) && y == x.Value);
    static long Now => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    /// Tras un cambio: a los pocos segundos, sincroniza si de verdad hay algo nuevo.
    public static async void Soon()
    {
        if (_s is null || _waiting) return;
        _waiting = true;
        try { await Task.Delay(4000); } finally { _waiting = false; }
        if (_s is { } s && (s.Dirty || !Same(s.Doc, Note(s.Doc, Current(), false, Now)))) await SyncAsync();
    }

    /// Se llama siempre desde la ventana: entre leer Store y escribirlo no se cuela nadie.
    public static async Task SyncAsync()
    {
        if (_s is null) return;
        await _one.WaitAsync();
        LastTry = DateTime.Now;
        try
        {
            for (var n = 0; n < 5 && _s is { } s; n++)
            {
                var id = IdOf(s.User);
                var (code, a) = await AskAsync(HttpMethod.Get, "/datos", id, s.Token, null, s.Version);
                if (code == 401) { _s = null; Save(); Problem = "Este equipo ha dejado de estar conectado a la cuenta. Vuelve a entrar."; return; }
                if (code is not (200 or 304)) { Problem = "El servidor no responde bien. Se volverá a intentar."; return; }
                var there = code == 200 ? a!.Caja is null ? [] : JsonSerializer.Deserialize<Box>(Open(s.Key, id, a.Caja), Web)!.Cosas : null;
                var first = s.Version < 0; var now = Current(); var time = Now;
                var mine = Note(s.Doc, now, first && there is { Count: > 0 }, time);
                // Lo que se quitó hace tiempo en otro equipo no borra lo que este trae al entrar.
                if (first && there != null) foreach (var (k, v) in there) if (v.D is null && now.TryGetValue(k, out var d)) mine[k] = new(Math.Max(time, v.T + 1), d);
                var all = there is null ? mine : Merge(mine, there);
                foreach (var k in all.Where(x => x.Value.D is null && x.Value.T < time - 180L * 86400_000).Select(x => x.Key).ToList()) all.Remove(k);
                var version = code == 200 ? a!.Version : s.Version;
                var dirty = there is null ? s.Dirty || !Same(all, s.Doc) : !Same(all, there);
                if (!Same(all, mine)) { Apply(all); all = Note(all, Current(), false, time); Arrived?.Invoke(); }
                _s = s = s with { Doc = all, Version = version, Dirty = dirty }; Save();
                if (dirty)
                {
                    var box = Seal(s.Key, id, JsonSerializer.SerializeToUtf8Bytes(new Box(1, all), Web));
                    (code, a) = await AskAsync(HttpMethod.Put, "/datos", id, s.Token, new { version, caja = box });
                    if (code == 409) continue; // otro equipo ha guardado entre medias: se mezcla otra vez
                    if (code == 413) { Problem = "Hay demasiados favoritos para sincronizarlos."; return; }
                    if (code != 200) { Problem = "El servidor no responde bien. Se volverá a intentar."; return; }
                    _s = s with { Version = a!.Version, Dirty = false }; Save();
                }
                Problem = ""; LastSync = DateTime.Now;
                return;
            }
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { Problem = "Sin conexión con la cuenta. Se volverá a intentar."; }
        catch (Exception e) when (e is CryptographicException or JsonException or FormatException or ArgumentException) { Problem = "Lo guardado en la cuenta no se puede abrir con esta contraseña."; }
        finally { _one.Release(); Changed?.Invoke(); }
    }
}
