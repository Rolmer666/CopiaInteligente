using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace CopiaInteligente;

// Colores, textos y piezas comunes de las pantallas animadas.
public abstract class Lienzo : FrameworkElement
{
    readonly Dictionary<(string, Color, double), FormattedText> textos = [];
    static readonly Dictionary<Color, SolidColorBrush> pinceles = [];
    protected Color Tinta => (TryFindResource("TextFillColorPrimaryBrush") as SolidColorBrush)?.Color ?? Colors.Gray;
    protected static readonly Color Verde = Color.FromRgb(46, 158, 79), Azul = Color.FromRgb(40, 130, 230), Morado = Color.FromRgb(160, 85, 225), Rojo = Color.FromRgb(229, 72, 77), Ambar = Color.FromRgb(215, 140, 20), Gris = Color.FromRgb(128, 128, 128);

    protected static string Corto(string s, int max) => s.Length <= max ? s : s[..(max * 2 / 3)] + "…" + s[^(max / 3 - 1)..];

    protected static SolidColorBrush P(Color c, double a = 1)
    {
        c.A = (byte)((int)(Math.Clamp(a, 0, 1) * 15 + 0.5) * 17);   // 16 niveles, para reutilizar pinceles
        if (!pinceles.TryGetValue(c, out var p)) { p = new SolidColorBrush(c); p.Freeze(); pinceles[c] = p; }
        return p;
    }
    protected static Color Oscuro(Color c) => Color.FromRgb((byte)(c.R * 0.6), (byte)(c.G * 0.6), (byte)(c.B * 0.6));

    protected FormattedText T(string s, Color c, double tam, bool negrita = false)
    {
        var clave = (s + (negrita ? "#" : ""), c, tam);
        if (!textos.TryGetValue(clave, out var f))
        {
            if (textos.Count > 400) textos.Clear();
            textos[clave] = f = new FormattedText(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, negrita ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal), tam, P(c), VisualTreeHelper.GetDpi(this).PixelsPerDip);
        }
        return f;
    }

    protected void Lado(DrawingContext d, Rect r, string nombre, string icono, Color color, double desde, Color tinta)
    {
        double brillo = Math.Max(0, 1 - desde / 0.5);
        if (brillo > 0) { var g = r; g.Inflate(10 * (1 - brillo) + 2, 10 * (1 - brillo) + 2); d.DrawRoundedRectangle(null, new Pen(P(color, brillo), 3), g, 16, 16); }
        d.DrawRoundedRectangle(P(color, 0.2 + brillo * 0.2), new Pen(P(Oscuro(color)), 1.5), r, 10, 10);
        var i = new FormattedText(icono, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe Fluent Icons, Segoe MDL2 Assets"), 34, P(tinta), VisualTreeHelper.GetDpi(this).PixelsPerDip);
        d.DrawText(i, new Point(r.X + (r.Width - i.Width) / 2, r.Y + 24));
        var n = T(nombre, tinta, 13, true);
        d.DrawText(n, new Point(r.X + (r.Width - n.Width) / 2, r.Bottom - 34));
    }
}
