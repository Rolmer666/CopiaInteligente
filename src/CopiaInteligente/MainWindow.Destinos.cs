using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace CopiaInteligente;

// «Buscar proyectos» > «En los destinos»: qué hay allí que no esté en este equipo, y traerlo.
public partial class MainWindow
{
    List<DestinoMirado>? mirados;
    DateTime miradoA;
    readonly HashSet<string> sinMirar = [], marcadas = new(StringComparer.OrdinalIgnoreCase);
    DestinoCfg? mirandoAhora;
    bool? soloNuevas;          // verdadero, solo las que no están aquí; falso, solo las que ya están
    bool pintandoRem;
    List<Remota> HayRemotas => mirados == null ? [] : Remotas.Juntar(ajustes, mirados.Where(m => !sinMirar.Contains(m.Cfg.Identidad)));
    List<RemotaVista> Visibles => ListaRemotas.ItemsSource as List<RemotaVista> ?? [];

    void CambiarDonde(object s, RoutedEventArgs e)
    {
        if (PanelDestinos == null) return;
        PanelEquipo.Visibility = DondeEquipo.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PanelDestinos.Visibility = DondeDestinos.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        if (DondeDestinos.IsChecked == true) PintarRemotas();
    }

    void PintarRemotas()
    {
        if (PanelDestinos?.IsVisible != true && !prueba) return;
        bool ocupado = todos != null;
        var conex = ajustes.YaConfiguradas();
        ListaConexiones.ItemsSource = conex.Select(c => new ConexionVista(c.Cfg, c.Usan.Count, !sinMirar.Contains(c.Cfg.Identidad), !ocupado,
            mirandoAhora?.Identidad == c.Cfg.Identidad ? ("Mirando…", Tono.Azul) : ocupado ? null : mirados?.FirstOrDefault(m => m.Cfg.Identidad == c.Cfg.Identidad) is not { } m ? null : m.Error == null ? ("Mirado", Tono.Verde) : ("Sin mirar", Tono.Rojo))).ToList();
        SinConexiones.Visibility = conex.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        BotonMirar.Visibility = conex.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        BotonMirar.IsEnabled = ocupado || conex.Any(c => !sinMirar.Contains(c.Cfg.Identidad));
        BotonMirar.Content = ocupado ? "Parar" : mirados == null ? "Mirar en los destinos" : "Volver a mirar";
        BotonConexion.IsEnabled = ListaRemotas.IsEnabled = !ocupado;

        var todas = ocupado ? [] : HayRemotas;
        int nuevas = todas.Count(r => r.Aqui == null);
        if (soloNuevas == true && nuevas == 0 || soloNuevas == false && nuevas == todas.Count) soloNuevas = null;
        pintandoRem = true;
        FiltrosRem.ItemsSource = todas.Count == 0 ? null : new[] { (Texto: $"Todas  {todas.Count:N0}", Cual: (bool?)null, N: 1), ($"No están aquí  {nuevas:N0}", true, nuevas), ($"Ya en este equipo  {todas.Count - nuevas:N0}", false, todas.Count - nuevas) }
            .Where(f => f.N > 0).Select(f => new FiltroRemota(f.Texto, f.Cual, soloNuevas == f.Cual)).ToList();
        pintandoRem = false;
        marcadas.IntersectWith(todas.Where(r => r.No == null).Select(r => r.Nombre));
        string dentro = ajustes.BaseParaTraer;
        var ver = todas.Where(r => soloNuevas == null || r.Aqui == null == soloNuevas).Select(r => new RemotaVista(r, r.Estado(dentro), marcadas.Contains(r.Nombre))).ToList();
        foreach (var g in ver.GroupBy(v => v.Grupo)) g.First().Cuantos = $"{g.Count():N0}";
        ListaRemotas.ItemsSource = ver;

        var fallan = ocupado ? [] : (mirados ?? []).Where(m => m.Error != null && !sinMirar.Contains(m.Cfg.Identidad)).ToList();
        CajaFallan.Visibility = fallan.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        TextoFallan.Text = string.Join("\n", fallan.Select(m => $"{m.Cfg.Principal}: {m.Error!.TrimEnd('.')}. Lo que haya allí no sale en la lista."));
        NadaNuevo.Visibility = !ocupado && mirados != null && nuevas == 0 && mirados.Count > fallan.Count ? Visibility.Visible : Visibility.Collapsed;
        TextoNada.Text = todas.Count == 0 ? "No hay ninguna carpeta en los destinos mirados." : "Todo lo que hay en los destinos mirados ya está en este equipo.";
        EstadoRem.Text = ocupado ? "Mirando en los destinos. No se copia nada." : mirados == null ? "Todavía no se ha mirado." : $"{(nuevas == 1 ? "1 carpeta nueva" : $"{nuevas:N0} carpetas nuevas")} de {todas.Count:N0}. Mirado a las {miradoA:HH:mm}.";
        RevisarRemotas();
    }

    void RevisarRemotas()
    {
        var pueden = Visibles.Where(v => v.Puede).ToList();
        int n = marcadas.Count;
        BotonTodasRem.IsEnabled = pueden.Count > 0;
        BotonTodasRem.Content = pueden.Count > 0 && pueden.All(v => v.Marcada) ? "Ninguna" : "Todas";
        BotonTraer.IsEnabled = n > 0 && todos == null;
        BotonTraer.Content = n == 0 ? "Traer las marcadas…" : n == 1 ? "Traer 1 marcada…" : $"Traer {n:N0} marcadas…";
    }

    void MarcarRemota(object s, RoutedEventArgs e)
    {
        var v = (RemotaVista)((FrameworkElement)s).DataContext;
        if (v.Marcada) marcadas.Add(v.Nombre); else marcadas.Remove(v.Nombre);
        RevisarRemotas();
    }

    void MarcarTodasRemotas(object s, RoutedEventArgs e)
    {
        var pueden = Visibles.Where(v => v.Puede).ToList();
        bool marcar = pueden.Any(v => !v.Marcada);
        foreach (var v in pueden) if (marcar) marcadas.Add(v.Nombre); else marcadas.Remove(v.Nombre);
        PintarRemotas();
    }

    void FiltrarRemotas(object s, RoutedEventArgs e)
    {
        if (pintandoRem || ((FrameworkElement)s).DataContext is not FiltroRemota f || f.Cual == soloNuevas) return;
        soloNuevas = f.Cual;
        Dispatcher.InvokeAsync(PintarRemotas);
    }

    void ElegirConexion(object s, RoutedEventArgs e)
    {
        var v = (ConexionVista)((FrameworkElement)s).DataContext;
        if (((CheckBox)s).IsChecked == true) sinMirar.Remove(v.Cfg.Identidad); else sinMirar.Add(v.Cfg.Identidad);
        Dispatcher.InvokeAsync(PintarRemotas);
    }

    void QuitarConexion(object s, RoutedEventArgs e)
    {
        var v = (ConexionVista)((FrameworkElement)s).DataContext;
        ajustes.Releer();
        ajustes.Sueltas.RemoveAll(d => d.Identidad == v.Cfg.Identidad);
        ajustes.Guardar();
        mirados?.RemoveAll(m => m.Cfg.Identidad == v.Cfg.Identidad);
        PintarRemotas();
    }

    async void AnadirConexion(object s, RoutedEventArgs e)
    {
        var v = new DestinosWindow(ajustes, conexiones) { Owner = this };
        if (v.ShowDialog() != true) return;
        PintarRemotas();
        await MirarDestinos();
    }

    async void Mirar(object s, RoutedEventArgs e)
    {
        if (todos != null) { todos.Cancel(); BotonMirar.IsEnabled = false; return; }
        await MirarDestinos();
    }

    async Task MirarDestinos()
    {
        if (todos != null || copia != null || comparando != null || busqueda != null) return;
        var cuales = ajustes.YaConfiguradas().Select(x => x.Cfg).Where(d => !sinMirar.Contains(d.Identidad)).ToList();
        if (cuales.Count == 0) return;
        todos = new();
        Navegacion(false);
        Ocupado(true);
        bool parado = false;
        PintarRemotas();
        try { mirados = await Remotas.Mirar(cuales, conexiones, todos.Token, d => { mirandoAhora = d; PintarRemotas(); }); miradoA = DateTime.Now; }
        catch (OperationCanceledException) { parado = true; }
        finally
        {
            todos.Dispose();
            (todos, mirandoAhora) = (null, null);
            Ocupado(false);
            Navegacion(true);
            PintarProyectos();
            PintarRemotas();
        }
        if (parado) EstadoRem.Text = "Parado. No se ha copiado nada.";
    }

    void PulsarRemota(object s, RoutedEventArgs e)
    {
        var r = ((RemotaVista)((FrameworkElement)s).DataContext).Remota;
        if (r.Otro is { } otro) { if (EditarDestinos(otro)) PintarRemotas(); return; }
        Traer([r]);
    }
    void TraerMarcadas(object s, RoutedEventArgs e) => Traer([.. HayRemotas.Where(r => marcadas.Contains(r.Nombre))]);

    async void Traer(List<Remota> cuales)
    {
        if (cuales.Count == 0 || todos != null || copia != null || comparando != null) return;
        var v = new TraerWindow(ajustes.BaseParaTraer, cuales, (r, parar) => Remotas.Medir(r, conexiones, parar)) { Owner = this };
        Raiz.Opacity = 0.45;
        bool si;
        try { si = v.ShowDialog() == true; } finally { Raiz.Opacity = 1; }
        if (si) await Traer(cuales, v.Dentro, v.Copiar);
    }

    async Task Traer(List<Remota> cuales, string dentro, bool copiar)
    {
        ajustes.Releer();
        ajustes.TraerA = dentro;
        List<ProyectoCfg> van = [], tenian = [];
        var fallos = new List<string>();
        foreach (var r in cuales)
            try { var (p, tenia) = Remotas.Anadir(ajustes, r, Path.Combine(dentro, r.Nombre)); (tenia ? tenian : van).Add(p); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { fallos.Add($"{r.Nombre}: {ex.Message}"); }
        ajustes.Guardar();
        marcadas.Clear();
        recado = null;
        Refrescar();
        PintarRemotas();
        if (fallos.Count > 0) Decir(Mensajes.Problema(fallos.Count == 1 ? "Hay una carpeta que no se ha añadido" : $"{fallos.Count:N0} carpetas no se han añadido", "No se ha copiado nada de ellas.", string.Join("\n", fallos)));
        if (van.Count + tenian.Count == 0) return;
        NavProj.IsChecked = true;
        if (copiar && van.Count > 0) await CopiarVarios([.. van.Select(p => new PlanProyecto(p, null, 0, 0, 0, 0, null))], false);
        else if (copiar && tenian.Count == 1) { await Abrir(tenian[0]); return; }
        string Nombres(List<ProyectoCfg> l) => string.Join(", ", l.Take(6).Select(p => p.Nombre)) + (l.Count > 6 ? $" y {l.Count - 6:N0} más" : "");
        if (!copiar) recado = $"Añadido sin copiar nada: {Nombres([.. van, .. tenian])}.";
        else if (tenian.Count > 0) recado += $" Ya tenían archivos y no se han tocado: {Nombres(tenian)}. Compáralos.";
        PintarProyectos();
    }

    // Autoprueba con carpetas temporales: --destinos <resultados>
    async Task ProbarDestinos(string salida)
    {
        var log = new List<string>();
        try
        {
            string nas = Path.Combine(salida, "nas"), usb = Path.Combine(salida, "usb"), aqui = Path.Combine(salida, "aqui"), otroPc = Path.Combine(salida, "otro-equipo");
            void Pon(string donde, string f, string t = "uno") { string r = Path.Combine(donde, f); Directory.CreateDirectory(Path.GetDirectoryName(r)!); File.WriteAllText(r, t); }
            Directory.CreateDirectory(usb);
            // Lo que otro equipo dejó en el destino.
            foreach (var n in new[] { "Recetas", "Bot de avisos", "Notas", "Proyecto web" }) { Pon(Path.Combine(otroPc, n), "a.txt"); Pon(Path.Combine(otroPc, n), "src/b.txt", "dos"); }
            Pon(Path.Combine(otroPc, "Facturas 2026"), "enero.pdf");
            foreach (var d in Directory.GetDirectories(otroPc))
            {
                var p = AnadirComo(d, Path.GetFileName(d).StartsWith("Facturas"), [])!; p.Destinos = [new() { Tipo = "carpeta", Carpeta = nas }, new()];
                Directory.CreateDirectory(nas); CrearFicha(p); await Abrir(p); await Copiar();
            }
            Soltar(); string ficha = Path.Combine(nas, "Bot de avisos", "copia.md"); File.WriteAllText(ficha, File.ReadAllText(ficha).Replace("Reservado para: ninguno", "Reservado para: PORTATIL"));
            Pon(nas, "Escaneos/foto.jpg"); Pon(nas, "Escaneos/.env"); Pon(nas, "@eaDir/x"); Pon(nas, "#recycle/x"); ajustes.Proyectos.Clear(); ajustes.Guardar(); Refrescar();
            NavBuscar.IsChecked = true; DondeDestinos.IsChecked = true; await Task.Delay(300); Foto(Path.Combine(salida, "1-sin-conexiones.png")); log.Add($"sin conexiones: {SinConexiones.IsVisible}, mirar={BotonMirar.IsVisible}");
            var w = new DestinosWindow(ajustes, conexiones) { Owner = this }; w.Show(); log.Add("conexión vacía: " + w.Aplicar()); w.A.Carpeta = nas; w.A.Avisar(null); await w.Probar(w.A); await Task.Delay(200); Foto(Path.Combine(salida, "2-conexion.png"), w.Raiz); log.Add($"conexión: {w.A.Resultado} · {w.Aplicar() ?? "bien"} · guardada={Ajustes.Cargar().Sueltas.Count}"); w.Close();
            ajustes.TraerA = aqui; Pon(aqui, "Notas/a.txt", "otra cosa"); ajustes.Sueltas.Add(new() { Tipo = "carpeta", Carpeta = Path.Combine(salida, "no-existe") }); ajustes.Guardar();
            var t = MirarDestinos(); await Task.Delay(1); log.Add($"mirando: {BotonMirar.Content}"); await t; await Task.Delay(300); Foto(Path.Combine(salida, "3-lista.png"));
            log.Add($"{EstadoRem.Text[..EstadoRem.Text.IndexOf('.')]} · {TextoFallan.Text.Replace(salida, "")}"); foreach (var v in Visibles) log.Add($"  {v.Nombre} | {v.Clase} | {v.Estado.Titulo} | {v.Boton} | reserva={v.Remota.Reserva}");
            MarcarTodasRemotas(this, new()); await Task.Delay(100); log.Add($"marcadas: {BotonTraer.Content}, {BotonTodasRem.Content}"); var l = HayRemotas.Where(r => marcadas.Contains(r.Nombre)).ToList();
            var tw = new TraerWindow(aqui, l, (r, parar) => Remotas.Medir(r, conexiones, parar)) { Owner = this }; tw.Show(); await tw.Midiendo; await Task.Delay(200); Foto(Path.Combine(salida, "4-traer.png"), tw.Cuerpo); log.Add($"ventana: {tw.Total} · {tw.Aceptar}"); tw.Dentro = "no vale"; log.Add($"ruta mala: se puede={tw.Puede}"); tw.Dentro = Path.Combine(salida, "otra"); log.Add($"otra ruta: {tw.Aceptar}, avisa de Notas={tw.Avisos.Contains("Notas")}"); tw.Close();
            CambiarTema(this, new()); await Task.Delay(300); Foto(Path.Combine(salida, "5-lista-claro.png")); CambiarTema(this, new());
            await Traer(l, aqui, true); await Task.Delay(300); Foto(Path.Combine(salida, "6-traido.png")); log.Add(EstadoProj.Text);
            log.Add($"traído: {File.Exists(Path.Combine(aqui, "Recetas", "src", "b.txt"))} {File.Exists(Path.Combine(aqui, "Facturas 2026", "enero.pdf"))} claves={File.Exists(Path.Combine(aqui, "Escaneos", ".env"))} · Notas sin tocar={File.ReadAllText(Path.Combine(aqui, "Notas", "a.txt")) == "otra cosa"} · sueltas={ajustes.Sueltas.Count}");
            NavBuscar.IsChecked = true; PintarRemotas(); await Task.Delay(300); Foto(Path.Combine(salida, "7-nada-nuevo.png")); log.Add($"después: {EstadoRem.Text[..EstadoRem.Text.IndexOf('.')]} · nada nuevo={NadaNuevo.IsVisible}");
            // Quitarlo, borrar la carpeta y volver a traerlo: lo que falta no puede pasar por borrado.
            var rec = ajustes.Proyectos.First(p => p.Nombre == "Recetas"); ajustes.Proyectos.Remove(rec); Directory.Delete(rec.Ruta, true); ajustes.Guardar();
            await Traer([.. HayRemotas.Where(r => r.Nombre == "Recetas")], aqui, true); log.Add($"otra vez: {File.Exists(Path.Combine(aqui, "Recetas", "a.txt"))} · {EstadoProj.Text}");
            log.Add(Memoria());
        }
        catch (Exception ex) { log.Add("FALLO " + ex); }
        File.WriteAllLines(Path.Combine(salida, "destinos.txt"), log);
        Close();
    }
}

public record FiltroRemota(string Texto, bool? Cual, bool Activo) { public Tono Tono => Cual == true ? Tono.Azul : Tono.Neutro; }

// Una conexión en la que se puede mirar.
public class ConexionVista(DestinoCfg d, int usan, bool elegida, bool libre, (string Texto, Tono Tono)? estado)
{
    public DestinoCfg Cfg => d;
    public bool Elegida => elegida;
    public bool Libre => libre;
    public string Sigla => d.Sigla;
    public string Nombre => d.Principal;
    public string Detalle => string.Join(" · ", new[] { d.Detalle, usan == 0 ? "todavía sin proyectos" : usan == 1 ? "1 proyecto" : $"{usan:N0} proyectos" }.Where(x => x.Length > 0));
    public string Estado => estado?.Texto ?? "";
    public Tono Tono => estado?.Tono ?? Tono.Neutro;
    public Visibility VerEstado => estado == null ? Visibility.Collapsed : Visibility.Visible;
    public Visibility VerQuitar => usan == 0 && libre ? Visibility.Visible : Visibility.Collapsed;
}

// Una carpeta de los destinos.
public class RemotaVista(Remota r, Estado e, bool marcada)
{
    public Remota Remota => r;
    public Estado Estado => e;
    public Tono Tono => TonoDeNombre.De(e.Color);
    public string Nombre => r.Nombre;
    public string Clase => r.Clase;
    public string Donde => string.Join("  y  ", r.Donde.Select(x => x.Cfg.Principal));
    // Para el icono solo se mira en este equipo; los dos puntos evitan que se confunda con una carpeta de aquí.
    public string Ruta => r.Aqui?.Ruta ?? "destino:" + r.Nombre;
    public bool Marcada { get; set; } = marcada;
    public bool Puede => r.No == null;
    public Visibility VerCasilla => Puede ? Visibility.Visible : Visibility.Hidden;
    public Visibility VerBoton => Puede || r.Otro != null ? Visibility.Visible : Visibility.Collapsed;
    public string Boton => r.Otro != null ? "Destinos…" : e.Orden == 1 ? "Enlazar…" : "Traer…";
    public string Reserva => r.Reserva == null ? "" : "Reservado para " + r.Reserva;
    public Visibility VerReserva => r.Reserva == null ? Visibility.Collapsed : Visibility.Visible;
    public string Grupo => r.Aqui == null ? "No están en este equipo" : "Ya en este equipo";
    public string? Cuantos { get; set; }
    public Visibility VerGrupo => Cuantos == null ? Visibility.Collapsed : Visibility.Visible;
}
