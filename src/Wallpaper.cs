using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Zarpa;

/// El fondo de la página de inicio: uno de los que dibuja la propia página, o una imagen del usuario.
public static class Wallpaper
{
    public static readonly (string Id, string Name)[] All = [("hogar", "Hogar"), ("colinas", "Colinas"), ("caramelo", "Caramelo"), ("tropico", "Trópico"), ("laguna", "Laguna"), ("papel", "Papel"), ("vivo", "Tus colores"), ("aurora", "Aurora"), ("ondas", "Ondas"), ("ocaso", "Ocaso"), ("estrellas", "Estrellas"), ("rayas", "Zarpazos"), ("negro", "Negro")];
    public static string FilePath => Path.Combine(Store.Dir, "fondo.jpg");
    const int MaxSide = 2560;

    /// Guarda una copia del tamaño de la pantalla: una foto de móvil ocuparía cientos de megas en memoria al abrir cada pestaña.
    public static void Use(string file)
    {
        BitmapSource b;
        using (var s = File.OpenRead(file))
        {
            var head = BitmapDecoder.Create(s, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None).Frames[0];
            var scale = Math.Min(1, MaxSide / (double)Math.Max(head.PixelWidth, head.PixelHeight));
            var turn = Turn(head);
            var width = head.PixelWidth;
            s.Position = 0;
            var i = new BitmapImage();
            i.BeginInit();
            i.CacheOption = BitmapCacheOption.OnLoad; i.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            i.StreamSource = s; i.DecodePixelWidth = (int)(width * scale); // se reduce al leerla, sin pasar por el tamaño completo
            i.EndInit();
            b = turn == 0 ? i : new TransformedBitmap(i, new RotateTransform(turn));
        }
        var e = new JpegBitmapEncoder { QualityLevel = 88 };
        e.Frames.Add(BitmapFrame.Create(b));
        using (var o = File.Create(FilePath + ".tmp")) e.Save(o);
        File.Move(FilePath + ".tmp", FilePath, true);
    }

    /// Las fotos de móvil vienen tumbadas, con una nota que dice cómo ponerlas de pie.
    static double Turn(BitmapFrame f)
    {
        try { return (f.Metadata as BitmapMetadata)?.GetQuery("/app1/ifd/{ushort=274}") switch { (ushort)3 => 180, (ushort)6 => 90, (ushort)8 => 270, _ => 0 }; }
        catch (Exception e) when (e is NotSupportedException or InvalidOperationException or ArgumentException) { return 0; } // formato sin notas
    }

    /// Lo que la página de inicio necesita saber.
    public static object Data => new { id = Id, oscuro = Store.S.WallpaperDim, liso = Store.S.WallColor, url = "https://zarpa.internal/fondo.jpg?" + (File.Exists(FilePath) ? File.GetLastWriteTimeUtc(FilePath).Ticks : 0) };
    public static string Id => Store.S.Wallpaper == "propio" && !File.Exists(FilePath) ? "hogar" : Store.S.Wallpaper;
}
