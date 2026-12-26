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
    public WeakReference<Tab>? From; // la que la abrió: al cerrarse se vuelve a ella
    public string Opener = "";
    public string Host = "";       // última web vista: para contar solo las llegadas
    public int Downloads;         // en curso: con alguna, no se duerme
    public bool Typed;            // tiene algo escrito sin enviar: no se descarga
    public (string Site, string User, DateTime When)? Who; // el nombre escrito en una página que aún no pide la contraseña
    public Login? Entering;       // lo que se acaba de enviar, hasta saber si ha valido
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
    double _w, _drawn;
    readonly Dictionary<UIElement, double> _at = [];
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
        var resized = _drawn != _w && _at.Count == InternalChildren.Count; // al cambiar el ancho de la ventana, siguen al ratón
        _drawn = _w;
        foreach (UIElement c in InternalChildren)
        {
            c.Arrange(new Rect(x, 0, _w, H));
            // Las que ya estaban se deslizan hasta su sitio; la nueva sube desde abajo.
            if (!_at.TryGetValue(c, out var was)) { if (_at.Count > 0) Motion.Enter(c, 14, ms: 230); }
            else if (Math.Abs(was - x) > .5 && Motion.On && !resized)
            {
                var t = c.RenderTransform is TranslateTransform { IsFrozen: false } old ? old : new TranslateTransform();
                c.RenderTransform = t;
                Motion.To(t, TranslateTransform.XProperty, 0, 200, from: was + t.X - x);
            }
            _at[c] = x;
            x += _w;
        }
        foreach (var gone in _at.Keys.Where(k => !InternalChildren.Contains(k)).ToList()) _at.Remove(gone);
        return f;
    }
}
