using System.ComponentModel;
using System.IO;
using System.Windows;
using CopiaInteligente.Motor;

namespace CopiaInteligente;

public class FilaVersion(ArchivoGuardado a) : INotifyPropertyChanged
{
    bool incluir;
    public ArchivoGuardado Dato => a;
    public bool Incluir { get => incluir; set { incluir = value; PropertyChanged?.Invoke(this, new(nameof(Incluir))); } }
    public bool Puede => !a.Igual;
    public string Archivo => a.Guardado.Ruta.Replace('/', '\\');
    static string Datos(Entrada e) => $"{e.FechaUtc.ToLocalTime():dd/MM/yyyy HH:mm} · {(e.Tamano + 1023) / 1024:N0} KB";
    public string Ahora => a.Actual == null ? "Ya no existe" : Datos(a.Actual);
    public string Guardado => Datos(a.Guardado);
    public string Situacion => a.Igual ? "=  Igual" : a.Actual == null ? "Se recupera" : "Distinto";
    public Tono TonoAhora => a.Igual ? Tono.Verde : Tono.Neutro;
    public Tono TonoGuardado => a.Igual ? Tono.Verde : a.Actual == null ? Tono.Morado : Tono.Ambar;
    public event PropertyChangedEventHandler? PropertyChanged;
}

public record CajaVersion(VersionGuardada Dato, List<Entrada>? Archivos)
{
    public string Titulo => $"{(Archivos == null ? "Los archivos" : Archivos.Count == 1 ? "El archivo" : $"Los {Archivos.Count:N0} archivos")} que había {(Dato.EnDestino ? "en el destino" : "en este equipo")}";
    public string Donde => (Archivos == null ? "" : $"{(Archivos.Sum(a => a.Tamano) + 1023) / 1024:N0} KB · ") + (Dato.EnDestino ? "versión guardada en el destino" : "versión guardada en este equipo");
    public string Nombres => Archivos == null ? "Leyendo…" : string.Join("\n", Archivos.Take(4).Select(a => a.Ruta.Replace('/', '\\'))) + (Archivos.Count > 4 ? $"\ny {Archivos.Count - 4:N0} más" : "");
    public Tono Tono => Dato.EnDestino ? Tono.Morado : Tono.Azul;
}

// Una línea del historial: qué se hizo y qué se puede recuperar de ello.
public class CopiaVista(Hecho h, string equipo, bool conDestino) : INotifyPropertyChanged
{
    bool abierta;
    readonly Dictionary<VersionGuardada, List<Entrada>> contenido = [];
    bool AquiMismo => h.Equipo.Equals(equipo, StringComparison.OrdinalIgnoreCase);

    public Hecho Dato => h;
    public bool Abierta { get => abierta; set { abierta = value; PropertyChanged?.Invoke(this, new(null)); } }
    public string Dia { get; set; } = "";
    public Visibility VerDia => Dia.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    public string Hora => h.Cuando.ToString("HH:mm");
    public string Verbo => h.Que switch { Hizo.Copiar => "Copia", Hizo.SinTerminar => "Copia sin terminar", _ => h.Que.ToString() };
    public string Desde => $" desde {h.Equipo}" + (AquiMismo ? " (este equipo)" : "");
    public string Detalle
    {
        get
        {
            static string N(int n, string uno, string varios) => n == 0 ? "" : n == 1 ? $"1 {uno}" : $"{n:N0} {varios}";
            if (h.Que == Hizo.SinTerminar) return "Se cortó o no llegó a anotarse en copia.md";
            if (h.Que == Hizo.Restaurar) return N(h.Bajados, "archivo recuperado", "archivos recuperados");
            var partes = new[] { N(h.Subidos, "llevado", "llevados"), N(h.Bajados, "traído", "traídos"), N(h.Borrados, "borrado", "borrados"), N(h.Conflictos, "conflicto", "conflictos"), N(h.Errores, "con error", "con error") }.Where(x => x.Length > 0).ToList();
            return partes.Count == 0 ? "Sin archivos que copiar" : string.Join(" · ", partes);
        }
    }

    bool Leido => h.Versiones.All(contenido.ContainsKey);
    public int? Archivos => Leido ? contenido.Values.Sum(l => l.Count) : null;
    public bool Puede => h.Versiones.Count > 0 && Archivos != 0;
    bool Caducada => h.Caduca < DateTime.Now;
    string Plazo => Caducada ? "hasta la próxima copia" : $"hasta el {h.Caduca:dd/MM}";
    // Hubo versiones, no han caducado y aquí no se ven.
    bool Ausente => h.Versiones.Count == 0 && h.Sello != null && !Caducada;

    public string Etiqueta => Puede ? Archivos switch { null => $"Se puede recuperar · {Plazo}", 1 => $"Se puede recuperar 1 archivo · {Plazo}", var n => $"Se pueden recuperar {n:N0} archivos · {Plazo}" }
        : Ausente && !conDestino ? "Falta conectar el destino" : Ausente && !AquiMismo ? $"Solo desde {h.Equipo} · {Plazo}" : "Solo registro";
    public Tono Tono => Puede ? Tono.Verde : Ausente && (!conDestino || !AquiMismo) ? Tono.Ambar : Tono.Neutro;
    public List<CajaVersion> Cajas => Puede && abierta ? [.. h.Versiones.OrderBy(v => v.EnDestino).Select(v => new CajaVersion(v, contenido.GetValueOrDefault(v))).Where(c => c.Archivos?.Count != 0)] : [];
    public string Explica =>
        Puede ? (!conDestino && h.Sello != null && h.Que != Hizo.Restaurar ? "Puede haber más archivos guardados en el destino, que no está conectado." : !AquiMismo && h.Bajados + h.Borrados > 0 ? $"Lo que se sustituyera en {h.Equipo} solo se recupera desde ese equipo." : "")
        : h.Sello == null ? "No sustituyó ni borró nada, así que no hay nada que recuperar."
        : Caducada ? $"Lo que sustituyó se guardó 7 días y caducó el {h.Caduca:dd/MM/yyyy}. Queda la constancia de la copia."
        : !conDestino ? "Lo que sustituyó está guardado en el destino, que no está conectado."
        : !AquiMismo ? $"{h.Equipo} guardó en su propio disco lo que sustituyó. Abre este programa en ese equipo para recuperarlo."
        : "Lo que sustituyó ya no está guardado.";
    public Visibility VerExplica => Explica.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility VerDetalle => abierta ? Visibility.Visible : Visibility.Collapsed;
    public string Signo => abierta ? "\uE70E" : "\uE70D";
    public string Lectura => $"{h.Cuando:dd/MM/yyyy HH:mm}, {Verbo}{Desde}, {Detalle}, {Etiqueta}";

    public void Poner(VersionGuardada v, List<Entrada> archivos) { contenido[v] = archivos; PropertyChanged?.Invoke(this, new(null)); }
    public event PropertyChangedEventHandler? PropertyChanged;
}

public partial class MainWindow
{
    VersionGuardada? version;
    int pedido;
    Sincronizador? motorHist;             // el del proyecto elegido; si no es el activo, solo ve este equipo hasta conectar
    IAlmacen? destinoHist;                // conexión abierta desde el historial
    DestinoCfg? usadoHist;
    List<CopiaVista> copias = [];

    void SoltarHistorial()
    {
        pedido++;
        (destinoHist as IDisposable)?.Dispose();
        (destinoHist, usadoHist, motorHist) = (null, null, null);
    }

    async Task CargarHistorial()
    {
        int mio = ++pedido;
        if (sitio is not { } p) return;
        bool es = EsActivo(p), conDestino = es || destinoHist != null;
        motorHist = es ? activo! : destinoHist != null ? motorHist! : SoloAqui(p);
        var motor = motorHist;
        // Se recorta por el medio: el final es lo que dice qué proyecto es.
        static string Corta(string r) => r.Length <= 40 ? r : r[..Math.Min(r.StartsWith(@"\\") ? r.IndexOf('\\', 2) + 1 : 3, 15)] + "…" + r[^27..];
        RutaHist.Text = Corta(p.Ruta);
        RutaHist.ToolTip = p.Ruta;
        DestinoHist.Text = p == demo ? Path.Combine(Demo.Destino, "Demo") : ((es ? usado : usadoHist) ?? p.Destinos.FirstOrDefault(d => d.Definido))?.Donde(p.Nombre) ?? "Sin definir";
        DestinoHist.ToolTip = DestinoHist.Text;
        DestinoHist.Text = Corta(DestinoHist.Text);
        PuedesHist.Text = "Buscando…";
        CajaConectar.Visibility = Visibility.Collapsed;
        EstadoHist.Visibility = Visibility.Collapsed;
        var abiertas = copias.Where(c => c.Abierta).Select(c => c.Dato.Cuando).ToHashSet();
        bool otro = ListaHist.Tag != p;
        if (otro) { ListaHist.Tag = p; copias = []; ListaHist.ItemsSource = null; }
        string? fallo = null;
        try
        {
            (var hechos, fallo) = await Task.Run(() =>
            {
                var v = motor.VerVersiones(false);
                string? f = null;
                if (conDestino) try { v.AddRange(motor.VerVersiones(true)); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { f = ex.Message; }
                return (Cronologia.Unir(p.Ruta, v), f);
            });
            if (mio != pedido) return;
            if (fallo != null) conDestino = false;
            copias = [.. hechos.Select(h => new CopiaVista(h, Environment.MachineName, conDestino))];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (mio != pedido) return;
            copias = [];
            FiltrarHistorial(this, new RoutedEventArgs());
            (PuedesHist.Text, EstadoHist.Text, EstadoHist.Visibility) = ("—", "No se ha podido leer el historial: " + ex.Message, Visibility.Visible);
            return;
        }
        if (otro) { if (copias.FirstOrDefault(c => c.Puede) is { } primera) primera.Abierta = true; }
        else foreach (var c in copias) c.Abierta = abiertas.Contains(c.Dato.Cuando);
        if (!conDestino && p.Listo)
        {
            CajaConectar.Visibility = Visibility.Visible;
            TextoConectar.Text = fallo != null ? "No se ha podido leer lo guardado en el destino: " + fallo : "Solo ves lo guardado en este equipo. Conecta para ver también lo del destino.";
            BotonConectar.Visibility = es ? Visibility.Collapsed : Visibility.Visible;
        }
        FiltrarHistorial(this, new RoutedEventArgs());
        // Los archivos de cada versión se cuentan después: por SFTP puede tardar.
        foreach (var c in copias.Where(c => c.Dato.Versiones.Count > 0).ToList())
            foreach (var v in c.Dato.Versiones)
            {
                try
                {
                    var l = await Task.Run(() => motor.Contenido(v));
                    if (mio != pedido) return;
                    c.Poner(v, l);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ObjectDisposedException) { if (mio != pedido) return; }
            }
        ContarHistorial();
        if (HistPuede.IsChecked == true) FiltrarHistorial(this, new RoutedEventArgs());
    }

    void ContarHistorial()
    {
        var puede = copias.Where(c => c.Puede).ToList();
        HistTodo.Content = $"Todas las copias  {copias.Count:N0}";
        HistPuede.Content = $"Se puede recuperar  {puede.Count:N0}";
        string de = puede.Count == 1 ? "1 copia" : $"{puede.Count:N0} copias";
        PuedesHist.Text = puede.Count == 0 ? "Nada por ahora" : puede.Any(c => c.Archivos == null) ? $"Archivos de {de}" : $"{Mensajes.Archivos(puede.Sum(c => c.Archivos!.Value))} de {de}";
    }

    void FiltrarHistorial(object s, RoutedEventArgs e)
    {
        if (ListaHist == null) return;
        ContarHistorial();
        bool solo = HistPuede.IsChecked == true;
        var ver = copias.Where(c => !solo || c.Puede).ToList();
        var es = System.Globalization.CultureInfo.GetCultureInfo("es-ES");
        DateTime? antes = null;
        foreach (var c in ver)
        {
            var d = c.Dato.Cuando.Date;
            c.Dia = d == antes ? "" : (d == DateTime.Today ? "Hoy, " : d == DateTime.Today.AddDays(-1) ? "Ayer, " : "") + d.ToString("d 'de' MMMM 'de' yyyy", es);
            antes = d;
        }
        ListaHist.ItemsSource = ver;
        EstadoHist.Visibility = ver.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        EstadoHist.Text = solo ? "No hay nada que recuperar en este proyecto. Aparecerá cuando una copia sustituya o borre algo." : "Este proyecto todavía no se ha sincronizado.";
    }

    async void ConectarHistorial(object s, RoutedEventArgs e) => await ConectarHistorial();
    async Task ConectarHistorial()
    {
        if (sitio is not { } p || EsActivo(p) || copia != null || comparando != null) return;
        int mio = ++pedido;
        BotonConectar.IsEnabled = false;
        TextoConectar.Text = "Conectando con el destino…";
        string? fallo = null;
        try
        {
            var (a, _) = await conexiones.Abrir(p);
            if (mio != pedido || sitio != p) { (a as IDisposable)?.Dispose(); return; }
            (destinoHist as IDisposable)?.Dispose();
            (destinoHist, usadoHist) = (a, conexiones.Usado);
            motorHist = new Sincronizador(p.Nombre, p.Ruta, a, DatosDe(p), Exclusiones.Iniciales);
        }
        catch (Cancelado) { }
        catch (HuellaNoConfiada) { fallo = "La huella del servidor ha cambiado. Revísala en «Destinos…» con «Probar conexión»."; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { fallo = ex.Message; }
        finally { BotonConectar.IsEnabled = true; }
        if (mio != pedido) return;
        await CargarHistorial();
        if (fallo != null) TextoConectar.Text = "No se ha podido conectar: " + fallo;
    }

    async void AbrirVersion(object s, RoutedEventArgs e) => await VerVersion(((CajaVersion)((FrameworkElement)s).DataContext).Dato);

    async Task VerVersion(VersionGuardada v)
    {
        if (motorHist is not { } motor || sitio == null || copia != null) return;
        version = v;
        VistaHist.Visibility = Visibility.Collapsed;
        VistaRest.Visibility = Visibility.Visible;
        SubtituloRest.Text = $"{sitio.Nombre} · antes de la copia del {v.Cuando:dd/MM/yyyy} a las {v.Cuando:HH:mm} · {(v.EnDestino ? "lo que había en el destino" : "lo que había en este equipo")}";
        ListaRest.ItemsSource = null;
        BotonRest.IsEnabled = BotonRestTodos.IsEnabled = false;
        EstadoRest.Text = "Comparando con lo que hay ahora…";
        try
        {
            var filasV = (await Task.Run(() => motor.VerContenido(v))).Select(x => new FilaVersion(x)).OrderBy(f => !f.Puede).ToList();
            if (version != v) return;
            ListaRest.ItemsSource = filasV;
            BotonRestTodos.IsEnabled = filasV.Any(f => f.Puede);
            RevisarRest(this, new RoutedEventArgs());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { EstadoRest.Text = "No se ha podido leer: " + ex.Message; }
    }

    List<FilaVersion> FilasRest => ListaRest.ItemsSource as List<FilaVersion> ?? [];

    void RevisarRest(object s, RoutedEventArgs e)
    {
        int n = FilasRest.Count(f => f.Incluir), puede = FilasRest.Count(f => f.Puede);
        BotonRest.IsEnabled = n > 0;
        BotonRest.Content = n == 0 ? "Restaurar" : $"Restaurar {Mensajes.Archivos(n)}";
        BotonRestTodos.Content = n > 0 && n == puede ? "Ninguno" : "Todos";
        EstadoRest.Text = puede == 0 ? "Todo está igual que en esta versión: no hay nada que restaurar." : "Marca lo que quieras recuperar. Lo que hay ahora se guarda antes.";
    }

    void MarcarRest(object s, RoutedEventArgs e)
    {
        var pueden = FilasRest.Where(f => f.Puede).ToList();
        bool marcar = pueden.Any(f => !f.Incluir);
        foreach (var f in pueden) f.Incluir = marcar;
        RevisarRest(s, e);
    }

    void VolverAHistorial(object s, RoutedEventArgs e) { version = null; NavHist.IsChecked = true; Navegar(s, e); }

    async void Restaurar(object s, RoutedEventArgs e) => await RestaurarMarcados();

    async Task RestaurarMarcados()
    {
        var cuales = FilasRest.Where(f => f.Incluir).Select(f => f.Dato).ToList();
        if (motorHist is not { } motor || sitio is not { } p || version is not { } v || cuales.Count == 0 || !Preguntar(Mensajes.Restaurar(cuales.Count, cuales.Count(x => x.Actual != null), v.Cuando))) return;
        VistaRest.IsEnabled = NavDiff.IsEnabled = NavSync.IsEnabled = false;
        Navegacion(false);
        EstadoRest.Text = "Restaurando…";
        Resultado? r = null;
        string? error = null;
        try { r = await Task.Run(() => motor.Restaurar(v, cuales)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { error = ex.Message; }
        VistaRest.IsEnabled = true;
        Navegacion(true);
        // Lo comparado antes ya no vale.
        if (EsActivo(p)) YaNoVale();
        else NavDiff.IsEnabled = NavSync.IsEnabled = comparacion != null;
        if (error != null) Decir(Mensajes.Problema("No se ha podido restaurar", error));
        else if (r!.Errores.Count > 0) Decir(Mensajes.Problema($"{Mensajes.Archivos(r.Errores.Count)} sin restaurar", $"Se han restaurado {r.Bajados:N0}. El resto sigue como estaba.", Mensajes.Errores(r.Errores)));
        else if (!prueba && Aviso.Abrir(this, Mensajes.Restaurado(r.Bajados))) { CompararSitio(this, new RoutedEventArgs()); return; }
        await VerVersion(v);
    }
}
