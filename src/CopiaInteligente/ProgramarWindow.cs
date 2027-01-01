using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace CopiaInteligente;

// Qué se copia solo y cada cuánto.
public class ProgramarWindow : Window
{
    readonly Ajustes ajustes;
    readonly Programada? p;
    readonly List<Programada> hay;
    public readonly RadioButton Todos, Uno, Dia, CadaHoras, Sesion;
    public readonly ComboBox Cual = new() { DisplayMemberPath = "Nombre", MinWidth = 320, HorizontalAlignment = HorizontalAlignment.Left }, Horas = new() { MinWidth = 80 };
    public readonly TextBox Hora = new() { Width = 80 };
    readonly TextBlock sustituye = new() { TextWrapping = TextWrapping.Wrap }, falta = new() { TextWrapping = TextWrapping.Wrap };
    readonly TextBlock unidad = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new(8, 0, 0, 0) };
    readonly StackPanel filaDia, filaHoras;
    readonly Border cajaSustituye, cajaFalta;
    public readonly Button Si;
    public FrameworkElement Cuerpo { get; }

    public string? Ruta => Todos.IsChecked == true ? null : (Cual.SelectedItem as ProyectoCfg)?.Ruta;
    public Horario? Horario => Sesion.IsChecked == true ? new(Cada.Sesion) : CadaHoras.IsChecked == true ? new(Cada.Horas, Horas: (int)Horas.SelectedItem) : Horario.LeerHora(Hora.Text) is { } h ? new(Cada.Dia, h) : null;

    public ProgramarWindow(Ajustes ajustes, List<Programada> hay, Programada? p)
    {
        (this.ajustes, this.hay, this.p) = (ajustes, hay, p);
        Aviso.Preparar(this, "Copia inteligente", 660);
        bool Tiene(string? ruta) => hay.Any(x => Programacion.Igual(x.Ruta, ruta));
        // Propone lo que aún no está programado, para no sustituir nada sin querer.
        string? ruta = p != null ? p.Ruta : Tiene(null) ? (ajustes.Proyectos.FirstOrDefault(x => !Tiene(x.Ruta)) ?? ajustes.Proyectos.FirstOrDefault())?.Ruta : null;
        var h = p?.Horario ?? new(Cada.Dia, new(20, 0));

        var todo = new StackPanel { Margin = new(22) };
        todo.Children.Add(Aviso.Cabecera("\uE823", p == null ? "Programar copia" : "Cambiar la copia programada", "Windows la hará aunque esta ventana esté cerrada.", Tono.Azul));
        Todos = Opcion("que", "Todos", "También los que añadas después");
        Uno = Opcion("que", "Solo uno", "Un proyecto o una carpeta");
        todo.Children.Add(Titulo("Qué copiar"));
        todo.Children.Add(Fila(Todos, Uno));
        Cual.ItemsSource = ajustes.Proyectos.ToList();
        Cual.SelectedItem = (ruta == null ? null : Programacion.Busca(ajustes, ruta)) ?? ajustes.Proyectos.FirstOrDefault();
        AutomationProperties.SetName(Cual, "Proyecto o carpeta");
        todo.Children.Add(Cual);
        Dia = Opcion("cuando", "Cada día", "A una hora fija");
        CadaHoras = Opcion("cuando", "Cada varias horas", "Mientras esté encendido");
        Sesion = Opcion("cuando", "Al iniciar sesión", "Cuando entras en Windows");
        todo.Children.Add(Titulo("Cuándo"));
        todo.Children.Add(Fila(Dia, CadaHoras, Sesion));
        Hora.Text = h.Cada == Cada.Dia ? $"{h.Hora:HH\\:mm}" : "20:00";
        AutomationProperties.SetName(Hora, "Hora, por ejemplo 20:00");
        int horas = h.Cada == Cada.Horas ? h.Horas : 2;
        Horas.ItemsSource = new[] { 1, 2, 3, 4, 6, 8, 12, horas }.Distinct().Order().ToList();
        Horas.SelectedItem = horas;
        AutomationProperties.SetName(Horas, "Cada cuántas horas");
        static TextBlock T(string t) => new() { Text = t, VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 8, 0) };
        filaDia = new() { Orientation = Orientation.Horizontal, Children = { T("A las"), Hora } };
        filaHoras = new() { Orientation = Orientation.Horizontal, Children = { T("Cada"), Horas, unidad } };
        todo.Children.Add(filaDia);
        todo.Children.Add(filaHoras);
        static Border Caja(UIElement dentro, Tono t) => new() { CornerRadius = new(6), BorderThickness = new(1.5), Padding = new(14, 10, 14, 10), Margin = new(0, 12, 0, 0), Background = t.Fondo, BorderBrush = t.Marco, Child = dentro };
        todo.Children.Add(cajaSustituye = Caja(sustituye, Tono.Ambar));
        todo.Children.Add(cajaFalta = Caja(falta, Tono.Ambar));
        todo.Children.Add(Caja(new TextBlock { TextWrapping = TextWrapping.Wrap, LineHeight = 21, Text = "• Copia lo más reciente en los dos sentidos.\n• No borra nada. Un proyecto con conflictos no se toca.\n• Solo avisa si hay algo que revisar.\n• Necesita tu sesión de Windows iniciada, aunque la pantalla esté bloqueada. Si el equipo estaba apagado, copia en cuanto pueda." }, Tono.Neutro));
        Si = Aviso.Boton(p == null ? "Programar" : "Guardar", null, true);
        var no = Aviso.Boton("Cancelar", null, false);
        no.IsCancel = Si.IsDefault = true;
        Si.Click += (_, _) => DialogResult = true;
        todo.Children.Add(Aviso.Botones(no, Si));
        Content = Cuerpo = Aviso.Fondo(todo);

        (ruta == null ? Todos : Uno).IsChecked = true;
        (h.Cada switch { Cada.Dia => Dia, Cada.Horas => CadaHoras, _ => Sesion }).IsChecked = true;
        foreach (var b in new[] { Todos, Uno, Dia, CadaHoras, Sesion }) b.Checked += (_, _) => Mirar();
        Cual.SelectionChanged += (_, _) => Mirar();
        Horas.SelectionChanged += (_, _) => Mirar();
        Hora.TextChanged += (_, _) => Mirar();
        Mirar();
        Loaded += (_, _) => (Ruta == null ? Todos : Uno).Focus();
    }

    static TextBlock Titulo(string t) => new() { Text = t, FontWeight = FontWeights.SemiBold, Margin = new(0, 16, 0, 8) };
    static UniformGrid Fila(params RadioButton[] l) { var g = new UniformGrid { Rows = 1, Margin = new(0, 0, -8, 2) }; foreach (var b in l) g.Children.Add(b); return g; }
    static RadioButton Opcion(string grupo, string nombre, string nota)
    {
        var b = new RadioButton { GroupName = grupo, Content = nombre, Tag = nota, HorizontalContentAlignment = HorizontalAlignment.Left };
        b.SetResourceReference(StyleProperty, "Opcion");
        AutomationProperties.SetName(b, nombre);
        AutomationProperties.SetHelpText(b, nota);
        return b;
    }

    void Mirar()
    {
        static Visibility Ver(bool si) => si ? Visibility.Visible : Visibility.Collapsed;
        bool uno = Uno.IsChecked == true;
        unidad.Text = Horas.SelectedItem is 1 ? "hora" : "horas";
        (Cual.Visibility, filaDia.Visibility, filaHoras.Visibility) = (Ver(uno), Ver(Dia.IsChecked == true), Ver(CadaHoras.IsChecked == true));
        var otra = hay.FirstOrDefault(x => x != p && Programacion.Igual(x.Ruta, Ruta));
        cajaSustituye.Visibility = Ver(otra != null);
        if (otra != null) sustituye.Text = $"Ya está programado: {otra.Horario.Texto.ToLowerInvariant()}. Al guardar, se sustituye.";
        var sin = ajustes.Proyectos.Where(x => !uno || x.Ruta == Ruta).Select(x => (x.Nombre, Falta: Programacion.Falta(x))).Where(x => x.Falta != null).ToList();
        cajaFalta.Visibility = Ver(sin.Count > 0);
        falta.Text = string.Join("\n", sin.Take(4).Select(x => $"{x.Nombre}: {x.Falta}.")) + (sin.Count > 4 ? $"\n… y {sin.Count - 4} más." : "") + "\nHasta que lo hagas en «Destinos…», no se copiará.";
        Si.IsEnabled = Horario != null && (!uno || Ruta != null);
        Hora.ToolTip = Horario == null ? "Escribe una hora, como 20:00" : null;
    }
}
