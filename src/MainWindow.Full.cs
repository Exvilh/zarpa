using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Web.WebView2.Core;

namespace Zarpa;

/// Pantalla completa. La ventana no cambia de estado: se le quita el marco y se estira hasta tapar la pantalla, de una vez.
/// Restaurarla y volverla a maximizar enseñaría entre medias una ventana pequeña sobre el escritorio.
public partial class MainWindow
{
    [StructLayout(LayoutKind.Sequential)] record struct Box(int L, int T, int R, int B);
    [StructLayout(LayoutKind.Sequential)] struct Screen { public int Size; public Box All, Work; public uint Flags; }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] static extern int GetStyle(nint h, int i);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")] static extern int SetStyle(nint h, int i, int v);
    [DllImport("user32.dll")] static extern bool GetWindowRect(nint h, out Box r);
    [DllImport("user32.dll")] static extern bool SetWindowPos(nint h, nint after, int x, int y, int w, int t, uint flags);
    [DllImport("user32.dll")] static extern nint MonitorFromWindow(nint h, uint flags);
    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")] static extern bool GetMonitorInfo(nint m, ref Screen s);

    const int Frame = 0x00C00000 | 0x00040000; // WS_CAPTION | WS_THICKFRAME

    bool _full, _f11;  // _f11: la ha pedido la persona, no un vídeo
    bool _backMax;
    Box _back, _backWork; // dónde estaba la ventana

    nint Handle => new WindowInteropHelper(this).Handle;
    Screen ScreenOf(nint h) { var s = new Screen { Size = Marshal.SizeOf<Screen>() }; GetMonitorInfo(MonitorFromWindow(h, 2), ref s); return s; }
    static bool Filling(Tab? t) { try { return t?.View?.CoreWebView2?.ContainsFullScreenElement == true; } catch (Exception ex) when (ex is COMException or InvalidOperationException) { return false; } }

    /// Un vídeo que ocupa la pantalla deja de ocuparla cuando se pasa a otra pestaña.
    static void Unfill(Tab? t)
    {
        if (Filling(t)) _ = RunQuietAsync(t!.View!.CoreWebView2);
        static async Task RunQuietAsync(CoreWebView2 c) { try { await c.ExecuteScriptAsync("document.exitFullscreen().catch(()=>0)"); } catch (Exception ex) when (ex is COMException or InvalidOperationException) { } }
    }

    void ToggleFull()
    {
        _f11 = !_full;
        Unfill(_cur);
        SetFullScreen(_f11);
    }

    void RefreshFull() => SetFullScreen(_f11 || Filling(_cur));

    void SetFullScreen(bool on)
    {
        if (on == _full) return;
        _full = on;
        var h = Handle;
        if (on)
        {
            _backMax = WindowState == WindowState.Maximized;
            GetWindowRect(h, out _back);
            _backWork = ScreenOf(h).Work;
        }
        Strip.Visibility = Bar.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
        if (on) { Info.Visibility = Visibility.Collapsed; ClosePopups(); }
        RefreshFavorites();
        FitFrame();
        var style = GetStyle(h, -16);
        SetStyle(h, -16, on ? style & ~Frame : style | Frame);
        if (on) { Cover(); return; }
        Move(h, _back);
        // Si entretanto cambió la pantalla o el estado de la ventana, el sitio guardado ya no vale: que la coloque Windows.
        if (_backMax && (WindowState != WindowState.Maximized || ScreenOf(h).Work != _backWork)) { WindowState = WindowState.Normal; WindowState = WindowState.Maximized; }
    }

    void Cover() { var h = Handle; Move(h, ScreenOf(h).All); }

    static void Move(nint h, Box r) => SetWindowPos(h, 0, r.L, r.T, r.R - r.L, r.B - r.T, 0x0004 | 0x0010 | 0x0020); // sin cambiar el orden, sin activar, marco nuevo
}
