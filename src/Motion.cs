using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Zarpa;

/// Las animaciones de la ventana. Todas responden a algo que hace el usuario y terminan solas: en reposo no queda ninguna en marcha.
public static class Motion
{
    public static bool On { get; private set; }
    static readonly IEasingFunction Out = Frozen(new CubicEase()), Spring = Frozen(new BackEase { Amplitude = .55 });
    static IEasingFunction Frozen(EasingFunctionBase e) { e.EasingMode = EasingMode.EaseOut; e.Freeze(); return e; }

    public static void Apply() => On = Store.S.Motion && SystemParameters.ClientAreaAnimation;

    static Motion()
    {
        Apply();
        Class<ButtonBase>(UIElement.MouseEnterEvent, new MouseEventHandler((s, _) => Hover(s, 1)));
        Class<ButtonBase>(UIElement.MouseLeaveEvent, new MouseEventHandler((s, _) => { Hover(s, 0); Press(s, 1); }));
        Class<ButtonBase>(UIElement.PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler((s, _) => Press(s, .84)));
        Class<ButtonBase>(UIElement.PreviewMouseLeftButtonUpEvent, new MouseButtonEventHandler((s, _) => Press(s, 1)));
        Class<CheckBox>(FrameworkElement.LoadedEvent, new RoutedEventHandler((s, _) => Slide((CheckBox)s, false)));
        Class<CheckBox>(ToggleButton.CheckedEvent, new RoutedEventHandler((s, _) => Slide((CheckBox)s, true)));
        Class<CheckBox>(ToggleButton.UncheckedEvent, new RoutedEventHandler((s, _) => Slide((CheckBox)s, true)));
    }
    static void Class<T>(RoutedEvent e, Delegate h) => EventManager.RegisterClassHandler(typeof(T), e, h);

    /// Lleva una propiedad hasta su valor. Si no hay animaciones, lo pone y ya está.
    public static void To(IAnimatable o, DependencyProperty p, double to, int ms, IEasingFunction? ease = null, double? from = null, int wait = 0)
    {
        if (!On) { o.BeginAnimation(p, null); ((DependencyObject)o).SetValue(p, to); return; }
        var a = new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)) { From = from, EasingFunction = ease ?? Out };
        if (wait > 0) { a.BeginTime = TimeSpan.FromMilliseconds(wait); if (from is { } f) ((DependencyObject)o).SetValue(p, f); }
        // Al acabar se queda el valor, no la animación: una animación terminada sigue ocupando el reloj.
        a.Completed += (_, _) => { if (((DependencyObject)o).GetValue(p) is double v && Math.Abs(v - to) < .001) { o.BeginAnimation(p, null); ((DependencyObject)o).SetValue(p, to); } };
        o.BeginAnimation(p, a);
    }

    static T? Part<T>(object s, string name) where T : class { var c = (Control)s; return c.Template?.FindName(name, c) as T; }

    static void Hover(object s, double to) { if (Part<UIElement>(s, "h") is { } h) To(h, UIElement.OpacityProperty, to, to > 0 ? 110 : 190); }

    static void Press(object s, double to)
    {
        if (Part<UIElement>(s, "c") is not { } c) return;
        if (c.RenderTransform is not ScaleTransform { IsFrozen: false } t) { if (to == 1) return; c.RenderTransformOrigin = new(.5, .5); c.RenderTransform = t = new ScaleTransform(); }
        foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) To(t, p, to, to < 1 ? 70 : 260, to < 1 ? Out : Spring);
    }

    static void Slide(CheckBox c, bool moving)
    {
        if (Part<FrameworkElement>(c, "dot") is not { } dot) return;
        if (dot.RenderTransform is not TranslateTransform { IsFrozen: false } t) dot.RenderTransform = t = new TranslateTransform();
        var x = c.IsChecked == true ? 18.0 : 0;
        if (moving && c.IsVisible) To(t, TranslateTransform.XProperty, x, 240, Spring); else { t.BeginAnimation(TranslateTransform.XProperty, null); t.X = x; }
    }

    /// Aparece desplazándose un poco, desde arriba o desde donde se diga.
    public static void Enter(UIElement e, double fromY = -8, double fromX = 0, int ms = 190)
    {
        if (!On) return;
        var t = new TranslateTransform();
        e.RenderTransform = t;
        if (fromY != 0) To(t, TranslateTransform.YProperty, 0, ms, from: fromY);
        if (fromX != 0) To(t, TranslateTransform.XProperty, 0, ms, from: fromX);
        To(e, UIElement.OpacityProperty, 1, ms - 40, from: 0);
    }

    public static void Popups(params Popup[] all)
    {
        foreach (var p in all) p.Opened += (_, _) => { if (p.Child is { } c) Enter(c); };
    }

    /// Un saltito, para confirmar que se ha hecho.
    public static void Pop(UIElement e)
    {
        if (!On) return;
        e.RenderTransformOrigin = new(.5, .5);
        var t = new ScaleTransform();
        e.RenderTransform = t;
        foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) To(t, p, 1, 380, Spring, .55);
    }

    public static void Spin(UIElement e)
    {
        if (!On) return;
        e.RenderTransformOrigin = new(.5, .5);
        var t = new RotateTransform();
        e.RenderTransform = t;
        To(t, RotateTransform.AngleProperty, 360, 520, from: 0);
    }
}
