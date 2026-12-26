using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Web.WebView2.Wpf;

namespace Zarpa;

public class Tab : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    void Set<T>(ref T f, T v, [CallerMemberName] string? n = null)
    {
        if (Equals(f, v)) return;
        f = v;
        PropertyChanged?.Invoke(this, new(n));
    }

    string _title = "Nueva pestaña", _url = "";
    ImageSource? _icon;
    bool _selected, _loading, _audible, _muted;

    public string Title { get => _title; set => Set(ref _title, value); }
    public string Url { get => _url; set => Set(ref _url, value); }
    public ImageSource? Icon { get => _icon; set => Set(ref _icon, value); }
    public bool Selected { get => _selected; set => Set(ref _selected, value); }
    public bool Loading { get => _loading; set => Set(ref _loading, value); }
    public bool Audible { get => _audible; set => Set(ref _audible, value); }
    public bool Muted { get => _muted; set => Set(ref _muted, value); }

    public string? NightScript;   // identificador del script nocturno registrado en esta pestaña
    public bool DarkSuspended;    // el modo oscuro está apagado para la web actual
    public bool Stale;            // cambió la luz mientras dormía
    public bool Ready;            // vista creada de antemano, a la espera de su primera página
    public bool Fresh;            // ventana abierta por una web que aún no ha cargado nada
    public string Opener = "";
    public int Downloads;         // en curso: con alguna, no se duerme
    public bool Typed;            // tiene algo escrito sin enviar: no se descarga
    public DateTime LastSeen = DateTime.UtcNow;
    public WebView2? View; // null hasta que se abre por primera vez
}

public class HasValue : System.Windows.Data.IValueConverter
{
    public static readonly HasValue I = new();
    public object Convert(object? v, Type t, object? p, System.Globalization.CultureInfo c) => v != null;
    public object ConvertBack(object? v, Type t, object? p, System.Globalization.CultureInfo c) => throw new NotSupportedException();
}

/// Reparte el ancho entre las pestañas, encogiéndolas cuando no caben.
public class TabPanel : Panel
{
    const double Max = 220, H = 36;
    double _w;
    protected override Size MeasureOverride(Size a)
    {
        var n = InternalChildren.Count;
        if (n == 0) return new Size(0, H);
        _w = double.IsInfinity(a.Width) ? Max : Math.Min(Max, a.Width / n);
        foreach (UIElement c in InternalChildren) c.Measure(new Size(_w, H));
        return new Size(_w * n, H);
    }
    protected override Size ArrangeOverride(Size f)
    {
        var x = 0.0;
        foreach (UIElement c in InternalChildren) { c.Arrange(new Rect(x, 0, _w, H)); x += _w; }
        return f;
    }
}
