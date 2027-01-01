using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace CopiaInteligente;

public partial class MainWindow
{
    readonly ObservableCollection<string> raices = [];
    CancellationTokenSource? busqueda;

    void AnadirRaiz(object s, RoutedEventArgs e)
    {
        var d = new Microsoft.Win32.OpenFolderDialog { Title = "Carpetas donde buscar proyectos", Multiselect = true };
        if (d.ShowDialog(this) != true) return;
        foreach (var f in d.FolderNames)
            if (!raices.Contains(f, StringComparer.OrdinalIgnoreCase)) raices.Add(f);
    }

    void QuitarRaiz(object s, RoutedEventArgs e) => raices.Remove((string)((Button)s).DataContext);

    async void Buscar(object s, RoutedEventArgs e)
    {
        if (busqueda != null) { busqueda.Cancel(); return; }
        if (todos != null) return;
        await BuscarProyectos();
    }

    async Task BuscarProyectos()
    {
        if (raices.Count == 0) { EstadoBusqueda.Text = "Añade al menos una carpeta."; return; }
        busqueda = new CancellationTokenSource();
        BotonBuscar.Content = "Parar";
        var t = Stopwatch.StartNew();
        int carpetas = 0;
        var avance = new Progress<int>(n => { carpetas = n; if (busqueda != null) EstadoBusqueda.Text = $"Buscando… {n:N0} carpetas"; });
        try
        {
            var origen = raices.ToArray();
            var parar = busqueda.Token;
            var lista = await Task.Run(() => Buscador.Buscar(origen, parar, avance));
            (hallazgos, soloEstado) = (lista, null);
            PintarHallazgos();
            EstadoBusqueda.Text = $"{(lista.Count == 1 ? "1 proyecto" : $"{lista.Count:N0} proyectos")} en {t.Elapsed.TotalSeconds:0.0} s · {carpetas:N0} carpetas miradas. «Copiado» es la última copia; para saber si hay cambios, compara.";
        }
        catch (OperationCanceledException) { EstadoBusqueda.Text = "Búsqueda parada."; }
        finally { busqueda.Dispose(); busqueda = null; BotonBuscar.Content = "Buscar proyectos"; }
    }

    // ---------- Encontrados ----------

    List<Hallazgo> hallazgos = [];
    string? soloEstado;
    bool pintandoHall;

    void PintarHallazgos()
    {
        if (hallazgos.Count == 0) { Hallazgos.ItemsSource = null; FiltrosHall.ItemsSource = null; BotonCompHall.IsEnabled = todos != null; RevisarMarcas(); return; }
        var todas = hallazgos.Select(h =>
        {
            var p = ajustes.Proyectos.FirstOrDefault(x => x.Ruta.Equals(h.Ruta, StringComparison.OrdinalIgnoreCase));
            if (p != null) h.Incluir = false;
            return new HallazgoVista(h, p, Estado.De(p, p == null ? null : resumenes.GetValueOrDefault(p)));
        }).OrderBy(v => v.Estado.Orden).ToList();
        if (!todas.Any(v => v.Estado.Titulo == soloEstado)) soloEstado = null;
        pintandoHall = true;
        FiltrosHall.ItemsSource = new[] { new FiltroHallazgo($"Todos  {todas.Count:N0}", Tono.Neutro, null, soloEstado == null) }
            .Concat(todas.GroupBy(v => v.Estado.Titulo).Select(g => new FiltroHallazgo($"{g.Key}  {g.Count():N0}", TonoDeNombre.De(g.First().Estado.Color), g.Key, soloEstado == g.Key))).ToList();
        pintandoHall = false;
        var ver = todas.Where(v => soloEstado == null || v.Estado.Titulo == soloEstado).ToList();
        foreach (var g in ver.GroupBy(v => v.Estado.EnApp)) g.First().Cuantos = $"{g.Count():N0}";
        Hallazgos.ItemsSource = ver;
        BotonCompHall.IsEnabled = todos != null || todas.Any(v => v.Cfg?.Listo == true);
        RevisarMarcas();
    }

    void FiltrarHallazgos(object s, RoutedEventArgs e)
    {
        if (pintandoHall || ((FrameworkElement)s).DataContext is not FiltroHallazgo f || f.Cual == soloEstado) return;
        soloEstado = f.Cual;
        Dispatcher.InvokeAsync(PintarHallazgos);
    }

    async void CompararHallazgos(object s, RoutedEventArgs e)
    {
        if (todos != null) { todos.Cancel(); BotonCompHall.IsEnabled = false; return; }
        await CompararEncontrados();
    }
    Task CompararEncontrados() => CompararVarios([.. ajustes.Proyectos.Where(p => p.Listo && hallazgos.Any(h => h.Ruta.Equals(p.Ruta, StringComparison.OrdinalIgnoreCase)))], false);

    async void PulsarHallazgo(object s, RoutedEventArgs e)
    {
        if (((FrameworkElement)s).DataContext is not HallazgoVista { Cfg: { } p }) return;
        if (!p.Listo) { EditarDestinos(p); return; }
        await CompararUno(p);
    }

    // Marca los que se ven y no están añadidos; si ya lo están todos, los desmarca.
    List<HallazgoVista> Marcables => (Hallazgos.ItemsSource as List<HallazgoVista> ?? []).Where(v => v.Cfg == null).ToList();
    void MarcarTodos(object s, RoutedEventArgs e)
    {
        bool marcar = Marcables.Any(h => !h.Incluir);
        foreach (var h in Marcables) h.Incluir = marcar;
        Hallazgos.Items.Refresh();
        RevisarMarcas();
    }
    void RevisarMarcas(object s, RoutedEventArgs e) => RevisarMarcas();
    void RevisarMarcas()
    {
        int n = hallazgos.Count(h => h.Incluir);
        BotonTodos.IsEnabled = Marcables.Count > 0;
        BotonTodos.Content = Marcables.Count > 0 && Marcables.All(h => h.Incluir) ? "Ninguno" : "Todos";
        BotonMarcados.IsEnabled = n > 0 && todos == null;
        BotonMarcados.Content = n == 0 ? "Añadir los marcados" : n == 1 ? "Añadir 1 marcado" : $"Añadir {n:N0} marcados";
    }

    void AnadirProyectos(object s, RoutedEventArgs e)
    {
        var marcados = hallazgos.Where(h => h.Incluir).ToList();
        if (marcados.Count == 0) return;
        foreach (var h in marcados) Anadir(h.Ruta);
        ajustes.Guardar();
        Refrescar();
        EstadoBusqueda.Text = $"{(marcados.Count == 1 ? "Añadido 1 proyecto" : $"Añadidos {marcados.Count:N0} proyectos")}. Falta elegir su destino.";
    }

    // Autoprueba: --buscar <carpeta donde buscar> <carpeta de resultados>
    async Task ProbarBusqueda(string raiz, string salida)
    {
        Directory.CreateDirectory(salida);
        var log = new List<string>();
        try
        {
            raices.Clear();
            raices.Add(raiz);
            NavBuscar.IsChecked = true;
            string Estados() => string.Join(", ", FiltrosHall.Items.Cast<FiltroHallazgo>().Select(f => f.Texto));
            await BuscarProyectos(); await Task.Delay(500);
            log.Add(EstadoBusqueda.Text + " " + Memoria());
            log.AddRange(hallazgos.Select(h => $"{Path.GetRelativePath(raiz, h.Ruta)} | {string.Join(", ", h.Etiquetas.Select(x => x.Nombre))} | icono={Iconos.De(h.Ruta).Result != null}"));
            Foto(Path.Combine(salida, "buscar.png"));
            MarcarTodos(this, new()); string m = $"{BotonMarcados.Content}, {BotonTodos.Content}"; MarcarTodos(this, new()); log.Add($"todos: {m} | ninguno: {BotonMarcados.Content}, activo={BotonMarcados.IsEnabled}, {BotonTodos.Content}");
            foreach (var h in hallazgos.OrderBy(h => h.Nombre).Take(6)) h.Incluir = true;
            int antes = ajustes.Proyectos.Count;
            AnadirProyectos(this, new()); AnadirProyectos(this, new());   // repetir no debe duplicar
            log.Add($"añadidos={ajustes.Proyectos.Count - antes} · {EstadoBusqueda.Text} · {Estados()}");
            // Un destino para cada situación.
            string dest = Path.Combine(salida, "destino"); Directory.CreateDirectory(dest);
            var l = ajustes.Proyectos.TakeLast(6).ToList();
            if (File.Exists(Path.Combine(raiz, ".prueba"))) foreach (var p in l.Skip(1)) p.Destinos[0] = new() { Tipo = "carpeta", Carpeta = dest };
            // Esta parte escribe en los proyectos: solo si la carpeta lleva la marca de que es de prueba.
            if (l.Count == 6 && File.Exists(Path.Combine(raiz, ".prueba")))
            {
                foreach (var p in l.Skip(2).Take(3)) { await Abrir(p); await Copiar(); }
                File.WriteAllText(Path.Combine(l[2].Ruta, "nuevo.txt"), "x");
                File.WriteAllText(Path.Combine(l[3].Ruta, "choca.txt"), "aquí"); File.WriteAllText(Path.Combine(dest, l[3].Nombre, "choca.txt"), "allí!");
                l[5].Destinos[0] = new() { Tipo = "carpeta", Carpeta = Path.Combine(salida, "no-existe") };
                resumenes.Clear(); NavBuscar.IsChecked = true; Refrescar(); await Task.Delay(300); log.Add("sin comparar: " + Estados()); Foto(Path.Combine(salida, "estados.png"));
                var t = CompararEncontrados(); log.Add($"durante: {BotonCompHall.Content}, lista={Hallazgos.IsEnabled}"); await t; await Task.Delay(300);
                log.Add($"comparado: {Estados()} · {EstadoBusqueda.Text} · {string.Join(" | ", ((List<HallazgoVista>)Hallazgos.ItemsSource).Select(v => $"{v.Nombre}: {v.Estado.Titulo} [{v.Boton}]"))}"); Foto(Path.Combine(salida, "comparado.png"));
                soloEstado = "Con conflictos"; PintarHallazgos(); log.Add($"filtro: {Hallazgos.Items.Count}"); soloEstado = null; PintarHallazgos();
                CambiarTema(this, new()); await Task.Delay(300); Foto(Path.Combine(salida, "comparado-claro.png"));
            }
        }
        catch (Exception ex) { log.Add("FALLO " + ex); }
        File.WriteAllLines(Path.Combine(salida, "hallazgos.txt"), log);
        Close();
    }
}

// Un proyecto encontrado, con su estado y lo que toca hacer.
public class HallazgoVista(Hallazgo h, ProyectoCfg? p, Estado e)
{
    public ProyectoCfg? Cfg => p;
    public Estado Estado => e;
    public Tono Tono => TonoDeNombre.De(e.Color);
    public string Nombre => p?.Nombre ?? h.Nombre;
    public string Ruta => h.Ruta;
    public string Detalle => h.Detalle;
    public List<Etiqueta> Etiquetas => h.Etiquetas;
    public bool Incluir { get => h.Incluir; set => h.Incluir = value; }
    public Visibility VerCasilla => p == null ? Visibility.Visible : Visibility.Collapsed;
    public Visibility VerBoton => p == null ? Visibility.Collapsed : Visibility.Visible;
    // El título va en la primera fila de cada grupo.
    public string Grupo => p == null ? "Sin añadir" : "Ya en la aplicación";
    public string? Cuantos { get; set; }
    public Visibility VerGrupo => Cuantos == null ? Visibility.Collapsed : Visibility.Visible;
    public System.Windows.Media.Brush Relleno => p == null ? System.Windows.Media.Brushes.Transparent : Tono.Neutro.Fondo;
    public string Boton => e.Titulo switch { "Falta el destino" => "Destinos…", "Con conflictos" or "Con cambios" => "Revisar", "Sin conexión" => "Reintentar", "Al día" => "Abrir", _ => "Comparar" };
}
public record FiltroHallazgo(string Texto, Tono Tono, string? Cual, bool Activo);
