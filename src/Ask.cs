using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace Zarpa;

/// Pregunta con los colores de Zarpa: los avisos de Windows salen en blanco.
public static class Ask
{
    [DllImport("uxtheme.dll", EntryPoint = "#135")] static extern int SetPreferredAppMode(int mode);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);

    /// Selector de archivos en oscuro. Función sin documentar: si un día falta, el selector sigue el tema de Windows.
    public static void DarkenSystemDialogs()
    {
        try { SetPreferredAppMode(2); } catch (EntryPointNotFoundException) { }
    }

    public static void DarkTitle(Window w)
    {
        var on = Themes.Tone.Id == "claro" ? 0 : 1;
        DwmSetWindowAttribute(new WindowInteropHelper(w).Handle, 20, ref on, 4);
    }

    public static bool Confirm(Window owner, string title, string text, string yes)
    {
        Brush B(string k) => (Brush)owner.FindResource(k);
        var ok = new Button { Content = yes, Style = (Style)owner.FindResource("Flat"), Background = B("Line"), Padding = new(16, 0, 16, 0), Margin = new(8, 0, 0, 0) };
        var no = new Button { Content = "Cancelar", Style = (Style)owner.FindResource("Flat"), Padding = new(16, 0, 16, 0), IsCancel = true, IsDefault = true };
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new(0, 24, 0, 0), Children = { no, ok } };
        var w = new Window
        {
            Title = title, Owner = owner, WindowStartupLocation = WindowStartupLocation.CenterOwner, SizeToContent = SizeToContent.WidthAndHeight,
            ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Background = B("Raised"), Foreground = B("Ink"), FontFamily = owner.FontFamily, FontSize = 14,
            Content = new StackPanel { Margin = new(24, 20, 24, 20), Width = 400, Children = { new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, LineHeight = 21 }, row } },
        };
        w.SourceInitialized += (_, _) => DarkTitle(w);
        w.Loaded += (_, _) => no.Focus();
        ok.Click += (_, _) => w.DialogResult = true;
        return w.ShowDialog() == true;
    }
}
