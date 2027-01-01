using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;

namespace CopiaInteligente;

// Al añadir una carpeta: si es un proyecto o una carpeta normal, y qué se copia en cada caso.
public class ClaseWindow : Window
{
    readonly Vistazo v;
    readonly RadioButton proyecto, carpeta;
    readonly CheckBox sinClaves = new() { Margin = new(0, 8, 0, 0) };
    readonly Border efecto = new() { CornerRadius = new(6), BorderThickness = new(1.5), Padding = new(14, 10, 14, 10), Margin = new(0, 4, 0, 0) };
    readonly TextBlock titulo = new() { TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold }, detalle = new() { TextWrapping = TextWrapping.Wrap };
    readonly Button si = Aviso.Boton("Añadir", null, true);
    public FrameworkElement Cuerpo { get; }
    public bool EsCarpeta { get => carpeta.IsChecked == true; set => (value ? carpeta : proyecto).IsChecked = true; }
    public bool SinClaves { get => sinClaves.IsChecked == true; set => sinClaves.IsChecked = value; }
    public List<string> Excluir => EsCarpeta && SinClaves ? v.Claves : [];

    public ClaseWindow(string ruta, Vistazo v, int cual = 1, int total = 1)
    {
        this.v = v;
        Aviso.Preparar(this, "Copia inteligente", 780);
        string nombre = System.IO.Path.GetFileName(System.IO.Path.TrimEndingDirectorySeparator(ruta));
        var todo = new StackPanel { Margin = new(22) };
        todo.Children.Add(Aviso.Cabecera("\uE8B7", $"¿Qué es «{(nombre.Length > 0 ? nombre : ruta)}»?", ruta + (total > 1 ? $"  ·  carpeta {cual} de {total}" : ""), Tono.Azul));
        proyecto = Opcion("Proyecto", !v.PareceCarpeta, "Un programa, una web o un trabajo que haces con una IA.", "tu código y tus documentos.", "lo que se puede volver a generar, el historial de Git, los temporales ni las claves.");
        carpeta = Opcion("Carpeta normal", v.PareceCarpeta, "Fotos, documentos, música o lo que quieras.", "todo, sea lo que sea.", "solo lo que tú digas.");
        var fila = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, Margin = new(0, 16, -8, 0) };
        fila.Children.Add(proyecto);
        fila.Children.Add(carpeta);
        todo.Children.Add(fila);
        sinClaves.Content = "No copiar " + Vistazo.Lista(v.Claves);
        var dentro = new StackPanel();
        foreach (var x in new UIElement[] { titulo, detalle, sinClaves }) dentro.Children.Add(x);
        efecto.Child = dentro;
        AutomationProperties.SetLiveSetting(titulo, AutomationLiveSetting.Polite);
        todo.Children.Add(efecto);
        var nota = new TextBlock { Text = v.Motivo + " Puedes cambiarlo después en «Opciones».", Margin = new(0, 10, 0, 0) };
        nota.SetResourceReference(StyleProperty, "Sub");
        todo.Children.Add(nota);
        var no = Aviso.Boton(total > 1 ? "Saltar esta" : "Cancelar", null, false);
        no.IsCancel = si.IsDefault = true;
        si.Click += (_, _) => DialogResult = true;
        todo.Children.Add(Aviso.Botones(no, si));
        Content = Cuerpo = Aviso.Fondo(todo);
        proyecto.Checked += (_, _) => Pintar();
        carpeta.Checked += (_, _) => Pintar();
        EsCarpeta = v.PareceCarpeta;
        Loaded += (_, _) => (EsCarpeta ? carpeta : proyecto).Focus();
    }

    static RadioButton Opcion(string nombre, bool parece, string que, string copia, string fuera)
    {
        static TextBlock Linea(string negrita, string t) => new() { TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.Normal, FontSize = 13, Margin = new(0, 6, 0, 0), Inlines = { new Run(negrita) { FontWeight = FontWeights.SemiBold }, new Run(t) } };
        var s = new StackPanel();
        foreach (var x in new[] { Linea("", que), Linea("Copia: ", copia), Linea("No copia: ", fuera) }) s.Children.Add(x);
        var b = new RadioButton { GroupName = "clase", Tag = nombre + (parece ? "  ·  parece esto" : ""), Content = s };
        b.SetResourceReference(StyleProperty, "OpcionGrande");
        AutomationProperties.SetName(b, nombre);
        AutomationProperties.SetHelpText(b, $"{que} Copia {copia} No copia {fuera}");
        return b;
    }

    void Pintar()
    {
        bool claves = EsCarpeta && v.Claves.Count > 0;
        sinClaves.Visibility = claves ? Visibility.Visible : Visibility.Collapsed;
        (titulo.Text, detalle.Text, var tono) = claves ? ("Aquí hay archivos con claves: " + Vistazo.Lista(v.Claves), "También se copiarán al destino, salvo que los excluyas.", Tono.Ambar)
            : EsCarpeta ? ("Se copiará todo lo que hay en esta carpeta", "Después puedes excluir lo que quieras en «Opciones».", Tono.Verde)
            : v.Fuera.Count > 0 ? ("En esta carpeta no se copiará", Vistazo.Lista(v.Fuera), Tono.Azul) : ("A primera vista no se queda nada fuera", "Solo se ha mirado el primer nivel de la carpeta.", Tono.Neutro);
        (efecto.Background, efecto.BorderBrush) = (tono.Fondo, tono.Marco);
        si.Content = EsCarpeta ? "Añadir como carpeta normal" : "Añadir como proyecto";
    }
}
