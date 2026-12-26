using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Zarpa;

/// Una contraseña guardada. Site es el origen exacto: https://ejemplo.com, con el puerto si no es el normal.
public record Login(string Site, string User, string Pass, DateTime Used);

/// Las contraseñas de las webs. Se guardan cifradas con la sesión de Windows y no salen del equipo.
/// Hace lo mismo que Keys.swift en el Mac: lo que cambie en uno, hay que cambiarlo en el otro.
public static class Keys
{
    record Box(int F, List<Login> Claves, List<string> Nunca);

    static Box? _b;
    static string File_ => Path.Combine(Store.Dir, "claves.bin");
    static Box B => _b ??= Load();

    public static IReadOnlyList<Login> All => B.Claves;
    public static IReadOnlyList<string> Never => B.Nunca;

    static Box Load()
    {
        if (File.Exists(File_))
            try { if (JsonSerializer.Deserialize<Box>(ProtectedData.Unprotect(File.ReadAllBytes(File_), null, DataProtectionScope.CurrentUser)) is { Claves: not null, Nunca: not null } b) return b; }
            catch (Exception e) when (e is CryptographicException or JsonException)
            {
                // Es de otro equipo o está dañado: se aparta en vez de pisarlo.
                File.Move(File_, File_ + ".danado", true);
            }
        return new(1, [], []);
    }

    static void Save()
    {
        File.WriteAllBytes(File_ + ".tmp", ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(B), null, DataProtectionScope.CurrentUser));
        File.Move(File_ + ".tmp", File_, true);
    }

    /// El origen de una página en la que se pueden usar contraseñas, o nada: solo conexiones cifradas y el propio equipo.
    public static string? SiteOf(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Host != "" && u.UserInfo == "" && (u.Scheme == "https" || u.Scheme == "http" && u.Host is "localhost" or "127.0.0.1")
            ? $"{u.Scheme}://{u.IdnHost.ToLowerInvariant()}{(u.IsDefaultPort ? "" : ":" + u.Port)}" : null;

    /// Lo que se enseña: sin https:// ni www.
    public static string Name(string site) { var s = site[(site.IndexOf("://") + 3)..]; return s.StartsWith("www.") ? s[4..] : s; }

    static bool Same(string a, string b) => a == b || a.StartsWith("https://") && b.StartsWith("https://") && Name(a) == Name(b);

    public static List<Login> For(string site) => B.Claves.Where(l => Same(l.Site, site)).OrderByDescending(l => l.Used).ToList();
    public static Login? Find(string site, string user) => B.Claves.Find(l => Same(l.Site, site) && l.User == user);

    static void Put(Login n)
    {
        var i = B.Claves.FindIndex(l => Same(l.Site, n.Site) && l.User == n.User);
        if (i < 0) B.Claves.Add(n); else B.Claves[i] = n with { Site = B.Claves[i].Site };
    }
    public static void Set(string site, string user, string pass) { Put(new(site, user, pass, DateTime.UtcNow)); Save(); }
    public static void Touch(Login l) => Set(l.Site, l.User, l.Pass);
    public static void Remove(string site, string user) { if (B.Claves.RemoveAll(l => l.Site == site && l.User == user) > 0) Save(); }
    public static bool IsNever(string site) => B.Nunca.Any(n => Same(n, site));
    public static void SetNever(string site, bool on) { B.Nunca.RemoveAll(n => Same(n, site)); if (on) B.Nunca.Add(site); Save(); }

    // ── Inventar una ──

    /// Tres grupos de seis con mayúsculas, minúsculas y cifras: fácil de copiar a mano y aceptada casi en todas partes.
    public static string Invent(int max)
    {
        const string low = "abcdefghijkmnpqrstuvwxyz", up = "ABCDEFGHJKLMNPQRSTUVWXYZ", num = "23456789";
        var n = max is > 0 and < 20 ? max : 18;
        while (true)
        {
            var s = RandomNumberGenerator.GetString(low + up + num, n);
            if (n >= 3 && !(s.Any(low.Contains) && s.Any(up.Contains) && s.Any(num.Contains))) continue;
            return n == 18 && max is 0 or >= 20 ? $"{s[..6]}-{s[6..12]}-{s[12..]}" : s;
        }
    }

    // ── Traer y llevar ──

    /// Lee el CSV que exportan Chrome, Edge, Firefox, Safari y Bitwarden. Devuelve cuántas había y cuántas son nuevas o distintas.
    public static (int Read, int New) Import(string csv)
    {
        var rows = Rows(csv);
        if (rows.Count == 0) return (0, 0);
        var head = rows[0].Select(h => h.Trim('\uFEFF', ' ').ToLowerInvariant()).ToList();
        int Col(params string[] names) => head.FindIndex(names.Contains);
        int url = Col("url", "login_uri", "website"), user = Col("username", "login_username", "user"), pass = Col("password", "login_password");
        if (url < 0 || pass < 0) return (0, 0);
        int read = 0, fresh = 0;
        foreach (var r in rows.Skip(1))
        {
            string At(int i) => i >= 0 && i < r.Count ? r[i] : "";
            if (SiteOf(At(url)) is not { } site || At(pass) == "") continue;
            read++;
            if (Find(site, At(user))?.Pass == At(pass)) continue;
            Put(new(site, At(user), At(pass), DateTime.UtcNow));
            fresh++;
        }
        if (fresh > 0) Save();
        return (read, fresh);
    }

    static List<List<string>> Rows(string s)
    {
        var all = new List<List<string>>(); var row = new List<string>(); var c = new StringBuilder(); var inside = false;
        void Cell() { row.Add(c.ToString()); c.Clear(); }
        void Line() { Cell(); if (row.Count > 1 || row[0] != "") all.Add(row); row = []; }
        for (var i = 0; i < s.Length; i++)
            if (inside) { if (s[i] != '"') c.Append(s[i]); else if (i + 1 < s.Length && s[i + 1] == '"') { c.Append('"'); i++; } else inside = false; }
            else if (s[i] == '"') inside = true;
            else if (s[i] == ',') Cell();
            else if (s[i] == '\n') Line();
            else if (s[i] != '\r') c.Append(s[i]);
        if (c.Length > 0 || row.Count > 0) Line();
        return all;
    }

    public static string Export()
    {
        static string Q(string s) => "\"" + s.Replace("\"", "\"\"") + "\"";
        return "name,url,username,password\r\n" + string.Concat(B.Claves.OrderBy(l => Name(l.Site)).Select(l => $"{Q(Name(l.Site))},{Q(l.Site + "/")},{Q(l.User)},{Q(l.Pass)}\r\n"));
    }
}

/// Windows Hello: cara, huella o PIN. Se llama a mano porque la biblioteca de Microsoft para esto pesa más que todo Zarpa.
public static class Hello
{
    [DllImport("combase.dll", CharSet = CharSet.Unicode)] static extern int WindowsCreateString(string s, int n, out nint h);
    [DllImport("combase.dll")] static extern int WindowsDeleteString(nint h);
    [DllImport("combase.dll")] static extern int RoGetActivationFactory(nint name, in Guid iid, out nint f);

    static readonly Guid Statics = new("AF4F3F91-564C-4DDC-B8B5-973447627C65"), Interop = new("39E050C3-4E74-441A-8DC0-B81104DF949C"),
        Answer = new("fd596ffd-2318-558f-9dbe-d21df43764a5"), Info = new("00000036-0000-0000-C000-000000000046");

    static unsafe nint Slot(nint o, int n) => (*(nint**)o)[n];

    static unsafe nint Factory(Guid iid)
    {
        const string name = "Windows.Security.Credentials.UI.UserConsentVerifier";
        Marshal.ThrowExceptionForHR(WindowsCreateString(name, name.Length, out var h));
        try { Marshal.ThrowExceptionForHR(RoGetActivationFactory(h, iid, out var f)); return f; } finally { WindowsDeleteString(h); }
    }

    /// Espera a que termine una operación de Windows y devuelve su resultado, que aquí siempre es un número.
    static async Task<int> WaitAsync(nint op)
    {
        try
        {
            Marshal.ThrowExceptionForHR(Marshal.QueryInterface(op, in Info, out var info));
            try { while (Status(info) == 0) await Task.Delay(80); if (Status(info) != 1) return -1; } finally { Marshal.Release(info); }
            return Result(op);
        }
        finally { Marshal.Release(op); }
        static unsafe int Status(nint i) { int s; Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<nint, int*, int>)Slot(i, 7))(i, &s)); return s; }
        static unsafe int Result(nint o) { int r; Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<nint, int*, int>)Slot(o, 8))(o, &r)); return r; }
    }

    static unsafe nint AskAvailable() { var f = Factory(Statics); try { nint op; Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<nint, nint*, int>)Slot(f, 6))(f, &op)); return op; } finally { Marshal.Release(f); } }
    static unsafe nint AskPerson(nint window, string why)
    {
        var f = Factory(Interop);
        Marshal.ThrowExceptionForHR(WindowsCreateString(why, why.Length, out var h));
        try { nint op; var id = Answer; Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<nint, nint, nint, Guid*, nint*, int>)Slot(f, 6))(f, window, h, &id, &op)); return op; }
        finally { WindowsDeleteString(h); Marshal.Release(f); }
    }

    /// Si este equipo tiene Hello configurado.
    public static async Task<bool> ReadyAsync() { try { return await WaitAsync(AskAvailable()) == 0; } catch (Exception e) when (e is COMException or EntryPointNotFoundException or DllNotFoundException or InvalidCastException) { return false; } }

    /// ¿Es quien dice ser? Si el equipo no tiene Hello, no hay nada que preguntar y vale con haber abierto la sesión de Windows.
    public static async Task<bool> ConfirmAsync(nint window, string why)
    {
        if (!await ReadyAsync()) return true;
        try { return await WaitAsync(AskPerson(window, why)) == 0; } catch (COMException) { return false; }
    }
}
