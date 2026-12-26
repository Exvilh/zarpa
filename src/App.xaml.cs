using System.IO;
using System.IO.Pipes;
using System.Windows;

namespace Zarpa;

public partial class App : Application
{
    Mutex? _mutex;
    public static string? CompileFrom;
    public static TimeSpan? SleepAfter;
    public static string[] KeptArgs = []; // las que se repiten al reiniciar

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // Uso: Zarpa.exe [url] [--datos=carpeta] [--depurar=puerto] [--dormir=segundos] [--memoria=GB] [--cuentas=servidor] [--compilar=carpeta con las listas]
        string? Opt(string n) => e.Args.FirstOrDefault(a => a.StartsWith($"--{n}="))?[(n.Length + 3)..];
        var url = e.Args.FirstOrDefault(a => !a.StartsWith("--"));
        if (url != null && File.Exists(url)) url = new Uri(Path.GetFullPath(url)).AbsoluteUri;
        CompileFrom = Opt("compilar");
        if (Opt("dormir") is { } z) SleepAfter = TimeSpan.FromSeconds(int.Parse(z));
        if (Opt("memoria") is { } gb) Memory.Pretend = double.Parse(gb, System.Globalization.CultureInfo.InvariantCulture);
        KeptArgs = e.Args.Where(a => a.StartsWith("--") && !a.StartsWith("--esperar=")).ToArray();
        if (Opt("esperar") is { } pid) // reinicio: espera a que se cierre la ventana anterior
            try { System.Diagnostics.Process.GetProcessById(int.Parse(pid)).WaitForExit(30000); } catch (ArgumentException) { }
        Store.Dir = Path.GetFullPath(Opt("datos") ?? DefaultDir());
        Directory.CreateDirectory(Store.Dir);

        var id = "Zarpa-" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(Store.Dir.ToLowerInvariant())))[..16];
        _mutex = new Mutex(true, id, out var first);
        if (!first)
        {
            try
            {
                using var c = new NamedPipeClientStream(".", id, PipeDirection.Out, PipeOptions.CurrentUserOnly);
                c.Connect(3000);
                using var w = new StreamWriter(c);
                w.WriteLine(url ?? "");
            }
            catch (Exception ex) when (ex is TimeoutException or IOException) { }
            Shutdown();
            return;
        }

        Ask.DarkenSystemDialogs();
        Store.Load();
        Account.Load(Opt("cuentas"));
        Themes.Apply();
        var win = new MainWindow(url, Opt("depurar"));
        MainWindow = win;
        win.Show();
        _ = Listen(id, win);
        _ = Task.Run(Updater.Clean);
    }

    /// Quien viene de cuando el navegador se llamaba Candil conserva su carpeta: dentro hay rutas que no se pueden mover.
    static string DefaultDir()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var now = Path.Combine(home, ".zarpa"); var before = Path.Combine(home, ".candil");
        return !Directory.Exists(now) && File.Exists(Path.Combine(before, "ajustes.json")) ? before : now;
    }

    static async Task Listen(string id, MainWindow win)
    {
        while (true)
        {
            try
            {
                using var s = new NamedPipeServerStream(id, PipeDirection.In, 1, PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await s.WaitForConnectionAsync();
                using var r = new StreamReader(s);
                win.OpenFromOutside(await r.ReadLineAsync());
            }
            catch (IOException) { await Task.Delay(200); }
        }
    }
}
