using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;

namespace Zarpa;

/// Contraseñas: el desplegable bajo los campos, la pregunta de guardar y las órdenes de Ajustes.
public partial class MainWindow
{
    static readonly string KeysSource = Asset("claves.js");
    static readonly string KeysJs = KeysSource.Replace("/*ENVIA*/null", "(p => m => p(m))(chrome.webview.postMessage.bind(chrome.webview))");
    static string KeysOrder(object o) => KeysSource.Replace("/*ORDEN*/null", JsonSerializer.Serialize(o));
    const string PassUrl = SettingsUrl + "#/claves";

    Tab? _keyTab; string _keySite = ""; int _keyMax;
    DateTime _keyQuiet; // recién rellenado: los avisos que provoca eso no cuentan
    readonly DispatcherTimer _keyOut = new() { Interval = TimeSpan.FromMilliseconds(160) };

    /// Lo que cuenta una web. Solo se le cree su origen, que lo dice el motor: el resto son datos suyos.
    void OnKeyMessage(Tab t, CoreWebView2 c, string source, JsonElement m)
    {
        if (!Store.S.KeepKeys || Keys.SiteOf(source) is not { } site) return;
        string Str(string k) => m.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: <= 500 } s ? s : "";
        double Num(string k) => m.TryGetProperty(k, out var v) && v.TryGetDouble(out var d) && double.IsFinite(d) ? d : 0;
        switch (Str("op"))
        {
            case "foco":
                if (t != _cur || DateTime.UtcNow < _keyQuiet || t.View is null) return;
                _keyMax = (int)Math.Clamp(Num("max"), 0, 1000);
                ShowKeys(t, site, Str("tipo"), new Rect(Num("x"), Num("y"), Math.Max(0, Num("w")), Math.Max(0, Num("h"))));
                break;
            case "fuera": if (KeyPop.IsOpen) { _keyOut.Stop(); _keyOut.Start(); } break;
            case "usuario": if (Str("usuario") is { Length: > 0 } u) t.Who = (site, u, DateTime.UtcNow); break;
            case "envio":
                if (Str("valor") is not { Length: > 0 } pass) return;
                var user = Str("usuario");
                if (user == "" && t.Who is { } w && w.Site == site && DateTime.UtcNow - w.When < TimeSpan.FromMinutes(10)) user = w.User; // la web pidió el nombre en la página anterior
                t.Entering = new(site, user, pass, DateTime.UtcNow);
                break;
            case "dentro": OfferKey(t); break;
        }
    }

    /// En esa primera página el motor pierde los mensajes de la web, así que se le van preguntando: cada respuesta espera a que haya algo que contar.
    async Task ListenPopupAsync(Tab t, CoreWebView2 c, string source)
    {
        var js = OwnPopup + "const cola=[];let avisa=()=>{};\n" + KeysSource.Replace("/*ENVIA*/null", "m=>{cola.push(m);avisa()}") + ";\nreturn async()=>{if(!cola.length)await new Promise(r=>avisa=r);return JSON.stringify(cola.splice(0))}})()";
        try
        {
            using var f = JsonDocument.Parse(await c.CallDevToolsProtocolMethodAsync("Runtime.evaluate", JsonSerializer.Serialize(new { expression = js })));
            if (!f.RootElement.GetProperty("result").TryGetProperty("objectId", out var id)) return;
            var next = JsonSerializer.Serialize(new { objectId = id.GetString(), functionDeclaration = "function(){return this()}", awaitPromise = true, returnByValue = true });
            while (t.View?.CoreWebView2 == c)
            {
                using var r = JsonDocument.Parse(await c.CallDevToolsProtocolMethodAsync("Runtime.callFunctionOn", next));
                if (!r.RootElement.GetProperty("result").TryGetProperty("value", out var v) || v.GetString() is not { Length: < 20000 } text) return;
                using var all = JsonDocument.Parse(text);
                foreach (var m in all.RootElement.EnumerateArray()) OnKeyMessage(t, c, source, m);
            }
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException or ArgumentException or JsonException) { } // ha pasado a otra página, donde ya funciona lo normal, o se ha cerrado
    }

    void ShowKeys(Tab t, string site, string kind, Rect r)
    {
        _keyOut.Stop();
        var have = Keys.For(site);
        if (have.Count == 0 && kind != "nueva") { KeyPop.IsOpen = false; return; }
        (_keyTab, _keySite) = (t, site);
        KeyList.Children.Clear();
        if (kind == "nueva") Row("Usar una contraseña segura", "Zarpa la inventa y la recuerda por ti", () => _ = InventKeyAsync());
        foreach (var l in have.Take(6)) Row(l.User == "" ? "Sin nombre de usuario" : l.User, "••••••••", () => _ = FillKeyAsync(t, l));
        KeyList.Children.Add(new Border { Height = 1, Background = (Brush)FindResource("Line"), Margin = new(4, 4, 4, 4) });
        Row("Contraseñas guardadas", null, () => _ = OpenAsync(PassUrl));

        var z = t.View!.ZoomFactor;
        KeyPop.PlacementTarget = t.View;
        KeyPop.HorizontalOffset = Math.Clamp(r.X * z, 0, Math.Max(0, t.View.ActualWidth - 260));
        KeyPop.VerticalOffset = Math.Clamp((r.Y + r.Height) * z + 4, 0, t.View.ActualHeight);
        KeyBox.Width = Math.Clamp(r.Width * z, 260, 420);
        var was = KeyPop.IsOpen;
        KeyPop.IsOpen = true;
        if (!was) Motion.Enter(KeyBox, -6);

        void Row(string title, string? under, Action run)
        {
            var text = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis };
            text.Inlines.Add(new Run(title));
            if (under != null) { text.Inlines.Add(new LineBreak()); text.Inlines.Add(new Run(under) { Foreground = (Brush)FindResource("Dim"), FontSize = 12 }); }
            var b = new Button { Style = (Style)FindResource("Flat"), Height = under is null ? 34 : 46, Padding = new(12, 0, 12, 0), HorizontalContentAlignment = HorizontalAlignment.Left, Focusable = false, Content = text };
            System.Windows.Automation.AutomationProperties.SetName(b, title);
            b.Click += (_, _) => { KeyPop.IsOpen = false; run(); };
            KeyList.Children.Add(b);
        }
    }

    async Task<bool> OrderKeyAsync(Tab t, object order)
    {
        if (t.View?.CoreWebView2 is not { } c) return false;
        try { return await c.ExecuteScriptAsync(KeysOrder(order)) == "true"; }
        catch (Exception ex) when (ex is COMException or InvalidOperationException) { return false; } // cerrada entretanto
    }

    async Task FillKeyAsync(Tab t, Login l)
    {
        // El origen va dentro de la orden y se comprueba en la propia página: si ha cambiado entre medias, no se escribe nada.
        if (Keys.SiteOf(t.View?.CoreWebView2?.Source) is not { } now || Keys.For(now).All(x => x != l)) return;
        _keyQuiet = DateTime.UtcNow.AddMilliseconds(700);
        t.View!.Focus();
        if (await OrderKeyAsync(t, new { op = "rellena", origen = now, usuario = l.User, clave = l.Pass })) Keys.Touch(l);
        t.Who = (now, l.User, DateTime.UtcNow);
    }

    async Task InventKeyAsync()
    {
        if (_keyTab is not { View: { } v } t || Keys.SiteOf(v.CoreWebView2?.Source) is not { } now || now != _keySite) return;
        var pass = Keys.Invent(_keyMax);
        _keyQuiet = DateTime.UtcNow.AddMilliseconds(700);
        v.Focus();
        if (await OrderKeyAsync(t, new { op = "rellena", origen = now, clave = pass, nueva = true }))
            t.Entering = new(now, t.Who is { } w && w.Site == now ? w.User : "", pass, DateTime.UtcNow); // por si la web envía el formulario sin que se note
    }

    /// Ctrl+Mayús+L: rellena la última que se usó en esta web.
    async Task FillFirstKeyAsync()
    {
        if (_cur is not { } t || Keys.SiteOf(t.View?.CoreWebView2?.Source) is not { } site) return;
        if (Keys.For(site).FirstOrDefault() is { } l) await FillKeyAsync(t, l); else ShowInfo("No hay ninguna contraseña guardada para esta web.");
    }

    /// Tras enviar un formulario se carga otra página. Si en ella ya no se pide la contraseña, es que ha valido.
    async Task AfterEnteringAsync(Tab t)
    {
        if (t.Entering is not { } p) return;
        await Task.Delay(900);
        if (t.Entering != p) return;
        if (DateTime.UtcNow - p.Used > TimeSpan.FromMinutes(5)) { t.Entering = null; return; }
        if (!await OrderKeyAsync(t, new { op = "mira" })) OfferKey(t);
    }

    void OfferKey(Tab t)
    {
        if (t.Entering is not { } p) return;
        t.Entering = null;
        if (Keys.IsNever(p.Site)) return;
        var same = Keys.Find(p.Site, p.User);
        if (same?.Pass == p.Pass) { Keys.Touch(same); return; }
        if (p.User == "" && Keys.For(p.Site).Any(l => l.Pass == p.Pass)) return;
        var who = p.User == "" ? "" : $" de {p.User}";
        if (same != null) ShowInfo($"¿Cambiar la contraseña guardada{who} en {Keys.Name(p.Site)}?", "Cambiar", () => Keep(p));
        else ShowInfo($"¿Guardar la contraseña{who} en {Keys.Name(p.Site)}?", "Guardar", () => Keep(p), "Nunca en esta web", () => { Keys.SetNever(p.Site, true); ShowKeyList(); });
        void Keep(Login l) { Keys.Set(l.Site, l.User, l.Pass); ShowKeyList(); }
    }

    // ── Ajustes ──

    void ShowKeyList() => Tell(SettingsUrl, new { claves = new { lista = Keys.All.OrderBy(l => Keys.Name(l.Site)).ThenBy(l => l.User).Select(l => new { s = l.Site, n = Keys.Name(l.Site), u = l.User }), nunca = Keys.Never.Select(n => new { s = n, n = Keys.Name(n) }), antiguas = Store.S.OldKeys == true } });

    DateTime _keyTrust; // confirmada la identidad, vale unos minutos
    async Task<bool> ItIsYouAsync(string why)
    {
        if (DateTime.UtcNow < _keyTrust) return true;
        if (!await Hello.ConfirmAsync(new WindowInteropHelper(this).Handle, why)) return false;
        _keyTrust = DateTime.UtcNow.AddMinutes(2);
        return true;
    }

    async Task OnKeyOrderAsync(string op, JsonElement m)
    {
        string Str(string k) => m.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
        await Dispatcher.Yield(); // un cuadro abierto dentro de un aviso del motor congela las páginas
        var l = Keys.All.FirstOrDefault(x => x.Site == Str("v") && x.User == Str("u"));
        switch (op)
        {
            case "claves": break;
            case "verclave":
                if (l != null && await ItIsYouAsync("Para ver tus contraseñas")) Tell(SettingsUrl, new { clave = new { s = l.Site, u = l.User, p = l.Pass } });
                return;
            case "copiaclave":
                if (l != null && await ItIsYouAsync("Para copiar tus contraseñas")) CopySecret(l.Pass);
                return;
            case "quitaclave": Keys.Remove(Str("v"), Str("u")); break;
            case "nuncaclave": Keys.SetNever(Str("v"), false); break;
            case "antiguasclaves":
                if (Profile is { } p) await p.ClearBrowsingDataAsync(CoreWebView2BrowsingDataKinds.PasswordAutosave);
                Store.S.OldKeys = false; Store.SaveSettings();
                ShowInfo("Contraseñas antiguas borradas.");
                break;
            case "importaclaves":
                var f = new Microsoft.Win32.OpenFileDialog { Title = "Elige el archivo de contraseñas", Filter = "Contraseñas exportadas (*.csv)|*.csv" };
                if (f.ShowDialog(this) != true) return;
                try
                {
                    var (read, fresh) = new FileInfo(f.FileName).Length > 20_000_000 ? (0, 0) : Keys.Import(await File.ReadAllTextAsync(f.FileName));
                    ShowInfo(read == 0 ? "Ese archivo no tiene contraseñas que Zarpa sepa leer. Vale el .csv que exportan Chrome, Edge, Firefox y Safari."
                        : $"{(fresh == 1 ? "Una contraseña añadida" : fresh + " contraseñas añadidas")} de {read}. Borra el archivo .csv: cualquiera que lo abra puede leerlas.");
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { ShowInfo("No se pudo leer el archivo: " + ex.Message); }
                break;
            case "exportaclaves":
                if (Keys.All.Count == 0 || !await ItIsYouAsync("Para exportar tus contraseñas")) return;
                if (!Ask.Confirm(this, "Exportar contraseñas", "El archivo no va cifrado: cualquiera que lo abra podrá leer todas tus contraseñas. Bórralo en cuanto lo hayas usado.", "Exportar")) return;
                var g = new Microsoft.Win32.SaveFileDialog { Title = "Guardar contraseñas", FileName = "contraseñas de Zarpa.csv", Filter = "CSV|*.csv" };
                if (g.ShowDialog(this) != true) return;
                try { await File.WriteAllTextAsync(g.FileName, Keys.Export()); ShowInfo("Contraseñas exportadas. Borra el archivo cuando no lo necesites."); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { ShowInfo("No se pudo guardar el archivo: " + ex.Message); }
                return;
        }
        ShowKeyList();
    }

    /// Al portapapeles, sin que quede en el historial de Windows ni suba a la nube, y solo durante un minuto.
    void CopySecret(string s)
    {
        var d = new DataObject();
        d.SetText(s);
        d.SetData("ExcludeClipboardContentFromMonitorProcessing", new MemoryStream(4));
        d.SetData("CanIncludeInClipboardHistory", new MemoryStream(new byte[4]));
        d.SetData("CanUploadToCloudClipboard", new MemoryStream(new byte[4]));
        try { Clipboard.SetDataObject(d, true); } catch (COMException) { ShowInfo("Otro programa está usando el portapapeles. Prueba otra vez."); return; }
        ShowInfo("Contraseña copiada. Se borra del portapapeles en un minuto.");
        var t = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
        t.Tick += (_, _) => { t.Stop(); try { if (Clipboard.ContainsText() && Clipboard.GetText() == s) Clipboard.Clear(); } catch (COMException) { } };
        t.Start();
    }
}
