using System.Collections.Concurrent;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CopiaInteligente.Motor;

namespace CopiaInteligente;

// Busca el icono propio de un proyecto entre sus .ico y .png. Solo lee; nunca descarga archivos que estén solo en la nube.
public static class Iconos
{
    const int Niveles = 6, MaxCarpetas = 600, MaxBytes = 2_000_000;
    const FileAttributes EnLaNube = FileAttributes.Offline | (FileAttributes)0x400000;   // RECALL_ON_DATA_ACCESS
    static readonly ConcurrentDictionary<string, Task<ImageSource?>> vistos = new(StringComparer.OrdinalIgnoreCase);
    static readonly SemaphoreSlim turno = new(1);   // de uno en uno, para no competir con lo importante

    // Se busca una vez por proyecto mientras el programa está abierto.
    public static Task<ImageSource?> De(string ruta) => vistos.GetOrAdd(ruta, r => Task.Run(async () =>
    {
        await turno.WaitAsync();
        try { return Buscar(r); } finally { turno.Release(); }
    }));

    // Menor, mejor. Nulo si el nombre no parece el de un icono.
    static int? Puesto(string nombre, string proyecto)
    {
        string n = Path.GetFileNameWithoutExtension(nombre).ToLowerInvariant();
        bool ico = nombre.EndsWith(".ico", StringComparison.OrdinalIgnoreCase);
        if (!ico && !nombre.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) return null;
        if (ico && (n == "app" || n == proyecto) || n is "appicon" or "app-icon" or "app_icon" or "icon" or "icono") return 0;
        if (n.StartsWith("favicon") || n.StartsWith("apple-touch-icon") || n.StartsWith("ic_launcher")) return 1;
        if (n == "logo") return 2;
        if (n.StartsWith("icon-") || n.StartsWith("icon_") || n.StartsWith("icono-") || n.StartsWith("icono_") || n.StartsWith("logo-") || n.StartsWith("logo_")) return 3;
        return ico ? 4 : null;
    }

    static ImageSource? Buscar(string raiz)
    {
        var hay = new List<(int puesto, int nivel, FileInfo f)>();
        var cola = new Queue<(DirectoryInfo d, int nivel)>([(new DirectoryInfo(raiz), 0)]);
        string proyecto = Path.GetFileName(raiz).ToLowerInvariant();
        for (int n = 0; cola.Count > 0 && n < MaxCarpetas; n++)
        {
            var (d, nivel) = cola.Dequeue();
            try
            {
                foreach (var x in d.EnumerateFileSystemInfos())
                    if (x is DirectoryInfo h) { if (nivel < Niveles && h.Name[0] != '.' && !Buscador.Saltar.Contains(h.Name) && h.LinkTarget == null) cola.Enqueue((h, nivel + 1)); }
                    else if (x is FileInfo f && Puesto(f.Name, proyecto) is { } p && f.Length is > 0 and < MaxBytes && (f.Attributes & EnLaNube) == 0) hay.Add((p, nivel, f));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        foreach (var (_, _, f) in hay.OrderBy(x => x.puesto).ThenBy(x => x.nivel).ThenByDescending(x => x.f.Length).Take(5))
            if (Leer(f.FullName) is { } i) return i;
        return null;
    }

    static ImageSource? Leer(string ruta)
    {
        try
        {
            var datos = new MemoryStream(File.ReadAllBytes(ruta));
            BitmapSource i;
            if (ruta.EndsWith(".ico", StringComparison.OrdinalIgnoreCase))
            {
                // Un .ico trae varios tamaños: basta el menor que se vea nítido.
                var t = BitmapDecoder.Create(datos, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames;
                i = t.Where(f => f.PixelWidth >= 96).OrderBy(f => f.PixelWidth).ThenByDescending(f => f.Format.BitsPerPixel).FirstOrDefault() ?? t.OrderByDescending(f => f.PixelWidth).First();
            }
            else
            {
                var medida = BitmapDecoder.Create(datos, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0];
                if (Math.Max(medida.PixelWidth, medida.PixelHeight) > 4096) return null;
                int ancho = Math.Min(medida.PixelWidth, 128);
                datos.Position = 0;
                var b = new BitmapImage();
                b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.DecodePixelWidth = ancho; b.StreamSource = datos; b.EndInit();
                i = b;
            }
            // Un rótulo alargado no sirve de icono.
            if (i.PixelWidth < 16 || i.PixelHeight < 16 || i.PixelWidth > i.PixelHeight * 1.5 || i.PixelHeight > i.PixelWidth * 1.5) return null;
            i.Freeze();
            return i;
        }
        // Un archivo dañado puede fallar de muchas formas; se queda en las iniciales.
        catch (Exception ex) when (ex is not OutOfMemoryException) { return null; }
    }
}

// El icono del proyecto; mientras se busca, o si no tiene, sus iniciales.
public class Emblema : Border
{
    public static readonly DependencyProperty RutaProperty = DependencyProperty.Register(nameof(Ruta), typeof(string), typeof(Emblema), new("", (o, _) => ((Emblema)o).Pintar()));
    public static readonly DependencyProperty NombreProperty = DependencyProperty.Register(nameof(Nombre), typeof(string), typeof(Emblema), new("", (o, _) => ((Emblema)o).Pintar()));
    public string Ruta { get => (string)GetValue(RutaProperty); set => SetValue(RutaProperty, value); }
    public string Nombre { get => (string)GetValue(NombreProperty); set => SetValue(NombreProperty, value); }

    async void Pintar()
    {
        if (string.IsNullOrEmpty(Ruta) || string.IsNullOrEmpty(Nombre)) { Child = null; Background = null; return; }
        string ruta = Ruta;
        var busca = Iconos.De(ruta);
        if (!busca.IsCompleted)
        {
            Iniciales();
            await busca;
            if (ruta != Ruta) return;   // la fila ya enseña otro proyecto
        }
        if (busca.Result is not { } i) { Iniciales(); return; }
        Background = null;
        var imagen = new Image { Source = i, Stretch = Stretch.Uniform };
        RenderOptions.SetBitmapScalingMode(imagen, BitmapScalingMode.HighQuality);
        Child = imagen;
    }

    void Iniciales()
    {
        var p = new ProyectoCfg { Nombre = Nombre };
        double lado = double.IsNaN(Width) ? 50 : Width;
        CornerRadius = new(lado * 0.18);
        Background = (Brush)new BrushConverter().ConvertFromString(p.Color)!;
        Child = new TextBlock { Text = p.Siglas, Foreground = Brushes.White, FontSize = lado * 0.36, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    }
}
