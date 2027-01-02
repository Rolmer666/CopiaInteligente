using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using CopiaInteligente.Motor;

namespace CopiaInteligente;

// Una línea del desplegable: un título, una conexión ya hecha o un tipo nuevo.
public record OpcionDestino(string Texto, int Tipo, DestinoCfg? Cfg = null, List<ProyectoCfg>? Usan = null, bool Titulo = false)
{
    public string Sigla => Cfg?.Sigla ?? (Titulo ? "" : Tipo switch { 1 => "SMB", 2 => "SFTP", _ => "" });
    public Visibility VerSigla => Sigla.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    public string Detalle => Cfg == null ? "" : string.Join(" · ", new[] { Cfg.Detalle, Cfg.Boveda.Length > 0 ? "contraseña guardada" : "", Usan is { Count: > 0 } u ? "en " + string.Join(", ", u.Take(3).Select(p => p.Nombre)) + (u.Count > 3 ? $" y {u.Count - 3} más" : "") : "" }.Where(x => x.Length > 0));
    public Visibility VerDetalle => Detalle.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    public bool Puede => !Titulo;
    public FontWeight Peso => Titulo || Cfg != null ? FontWeights.SemiBold : FontWeights.Normal;
    public override string ToString() => Texto;
}

public class DestinoVista : INotifyPropertyChanged
{
    readonly Ajustes ajustes;
    readonly ProyectoCfg proyecto;
    OpcionDestino elegida;
    bool cambia;
    string resultado = "";
    public string? Huella, Probada;
    public string Boveda = "";

    public DestinoVista(DestinoCfg d, Ajustes a, ProyectoCfg p)
    {
        (ajustes, proyecto) = (a, p);
        var hechas = a.YaConfiguradas().OrderByDescending(x => x.Usan.Count).Select(x => new OpcionDestino(x.Cfg.Principal, x.Cfg.Tipo == "sftp" ? 2 : 1, x.Cfg, x.Usan)).ToList();
        Opciones = [new("Sin definir", 0), .. hechas.Count > 0 ? [new OpcionDestino("Ya configuradas", 0, Titulo: true), .. hechas] : Array.Empty<OpcionDestino>(),
            new("Nueva", 0, Titulo: true), new("Carpeta compartida o local…", 1), new("Servidor…", 2)];
        elegida = d.Definido ? hechas.First(x => x.Cfg!.Identidad == d.Identidad) : Opciones[0];
        Rellenar(d);
    }

    void Rellenar(DestinoCfg d)
    {
        (Carpeta, CarpetaSftp) = d.Tipo == "sftp" ? ("", d.Carpeta) : (d.Carpeta, "");
        (Servidor, Puerto, Usuario, Huella, Boveda, Probada) = (d.Servidor, d.Puerto.ToString(), d.Usuario, d.Huella, d.Boveda, null);
    }

    public List<OpcionDestino> Opciones { get; }
    public OpcionDestino Elegida
    {
        get => elegida;
        set
        {
            if (value == null || value.Titulo || value == elegida) return;
            (elegida, cambia, resultado) = (value, false, "");
            Rellenar(value.Cfg ?? new());
            Avisar(null);
        }
    }
    // Solo el tipo: 1, carpeta nueva; 2, SFTP nuevo.
    public int Tipo { get => elegida.Tipo; set => Elegida = value == 0 ? Opciones[0] : Opciones.Last(o => o.Tipo == value && o.Cfg == null); }
    public void Cambiar() { cambia = true; resultado = ""; Avisar(null); }

    // Una conexión sin proyecto, para mirar qué hay en ella.
    public bool Suelta { get; init; }
    public string Titulo => Suelta ? "Conexión nueva" : $"Prioridad {puesto}";
    public string Papel => Suelta ? "La misma que usan tus otros equipos" : puesto == 1 ? "Se usa siempre que responda" : "De reserva: se usa si la 1 no responde";
    int puesto = 1;
    public int Puesto { get => puesto; set { puesto = value; Avisar(null); } }
    public Tono Tono => elegida.Tipo == 0 ? Tono.Neutro : DestinoFila.De(puesto);
    public string Resultado { get => resultado; set { resultado = value; Avisar(nameof(Resultado)); } }
    public string Carpeta { get; set; } = "";
    public string CarpetaSftp { get; set; } = "";
    public string Servidor { get; set; } = "";
    public string Puerto { get; set; } = "22";
    public string Usuario { get; set; } = "";

    bool Hecha => elegida.Cfg != null && !cambia;
    public List<ProyectoCfg> Otros => elegida.Usan?.Where(p => p != proyecto).ToList() ?? [];
    // La conexión que se está cambiando, si es que se cambia.
    public string? Antes => cambia ? elegida.Cfg!.Identidad : null;
    static Visibility Ver(bool si) => si ? Visibility.Visible : Visibility.Collapsed;
    public Visibility VerHecha => Ver(Hecha);
    public Visibility VerCarpeta => Ver(elegida.Tipo == 1 && !Hecha);
    public Visibility VerSftp => Ver(elegida.Tipo == 2 && !Hecha);
    public Visibility VerProbar => Ver(elegida.Tipo != 0);
    public string NotaHecha => (Boveda.Length > 0 ? "Contraseña guardada y cifrada: no hay que volver a escribirla. " : elegida.Tipo == 2 ? "La contraseña se pide al conectar. " : "")
        + (Otros.Count == 0 ? "Solo la usa este proyecto." : $"También {(Otros.Count == 1 ? "la usa" : "la usan")} {string.Join(", ", Otros.Take(4).Select(p => p.Nombre))}{(Otros.Count > 4 ? $" y {Otros.Count - 4} más" : "")}.");
    public string NotaClave => Boveda.Length > 0 ? "Contraseña guardada y cifrada para tu usuario de Windows en este equipo." : "La contraseña se pide al conectar. Ahí eliges si guardarla cifrada o solo usarla en esta sesión.";
    public event PropertyChangedEventHandler? PropertyChanged;
    public void Avisar(string? n) => PropertyChanged?.Invoke(this, new(n));

    // Devuelve la configuración o el motivo por el que no vale.
    public (DestinoCfg? cfg, string error) Leer()
    {
        if (elegida.Tipo == 0) return (new(), "");
        if (Hecha) { var c = elegida.Cfg!.Copia(); (c.Huella, c.Boveda) = (Huella, Boveda); return (c, ""); }
        if (elegida.Tipo == 1)
        {
            string c = Carpeta.Trim().Trim('"');
            return Path.IsPathFullyQualified(c) ? (new() { Tipo = "carpeta", Carpeta = c }, "") : (null, "Escribe la ruta completa de la carpeta.");
        }
        if (Servidor.Trim().Length == 0 || Usuario.Trim().Length == 0 || CarpetaSftp.Trim().Length == 0) return (null, "Faltan el servidor, el usuario o la carpeta.");
        if (!int.TryParse(Puerto, out int p) || p is < 1 or > 65535) return (null, "El puerto no es válido.");
        var n = new DestinoCfg { Tipo = "sftp", Servidor = Servidor.Trim(), Puerto = p, Usuario = Usuario.Trim(), Carpeta = CarpetaSftp.Trim() };
        // La huella y la contraseña solo valen para el mismo servidor y usuario.
        if (Probada == n.Cuenta || (cambia && elegida.Cfg!.Cuenta == n.Cuenta)) (n.Huella, n.Boveda) = (Huella, Boveda);
        else ajustes.Completar(n);
        return (n, "");
    }
}

public partial class DestinosWindow : Window
{
    readonly ProyectoCfg proyecto;
    readonly Ajustes ajustes;
    readonly Conexiones conexiones;
    public DestinoVista A, B;
    // Qué hacer si se cambia una conexión que usan otros proyectos.
    public Func<List<ProyectoCfg>, Eleccion> Compartida;

    public DestinosWindow(ProyectoCfg p, Ajustes a, Conexiones c)
    {
        InitializeComponent();
        (proyecto, ajustes, conexiones) = (p, a, c);
        Nombre.Text = p.Nombre;
        (Emblema.Ruta, Emblema.Nombre) = (p.Ruta, p.Nombre);
        (A, B) = (new(p.Destinos[0], a, p), new(p.Destinos[1], a, p));
        Compartida = l => Aviso.Elegir(this, Mensajes.Compartida([.. l.Select(x => x.Nombre)]));
        Colocar();
    }

    // Solo la conexión: se guarda para mirar qué hay en ella, sin ser de ningún proyecto.
    public DestinosWindow(Ajustes a, Conexiones c) : this(new ProyectoCfg { Nombre = "Conexión", Ruta = Ajustes.Carpeta }, a, c)
    {
        suelta = true;
        Title = "Añadir conexión";
        Width = 520;
        A = new(new(), a, proyecto) { Suelta = true, Tipo = 1 };
        Uno.Content = A;
        foreach (var x in new UIElement[] { PanelNombre, NotaNombre, Dos, BotonCambio }) x.Visibility = Visibility.Collapsed;
        Hueco.Width = ColDos.Width = new(0);
        NotaFinal.Text = "Al guardar se mira qué hay en ella. No se copia ni se cambia nada.";
    }
    readonly bool suelta;

    string? GuardarSuelta()
    {
        var (d, error) = A.Leer();
        if (d == null) return error;
        if (!d.Definido) return "Elige un tipo de conexión.";
        ajustes.Releer();
        if (ajustes.YaConfiguradas().All(x => x.Cfg.Identidad != d.Identidad)) ajustes.Sueltas.Add(d);
        if (d.Tipo == "sftp" && d.Huella != null) ajustes.Propagar(d);
        ajustes.Guardar();
        return null;
    }

    void CambiarDatos(object s, RoutedEventArgs e) => ((DestinoVista)((FrameworkElement)s).DataContext).Cambiar();

    void Colocar() { (A.Puesto, B.Puesto) = (1, 2); Uno.Content = A; Dos.Content = B; }
    void Intercambiar(object s, RoutedEventArgs e) { (A, B) = (B, A); Colocar(); }

    void ElegirCarpeta(object s, RoutedEventArgs e)
    {
        var v = (DestinoVista)((FrameworkElement)s).DataContext;
        var d = new Microsoft.Win32.OpenFolderDialog { Title = "Carpeta de destino" };
        if (d.ShowDialog(this) == true) { v.Carpeta = d.FolderName; v.Avisar(null); }
    }

    async void Probar(object s, RoutedEventArgs e)
    {
        var boton = (Button)s;
        boton.IsEnabled = false;
        await Probar((DestinoVista)boton.DataContext);
        boton.IsEnabled = true;
    }

    public async Task Probar(DestinoVista v)
    {
        var (cfg, error) = v.Leer();
        if (cfg == null || !cfg.Definido) { v.Resultado = cfg == null ? error : "Elige un tipo de destino."; return; }
        v.Resultado = "Conectando…";
        try
        {
            IAlmacen a;
            try { a = await conexiones.Abrir(cfg, proyecto.Ruta); }
            catch (HuellaNoConfiada h) when (h.Cambiada && conexiones.ConfiarCambio(cfg, h.Huella)) { cfg.Huella = h.Huella; a = await conexiones.Abrir(cfg, proyecto.Ruta); }
            (a as IDisposable)?.Dispose();
            v.Resultado = "Conecta bien.";
            if (cfg.Tipo == "sftp") (v.Huella, v.Boveda, v.Probada) = (cfg.Huella, cfg.Boveda, cfg.Cuenta);
            v.Avisar(nameof(v.NotaClave));
            v.Avisar(nameof(v.NotaHecha));
        }
        catch (Cancelado) { v.Resultado = "Cancelado."; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { v.Resultado = ex.Message; }
    }

    void Guardar(object s, RoutedEventArgs e) { if (Aplicar() is { } error) { if (error.Length > 0) Aviso.Abrir(this, Mensajes.Problema("Falta algo por revisar", error)); } else DialogResult = true; }

    public string? Aplicar()
    {
        if (suelta) return GuardarSuelta();
        string nombre = Nombre.Text.Trim();
        if (nombre.Length == 0 || Ajustes.Limpiar(nombre) != nombre) return "El nombre no puede estar vacío, empezar por punto o guion bajo ni llevar signos como / : * ?";
        if (ajustes.Usado(nombre, proyecto)) return "Ya hay otro proyecto con ese nombre. Los dos acabarían en la misma carpeta del destino.";
        var (a, ea) = A.Leer();
        var (b, eb) = B.Leer();
        if (a == null) return "Prioridad 1: " + ea;
        if (b == null) return "Prioridad 2: " + eb;
        if (a.Definido && b.Definido && a.Identidad == b.Identidad) return "Los dos destinos son el mismo.";
        // Primero se pregunta todo y después se cambia: cancelar no deja nada a medias.
        var enTodos = new List<(string antes, DestinoCfg nueva)>();
        foreach (var (v, nueva) in new[] { (A, a), (B, b) })
        {
            if (v.Antes is not { } antes || antes == nueva.Identidad || v.Otros.Count == 0) continue;
            var que = Compartida(v.Otros);
            if (que == Eleccion.Nada) return "";
            if (que == Eleccion.Otra) enTodos.Add((antes, nueva));
        }
        foreach (var (antes, nueva) in enTodos) ajustes.CambiarEnTodos(antes, nueva);
        if (!a.Definido && b.Definido) (a, b) = (b, a);
        proyecto.Nombre = nombre;
        proyecto.Destinos = [a, b];
        foreach (var x in proyecto.Destinos.Where(x => x.Tipo == "sftp" && x.Huella != null)) ajustes.Propagar(x);
        ajustes.Guardar();
        return null;
    }
}

