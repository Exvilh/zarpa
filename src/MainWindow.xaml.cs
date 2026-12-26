using System.Collections.ObjectModel;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Zarpa;

public partial class MainWindow : Window
{
    internal const string Internal = "https://zarpa.internal/";
    const string StartUrl = Internal + "inicio.html";
    const string HistoryUrl = Internal + "historial.html";
    const string DrmUrl = Internal + "drm.html";
    const string ExtUrl = Internal + "extensiones.html";
    const string SettingsUrl = Internal + "ajustes.html";

    readonly ObservableCollection<Tab> _tabs = [];
    readonly Stack<string> _closed = new();
    readonly string? _firstUrl, _debugPort;
    readonly DispatcherTimer _save = new() { Interval = TimeSpan.FromSeconds(10) };
    CoreWebView2Environment? _env;
    Func<CoreWebView2Profile, Task>? _guard;
    Task? _guarded; // el escudo está puesto
    Extensions? _ext;
    Tab? _cur;
    Action? _infoAction;
    bool _cleared, _closing, _typing, _full, _wasMax, _filling;

    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int k);

    public MainWindow(string? url, string? debugPort)
    {
        InitializeComponent();
        _firstUrl = url;
        _debugPort = debugPort;
        Width = Store.S.Width;
        Height = Store.S.Height;
        if (Store.S.Maximized) WindowState = WindowState.Maximized;
        TabList.ItemsSource = _tabs;
        Motion.Popups(SuggestPop, DarkPop, AdsPop, MenuPop);
        SetChrome();
        RefreshFavorites();
        RefreshShields();
        SizeChanged += (_, _) => TabList.MaxWidth = Math.Max(120, ActualWidth - 260);
        StateChanged += (_, _) => FitFrame();
        Deactivated += (_, _) => SuggestPop.IsOpen = KeyPop.IsOpen = false;
        _keyOut.Tick += (_, _) => { _keyOut.Stop(); KeyPop.IsOpen = false; };
        PreviewKeyDown += OnKeys;
        Closing += (_, e) =>
        {
            // El control WebView2 cierra la ventana entera cuando una web hace window.close(); aquí solo debe cerrarse su pestaña.
            // Llega como un Close() que Zarpa no ha pedido. Alt+F4, la barra de tareas y el apagado del equipo no pasan por Close().
            if (!_asked && new System.Diagnostics.StackTrace().GetFrames().Any(f => f.GetMethod() is { Name: "InternalClose" } m && m.DeclaringType == typeof(Window))) e.Cancel = true;
            else if (Store.S.ClearOnExit && !_cleared && Profile != null) { e.Cancel = true; _ = ClearAndCloseAsync(); }
            else Shut();
        };
        Application.Current.SessionEnding += (_, _) => _asked = true;
        SourceInitialized += (_, _) =>
        {
            Ask.DarkTitle(this);
            FitFrame();
        };
        Loaded += async (_, _) =>
        {
            try { await StartAsync(); }
            catch (Exception ex)
            {
                Boot.Text = "No se pudo arrancar el motor: " + ex.Message;
                Boot.TextWrapping = TextWrapping.Wrap;
            }
        };
        _save.Tick += async (_, _) => { Store.SaveHistoryLater(); SaveSession(); DailyTheme(); await RefreshGlowAsync(); await SleepIdleTabsAsync(); };
    }

    // ───────── Arranque y cierre ─────────

    static readonly TimeSpan ListsEvery = TimeSpan.FromDays(4), ExtensionsEvery = TimeSpan.FromDays(1), UpdateEvery = TimeSpan.FromDays(1);
    // Al ahorrar, quien abre muchas pestañas seguidas no puede esperar un minuto: en cuanto sobran, las más viejas se duermen ya.
    TimeSpan SleepAfter => App.SleepAfter ?? TimeSpan.FromMinutes(Memory.Tight || Memory.Saving && _tabs.Count(t => t.View != null) > MaxAlive ? .25 : Memory.Saving ? 1 : 5);
    static TimeSpan UnloadAfter => App.SleepAfter * 2 ?? TimeSpan.FromMinutes(10);
    const int MaxAlive = 4; // pestañas en memoria cuando se ahorra

    async Task StartAsync()
    {
        var ready = Task.Run(Shield.Prepare); // a la vez que el motor
        await WaitForOldEngineAsync();
        Privacy.PrepareDns();
        _env = await CoreWebView2Environment.CreateAsync(null, EngineDir, new CoreWebView2EnvironmentOptions
        {
            AreBrowserExtensionsEnabled = true,
            Language = System.Globalization.CultureInfo.CurrentUICulture.Name,
            AdditionalBrowserArguments = Privacy.Arguments(_debugPort),
            IsCustomCrashReportingEnabled = true, // los fallos no se envían a Microsoft
            EnableTrackingPrevention = false,     // de los rastreadores se encarga el escudo: dos filtros serían trabajo doble
        });
        _guard = async p =>
        {
            ApplyColorScheme();
            try { await Shield.InstallAsync(p, await ready); }
            catch (Exception ex) { ShowInfo("El bloqueador no se ha cargado: " + ex.Message); }
        };
        _ext = new Extensions(() => Profile ?? throw new InvalidOperationException("el motor aún no está listo"));
        if (App.CompileFrom is { } from) { await CompileListsAsync(from); return; }

        Boot.Visibility = Visibility.Collapsed;
        foreach (var p in Store.S.Session) _tabs.Add(new Tab { Url = p.Url, Title = p.Title });
        if (_firstUrl != null || _tabs.Count == 0) _tabs.Add(new Tab { Url = _firstUrl is null ? StartUrl : Resolve(_firstUrl) });
        await SelectAsync(_firstUrl != null ? _tabs[^1] : _tabs[Math.Clamp(Store.S.SessionIndex, 0, _tabs.Count - 1)]);
        _save.Start();
        _ = KeepListsFreshAsync();
        await Task.Delay(1500);
        await PrepareSpareAsync();
        _ = KeepAccountFreshAsync();
    }

    /// Lo que cambias aquí se manda a los pocos segundos; lo de los otros equipos se pregunta cada cuarto de hora y al volver a la ventana.
    async Task KeepAccountFreshAsync()
    {
        if (!Account.Ready) return;
        Account.Changed += ShowSettings;
        Account.Arrived += async () => { ApplyTheme(); TellStart(); RefreshFavorites(); RefreshBar(); RefreshShields(); await ApplyDarkAsync(); };
        Activated += async (_, _) => { if (DateTime.Now - Account.LastTry > TimeSpan.FromMinutes(3)) await Account.SyncAsync(); };
        while (!_closing) { await Account.SyncAsync(); await Task.Delay(TimeSpan.FromMinutes(15)); }
    }

    string _accountText = ""; bool _accountBusy;
    async Task OnAccountOrderAsync(string op, JsonElement m)
    {
        if (_accountBusy) return;
        (_accountBusy, _accountText) = (true, ""); ShowSettings();
        try
        {
            if (op == "entrar") _accountText = await Account.EnterAsync(m.GetProperty("v").GetString() ?? "", m.GetProperty("clave").GetString() ?? "", m.GetProperty("nueva").GetBoolean()) ?? "";
            else if (op == "sincronizar") await Account.SyncAsync();
            else await Account.LeaveAsync(op == "borrarcuenta");
        }
        finally { _accountBusy = false; ShowSettings(); }
    }

    Tab? _spare; // vista ya creada: al abrir una pestaña no hay que esperar a que el motor la prepare

    async Task PrepareSpareAsync()
    {
        if (_spare != null || Memory.Saving || Memory.Tight || _closing) return;
        var t = _spare = new Tab { Ready = true };
        try { await CreateViewAsync(t, false); }
        catch (Exception ex) when (ex is COMException or InvalidOperationException) { _spare = null; } // cerrando
    }

    /// Una pestaña para esta dirección; si hay una vista esperando, se usa.
    Tab NewTab(string url)
    {
        if (_spare is not { View.CoreWebView2: not null } t) return new Tab { Url = url };
        _spare = null;
        t.Url = url;
        t.LastSeen = DateTime.UtcNow;
        Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, async () => { await Task.Delay(700); await PrepareSpareAsync(); });
        return t;
    }

    static string EngineDir => Path.Combine(Store.Dir, "perfil");
    CoreWebView2Profile? Profile => _tabs.Select(t => t.View?.CoreWebView2).FirstOrDefault(c => c != null)?.Profile;

    /// Tras cerrar Zarpa el motor tarda un instante en irse, y hasta entonces no acepta ajustes nuevos.
    static async Task WaitForOldEngineAsync()
    {
        var f = Path.Combine(EngineDir, "EBWebView", "lockfile");
        for (var i = 0; i < 60 && File.Exists(f); i++)
        {
            try { using var _ = File.Open(f, FileMode.Open, FileAccess.ReadWrite, FileShare.None); return; }
            catch (IOException) { await Task.Delay(100); }
            catch (UnauthorizedAccessException) { await Task.Delay(100); }
        }
    }

    async Task KeepListsFreshAsync()
    {
        while (true)
        {
            await Task.Delay(TimeSpan.FromMinutes(1));
            if (DateTime.UtcNow - Shield.ListsDate > ListsEvery && !Directory.Exists(Shield.Staged))
                try { await UpdateListsAsync(); }
                catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or IOException or InvalidDataException or OperationCanceledException or COMException) { } // sin conexión: otra vez dentro de un rato
            if (DateTime.UtcNow - Store.S.ExtensionsChecked > ExtensionsEvery) await UpdateExtensionsAsync(false);
            if (Store.S.UpdateNotice && DateTime.UtcNow - Store.S.UpdateChecked > UpdateEvery) await NoticeUpdateAsync();
            await Task.Delay(TimeSpan.FromHours(1));
        }
    }

    async Task NoticeUpdateAsync()
    {
        try
        {
            var r = await Updater.CheckAsync();
            Store.S.UpdateChecked = DateTime.UtcNow;
            if (r != null) ShowInfo($"Ha salido Zarpa {r.Version}.", "Actualizar", async () => { await OpenAsync(SettingsUrl + "?actualiza"); });
        }
        catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or OperationCanceledException or JsonException or KeyNotFoundException) { } // sin conexión: otra vez dentro de un rato
    }

    string _updateText = "", _updateState = ""; // lo que enseña la página de ajustes
    async Task UpdateAppAsync()
    {
        if (_updateState is "ocupado" or "lista") return;
        void Say(string state, string text) { (_updateState, _updateText) = (state, text); Dispatcher.BeginInvoke(ShowSettings); }
        Say("ocupado", "Buscando una versión nueva…");
        try
        {
            var r = await Updater.CheckAsync();
            Store.S.UpdateChecked = DateTime.UtcNow;
            if (r is null) { Say("", "Tienes la última versión."); return; }
            await Updater.InstallAsync(r, p => Say("ocupado", $"Bajando Zarpa {r.Version}… {p} %"));
            Say("lista", $"Zarpa {r.Version} está lista. Se estrena al reiniciar; tus pestañas vuelven solas.");
        }
        catch (System.Net.Http.HttpRequestException) { Say("", "No se pudo conectar con GitHub. Prueba dentro de un rato."); }
        catch (OperationCanceledException) { Say("", "La descarga ha tardado demasiado. Prueba otra vez."); }
        catch (Exception ex) { Say("", "No se pudo actualizar: " + ex.Message + "."); }
    }

    async Task UpdateExtensionsAsync(bool asked)
    {
        if (_ext is not { } x || Store.S.UserExtensions.All(e => e.Key != e.Value)) { if (asked) ShowInfo("No tienes ninguna extensión de la tienda."); return; }
        var (done, wait) = await x.UpdateAsync(_env!.BrowserVersionString);
        Store.S.ExtensionsChecked = DateTime.UtcNow;
        Store.SaveSettings();
        if (wait.Count > 0) ShowInfo($"La versión nueva de {string.Join(" y ", wait)} pide más permisos. Si la quieres, añádela otra vez desde la tienda.");
        else if (asked) ShowInfo(done.Count == 0 ? "Tus extensiones de la tienda están al día." : $"Actualizada: {string.Join(", ", done)}.");
    }

    Task UpdateListsAsync() => WithCheckerAsync(Shield.UpdateAsync);

    /// Da a las listas una vista en blanco donde comprobar que cada selector es válido.
    async Task WithCheckerAsync(Func<Func<List<string>, Task<bool[]>>, Task> run)
    {
        var c = await _env!.CreateCoreWebView2ControllerAsync(new WindowInteropHelper(this).Handle);
        try
        {
            c.IsVisible = false;
            await run(async l =>
            {
                var r = await c.CoreWebView2.ExecuteScriptAsync("(l=>{const f=document.createDocumentFragment();return l.map(s=>{try{f.querySelector(s);return 1}catch{return 0}}).join('')})(" + JsonSerializer.Serialize(l) + ")");
                return r.Trim('"').Select(x => x == '1').ToArray();
            });
        }
        finally { c.Close(); }
    }

    /// Zarpa.exe --compilar=carpeta: prepara las listas que van de serie con el programa.
    async Task CompileListsAsync(string from)
    {
        var texts = Filters.Lists.ToDictionary(l => l.Name, l => File.ReadAllText(Path.Combine(from, l.Name + ".txt")));
        await WithCheckerAsync(async valid =>
        {
            var f = await Shield.CompileAsync(texts, valid);
            File.WriteAllLines(Path.Combine(Store.Dir, "compilado.txt"), f.Stats.Select(x => $"{x.Value,8} {x.Key}"));
        });
        Quit();
    }

    /// Las pestañas que llevan un rato sin verse dejan de gastar procesador y sueltan memoria. Al volver, siguen donde estaban.
    async Task SleepIdleTabsAsync()
    {
        var after = SleepAfter;
        foreach (var t in _tabs.ToList())
        {
            if (t == _cur || t.Loading || t.Audible || t.Downloads > 0 || DateTime.UtcNow - t.LastSeen < after) continue;
            try
            {
                if (t.View?.CoreWebView2 is not { IsSuspended: false } c) continue;
                t.Typed = await c.ExecuteScriptAsync(TypedJs) != "false";
                if (t != _cur && t.Downloads == 0) await c.TrySuspendAsync();
            }
            catch (Exception ex) when (ex is COMException or InvalidOperationException) { } // cerrada entretanto
        }
        UnloadIdleTabs();
    }

    // Si hay texto a medio escribir, la pestaña se duerme pero no se descarga.
    const string TypedJs = "[...document.querySelectorAll('textarea,input:not([type]),input[type=text],input[type=email],input[type=url],input[type=tel],input[type=number],[contenteditable=true],[contenteditable=\"\"]')].some(e=>!/search|combobox/.test(e.getAttribute('role')||'')&&!e.closest('[role=search],form[action*=search]')&&(e.value??e.textContent).trim()!==''&&e.getClientRects().length>0)";

    /// Con poca memoria, dormir no basta: las más olvidadas se descargan y se vuelven a abrir al pulsarlas.
    void UnloadIdleTabs()
    {
        var tight = Memory.Tight;
        if (!Memory.Saving && !tight) return;
        var asleep = _tabs.Where(t => t != _cur && !t.Typed && !t.Fresh && t.Downloads == 0 && t.View?.CoreWebView2 is { IsSuspended: true }).OrderBy(t => t.LastSeen).ToList();
        var extra = _tabs.Count(t => t.View != null) - MaxAlive;
        foreach (var t in asleep)
        {
            if (!tight && extra <= 0 && DateTime.UtcNow - t.LastSeen < UnloadAfter) break;
            var v = t.View!;
            t.View = null;
            t.NightScript = null;
            t.DarkSuspended = t.Stale = t.Loading = false;
            Views.Children.Remove(v);
            v.Dispose();
            extra--;
            if (tight) break; // de una en una: quizá con esto ya baste
        }
    }

    void Restart()
    {
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!, [.. App.KeptArgs, $"--esperar={Environment.ProcessId}"]));
        Quit();
    }

    void SaveSession()
    {
        if (_env == null || _tabs.Count == 0) return;
        Store.S.Session = Store.S.ClearOnExit ? [] : _tabs.Where(t => t.Url != "").Select(t => new Page(t.Url, t.Title, default)).ToList();
        Store.S.SessionIndex = _cur is null ? 0 : _tabs.IndexOf(_cur);
        Store.SaveSettings();
    }

    bool _asked; // el cierre lo ha pedido Zarpa
    void Quit() { _asked = true; Close(); }

    void Shut()
    {
        _closing = true;
        _save.Stop();
        Store.S.Maximized = _full ? _wasMax : WindowState == WindowState.Maximized;
        if (WindowState == WindowState.Normal) { Store.S.Width = Width; Store.S.Height = Height; }
        SaveSession();
        Store.SaveSettings();
        Store.SaveHistory();
        foreach (var t in _tabs) t.View?.Dispose();
        _spare?.View?.Dispose();
    }

    public async void OpenFromOutside(string? url)
    {
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        if (!string.IsNullOrWhiteSpace(url) && _env != null) await OpenAsync(Resolve(url));
    }

    // ───────── Pestañas ─────────

    async Task<Tab> OpenAsync(string url, bool background = false)
    {
        var t = NewTab(url);
        _tabs.Insert(_cur is null ? _tabs.Count : _tabs.IndexOf(_cur) + 1, t);
        if (background) await CreateViewAsync(t, true);
        else await SelectAsync(t);
        return t;
    }

    async Task SelectAsync(Tab t)
    {
        if (_cur != null) _cur.LastSeen = DateTime.UtcNow;
        _cur = t;
        foreach (var x in _tabs)
        {
            x.Selected = x == t;
            if (x.View == null) continue;
            x.View.Visibility = x == t ? Visibility.Visible : Visibility.Hidden;
            SetMemoryTarget(x);
        }
        ClosePopups();
        _typing = false;
        RefreshBar();
        if (t.View == null || t.Ready) await CreateViewAsync(t, true);
        else
        {
            await SyncDarkAsync(t, t.Url);
            if (t.Stale) { t.Stale = false; await RefreshGlowAsync(true); }
        }
        if (_cur != t) return;
        if (t.Url == StartUrl) FocusAddress();
        else t.View?.Focus();
    }

    /// Al ahorrar, una pestaña oculta suelta enseguida lo que no necesita, aunque aún no duerma.
    void SetMemoryTarget(Tab t)
    {
        if (!Memory.Saving) return;
        try { if (t.View?.CoreWebView2 is { IsSuspended: false } c) c.MemoryUsageTargetLevel = t == _cur ? CoreWebView2MemoryUsageTargetLevel.Normal : CoreWebView2MemoryUsageTargetLevel.Low; }
        catch (Exception ex) when (ex is COMException or InvalidOperationException) { } // el motor aún la está creando o cerrando
    }

    async Task CreateViewAsync(Tab t, bool navigate)
    {
        if (t is { Ready: true, View: { } ready } && t != _spare)
        {
            t.Ready = false;
            if (navigate) { await _guarded!; await SyncDarkAsync(t, t.Url); Start(ready); }
            return;
        }
        void Start(WebView2 w)
        {
            try { w.CoreWebView2.Navigate(t.Url); }
            catch (ArgumentException) { w.CoreWebView2.Navigate(StartUrl); }
        }
        var v = t.View = new WebView2
        {
            DefaultBackgroundColor = BackOf(t.Url),
            Visibility = t == _cur ? Visibility.Visible : Visibility.Hidden,
        };
        v.GotFocus += (_, _) => ClosePopups(); // el clic dentro de la web no llega a WPF
        Views.Children.Add(v);
        await v.EnsureCoreWebView2Async(_env);
        if (!_tabs.Contains(t) && t != _spare) return; // cerrada mientras se creaba
        Wire(t, v.CoreWebView2);
        _guarded ??= _guard!(v.CoreWebView2.Profile);
        await v.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(KeysJs);
        await SetNightScriptAsync(t);
        if (t.Url != StartUrl || !navigate) await _guarded; // ninguna web se abre sin el escudo
        if (navigate && _tabs.Contains(t)) Start(v);
    }

    void Wire(Tab t, CoreWebView2 c)
    {
        c.Settings.IsPasswordAutosaveEnabled = false; // de eso se encarga Keys
        c.Settings.IsGeneralAutofillEnabled = true;
        c.Settings.IsStatusBarEnabled = true;
        c.Settings.IsReputationCheckingRequired = Store.S.SafeBrowsing;

        c.AddWebResourceRequestedFilter(Internal + "*", CoreWebView2WebResourceContext.Document);
        c.AddWebResourceRequestedFilter(Internal + "fondo.jpg*", CoreWebView2WebResourceContext.Image);
        c.AddWebResourceRequestedFilter(Internal + "icono/*", CoreWebView2WebResourceContext.Image);
        c.WebResourceRequested += (_, e) => ServeInternal(e);
        c.WebMessageReceived += (_, e) =>
        {
            if (e.Source.StartsWith(Internal)) OnInternalMessage(t, c, e.WebMessageAsJson);

            else if (e.WebMessageAsJson is { Length: < 5000 } text && text.StartsWith("{\"t\":\"clave\"")) { using var d = JsonDocument.Parse(text); OnKeyMessage(t, c, e.Source, d.RootElement); }
            else if (t == _cur && !_adding && Extensions.StoreId(e.Source) is { } id) Dispatcher.BeginInvoke(async () => await AddFromStoreAsync(id));
        };

        c.SourceChanged += (_, _) => { if (t.Ready) return; t.Url = c.Source; if (t == _cur) RefreshBar(); };
        c.HistoryChanged += (_, _) => { if (t == _cur) RefreshBar(); };
        c.DocumentTitleChanged += (_, _) => { if (!t.Ready) t.Title = string.IsNullOrWhiteSpace(c.DocumentTitle) ? t.Url : c.DocumentTitle; };
        c.NavigationStarting += (_, e) =>
        {
            if (t.Fresh && Shield.IsAdPopup(e.Uri, t.Opener)) { e.Cancel = true; Dispatcher.BeginInvoke(async () => await CloseAsync(t)); return; }
            t.Loading = true;
            if (t == _keyTab) { KeyPop.IsOpen = false; _keyQuiet = default; }
            if (t == _cur) RefreshBar();
            _ = SyncDarkAsync(t, e.Uri);
        };
        c.DownloadStarting += (_, e) =>
        {
            t.Downloads++;
            var d = e.DownloadOperation;
            d.StateChanged += (_, _) => { if (d.State != CoreWebView2DownloadState.InProgress) t.Downloads--; };
        };
        c.NavigationCompleted += (_, e) =>
        {
            t.Loading = false;
            if (t.Entering != null) _ = AfterEnteringAsync(t);
            if (c.Source.StartsWith("http")) t.Fresh = false;
            if (t == _cur) RefreshBar();
            if (e.WebErrorStatus == CoreWebView2WebErrorStatus.HostNameNotResolved && Store.S.SecureDns)
                ShowInfo("No se encuentra esa web. Si te pasa con todas, esta red no admite el DNS cifrado.", "Apagarlo y reiniciar", () => { Store.S.SecureDns = false; Store.SaveSettings(); Restart(); });
            if (e.IsSuccess && c.Source.StartsWith("http") && !c.Source.StartsWith(Internal)) 
            {
                var host = new Uri(c.Source).Host;
                Store.Visit(c.Source, c.DocumentTitle, host != t.Host);
                t.Host = host;
                _ = GrabIconAsync(t, c);
            }
        };
        c.FaviconChanged += async (_, _) =>
        {
            try
            {
                if (c.FaviconUri == "") { t.Icon = null; return; }
                using var s = await c.GetFaviconAsync(CoreWebView2FaviconImageFormat.Png);
                var m = new MemoryStream(); // WPF no sabe leer directamente el flujo del motor
                await s.CopyToAsync(m);
                m.Position = 0;
                var b = new BitmapImage();
                b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.StreamSource = m; b.EndInit(); b.Freeze();
                t.Icon = b;
            }
            catch (Exception) { t.Icon = null; } // icono roto o pestaña cerrada: se queda el globo
        };
        c.IsDocumentPlayingAudioChanged += (_, _) => t.Audible = c.IsDocumentPlayingAudio;
        c.IsMutedChanged += (_, _) => t.Muted = c.IsMuted;
        c.ContainsFullScreenElementChanged += (_, _) => { if (t == _cur) SetFullScreen(c.ContainsFullScreenElement); };
        // Aplazado para no destruir la vista dentro de su propio evento.
        c.WindowCloseRequested += (_, _) => Dispatcher.BeginInvoke(async () => { OfferKey(t); await CloseAsync(t); }); // las ventanitas de acceso se cierran solas al entrar
        c.ProcessFailed += (_, e) =>
        {
            if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited)
                ShowInfo($"La pestaña «{t.Title}» se ha cerrado inesperadamente.", "Recargar", () => c.Reload());
            else if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited)
                ShowInfo("El motor se ha cerrado inesperadamente. Cierra y vuelve a abrir Zarpa.");
        };
        c.NewWindowRequested += async (_, e) =>
        {
            if (Shield.IsAdPopup(e.Uri, c.Source)) { e.Handled = true; return; }
            if (!e.IsUserInitiated)
            {
                e.Handled = true;
                var u = e.Uri;
                ShowInfo("Ventana emergente bloqueada: " + u, "Abrir", async () => await OpenAsync(u));
                return;
            }
            var background = (GetAsyncKeyState(0x11) & 0x8000) != 0 || (GetAsyncKeyState(0x04) & 1) != 0; // Ctrl o botón central
            var d = e.GetDeferral();
            e.Handled = true;
            var n = NewTab(e.Uri);
            (n.Title, n.Fresh, n.Opener, n.From) = ("Cargando…", true, c.Source, new(t));
            _tabs.Insert(_tabs.IndexOf(t) + 1, n);
            t.Downloads++; // mientras tanto, la que la abre no se duerme ni se descarga
            try { await CreateViewAsync(n, false); } finally { t.Downloads--; }
            // Si la cerraron entretanto, el motor ya no puede atender la petición (tocarla cierra el programa): la nueva va por su cuenta.
            var alive = t.View?.CoreWebView2 == c;
            if (n.View?.CoreWebView2 is not { } core) { if (alive) d.Complete(); return; }
            if (alive) { DressPopup(n, core); e.NewWindow = core; d.Complete(); } // conserva window.opener: lo necesitan los inicios de sesión emergentes
            else core.Navigate(n.Url);
            if (!background) await SelectAsync(n);
        };
    }

    async Task GrabIconAsync(Tab t, CoreWebView2 c)
    {
        if (!Store.S.ShowApps) return;
        await Task.Delay(1500); // primero, la página
        try { if (t.View?.CoreWebView2 == c && await Apps.GrabAsync(c)) TellStart(); }
        catch (Exception ex) when (ex is COMException or InvalidOperationException or IOException or JsonException) { } // pestaña cerrada entretanto
    }

    async Task CloseAsync(Tab t)
    {
        var i = _tabs.IndexOf(t);
        if (i < 0) return;
        if (t.Url != "" && t.Url != StartUrl && !t.Fresh) _closed.Push(t.Url);
        if (_full && t == _cur) SetFullScreen(false);
        _tabs.RemoveAt(i);
        if (t.View != null) { Views.Children.Remove(t.View); t.View.Dispose(); }
        if (_tabs.Count == 0) { _cur = null; await OpenAsync(StartUrl); }
        else if (t == _cur) await SelectAsync(t.From?.TryGetTarget(out var from) == true && _tabs.Contains(from) ? from : _tabs[Math.Min(i, _tabs.Count - 1)]);
    }

    static Tab Of(object s) => (Tab)((FrameworkElement)s).DataContext;
    async void Tab_Down(object s, MouseButtonEventArgs e) { if (_env != null) await SelectAsync(Of(s)); }
    async void TabClose_Click(object s, RoutedEventArgs e) => await CloseAsync(Of(s));
    async void Tab_Middle(object s, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Middle) return;
        GetAsyncKeyState(0x04); // consume la pulsación para que no cuente como «abrir en segundo plano»
        await CloseAsync(Of(s));
    }
    void Tab_Move(object s, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _cur == null || Of(s) == _cur) return;
        _tabs.Move(_tabs.IndexOf(_cur), _tabs.IndexOf(Of(s)));
    }
    void TabMute_Click(object s, RoutedEventArgs e) { if (Of(s).View?.CoreWebView2 is { } c) c.IsMuted = !c.IsMuted; }
    async void NewTab_Click(object s, RoutedEventArgs e) { if (_env != null) await OpenAsync(StartUrl); }

    // ───────── Barra de direcciones ─────────

    CoreWebView2? Core => _cur?.View?.CoreWebView2;

    static string Resolve(string s)
    {
        s = s.Trim();
        if (System.Text.RegularExpressions.Regex.IsMatch(s, "^(https?|file|edge|chrome-extension|view-source|about):", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) return s;
        if (!s.Contains(' ') && Uri.TryCreate("http://" + s, UriKind.Absolute, out var u))
        {
            if (u.Host == "localhost" || (IPAddress.TryParse(u.Host, out _) && u.Host.Count(c => c == '.') == 3 && s.StartsWith(u.Host))) return "http://" + s;
            if (u.Host.Contains('.') && !u.Host.EndsWith('.') && u.Host.Split('.')[^1].Length > 1 && !char.IsDigit(u.Host[^1])) return "https://" + s;
        }
        return "https://www.google.com/search?q=" + Uri.EscapeDataString(s);
    }

    async void Go(string text)
    {
        if (string.IsNullOrWhiteSpace(text) || _env == null) return;
        SuggestPop.IsOpen = false;
        _typing = false;
        var url = Resolve(text);
        if (Core is { } c)
        {
            try { c.Navigate(url); } catch (ArgumentException) { c.Navigate("https://www.google.com/search?q=" + Uri.EscapeDataString(text)); }
            _cur!.View!.Focus();
        }
        else await OpenAsync(url);
    }

    void RefreshBar()
    {
        if (_closing) return; // las vistas ya no existen, y al cerrarse la ventana aún avisa de que la barra pierde el cursor
        var url = _cur?.Url ?? "";
        var own = url.StartsWith(Internal);
        if (!_typing) Addr.Text = own ? "" : url;
        BackBtn.IsEnabled = Core?.CanGoBack ?? false;
        FwdBtn.IsEnabled = Core?.CanGoForward ?? false;
        ShowWick(_cur?.Loading == true);
        ReloadBtn.Content = _cur?.Loading == true ? "\uE711" : "\uE72C";
        LockIcon.Text = own || url == "" ? "\uE721" : url.StartsWith("https:") ? "\uE72E" : "\uE7BA";
        var fav = Store.Favorites.Any(f => f.Url == url);
        StarBtn.Content = fav ? "\uE735" : "\uE734";
        StarBtn.SetResourceReference(ForegroundProperty, fav ? "Accent" : "Dim");
        StarBtn.IsEnabled = url.StartsWith("http") && !own;
        OfferStoreExtension(url);
        RefreshShields();
    }

    string? _offered; // ficha de la tienda para la que ya se ha ofrecido añadir
    bool _offering, _adding;

    /// En la ficha de una extensión, el botón de Google solo sirve en Chrome: aquí la añade Zarpa.
    void OfferStoreExtension(string url)
    {
        var id = Extensions.StoreId(url);
        if (id == _offered) return;
        _offered = id;
        if (id is null) { if (_offering) Info.Visibility = Visibility.Collapsed; return; }
        if (Store.S.UserExtensions.ContainsKey(id)) ShowInfo("Ya tienes esta extensión en Zarpa.", "Ver extensiones", async () => await OpenAsync(ExtUrl));
        else ShowInfo("Puedes usar esta extensión en Zarpa.", "Añadir a Zarpa", async () => await AddFromStoreAsync(id));
        _offering = true;
    }

    async Task AddFromStoreAsync(string id)
    {
        if (_ext is not { } x || _adding) return;
        _adding = true;
        ShowInfo("Descargando la extensión…");
        try { if (!await AddExtensionAsync(x, await Extensions.FromStoreAsync(id, _env!.BrowserVersionString))) { Info.Visibility = Visibility.Collapsed; _offered = null; OfferStoreExtension(_cur?.Url ?? ""); } }
        catch (Exception ex) { ShowInfo("No se pudo añadir: " + ex.Message + "."); }
        finally { _adding = false; }
        await ShowExtensionsAsync();
    }

    void ShowWick(bool on)
    {
        if (on == (Wick.Visibility == Visibility.Visible)) return;
        Wick.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        WickMove.BeginAnimation(TranslateTransform.XProperty, !on || !Motion.On ? null
            : new System.Windows.Media.Animation.DoubleAnimation(-0.7, 0.9, TimeSpan.FromSeconds(1.3)) { RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever });
    }

    void FocusAddress() { Addr.Focus(); Keyboard.Focus(Addr); Addr.SelectAll(); }
    void Addr_Focus(object s, KeyboardFocusChangedEventArgs e) { AddrBox.SetResourceReference(Border.BorderBrushProperty, "Accent"); Addr.SelectAll(); }
    void Addr_Blur(object s, KeyboardFocusChangedEventArgs e)
    {
        AddrBox.BorderBrush = Brushes.Transparent;
        SuggestPop.IsOpen = false;
        _typing = false;
        RefreshBar();
    }
    void Addr_Click(object s, MouseButtonEventArgs e)
    {
        if (Addr.IsKeyboardFocusWithin) return;
        e.Handled = true;
        FocusAddress();
    }

    void Addr_Key(object s, KeyEventArgs e)
    {
        var n = Suggest.Items.Count;
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            Go(SuggestPop.IsOpen && Suggest.SelectedItem is Page p ? p.Url : Addr.Text);
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            if (SuggestPop.IsOpen) { SuggestPop.IsOpen = false; return; }
            _typing = false; RefreshBar(); Addr.SelectAll();
        }
        else if (SuggestPop.IsOpen && n > 0 && e.Key is Key.Down or Key.Up)
        {
            e.Handled = true;
            Suggest.SelectedIndex = e.Key == Key.Down ? Math.Min(Suggest.SelectedIndex + 1, n - 1) : Math.Max(Suggest.SelectedIndex - 1, -1);
        }
    }

    void Addr_Changed(object s, TextChangedEventArgs e)
    {
        if (!Addr.IsKeyboardFocused || Addr.Text == (_cur?.Url ?? "")) return;
        _typing = true;
        var q = Addr.Text.Trim();
        if (q.Length == 0) { SuggestPop.IsOpen = false; return; }
        Suggest.ItemsSource = Store.Favorites.Concat(Store.History)
            .Where(p => p.Url.Contains(q, StringComparison.OrdinalIgnoreCase) || p.Title.Contains(q, StringComparison.OrdinalIgnoreCase))
            .DistinctBy(p => p.Url).Take(7).ToList();
        SuggestPop.IsOpen = Suggest.Items.Count > 0;
    }

    void Suggest_Click(object s, MouseButtonEventArgs e)
    {
        if ((e.OriginalSource as FrameworkElement)?.DataContext is Page p) Go(p.Url);
        else if ((e.OriginalSource as FrameworkContentElement)?.DataContext is Page q) Go(q.Url);
    }

    void Back_Click(object s, RoutedEventArgs e) { if (Core?.CanGoBack == true) Core.GoBack(); }
    void Fwd_Click(object s, RoutedEventArgs e) { if (Core?.CanGoForward == true) Core.GoForward(); }
    void Reload_Click(object s, RoutedEventArgs e) { if (_cur?.Loading == true) Core?.Stop(); else { Motion.Spin(ReloadBtn); Core?.Reload(); } }

    // ───────── Favoritos ─────────

    void RefreshFavorites()
    {
        FavBar.ItemsSource = null;
        FavBar.ItemsSource = Store.Favorites;
        FavBar.Visibility = Store.Favorites.Count > 0 && !_full ? Visibility.Visible : Visibility.Collapsed;
    }

    void Star_Click(object? s, RoutedEventArgs? e)
    {
        if (_cur is not { } t || !StarBtn.IsEnabled) return;
        if (Store.Favorites.RemoveAll(f => f.Url == t.Url) == 0) Store.Favorites.Add(new Page(t.Url, t.Title, DateTime.Now));
        Store.SaveFavorites();
        RefreshFavorites();
        RefreshBar();
        Motion.Pop(StarBtn);
    }
    void Fav_Click(object s, RoutedEventArgs e) => Go(((Page)((FrameworkElement)s).DataContext).Url);
    void Fav_Remove(object s, MouseButtonEventArgs e)
    {
        var p = (Page)((FrameworkElement)s).DataContext;
        ShowInfo($"¿Quitar «{p.Title}» de favoritos?", "Quitar", () =>
        {
            Store.Favorites.Remove(p); Store.SaveFavorites(); RefreshFavorites(); RefreshBar();
        });
    }

    // ───────── Modo oscuro y bloqueador ─────────

    string? SiteHost() => HostOf(_cur?.Url);
    static string? HostOf(string? url)
    {
        if (url is null || url.StartsWith(Internal) || !Uri.TryCreate(url, UriKind.Absolute, out var u) || !u.Scheme.StartsWith("http")) return null;
        return u.Host.StartsWith("www.") ? u.Host[4..] : u.Host;
    }

    void RefreshShields()
    {
        var h = SiteHost();
        DarkBtn.SetResourceReference(ForegroundProperty, Store.S.DarkOn && (h is null || !Store.S.DarkOff.Contains(h)) ? "Accent" : "Dim");
        AdsBtn.SetResourceReference(ForegroundProperty, Store.S.AdsBlocked && (h is null || !Store.S.AdsAllowed.Contains(h)) ? "Accent" : "Dim");
    }

    void ApplyColorScheme()
    {
        if (Profile is { } p)
            p.PreferredColorScheme = Store.S.DarkOn ? CoreWebView2PreferredColorScheme.Dark : CoreWebView2PreferredColorScheme.Light;
    }

    /// Enciende o apaga la inversión del motor en una pestaña, según los ajustes y la web.
    async Task SyncDarkAsync(Tab t, string url)
    {
        if (t.View?.CoreWebView2 is not { } c || (c.IsSuspended && t != _cur)) return; // dormida: se pone al día al volver
        var back = BackOf(url);
        if (t.View.DefaultBackgroundColor != back) t.View.DefaultBackgroundColor = back;
        var off = DarkOff(url);
        if (off == t.DarkSuspended) return;
        t.DarkSuspended = off;
        try { await c.CallDevToolsProtocolMethodAsync("Emulation.setAutoDarkModeOverride", off ? "{\"enabled\":false}" : "{}"); }
        catch (Exception ex) when (ex is COMException or InvalidOperationException) { } // pestaña cerrada entretanto
    }

    static bool DarkOff(string url) => !Store.S.DarkOn || (HostOf(url) is { } h && Store.S.DarkOff.Contains(h));
    static System.Drawing.Color Of(System.Windows.Media.Color c) => System.Drawing.Color.FromArgb(c.R, c.G, c.B);
    /// Lo que se ve antes de que la página pinte: el mismo fondo que tendrá, para que no haya destellos.
    static System.Drawing.Color BackOf(string url) => url.StartsWith(Internal) ? Of(Themes.Page) : DarkOff(url) ? System.Drawing.Color.White : Of(WebBack);
    static System.Windows.Media.Color WebBack => Store.S.ToneWebs ? Themes.WebPage : Colors.Black;

    async Task ApplyDarkAsync()
    {
        Store.SaveSettings();
        RefreshShields();
        ApplyColorScheme();
        foreach (var t in _tabs.ToList()) await SyncDarkAsync(t, t.Url);
        await RefreshGlowAsync(true);
    }

    /// 0 de día; sube al anochecer (18-23 h), se mantiene de noche y se apaga entre las 6 y las 8.
    static double GlowNow()
    {
        if (!Store.S.DarkOn) return 0;
        var h = DateTime.Now.TimeOfDay.TotalHours;
        var night = !Store.S.GlowByHour ? 1 : h >= 23 || h < 6 ? 1 : h >= 18 ? (h - 18) / 5 : h < 8 ? (8 - h) / 2 : 0;
        return Math.Round(Store.S.Glow / 100.0 * night, 2);
    }

    double _glow = -1;
    static readonly string NightJs = Asset("noche.js") + "\n" + Asset("tienda.js");
    static string Asset(string name) => new StreamReader(typeof(MainWindow).Assembly.GetManifestResourceStream(name)!).ReadToEnd();

    string NightSource() => NightJs.Replace("/*LUZ*/0", _glow.ToString(System.Globalization.CultureInfo.InvariantCulture)).Replace("/*NEGRO*/#000", Themes.Hex(WebBack));

    /// Una ventana que abre una web hacia sí misma empieza en blanco y pasa a la página sin que el motor repita los guiones: se le ponen a mano.
    void DressPopup(Tab t, CoreWebView2 c)
    {
        void Once(object? _, CoreWebView2DOMContentLoadedEventArgs e)
        {
            if (!c.Source.StartsWith("http")) return;
            c.DOMContentLoaded -= Once;
            _ = c.ExecuteScriptAsync(OwnPopup + NightSource() + "\n})()");
            _ = ListenPopupAsync(t, c, c.Source);
        }
        c.DOMContentLoaded += Once;
    }
    const string OwnPopup = "(()=>{try{if(!opener||opener.location.origin!==location.origin)return}catch{return}\n";

    async Task SetNightScriptAsync(Tab t)
    {
        if (t.View?.CoreWebView2 is not { } c) return;
        if (_glow < 0) _glow = GlowNow();
        var old = t.NightScript;
        t.NightScript = await c.AddScriptToExecuteOnDocumentCreatedAsync(NightSource());
        if (old != null) c.RemoveScriptToExecuteOnDocumentCreated(old);
    }

    async Task RefreshGlowAsync(bool force = false)
    {
        var g = GlowNow();
        if (g == _glow && !force) return;
        _glow = g;
        if (_spare is { View.CoreWebView2: not null } s) await SetNightScriptAsync(s);
        var js = $"document.dispatchEvent(new CustomEvent('zarpa',{{detail:{{luz:{g.ToString(System.Globalization.CultureInfo.InvariantCulture)},negro:'{Themes.Hex(WebBack)}'}}}}))";
        foreach (var t in _tabs.ToList())
        {
            try
            {
                if (t.View?.CoreWebView2 is not { } c) continue;
                if (c.IsSuspended && t != _cur) { t.Stale = true; continue; }
                await SetNightScriptAsync(t);
                await c.ExecuteScriptAsync(js);
            }
            catch (Exception ex) when (ex is COMException or InvalidOperationException) { } // pestaña cerrada entretanto
        }
    }

    async Task ApplyAdsAsync(bool reload = true)
    {
        Store.SaveSettings();
        RefreshShields();
        if (Profile is not { } p) return;
        try
        {
            await Shield.ApplyAsync(p);
            if (reload) Core?.Reload();
        }
        catch (Exception ex) { ShowInfo("No se pudo aplicar el cambio: " + ex.Message); }
    }

    static void Toggle(List<string> list, string host, bool present)
    {
        list.Remove(host);
        if (present) list.Add(host);
    }

    void Dark_Click(object s, RoutedEventArgs e)
    {
        var h = SiteHost();
        _filling = true;
        DarkAll.IsChecked = Store.S.DarkOn;
        DarkSite.Content = h is null ? "En esta página" : "En " + h;
        DarkSite.IsEnabled = h != null && Store.S.DarkOn;
        DarkSite.IsChecked = h != null && Store.S.DarkOn && !Store.S.DarkOff.Contains(h);
        GlowBar.Value = Store.S.Glow;
        GlowHour.IsChecked = Store.S.GlowByHour;
        _filling = false;
        DarkPop.IsOpen = true;
    }
    async void DarkAll_Click(object s, RoutedEventArgs e)
    {
        if (_filling) return;
        Store.S.DarkOn = DarkAll.IsChecked == true;
        _filling = true;
        DarkSite.IsEnabled = SiteHost() != null && Store.S.DarkOn;
        DarkSite.IsChecked = DarkSite.IsEnabled && !Store.S.DarkOff.Contains(SiteHost()!);
        _filling = false;
        await ApplyDarkAsync();
    }
    async void DarkSite_Click(object s, RoutedEventArgs e)
    {
        if (_filling) return;
        if (SiteHost() is not { } h) return;
        Toggle(Store.S.DarkOff, h, DarkSite.IsChecked != true);
        await ApplyDarkAsync();
    }
    async void Glow_Changed(object s, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_filling || _env == null) return;
        Store.S.Glow = (int)GlowBar.Value;
        await RefreshGlowAsync();
    }
    async void GlowHour_Click(object s, RoutedEventArgs e)
    {
        if (_filling) return;
        Store.S.GlowByHour = GlowHour.IsChecked == true;
        Store.SaveSettings();
        await RefreshGlowAsync();
    }

    void Ads_Click(object s, RoutedEventArgs e)
    {
        var h = SiteHost();
        _filling = true;
        AdsAll.IsChecked = Store.S.AdsBlocked;
        AdsSite.Content = h is null ? "En esta página" : "En " + h;
        AdsSite.IsEnabled = h != null && Store.S.AdsBlocked;
        AdsSite.IsChecked = h != null && Store.S.AdsBlocked && !Store.S.AdsAllowed.Contains(h);
        _filling = false;
        AdsPop.IsOpen = true;
    }
    async void AdsAll_Click(object s, RoutedEventArgs e)
    {
        if (_filling) return;
        Store.S.AdsBlocked = AdsAll.IsChecked == true;
        AdsPop.IsOpen = false;
        await ApplyAdsAsync();
    }
    async void AdsSite_Click(object s, RoutedEventArgs e)
    {
        if (_filling) return;
        if (SiteHost() is not { } h) return;
        Toggle(Store.S.AdsAllowed, h, AdsSite.IsChecked != true);
        AdsPop.IsOpen = false;
        await ApplyAdsAsync();
    }
    async void Priv_Click(object s, RoutedEventArgs e) { ClosePopups(); if (_env != null) await OpenAsync(SettingsUrl); }

    // ───────── Menú ─────────

    void Menu_Click(object s, RoutedEventArgs e) => MenuPop.IsOpen = true;
    async void History_Click(object? s, RoutedEventArgs? e) { MenuPop.IsOpen = false; if (_env != null) await OpenAsync(HistoryUrl); }
    async void Ext_Click(object s, RoutedEventArgs e) { MenuPop.IsOpen = false; if (_env != null) await OpenAsync(ExtUrl); }
    async void Drm_Click(object s, RoutedEventArgs e) { MenuPop.IsOpen = false; if (_env != null) await OpenAsync(DrmUrl); }
    void Downloads_Click(object? s, RoutedEventArgs? e) { MenuPop.IsOpen = false; Core?.OpenDefaultDownloadDialog(); }
    void Print_Click(object s, RoutedEventArgs e) { MenuPop.IsOpen = false; Core?.ShowPrintUI(); }
    async void Reopen_Click(object? s, RoutedEventArgs? e) { MenuPop.IsOpen = false; if (_closed.TryPop(out var u)) await OpenAsync(u); }

    async void Update_Click(object s, RoutedEventArgs e)
    {
        MenuPop.IsOpen = false;
        if (_env == null) return;
        ShowInfo("Bajando las listas de anuncios y rastreadores…");
        try
        {
            await UpdateListsAsync();
            ShowInfo("Listas al día. Se estrenan al volver a abrir Zarpa.", "Reiniciar", Restart);
        }
        catch (Exception ex) { ShowInfo("No se pudo actualizar: " + ex.Message); }
    }

    async void Clear_Click(object s, RoutedEventArgs e)
    {
        MenuPop.IsOpen = false;
        if (Profile is not { } p || !Ask.Confirm(this, "Borrar datos de navegación", "Se borrarán el historial, las cookies y la caché. Se cerrará tu sesión en todas las webs. No se puede deshacer.\n\nLos favoritos y las contraseñas guardadas se mantienen.", "Borrar")) return;
        await ClearAsync(p);
        ShowInfo("Datos de navegación borrados.");
    }

    static async Task ClearAsync(CoreWebView2Profile p)
    {
        await p.ClearBrowsingDataAsync(CoreWebView2BrowsingDataKinds.AllSite | CoreWebView2BrowsingDataKinds.DiskCache
            | CoreWebView2BrowsingDataKinds.BrowsingHistory | CoreWebView2BrowsingDataKinds.DownloadHistory);
        Store.ClearHistory();
        Apps.Clear();
    }

    async Task ClearAndCloseAsync()
    {
        Hide();
        try { await ClearAsync(Profile!).WaitAsync(TimeSpan.FromSeconds(20)); }
        catch (Exception ex) when (ex is COMException or TimeoutException or InvalidOperationException) { } // se cierra igualmente
        _cleared = true;
        Quit();
    }

    Action? _infoOther;
    void ShowInfo(string text, string? action = null, Action? run = null, string? other = null, Action? runOther = null)
    {
        InfoText.Text = text;
        _infoAction = run;
        _offering = false;
        (InfoNo.Content, _infoOther) = (other, runOther);
        InfoNo.Visibility = other is null ? Visibility.Collapsed : Visibility.Visible;
        InfoAct.Content = action;
        InfoAct.Visibility = action is null ? Visibility.Collapsed : Visibility.Visible;
        if (Info.Visibility != Visibility.Visible) Motion.Enter(Info, -14);
        Info.Visibility = Visibility.Visible;
    }
    void InfoClose_Click(object s, RoutedEventArgs e) => Info.Visibility = Visibility.Collapsed;
    void InfoAct_Click(object s, RoutedEventArgs e) { Info.Visibility = Visibility.Collapsed; _infoAction?.Invoke(); }

    void InfoNo_Click(object s, RoutedEventArgs e) { Info.Visibility = Visibility.Collapsed; _infoOther?.Invoke(); }

    void ClosePopups() => KeyPop.IsOpen = DarkPop.IsOpen = AdsPop.IsOpen = MenuPop.IsOpen = SuggestPop.IsOpen = false;

    // ───────── Páginas propias ─────────

    void ServeInternal(CoreWebView2WebResourceRequestedEventArgs e)
    {
        var name = new Uri(e.Request.Uri).AbsolutePath.TrimStart('/');
        if (name == "fondo.jpg" || name.StartsWith("icono/"))
        {
            // Solo las páginas propias: una web no debe poder saber qué imagen tienes puesta ni qué webs usas.
            var own = e.Request.Headers.Contains("Referer") && e.Request.Headers.GetHeader("Referer").StartsWith(Internal);
            var data = !own ? null : name != "fondo.jpg" ? Apps.Icon(Uri.UnescapeDataString(name[6..])) : File.Exists(Wallpaper.FilePath) ? File.ReadAllBytes(Wallpaper.FilePath) : null;
            e.Response = data is null ? _env!.CreateWebResourceResponse(null, 404, "Not Found", "")
                : _env!.CreateWebResourceResponse(new MemoryStream(data), 200, "OK", $"Content-Type: {Apps.TypeOf(data) ?? "image/jpeg"}\r\nCache-Control: private, max-age=31536000\r\nCross-Origin-Resource-Policy: same-origin\r\nX-Content-Type-Options: nosniff");
            return;
        }
        if (!_pages.TryGetValue(name, out var html))
            using (var r = GetType().Assembly.GetManifestResourceStream(name)) _pages[name] = html = r is null || !name.EndsWith(".html") ? null : new StreamReader(r).ReadToEnd();
        if (html is null) { e.Response = _env!.CreateWebResourceResponse(null, 404, "Not Found", ""); return; }
        // Con los colores ya dentro, la página no parpadea al abrirse.
        var body = new MemoryStream(Encoding.UTF8.GetBytes(name == "inicio.html" ? Fill(html).Replace("/*WIDGETS*/", WidgetsJs).Replace("/*INICIO*/0", JsonSerializer.Serialize(StartData())) : Fill(html)));
        e.Response = _env!.CreateWebResourceResponse(body, 200, "OK", "Content-Type: text/html; charset=utf-8\r\nX-Frame-Options: DENY\r\nCache-Control: no-store");
    }
    readonly Dictionary<string, string?> _pages = [];
    static readonly string BaseCss = Asset("base.css"), WallCss = Asset("fondos.css"), WidgetsJs = Asset("widgets.js");
    static string Fill(string html) => html.Replace("/*BASE*/", BaseCss).Replace("/*FONDOS*/", WallCss).Replace("/*TEMA*/", Themes.Css);

    static object StartData() => new
    {
        fondo = Wallpaper.Data, reloj = Store.S.ShowClock, accesos = Store.S.ShowApps, webs = Store.S.ShowApps ? Apps.Data : Array.Empty<object>(), widgets = Store.S.Widgets,
        fondos = Wallpaper.All.Select(x => new { x.Id, x.Name }), mac = false,
    };
    void TellStart() => Tell(StartUrl, StartData());

    async Task OnAppOrderAsync(CoreWebView2 c, JsonElement m)
    {
        Apps.Order(m);
        TellStart();
        ShowSettings();
        if (m.GetProperty("op").GetString() == "poner" && await Apps.FetchAsync(c, m.GetProperty("url").GetString()!)) TellStart();
    }

    void TellMemory() => Tell(Internal, new { memoria = new { mb = Memory.UsedMb(_env!.GetProcessInfos().Select(p => p.ProcessId)), total = Memory.TotalMb, pest = _tabs.Count, duermen = _tabs.Count(t => t.View is null || t.View.CoreWebView2 is { IsSuspended: true }) } });

    void OnInternalMessage(Tab t, CoreWebView2 c, string json)
    {
        using var d = JsonDocument.Parse(json);
        switch (d.RootElement.GetProperty("t").GetString())
        {
            case "datos":
                if (c.Source.StartsWith(HistoryUrl)) c.PostWebMessageAsJson(JsonSerializer.Serialize(Store.History.Take(1000)));
                break;
            case "acceso": _ = OnAppOrderAsync(c, d.RootElement.Clone()); break;
            case "widgets":
                var text = d.RootElement.GetProperty("v").GetString() ?? "[]";
                if (text.Length > 200_000) break;
                Store.S.Widgets = text;
                Store.SaveSettings();
                foreach (var x in _tabs.Where(x => x != t && x.Url.StartsWith(StartUrl)).ToList())
                    try { if (x.View?.CoreWebView2 is { IsSuspended: false } o) o.PostWebMessageAsJson(JsonSerializer.Serialize(StartData())); }
                    catch (Exception ex) when (ex is COMException or InvalidOperationException) { } // cerrada entretanto
                break;
            case "fondo": Store.S.Wallpaper = d.RootElement.GetProperty("v").GetString() ?? "hogar"; ApplyWallpaper(); break;
            case "memoria": TellMemory(); break;
            case "ajustes": Dispatcher.BeginInvoke(async () => await OpenAsync(SettingsUrl + "#inicio")); break;
            case "ext":
                if (c.Source.StartsWith(ExtUrl)) _ = OnExtensionOrderAsync(d.RootElement.Clone());
                break;
            case "priv":
                if (c.Source.StartsWith(SettingsUrl)) _ = OnSettingsOrderAsync(d.RootElement.Clone());
                break;
            case "buscar":
                if (t == _cur) Go(d.RootElement.GetProperty("q").GetString() ?? "");
                break;
        }
    }

    async Task OnSettingsOrderAsync(JsonElement m)
    {
        if (m.TryGetProperty("op", out var op))
            switch (op.GetString())
            {
                case "tema": Store.S.Theme = m.GetProperty("v").GetString() ?? ""; Store.S.ThemeDaily = false; ApplyTheme(); return;
                case "fondo": Store.S.Wallpaper = m.GetProperty("v").GetString() ?? "hogar"; ApplyWallpaper(); return;
                case "oscuro": Store.S.WallpaperDim = Math.Clamp(m.GetProperty("v").GetInt32(), 0, 85); ApplyWallpaper(); return;
                case "liso":
                    if (Themes.Parse(m.GetProperty("v").GetString() ?? "") is null) return;
                    (Store.S.WallColor, Store.S.Wallpaper) = (m.GetProperty("v").GetString()!, "liso");
                    ApplyWallpaper();
                    return;
                case "tono": Store.S.Tone = m.GetProperty("v").GetString() ?? ""; ApplyTheme(); await ApplyDarkAsync(); return;
                case "luz": Store.S.Glow = Math.Clamp(m.GetProperty("v").GetInt32(), 0, 100); await RefreshGlowAsync(); return;
                case "entrar" or "salir" or "borrarcuenta" or "sincronizar": await OnAccountOrderAsync(op.GetString()!, m); return;
                case "memoria": TellMemory(); return;
                case { } x when x.EndsWith("clave") || x.EndsWith("claves"): await OnKeyOrderAsync(x, m); return;
                case "listas": Update_Click(this, new RoutedEventArgs()); return;
                case "limpiar": _ = Dispatcher.BeginInvoke(() => Clear_Click(this, new RoutedEventArgs())); return;
                case "recuperar": Store.S.AppsHidden.Clear(); Store.SaveSettings(); TellStart(); break;
                case "sitio":
                    var ads = m.GetProperty("l").GetString() == "AdsAllowed";
                    (ads ? Store.S.AdsAllowed : Store.S.DarkOff).Remove(m.GetProperty("v").GetString()!);
                    if (ads) await ApplyAdsAsync(false); else await ApplyDarkAsync();
                    break;
                case "abrir":
                    if (m.GetProperty("v").GetString() switch { "historial" => HistoryUrl, "extensiones" => ExtUrl, "drm" => DrmUrl, "inicio" => StartUrl, "codigo" => "https://github.com/Exvilh/zarpa", _ => null } is { } u) await OpenAsync(u);
                    return;
                case "imagen":
                    await System.Windows.Threading.Dispatcher.Yield(); // un cuadro abierto dentro de un aviso del motor congela las páginas
                    var f = new Microsoft.Win32.OpenFileDialog { Title = "Elige una imagen", Filter = "Imágenes|*.jpg;*.jpeg;*.png;*.webp;*.bmp;*.gif;*.tif;*.tiff;*.heic;*.avif" };
                    if (f.ShowDialog(this) == true)
                        try { await Task.Run(() => Wallpaper.Use(f.FileName)); Store.S.Wallpaper = "propio"; }
                        catch (Exception ex) when (ex is NotSupportedException or IOException or FileFormatException or COMException or ArgumentException or UnauthorizedAccessException) { ShowInfo("Esa imagen no se puede abrir. Prueba con un .jpg o un .png."); }
                    ApplyWallpaper();
                    return;
                case "actualizar": await UpdateAppAsync(); return;
                case "reiniciar": Restart(); return;
                case "dns":
                    Store.S.DnsProvider = m.GetProperty("v").GetString() == "quad9" ? "quad9" : "cloudflare";
                    Store.SaveSettings();
                    ShowInfo("El cambio se aplica al volver a abrir Zarpa.", "Reiniciar", Restart);
                    return;
            }
        if (m.TryGetProperty("k", out var k))
        {
            var on = m.GetProperty("on").GetBoolean();
            var restart = false;
            switch (k.GetString())
            {
                case "ThemeDaily": Store.S.ThemeDaily = on; ApplyTheme(); return;
                case "Motion": Store.S.Motion = on; Motion.Apply(); ApplyTheme(); return;
                case "ToneWebs": Store.S.ToneWebs = on; await ApplyDarkAsync(); break;
                case "ShowClock": Store.S.ShowClock = on; TellStart(); break;
                case "ShowApps": Store.S.ShowApps = on; TellStart(); break;
                case "ShowUsed": Store.S.ShowUsed = on; TellStart(); break;
                case "DarkOn": Store.S.DarkOn = on; await ApplyDarkAsync(); break;
                case "GlowByHour": Store.S.GlowByHour = on; await RefreshGlowAsync(); break;
                case "AdsBlocked": Store.S.AdsBlocked = on; await ApplyAdsAsync(false); break;
                case "UpdateNotice": Store.S.UpdateNotice = on; break;
                case "KeepKeys": Store.S.KeepKeys = on; break;
                case "ClearOnExit": Store.S.ClearOnExit = on; break;
                case "SafeBrowsing": Store.S.SafeBrowsing = on; restart = true; break;
                case "BlockThirdParty": Store.S.BlockThirdParty = on; restart = true; break;
                case "SecureDns": Store.S.SecureDns = on; restart = true; break;
                case "SaveMemory": Store.S.SaveMemory = on; restart = true; break;
                case "HidePrint":
                    Store.S.HidePrint = on;
                    if (Profile is { } p)
                        try { await Shield.ApplyAsync(p); ShowInfo("Recarga las páginas abiertas para notar el cambio."); }
                        catch (Exception ex) { ShowInfo("No se pudo aplicar el cambio: " + ex.Message); }
                    break;
                default: return;
            }
            Store.SaveSettings();
            if (restart) ShowInfo("El cambio se aplica al volver a abrir Zarpa.", "Reiniciar", Restart);
        }
        ShowSettings();
    }

    /// Pone al día la página de ajustes en todas las pestañas donde se esté viendo.
    void ShowSettings()
    {
        var s = Store.S;
        Tell(SettingsUrl, new
        {
            s.SafeBrowsing, s.BlockThirdParty, s.SecureDns, s.HidePrint, s.KeepKeys, s.ClearOnExit, s.ThemeDaily, s.UpdateNotice, s.ToneWebs, s.Motion, s.ShowClock, s.ShowApps, s.ShowUsed, s.DarkOn, s.GlowByHour, s.AdsBlocked, s.DarkOff, s.AdsAllowed, s.Glow, Hidden = s.AppsHidden.Count,
            Tone = Themes.Tone.Id, Tones = Themes.Tones.Select(t => new { t.Id, t.Name, Css = Themes.Preview(t) }), SaveMemory = Memory.Saving, Dns = s.DnsProvider,
            Theme = Themes.Current.Id, Color = Themes.Current.A, Themes = Themes.All.Select(t => new { t.Id, t.Name, t.A, t.B }),
            Wall = Wallpaper.Data, Walls = Wallpaper.All.Select(x => new { x.Id, x.Name }),
            Cuenta = !Account.Ready ? null : new { user = Account.User, texto = _accountText != "" ? _accountText : Account.Problem, mal = _accountText != "", ocupado = _accountBusy, hace = Account.LastSync == default ? -1 : (int)(DateTime.Now - Account.LastSync).TotalMinutes },
            Version = Updater.Current.ToString(), Update = _updateText, State = _updateState,
            Lists = Shield.ListsDate.ToLocalTime().ToString("d 'de' MMMM 'de' yyyy", new System.Globalization.CultureInfo("es")),
        });
    }

    void Tell(string page, object data)
    {
        var json = JsonSerializer.Serialize(data);
        foreach (var t in _tabs.Where(t => t.Url.StartsWith(page)).ToList())
            try { if (t.View?.CoreWebView2 is { IsSuspended: false } c) c.PostWebMessageAsJson(json); }
            catch (Exception ex) when (ex is COMException or InvalidOperationException) { } // página cerrada entretanto
    }

    void ApplyTheme()
    {
        Themes.Apply();
        Ask.DarkTitle(this);
        Store.SaveSettings();
        Tell(Internal, new { tema = Themes.Css });
        foreach (var t in _tabs) if (t.View?.CoreWebView2 != null && t.Url.StartsWith(Internal)) t.View.DefaultBackgroundColor = Of(Themes.Page);
        ShowSettings();
    }

    void ApplyWallpaper()
    {
        Store.SaveSettings();
        TellStart();
        ShowSettings();
    }

    DateTime _themeDay = DateTime.Today;
    void DailyTheme() { if (Store.S.ThemeDaily && _themeDay != DateTime.Today) { _themeDay = DateTime.Today; ApplyTheme(); } }

    async Task OnExtensionOrderAsync(JsonElement m)
    {
        if (_ext is not { } x) return;
        var id = m.TryGetProperty("id", out var i) ? i.GetString() ?? "" : "";
        try
        {
            switch (m.GetProperty("op").GetString())
            {
                case "tienda": await OpenAsync(Extensions.StoreHome + "category/extensions"); return;
                case "actualizar": ShowInfo("Buscando versiones nuevas…"); await UpdateExtensionsAsync(true); break;
                case "archivo":
                    var f = new Microsoft.Win32.OpenFileDialog { Title = "Elige la extensión", Filter = "Extensiones (*.zip, *.crx)|*.zip;*.crx" };
                    if (f.ShowDialog(this) == true) await AddExtensionAsync(x, await Task.Run(() => Extensions.Inspect(f.FileName)));
                    break;
                case "carpeta":
                    var g = new Microsoft.Win32.OpenFolderDialog { Title = "Elige la carpeta de la extensión" };
                    if (g.ShowDialog(this) == true) await AddExtensionAsync(x, await Task.Run(() => Extensions.Inspect(g.FolderName)));
                    break;
                case "activar":
                    await x.EnableAsync(id, m.GetProperty("on").GetBoolean());
                    ShowInfo("Recarga las páginas abiertas para notar el cambio.");
                    break;
                case "quitar":
                    if (Ask.Confirm(this, "Quitar extensión", "Se quitará la extensión y se borrarán sus ajustes.", "Quitar"))
                        await x.RemoveAsync(id);
                    break;
                case "abrir": if (x.PageOf(id, false) is { } p) await OpenAsync(p); return;
                case "ajustes": if (x.PageOf(id, true) is { } o) await OpenAsync(o); return;
            }
        }
        catch (Exception ex) { ShowInfo("No se pudo completar: " + ex.Message + "."); }
        await ShowExtensionsAsync();
    }

    /// Refresca la lista en todas las pestañas donde se esté viendo.
    async Task ShowExtensionsAsync()
    {
        if (_ext is not { } x) return;
        foreach (var t in _tabs.Where(t => t.Url.StartsWith(ExtUrl)).ToList())
            try { if (t.View?.CoreWebView2 is { IsSuspended: false } c) c.PostWebMessageAsJson(JsonSerializer.Serialize(await x.ListAsync())); }
            catch (Exception ex) when (ex is COMException or InvalidOperationException) { } // página cerrada entretanto
    }

    async Task<bool> AddExtensionAsync(Extensions x, Candidate c)
    {
        var can = c.Can.Count == 0 ? "No pide permisos especiales." : "Podrá:\n\n" + string.Join("\n", c.Can.Select(p => "•  " + p));
        var text = $"{c.Name} {c.Version}\n\n{can}\n\n{(c.Replaces ? "Sustituirá a la versión que ya tienes. " : "")}Instálala solo si confías en su autor.";
        if (!Ask.Confirm(this, "¿Añadir esta extensión?", text, "Añadir")) { Extensions.Discard(); return false; }
        await x.AddAsync(c);
        ShowInfo($"«{c.Name}» añadida. Recarga las páginas abiertas para que actúe en ellas.");
        return true;
    }

    // ───────── Ventana y teclado ─────────

    void SetChrome() => WindowChrome.SetWindowChrome(this, new WindowChrome
    {
        CaptionHeight = 40, CornerRadius = new(0), GlassFrameThickness = new(0, 0, 0, 1), ResizeBorderThickness = new(5), UseAeroCaptionButtons = false,
    });

    void FitFrame()
    {
        MaxBtn.Content = WindowState == WindowState.Maximized ? "\uE923" : "\uE922";
        // Maximizada, Windows saca el borde fuera de la pantalla; en ventana dejamos 4 px para poder redimensionar.
        Root.Margin = _full ? new(0) : WindowState == WindowState.Maximized ? new(8) : new(4, 0, 4, 4);
    }

    void SetFullScreen(bool on)
    {
        if (on == _full) return;
        _full = on;
        var v = on ? Visibility.Collapsed : Visibility.Visible;
        Strip.Visibility = Bar.Visibility = v;
        if (on) { Info.Visibility = Visibility.Collapsed; ClosePopups(); }
        RefreshFavorites();
        if (on)
        {
            _wasMax = WindowState == WindowState.Maximized;
            WindowChrome.SetWindowChrome(this, null);
            WindowState = WindowState.Normal; // si no, Windows deja visible la barra de tareas
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            WindowState = WindowState.Maximized;
        }
        else
        {
            WindowState = WindowState.Normal;
            WindowStyle = WindowStyle.SingleBorderWindow;
            ResizeMode = ResizeMode.CanResize;
            SetChrome();
            if (_wasMax) WindowState = WindowState.Maximized;
        }
        FitFrame();
    }

    void Min_Click(object s, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    void Max_Click(object s, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    void Close_Click(object s, RoutedEventArgs e) => Quit();

    async void OnKeys(object s, KeyEventArgs e)
    {
        if (_env == null) return;
        var m = Keyboard.Modifiers;
        var k = e.Key == Key.System ? e.SystemKey : e.Key;
        Func<Task>? run = null;
        if (m == ModifierKeys.Control)
        {
            if (k is Key.T) run = () => OpenAsync(StartUrl);
            else if (k is Key.W or Key.F4) run = () => _cur is null ? Task.CompletedTask : CloseAsync(_cur);
            else if (k is Key.L) run = Do(FocusAddress);
            else if (k is Key.D) run = Do(() => Star_Click(null, null));
            else if (k is Key.H) run = Do(() => History_Click(null, null));
            else if (k is Key.J) run = Do(() => Downloads_Click(null, null));
            else if (k is Key.R) run = Do(() => Core?.Reload());
            else if (k is Key.Tab) run = () => Step(1);
            else if (k is >= Key.D1 and <= Key.D9)
            {
                var i = k == Key.D9 ? _tabs.Count - 1 : k - Key.D1;
                if (i < _tabs.Count) run = () => SelectAsync(_tabs[i]);
            }
        }
        else if (m == (ModifierKeys.Control | ModifierKeys.Shift))
        {
            if (k is Key.T) run = Do(() => Reopen_Click(null, null));
            else if (k is Key.L) run = FillFirstKeyAsync;
            else if (k is Key.Tab) run = () => Step(-1);
        }
        else if (m == ModifierKeys.Alt)
        {
            if (k is Key.Left) run = Do(() => { if (Core?.CanGoBack == true) Core.GoBack(); });
            else if (k is Key.Right) run = Do(() => { if (Core?.CanGoForward == true) Core.GoForward(); });
            else if (k is Key.D) run = Do(FocusAddress);
        }
        else if (m == ModifierKeys.None)
        {
            if (k is Key.F5) run = Do(() => Core?.Reload());
            else if (k is Key.F6) run = Do(FocusAddress);
            else if (k is Key.F11) run = Do(() => SetFullScreen(!_full));
        }
        if (run is null) return;
        e.Handled = true;
        await run();
    }

    static Func<Task> Do(Action a) => () => { a(); return Task.CompletedTask; };
    Task Step(int by) => _cur is null || _tabs.Count < 2 ? Task.CompletedTask : SelectAsync(_tabs[(_tabs.IndexOf(_cur) + by + _tabs.Count) % _tabs.Count]);
}
