using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace CopiaInteligente;

// Lo que va a hacer «Sincronizar todos», para aceptarlo una sola vez.
public class TodosWindow : Window
{
    readonly Func<bool, List<PlanProyecto>> hacer;
    readonly StackPanel tablas = new();
    readonly Button si = Aviso.Boton("Sincronizar", null, true);
    readonly RadioButton lodemas = new() { GroupName = "conf", Content = "Copiar lo demás", Tag = "Solo los conflictos se quedan pendientes" };
    public FrameworkElement Cuerpo { get; }
    public bool CopiarLoDemas { get => lodemas.IsChecked == true; set => lodemas.IsChecked = value; }
    public List<PlanProyecto> Plan { get; private set; } = [];
    public string Aceptar => (string)si.Content;
    public static string Mb(long bytes) => bytes is > 0 and < 52429 ? "0,1 MB" : $"{bytes / 1048576.0:#,0.0} MB";

    public TodosWindow(Func<bool, List<PlanProyecto>> hacer)
    {
        this.hacer = hacer;
        Aviso.Preparar(this, "Copia inteligente", 760);
        var todo = new StackPanel { Margin = new(22) };
        todo.Children.Add(Aviso.Cabecera("\uE895", "Sincronizar todos", "Cada archivo va hacia donde falte o esté atrasado. No se borra nada, y lo que se sustituye se guarda 7 días.", Tono.Azul));
        todo.Children.Add(new ScrollViewer { Content = tablas, MaxHeight = 380, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new(0, 14, 0, 0), Focusable = false });
        if (hacer(true).Any(x => x.Conflictos > 0))
        {
            todo.Children.Add(new TextBlock { Text = "Si un proyecto tiene conflictos", FontWeight = FontWeights.SemiBold, Margin = new(0, 16, 0, 8) });
            var no = new RadioButton { GroupName = "conf", Content = "No tocar ese proyecto", Tag = "Lo revisas tú entero después", IsChecked = true };
            var fila = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, Margin = new(0, 0, -8, -8) };
            foreach (var b in new[] { no, lodemas }) { b.SetResourceReference(StyleProperty, "Opcion"); fila.Children.Add(b); }
            lodemas.Checked += (_, _) => Pintar();
            lodemas.Unchecked += (_, _) => Pintar();
            todo.Children.Add(fila);
        }
        var cancelar = Aviso.Boton("Cancelar", null, false);
        cancelar.IsCancel = true;
        si.IsDefault = true;
        si.Click += (_, _) => DialogResult = true;
        todo.Children.Add(Aviso.Botones(cancelar, si));
        Content = Cuerpo = Aviso.Fondo(todo);
        Pintar();
        Loaded += (_, _) => si.Focus();
    }

    void Pintar()
    {
        Plan = hacer(CopiarLoDemas);
        var van = Plan.Where(x => x.No == null).ToList();
        var no = Plan.Where(x => x.No != null).ToList();
        tablas.Children.Clear();
        static string N(int n) => n == 0 ? "—" : $"{n:N0}";
        if (van.Count > 0) tablas.Children.Add(Tabla([1, 0, 0, 0], ["Se copian", "Por llevar →", "← Por traer", "Tamaño"], van.Select(x => (new[] { x.Proyecto.Nombre, N(x.Llevar), N(x.Traer), Mb(x.Bytes) }, Nota(x)))));
        if (no.Count > 0) tablas.Children.Add(Tabla([1, 1.5], ["No se tocan", "Por qué"], no.Select(x => (new[] { x.Proyecto.Nombre, x.No! }, ""))));
        si.Content = van.Count == 0 ? "Nada que sincronizar" : $"Sincronizar {(van.Count == 1 ? "1 proyecto" : $"{van.Count:N0} proyectos")} · {Mb(van.Sum(x => x.Bytes))}";
        si.IsEnabled = van.Count > 0;
        AutomationProperties.SetName(si, (string)si.Content);
    }

    static string Nota(PlanProyecto x)
    {
        var l = new List<string>();
        if (x.Reservado != null) l.Add($"Reservado para {x.Reservado}: solo se trae");
        if (x.Conflictos > 0) l.Add(x.Conflictos == 1 ? "1 conflicto se queda sin tocar" : $"{x.Conflictos:N0} conflictos se quedan sin tocar");
        if (x.Llevar + x.Traer == 0) l.Add("Solo falta igualar copia.md");
        return string.Join(" · ", l);
    }

    // Ancho 0: columna de números, a la derecha.
    static Grid Tabla(double[] anchos, string[] titulos, IEnumerable<(string[] celdas, string nota)> filas)
    {
        var g = new Grid { Margin = new(0, 0, 8, 12) };
        foreach (double a in anchos) g.ColumnDefinitions.Add(new() { Width = a == 0 ? new(110) : new(a, GridUnitType.Star) });
        void Fila(string[] celdas, string nota, bool cabecera)
        {
            int f = g.RowDefinitions.Count;
            g.RowDefinitions.Add(new() { Height = GridLength.Auto });
            var raya = new Border { BorderThickness = new(0, 0, 0, 1) };
            raya.SetResourceReference(Border.BorderBrushProperty, "ControlStrokeColorDefaultBrush");
            Grid.SetRow(raya, f); Grid.SetColumnSpan(raya, celdas.Length);
            g.Children.Add(raya);
            for (int i = 0; i < celdas.Length; i++)
            {
                var t = new TextBlock { Text = celdas[i], TextWrapping = TextWrapping.Wrap, FontSize = cabecera ? 12 : 14, FontWeight = i == 0 && !cabecera ? FontWeights.SemiBold : FontWeights.Normal, TextAlignment = anchos[i] == 0 ? TextAlignment.Right : TextAlignment.Left };
                if (cabecera) t.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
                var p = new StackPanel { Margin = new(8, 6, 8, 7) };
                p.Children.Add(t);
                if (i == 0 && nota.Length > 0) { var n = new TextBlock { Text = nota }; n.SetResourceReference(StyleProperty, "Sub"); p.Children.Add(n); }
                Grid.SetRow(p, f); Grid.SetColumn(p, i);
                g.Children.Add(p);
            }
        }
        Fila(titulos, "", true);
        foreach (var (c, n) in filas) Fila(c, n, false);
        return g;
    }
}
