using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace CopiaInteligente;

// Dónde se guarda lo que se trae de los destinos, cuánto ocupa y qué conviene saber antes.
public class TraerWindow : Window
{
    readonly List<Remota> cuales;
    readonly Dictionary<Remota, (int Archivos, long Bytes)?> medidas = [];
    readonly TextBox caja = new();
    readonly StackPanel lineas = new(), avisos = new();
    readonly TextBlock total = new() { Margin = new(0, 12, 0, 0) };
    readonly Button si = Aviso.Boton("Traer ahora", null, true), solo = Aviso.Boton("Solo añadir a la lista", null, false);
    readonly CancellationTokenSource fin = new();
    public FrameworkElement Cuerpo { get; }
    public Task Midiendo { get; private set; } = Task.CompletedTask;
    public string Dentro { get => Limpia(caja.Text); set => caja.Text = value; }
    public bool Copiar { get; private set; }
    public string Aceptar => (string)si.Content;
    public string Total => total.Text;
    public string Avisos { get; private set; } = "";
    public bool Puede => si.IsEnabled;

    static string Limpia(string t) { t = t.Trim().Trim('"'); return Path.IsPathFullyQualified(t) ? Path.TrimEndingDirectorySeparator(t) : ""; }

    public TraerWindow(string dentro, List<Remota> cuales, Func<Remota, CancellationToken, Task<(int, long)>> medir)
    {
        this.cuales = cuales;
        Aviso.Preparar(this, "Copia inteligente", 720);
        var todo = new StackPanel { Margin = new(22) };
        todo.Children.Add(Aviso.Cabecera("\uE896", cuales.Count == 1 ? $"Traer «{cuales[0].Nombre}»" : $"Traer {cuales.Count:N0} carpetas", "Se añaden a tu lista y se copian a este equipo. En los destinos no se borra nada.", Tono.Azul));
        todo.Children.Add(new TextBlock { Text = "Guardar dentro de", FontWeight = FontWeights.SemiBold, Margin = new(0, 16, 0, 6) });
        var examinar = new Button { Content = "Elegir…", Margin = new(8, 0, 0, 0) };
        examinar.Click += (_, _) => { var d = new Microsoft.Win32.OpenFolderDialog { Title = "Dónde guardar lo que se trae" }; if (d.ShowDialog(this) == true) caja.Text = d.FolderName; };
        AutomationProperties.SetName(caja, "Guardar dentro de");
        var fila = new DockPanel();
        DockPanel.SetDock(examinar, Dock.Right);
        fila.Children.Add(examinar);
        fila.Children.Add(caja);
        todo.Children.Add(fila);
        todo.Children.Add(new ScrollViewer { Content = lineas, MaxHeight = 260, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new(0, 12, 0, 0), Focusable = false });
        todo.Children.Add(avisos);
        total.SetResourceReference(StyleProperty, "Sub");
        AutomationProperties.SetLiveSetting(total, AutomationLiveSetting.Polite);
        todo.Children.Add(total);
        var no = Aviso.Boton("Cancelar", null, false);
        no.IsCancel = si.IsDefault = true;
        si.Click += (_, _) => { Copiar = true; DialogResult = true; };
        solo.Click += (_, _) => DialogResult = true;
        todo.Children.Add(Aviso.Botones(solo, no, si));
        Content = Cuerpo = Aviso.Fondo(todo);
        caja.Text = dentro;
        caja.TextChanged += (_, _) => Pintar();
        Pintar();
        Loaded += (_, _) => { si.Focus(); Midiendo = Medir(medir); };
        Closed += (_, _) => fin.Cancel();
    }

    async Task Medir(Func<Remota, CancellationToken, Task<(int, long)>> medir)
    {
        foreach (var r in cuales)
        {
            try { medidas[r] = await medir(r, fin.Token); }
            catch (OperationCanceledException) { return; }
            // Sin la medida se puede traer igual: al copiar se vuelve a mirar todo.
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or Cancelado) { medidas[r] = null; }
            if (fin.IsCancellationRequested) return;
            Pintar();
        }
    }

    static string Mb(long b) => b >= 1073741824 ? $"{b / 1073741824.0:0.0} GB" : TodosWindow.Mb(b);

    void Pintar()
    {
        string dentro = Dentro;
        bool vale = dentro.Length > 0;
        lineas.Children.Clear();
        foreach (var r in cuales)
        {
            var nombre = new TextBlock { Text = r.Nombre, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
            var medida = new TextBlock { Text = (!medidas.TryGetValue(r, out var m) ? "Midiendo…" : m is { } x ? $"{Mensajes.Archivos(x.Archivos)} · {Mb(x.Bytes)}" : "Tamaño sin saber") + $" · desde {r.Donde[0].Cfg.Principal}", MaxWidth = 380, TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap, Margin = new(12, 2, 0, 0) };
            var donde = new TextBlock { Text = vale ? Path.Combine(dentro, r.Nombre) : "" };
            foreach (var t in new[] { medida, donde }) t.SetResourceReference(StyleProperty, "Sub");
            medida.TextWrapping = TextWrapping.NoWrap;
            var arriba = new DockPanel();
            DockPanel.SetDock(medida, Dock.Right);
            arriba.Children.Add(medida);
            arriba.Children.Add(nombre);
            var s = new StackPanel { Margin = new(0, 7, 8, 7) };
            s.Children.Add(arriba);
            s.Children.Add(donde);
            var raya = new Border { BorderThickness = new(0, 0, 0, 1), Child = s };
            raya.SetResourceReference(Border.BorderBrushProperty, "ControlStrokeColorDefaultBrush");
            lineas.Children.Add(raya);
        }
        var tenian = vale ? cuales.Where(r => !Remotas.Vacia(Path.Combine(dentro, r.Nombre))).ToList() : [];
        var van = cuales.Except(tenian).ToList();
        avisos.Children.Clear();
        Avisos = "";
        void Di(IEnumerable<Remota> l, string texto, Tono tono)
        {
            string n = string.Join(", ", l.Select(r => r.Nombre));
            if (n.Length == 0) return;
            Avisos += $"{n}: {texto}\n";
            avisos.Children.Add(new Border { CornerRadius = new(6), BorderThickness = new(1.5), Padding = new(12, 8, 12, 8), Margin = new(0, 10, 0, 0), Background = tono.Fondo, BorderBrush = tono.Marco, Child = new TextBlock { Text = $"{n}: {texto}", TextWrapping = TextWrapping.Wrap } });
        }
        Di(tenian, "ya hay una carpeta aquí con ese nombre. No se copia nada encima: se añade a la lista y ves las diferencias antes de decidir.", Tono.Ambar);
        Di(cuales.Where(r => r.Ficha.Config == null), "no tiene copia.md. Se trae como carpeta normal, con todo su contenido, y se le crea uno.", Tono.Ambar);
        foreach (var g in cuales.Where(r => r.Reserva != null).GroupBy(r => r.Reserva)) Di(g, $"reservado para {g.Key}. Puedes traerlo, pero no subir cambios mientras dure la reserva.", Tono.Azul);
        long bytes = van.Sum(r => medidas.GetValueOrDefault(r)?.Bytes ?? 0);
        int archivos = van.Sum(r => medidas.GetValueOrDefault(r)?.Archivos ?? 0);
        bool faltan = van.Any(r => medidas.GetValueOrDefault(r) == null);
        string? llena = vale ? Remotas.NoCaben(dentro, bytes) : null;
        total.Text = !vale ? "Escribe la ruta completa de una carpeta, por ejemplo D:\\Proyectos." : llena != null ? llena + "." : van.Count == 0 ? "No se copia nada." : $"{(faltan ? "Por ahora, " : "Se copian ")}{Mensajes.Archivos(archivos)}, {Mb(bytes)}.{(Remotas.Libre(dentro) is { } l ? $" Hay {Mb(l)} libres." : "")}";
        si.Content = van.Count == 0 && vale ? cuales.Count == 1 ? "Añadir y comparar" : "Añadir" : "Traer ahora";
        si.IsEnabled = vale && llena == null;
        solo.IsEnabled = vale;
    }
}
