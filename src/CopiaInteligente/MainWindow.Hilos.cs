using System.Windows;
using System.Windows.Controls;

namespace CopiaInteligente;

public record Numero(string Via, int Valor, string Texto, string Lectura, bool Elegido) { public string Grupo => "hilos-" + Via; public double Ancho => Valor == 0 ? 200 : 62; }

public record Via(string Clave, string Titulo, string Nota, int Recomendado, int Elegido, bool Usando)
{
    static readonly int[] Valores = [1, 2, 4, 6, 8, 12];
    public static List<Via> Todas(Ajustes a, string? usando) => [.. new[]
    {
        ("local", "Carpeta de este equipo o disco USB", "Depende del disco. En uno USB o mecánico suele ir mejor con 1 o 2."),
        ("smb", "Carpeta compartida (SMB)", "Depende de la red y del servidor."),
        ("sftp", "SFTP", "Si el servidor da errores o va lento, baja el número."),
    }.Select(v => new Via(v.Item1, v.Item2, v.Item3, Ajustes.Mejor(v.Item1), a.Hilos.GetValueOrDefault(v.Item1), v.Item1 == usando))];

    public Visibility EnUso => Usando ? Visibility.Visible : Visibility.Collapsed;
    public IEnumerable<Numero> Numeros => Valores.Concat(Elegido > 0 ? [Elegido] : []).Distinct().Order().Select(n => new Numero(Clave, n, n.ToString(), n == 1 ? "1 hilo" : $"{n} hilos", n == Elegido))
        .Prepend(new(Clave, 0, $"Recomendado: {Recomendado}", $"Recomendado, {Recomendado} hilos", Elegido == 0));
    public string Explica => Elegido == 0 ? $"Se usan {Recomendado}. Si una versión nueva cambia la recomendación, se aplica sola."
        : Elegido > Recomendado ? "Más que lo recomendado: gasta más y puede no ir más rápido."
        : Elegido < Recomendado ? "Menos que lo recomendado: más lento, pero carga menos el equipo y la red." : "Igual que lo recomendado, pero fijo.";
}

public partial class MainWindow
{
    void PintarHilos()
    {
        ListaVias.ItemsSource = Via.Todas(ajustes, almacen == null ? null : usado?.Via);
        BotonRecomendados.IsEnabled = ajustes.Hilos.Values.Any(v => v > 0);
    }

    void ElegirHilos(object s, RoutedEventArgs e)
    {
        var n = (Numero)((RadioButton)s).DataContext;
        if (ajustes.Hilos.GetValueOrDefault(n.Via) == n.Valor) return;
        bool teclado = ((RadioButton)s).IsKeyboardFocused;
        ajustes.Hilos[n.Via] = n.Valor;
        ajustes.Guardar();
        // Se repinta después de que el botón termine de marcarse; el foco vuelve al número elegido.
        Dispatcher.InvokeAsync(() =>
        {
            PintarHilos();
            if (!teclado) return;
            ListaVias.UpdateLayout();
            Buscar(ListaVias, n.Via, n.Valor)?.Focus();
        });
    }

    static RadioButton? Buscar(DependencyObject o, string via, int valor)
    {
        if (o is RadioButton { DataContext: Numero n } b && n.Via == via && n.Valor == valor) return b;
        for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(o); i++) if (Buscar(System.Windows.Media.VisualTreeHelper.GetChild(o, i), via, valor) is { } r) return r;
        return null;
    }

    void UsarRecomendados(object s, RoutedEventArgs e) { ajustes.Hilos.Clear(); ajustes.Guardar(); PintarHilos(); }
}
