using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Threading;
using CopiaInteligente.Motor;

namespace CopiaInteligente;

public record FiltroProyecto(string Texto, Tono Tono, Situacion? Cual, bool Activo, bool? Carpeta = null);

public partial class MainWindow
{
    readonly Dictionary<ProyectoCfg, Resumen> resumenes = [];
    List<ProyectoVista> vistas = [];
    CancellationTokenSource? todos;
    Situacion? soloSituacion;
    bool? soloCarpetas;        // verdadero, solo carpetas normales; falso, solo proyectos
    bool ordenar;      // tras comparar todos, lo urgente primero
    bool pintandoProy;
    readonly HashSet<ProyectoCfg> abiertos = [], recientes = [];
    readonly Dictionary<ProyectoCfg, DatosFicha?> fichas = [];
    string? recado;            // cómo acabó lo último; se quita al empezar otra cosa
    DateTime comparadoA = DateTime.Now;

    void PintarProyectos()
    {
        foreach (var p in resumenes.Keys.Except(ajustes.Proyectos).ToList()) resumenes.Remove(p);
        if (!resumenes.Values.Any(r => r.Situacion == soloSituacion)) soloSituacion = null;
        var hay = ajustes.Proyectos.Select(p => new ProyectoVista(p, resumenes.GetValueOrDefault(p), todos == null) { Abierto = abiertos.Contains(p), Reciente = recientes.Contains(p), Ficha = fichas.GetValueOrDefault(p), Leida = fichas.ContainsKey(p) });
        if (soloCarpetas is { } cl && !ajustes.Proyectos.Any(p => EsCarpeta(p) == cl)) soloCarpetas = null;
        vistas = [.. (ordenar ? hay.OrderBy(v => v.Resumen?.Situacion ?? Situacion.SinDestinos) : hay).Where(v => (soloSituacion == null || v.Resumen?.Situacion == soloSituacion) && (soloCarpetas == null || EsCarpeta(v.Cfg) == soloCarpetas))];
        ListaProj.ItemsSource = vistas;
        PintarFiltros();
        SinProyectos.Visibility = ajustes.Proyectos.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        BotonCompararTodos.IsEnabled = todos != null || ajustes.Proyectos.Any(p => p.Listo);
        bool puede = todos == null && Planes(true).Any(x => x.No == null);
        if (todos == null) { BotonSincTodos.IsEnabled = puede; EstadoProj.Text = recado ?? Totales(); }
        // El azul, para lo que toca ahora.
        foreach (var (b, si) in new[] { (BotonSincTodos, puede || copia != null), (BotonCompararTodos, !puede && copia == null) })
        {
            b.SetResourceReference(BackgroundProperty, si ? "AccentFillColorDefaultBrush" : "ControlFillColorSecondaryBrush");
            b.SetResourceReference(ForegroundProperty, si ? "TextOnAccentFillColorPrimaryBrush" : "TextFillColorPrimaryBrush");
        }
        LeerFichas();
        PintarHallazgos();
    }

    bool EsCarpeta(ProyectoCfg p) => fichas.GetValueOrDefault(p)?.Carpeta == true;

    // Por clase, si hay de las dos; por situación, si ya se ha comparado. Se elige uno a la vez.
    void PintarFiltros()
    {
        pintandoProy = true;
        int carpetas = ajustes.Proyectos.Count(EsCarpeta), proyectos = ajustes.Proyectos.Count - carpetas;
        var l = new List<FiltroProyecto>();
        if (carpetas > 0 && proyectos > 0)
        {
            l.Add(new($"Proyectos  {proyectos:N0}", ProyectoVista.TonoClase(false), null, soloCarpetas == false, false));
            l.Add(new($"Carpetas normales  {carpetas:N0}", ProyectoVista.TonoClase(true), null, soloCarpetas == true, true));
        }
        if (resumenes.Count >= 2) l.AddRange(resumenes.Values.GroupBy(r => r.Situacion).OrderBy(g => g.Key).Select(g => new FiltroProyecto($"{g.First().Titulo}  {g.Count():N0}", ProyectoVista.TonoDe(g.Key), g.Key, soloSituacion == g.Key)));
        if (l.Count > 0) l.Insert(0, new($"Todos  {ajustes.Proyectos.Count:N0}", Tono.Neutro, null, soloSituacion == null && soloCarpetas == null));
        FiltrosProj.ItemsSource = l;
        pintandoProy = false;
    }

    void FiltrarProyectos(object s, RoutedEventArgs e)
    {
        if (pintandoProy || ((FrameworkElement)s).DataContext is not FiltroProyecto f || (f.Cual == soloSituacion && f.Carpeta == soloCarpetas)) return;
        (soloSituacion, soloCarpetas) = (f.Cual, f.Carpeta);
        Dispatcher.InvokeAsync(PintarProyectos);   // al acabar de marcarse el botón
    }

    async void CompararTodos(object s, RoutedEventArgs e)
    {
        if (todos != null) { todos.Cancel(); BotonCompararTodos.IsEnabled = false; return; }
        await CompararVarios([.. ajustes.Proyectos], true);
    }

    class Ritmo { public int Leidos, Total, Van; }

    async Task CompararVarios(List<ProyectoCfg> cuales, bool enteros)
    {
        if (todos != null || copia != null || comparando != null) return;
        todos = new();
        recado = null;
        recientes.Clear();
        BotonSincTodos.IsEnabled = false;
        Navegacion(false);
        NavDiff.IsEnabled = NavSync.IsEnabled = false;
        if (enteros) { resumenes.Clear(); soloSituacion = null; ordenar = false; } else foreach (var p in cuales) resumenes.Remove(p);
        PintarProyectos();
        BotonCompararTodos.Content = BotonCompHall.Content = "Cancelar";
        Ocupado(true);
        foreach (var v in vistas.Where(v => cuales.Contains(v.Cfg) && v.Cfg.Listo)) v.Avanzar("En espera", "Se comparan varios a la vez", 0);
        var ritmos = new ConcurrentDictionary<ProyectoCfg, Ritmo>();
        int hechos = 0, total = cuales.Count(p => p.Listo);
        void Contar() => EstadoProj.Text = EstadoBusqueda.Text = $"Comparando: {hechos:N0} de {total:N0}. No se copia nada.";
        Contar();
        // Los avisos llegan de otros hilos y a miles: la pantalla mira cómo van unas pocas veces por segundo.
        var reloj = new DispatcherTimer(TimeSpan.FromMilliseconds(200), DispatcherPriority.Background, (_, _) =>
        {
            foreach (var v in vistas)
                if (ritmos.TryGetValue(v.Cfg, out var r) && v.EnMarcha) v.Avanzar("Comparando", r.Total > 0 ? $"{r.Van:N0} de {r.Total:N0} archivos" : $"Leyendo: {r.Leidos:N0} archivos", r.Total > 0 ? 100.0 * r.Van / r.Total : 0);
        }, Dispatcher);
        bool parado = false;
        try
        {
            await Todos.Comparar(cuales, conexiones, (p, m) =>
            {
                var r = ritmos.GetOrAdd(p, _ => new());
                if (m.Etapa != Etapa.Cruce) Interlocked.Increment(ref r.Leidos); else if (m.Caso == null) r.Total = m.Cuenta; else Interlocked.Increment(ref r.Van);
            }, (p, r) =>
            {
                ritmos.TryRemove(p, out _);
                resumenes[p] = r;
                if (vistas.FirstOrDefault(v => v.Cfg == p) is { } v) { v.Avanzar("", "", 0); v.Resumen = r; }
                if (r.Situacion != Situacion.SinDestinos) { hechos++; Contar(); }
            }, todos.Token);
        }
        catch (OperationCanceledException) { parado = true; }
        finally
        {
            reloj.Stop();
            todos.Dispose();
            todos = null;
            BotonCompararTodos.Content = "Comparar todos";
            BotonCompHall.Content = "Comparar los añadidos";
            Ocupado(false);
            Navegacion(true);
            NavDiff.IsEnabled = NavSync.IsEnabled = comparacion != null;
            ordenar |= enteros;
            PintarProyectos();
        }
        comparadoA = DateTime.Now;
        if (parado) recado = $"Cancelado: {hechos:N0} de {total:N0} comparados. No se ha copiado nada.";
        EstadoProj.Text = recado ?? Totales();
        EstadoBusqueda.Text = parado ? $"Cancelado: {hechos:N0} de {total:N0} comparados. No se ha copiado nada." : $"{(hechos == 1 ? "1 proyecto comparado" : $"{hechos:N0} proyectos comparados")}. No se ha copiado nada: entra en cada uno para revisar y decidir.";
    }

    // ---------- Sincronizar todos ----------

    List<PlanProyecto> Planes(bool copiarLoDemas) => [.. ajustes.Proyectos.Select(p => PlanProyecto.De(p, resumenes.GetValueOrDefault(p), copiarLoDemas))];

    async void SincronizarTodos(object s, RoutedEventArgs e)
    {
        if (copia != null && copia == todos) { todos.Cancel(); BotonSincTodos.IsEnabled = false; return; }
        if (todos != null || copia != null || comparando != null) return;
        var v = new TodosWindow(Planes) { Owner = this };
        Raiz.Opacity = 0.45;
        bool si;
        try { si = v.ShowDialog() == true; } finally { Raiz.Opacity = 1; }
        if (si) await CopiarVarios(v.Plan, v.CopiarLoDemas);
    }

    async Task CopiarVarios(List<PlanProyecto> plan, bool copiarLoDemas)
    {
        var van = plan.Where(x => x.No == null).Select(x => x.Proyecto).ToList();
        if (van.Count == 0 || todos != null || copia != null || comparando != null) return;
        Soltar();                  // su comparación deja de valer
        copia = todos = new();     // como copia, impide cerrar la ventana a medias
        recado = null;
        recientes.Clear();
        soloSituacion = null;
        Navegacion(false);
        PintarProyectos();
        Ocupado(true);
        BotonSincTodos.Content = "Parar";
        BotonSincTodos.IsEnabled = true;
        BotonCompararTodos.IsEnabled = false;
        foreach (var v in vistas.Where(v => van.Contains(v.Cfg))) v.Avanzar("En espera", "Se copia de uno en uno", 0);
        var ultimo = new ConcurrentDictionary<ProyectoCfg, Avance>();
        int hechos = 0, bien = 0;
        bool parado = false;
        void Contar() => EstadoProj.Text = $"Sincronizando: {hechos:N0} de {van.Count:N0} proyectos. Puedes parar cuando quieras.";
        void Turno(ProyectoCfg? p) { if (vistas.FirstOrDefault(v => v.Cfg == p) is { } v) v.Avanzar("Copiando", "Comprobando antes de copiar…", 0); }
        Contar();
        Turno(van[0]);
        var reloj = new DispatcherTimer(TimeSpan.FromMilliseconds(200), DispatcherPriority.Background, (_, _) =>
        {
            foreach (var v in vistas)
                if (v.EnMarcha && ultimo.TryGetValue(v.Cfg, out var a)) v.Avanzar("Copiando", $"{a.Hechos:N0} de {a.Total:N0} · {Path.GetFileName(a.Linea.Ruta)}", a.Total > 0 ? 100.0 * a.Hechos / a.Total : 0);
        }, Dispatcher);
        try
        {
            await Todos.Sincronizar(van, conexiones, ajustes.HilosDe, copiarLoDemas, (p, a) => ultimo[p] = a, (p, f) =>
            {
                ultimo.TryRemove(p, out _);
                hechos++;
                if (f.No == null)
                {
                    p.Ultima = $"{(f.Errores.Count == 0 ? "Sincronizado" : "Con problemas")} el {DateTime.Now:dd/MM/yyyy} a las {DateTime.Now:HH:mm}";
                    ajustes.Guardar();
                    if (f.Errores.Count == 0) { bien++; recientes.Add(p); }
                }
                if (f.Queda != null) resumenes[p] = f.Queda; else if (f.No != null) resumenes[p] = Resumen.Falla(f.No); else resumenes.Remove(p);
                if (vistas.FirstOrDefault(v => v.Cfg == p) is { } v) { v.Avanzar("", "", 0); v.Resumen = resumenes.GetValueOrDefault(p); v.Reciente = recientes.Contains(p); }
                Contar();
                Turno(van.ElementAtOrDefault(hechos));
            }, todos.Token);
        }
        catch (OperationCanceledException) { parado = true; foreach (var p in van.Skip(hechos).Take(1)) resumenes.Remove(p); }
        finally
        {
            reloj.Stop();
            todos.Dispose();
            copia = todos = null;
            BotonSincTodos.Content = "Sincronizar todos…";
            Ocupado(false);
            Navegacion(true);
            ordenar = true;
        }
        var falta = ajustes.Proyectos.Where(p => PlanProyecto.De(p, resumenes.GetValueOrDefault(p), false).Pendiente).Select(p => p.Nombre).ToList();
        recado = $"{(parado ? "Parado" : "Terminado")}: {(bien == 1 ? "1 proyecto copiado" : $"{bien:N0} proyectos copiados")}.{(falta.Count == 0 ? "" : $" Falta revisar: {string.Join(", ", falta.Take(6))}{(falta.Count > 6 ? $" y {falta.Count - 6:N0} más" : "")}.")}";
        PintarProyectos();
    }

    void Ocupado(bool si)
    {
        Hallazgos.IsEnabled = BotonBuscar.IsEnabled = !si;
        foreach (var b in new[] { BotonAnadir, BotonIrBuscar, BotonDemo }) b.IsEnabled = !si;
    }

    // ---------- Cada proyecto ----------

    void MasProyecto(object s, RoutedEventArgs e)
    {
        var v = (ProyectoVista)((FrameworkElement)s).DataContext;
        v.Abierto = !v.Abierto;
        if (v.Abierto) abiertos.Add(v.Cfg); else abiertos.Remove(v.Cfg);
    }
    void AjustarLista(object s, SizeChangedEventArgs e) => ListaProj.Tag = e.NewSize.Width < 860 ? "estrecha" : "";

    void OpcionesDe(object s, RoutedEventArgs e) => IrA(De(s), NavOpc);
    void HistorialDe(object s, RoutedEventArgs e) => IrA(De(s), NavHist);
    void IrA(ProyectoCfg p, RadioButton nav)
    {
        if (p != sitio && OpcionesSinGuardar && !Preguntar(Mensajes.SinGuardar("Descartar los cambios"))) return;
        PonerSitio(p);
        nav.IsChecked = true;
    }
    void CarpetaDe(object s, RoutedEventArgs e)
    {
        string r = De(s).Ruta;
        if (!Directory.Exists(r)) { Decir(Mensajes.Problema("No se encuentra la carpeta", "Puede que la hayan movido o borrado.", r)); return; }
        Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { r } })?.Dispose();
    }
    void TerminalDe(object s, RoutedEventArgs e) => Consola(De(s).Ruta);

    // Lo que dice cada copia.md se lee aparte: la lista no espera al disco.
    async void LeerFichas()
    {
        int antes = ajustes.Proyectos.Count(EsCarpeta);
        foreach (var v in vistas.ToList())
            try { var d = await Task.Run(() => DatosFicha.De(v.Ruta)); fichas[v.Cfg] = d; v.Ficha = d; v.Leida = true; }
            catch (Exception ex) when (ex is FormatException or InvalidOperationException) { }   // un copia.md mal escrito no impide ver la lista
        if (ajustes.Proyectos.Count(EsCarpeta) != antes) PintarFiltros();
    }

    string Totales()
    {
        if (ajustes.Proyectos.Count == 0) return "Copia tus proyectos a otra carpeta, a un equipo de la red o a un servidor.";
        if (resumenes.Count == 0) return "Compara para ver qué falta por copiar. Nada cambia hasta que lo confirmas.";
        int llevar = resumenes.Values.Sum(r => r.Aqui), traer = resumenes.Values.Sum(r => r.Destino), con = resumenes.Values.Sum(r => r.Conflictos);
        string t = llevar + traer + con == 0 ? "sin cambios" : $"{llevar:N0} por llevar · {traer:N0} por traer · {(con == 1 ? "1 conflicto" : $"{con:N0} conflictos")} · {TodosWindow.Mb(resumenes.Values.Sum(r => r.Bytes))}";
        return $"Comparado a las {comparadoA:H:mm} · {t}";
    }

    async Task ProbarTodos(string salida, ProyectoCfg p, ProyectoCfg q, List<string> log)
    {
        string smb = p.Destinos[1].Carpeta;
        ProyectoCfg Otro(string n, int archivos, params DestinoCfg[] d)
        {
            string r = Path.Combine(salida, "docs", n);
            Directory.CreateDirectory(r);
            for (int i = 0; i < archivos; i++) File.WriteAllText(Path.Combine(r, $"f{i}.txt"), n + i);
            var x = Anadir(r)!;
            for (int i = 0; i < d.Length; i++) x.Destinos[i] = d[i];
            return x;
        }
        Otro("Sin destinos", 1); Otro("Caído", 1, new DestinoCfg { Tipo = "carpeta", Carpeta = Path.Combine(salida, "no-existe") });
        var g = Otro("Grande", 1500, p.Destinos[1].Copia());
        ajustes.Guardar(); NavProj.IsChecked = true; Refrescar();
        var marcha = CompararVarios([.. ajustes.Proyectos], true);
        string durante = $"{BotonCompararTodos.Content}, historial={NavHist.IsEnabled}, libre={vistas[0].Libre}, otra a la vez={await Abrir(g)}";
        vistas.First(x => x.Cfg == g).Avanzar("Comparando", "812 de 1.500 archivos", 54);   // con tan pocos archivos acaba antes de poder verlo
        UpdateLayout(); Foto(Path.Combine(salida, "todos-durante.png")); await marcha; await Task.Delay(200); Foto(Path.Combine(salida, "todos.png"));
        log.Add($"comparar todos: {durante} · {EstadoProj.Text} · {string.Join(" | ", vistas.Select(v => $"{v.Nombre}: {v.Texto} [{v.Boton}]"))} · historial={NavHist.IsEnabled}");
        log.Add("no copia: " + !Directory.Exists(Path.Combine(smb, "Grande")));
        soloSituacion = Situacion.SinConexion; PintarProyectos(); log.Add($"filtro: {vistas.Count} · {string.Join(", ", FiltrosProj.Items.Cast<FiltroProyecto>().Select(f => f.Texto))}"); soloSituacion = null; PintarProyectos();
        marcha = CompararVarios([.. ajustes.Proyectos], true); CompararTodos(this, new()); await marcha; log.Add($"cancelar todos: {EstadoProj.Text} · botón={BotonCompararTodos.Content}, {BotonCompararTodos.IsEnabled}");
        log.Add($"revisar uno: {await Abrir(g)} · {resumenes[g].Texto}"); await Copiar(); log.Add($"tras copiar se quita: {!resumenes.ContainsKey(g)}"); NavProj.IsChecked = true;
        // Sincronizar todos, con un proyecto de cada clase en un destino aparte.
        {
            string dt = Path.Combine(salida, "dt"); Directory.CreateDirectory(dt); var previos = ajustes.Proyectos.ToList(); ajustes.Proyectos.Clear();
            DestinoCfg D() => new() { Tipo = "carpeta", Carpeta = dt };
            var l = new[] { "Proyecto web", "Notas", "Herramienta", "Aplicación móvil", "Documentación" }.Select(n => Otro(n, 12, D())).ToList(); Otro("Pruebas", 1); Otro("Informes", 1, new DestinoCfg { Tipo = "carpeta", Carpeta = Path.Combine(salida, "no-existe") });
            ajustes.Guardar(); await CompararVarios([.. ajustes.Proyectos], true); await CopiarVarios(Planes(false), false); log.Add("sincronizar todos, primera: " + EstadoProj.Text);
            void Pon(string raiz, string n, string f, string t) => File.WriteAllText(Path.Combine(raiz, n, f), t); string aqui = Path.Combine(salida, "docs");
            for (int i = 0; i < 6; i++) { Pon(aqui, l[0].Nombre, $"f{i}.txt", "nuevo" + i); Pon(aqui, l[1].Nombre, $"f{i}.txt", "nuevo" + i); Pon(dt, l[2].Nombre, $"g{i}.txt", new string('x', 200000)); }
            Pon(dt, l[0].Nombre, "f0.txt", "choca"); Pon(dt, l[0].Nombre, "f1.txt", "choca!!"); File.Delete(Path.Combine(aqui, l[1].Nombre, "f9.txt"));
            foreach (var r in new[] { aqui, dt }) { string f = Path.Combine(r, l[3].Nombre, "copia.md"); File.WriteAllText(f, File.ReadAllText(f).Replace("Reservado para: ninguno", "Reservado para: PORTATIL").Replace("Tipo: sin definir", "Tipo: trabajo")); } Pon(dt, l[3].Nombre, "h.txt", "h"); Pon(aqui, l[3].Nombre, "mio.txt", "h");
            await CompararVarios([.. ajustes.Proyectos], true); vistas[0].Abierto = true; await Task.Delay(400); Foto(Path.Combine(salida, "lista.png")); log.Add($"lista: {EstadoProj.Text} · {string.Join(" | ", vistas.Select(v => $"{v.Nombre}: {v.CajaTitulo} {string.Join("/", v.Numeros.Select(n => n.Numero))} [{v.Boton}] {string.Join(",", v.Marcas.Select(m => m.Texto))}"))}");
            vistas[0].Abierto = false; double ancho = Width; Width = 980; await Task.Delay(400); Foto(Path.Combine(salida, "lista-estrecha.png")); Width = ancho;
            foreach (bool demas in new[] { false, true }) { var w = new TodosWindow(Planes) { Owner = this, CopiarLoDemas = demas }; w.Show(); await Task.Delay(250); Foto(Path.Combine(salida, demas ? "todos-plan-demas.png" : "todos-plan.png"), w.Cuerpo); log.Add($"plan: {w.Aceptar} · {string.Join(" | ", w.Plan.Select(x => $"{x.Proyecto.Nombre}: {x.No ?? "sí"}"))}"); w.Close(); }
            var corre = CopiarVarios(Planes(false), false); log.Add($"copiando: {BotonSincTodos.Content}, comparar={BotonCompararTodos.IsEnabled}, historial={NavHist.IsEnabled}, protegida={copia != null}"); UpdateLayout(); Foto(Path.Combine(salida, "todos-copiando.png")); await corre; await Task.Delay(400); Foto(Path.Combine(salida, "todos-terminado.png"));
            bool Es(string raiz, string n, string f, string t) => File.Exists(Path.Combine(raiz, n, f)) && File.ReadAllText(Path.Combine(raiz, n, f)) == t;
            bool ok = Es(dt, "Notas", "f1.txt", "nuevo1") && Es(dt, "Notas", "f9.txt", "Notas9") && File.Exists(Path.Combine(aqui, "Herramienta", "g5.txt")) && File.Exists(Path.Combine(aqui, "Aplicación móvil", "h.txt")) && !File.Exists(Path.Combine(dt, "Aplicación móvil", "mio.txt")) && Es(dt, "Proyecto web", "f2.txt", "Proyecto web2") && Es(dt, "Proyecto web", "f0.txt", "choca");
            log.Add($"{(ok ? "bien" : "FALLO")}: cada uno como tocaba · {EstadoProj.Text} · botón={BotonSincTodos.IsEnabled}");
            await CompararVarios([.. ajustes.Proyectos], true); await CopiarVarios(Planes(true), true); ok = Es(dt, "Proyecto web", "f2.txt", "nuevo2") && Es(dt, "Proyecto web", "f0.txt", "choca") && Es(aqui, "Proyecto web", "f0.txt", "nuevo0"); log.Add($"{(ok ? "bien" : "FALLO")}: copiar lo demás · {EstadoProj.Text}");
            Pon(aqui, l[1].Nombre, "k.txt", "k"); Pon(aqui, l[2].Nombre, "k.txt", "k"); await CompararVarios([.. ajustes.Proyectos], true); corre = CopiarVarios(Planes(false), false); SincronizarTodos(this, new()); await corre; log.Add($"parar: {EstadoProj.Text} · libre={copia == null && todos == null}");
            IrA(l[1], NavHist); log.Add($"historial de: {sitio?.Nombre}"); NavProj.IsChecked = true; CambiarTema(this, new()); await Task.Delay(300); Foto(Path.Combine(salida, "lista-clara.png")); CambiarTema(this, new());
            var mn = CrearManual(); mn.Show(); var papel = ((FlowDocumentScrollViewer)((Border)mn.Content).Child).Document; papel.Blocks.LastBlock.BringIntoView(); await Task.Delay(400); Foto(Path.Combine(salida, "manual-automatizar.png"), (FrameworkElement)mn.Content); mn.Close();
            recado = null; ajustes.Proyectos.Clear(); Refrescar(); await Task.Delay(150); Foto(Path.Combine(salida, "lista-vacia.png")); ajustes.Proyectos.AddRange(previos); ajustes.Guardar(); Refrescar();
        }
        // Conexiones ya configuradas.
        var v = new DestinosWindow(g, ajustes, conexiones) { Owner = this };
        v.Show(); await Task.Delay(200); Foto(Path.Combine(salida, "destinos-hecha.png"), v.Raiz);
        log.Add($"desplegable: {string.Join(" / ", v.A.Opciones.Select(o => o.Texto))} · {v.A.NotaHecha}");
        static System.Windows.Controls.ComboBox? Lista(DependencyObject o) { for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(o); i++) { var h = System.Windows.Media.VisualTreeHelper.GetChild(o, i); if ((h as System.Windows.Controls.ComboBox ?? Lista(h)) is { } c) return c; } return null; }
        var lista = Lista(v.Raiz)!; lista.IsDropDownOpen = true; await Task.Delay(500);
        if (lista.ItemContainerGenerator.ContainerFromIndex(2) is System.Windows.Media.Visual fila && PresentationSource.FromVisual(fila)?.RootVisual is FrameworkElement raiz) Foto(Path.Combine(salida, "desplegable.png"), raiz);
        lista.IsDropDownOpen = false;
        v.B.Elegida = v.A.Elegida; log.Add("iguales: " + v.Aplicar()); v.B.Tipo = 0;
        string nueva = Path.Combine(salida, "destino2"); Directory.CreateDirectory(nueva);
        v.A.Cambiar(); v.A.Carpeta = nueva; v.Compartida = _ => Eleccion.Nada; await Task.Delay(150); Foto(Path.Combine(salida, "destinos-cambiar.png"), v.Raiz);
        log.Add($"cancelar la pregunta: [{v.Aplicar()}] sin cambios={g.Destinos[0].Carpeta == smb}");
        v.Compartida = l => { log.Add("pregunta por: " + string.Join(", ", l.Select(x => x.Nombre))); return Eleccion.Aceptar; }; log.Add($"solo aquí: {v.Aplicar() ?? "bien"} · este={g.Destinos[0].Carpeta == nueva}, el otro={p.Destinos[1].Carpeta == smb}"); v.Close();
        g.Destinos[0] = p.Destinos[1].Copia(); v = new DestinosWindow(g, ajustes, conexiones) { Owner = this }; v.A.Cambiar(); v.A.Carpeta = nueva; v.Compartida = _ => Eleccion.Otra;
        log.Add($"en todos: {v.Aplicar() ?? "bien"} · este={g.Destinos[0].Carpeta == nueva}, el otro={p.Destinos[1].Carpeta == nueva}"); v.Close();
        // Lo que guarde la línea de comandos aparece solo.
        var fuera = Ajustes.Cargar(); fuera.Proyectos.RemoveAll(x => x.Nombre == "Caído"); fuera.Hilos["smb"] = 3; fuera.Guardar();
        for (int i = 0; i < 40 && ajustes.Proyectos.Any(x => x.Nombre == "Caído"); i++) await Task.Delay(50);
        log.Add($"relee: {ajustes.Proyectos.Count} proyectos, en la lista {vistas.Count}, smb={ajustes.HilosDe("smb")}, mismo objeto={ajustes.Proyectos.Contains(g)}");
        var m = CrearManual(); m.Show(); await Task.Delay(300); Foto(Path.Combine(salida, "manual.png"), (FrameworkElement)m.Content); m.Close();
        CambiarTema(this, new()); await CompararVarios([.. ajustes.Proyectos], true); await Task.Delay(200); Foto(Path.Combine(salida, "todos-claro.png")); CambiarTema(this, new());
    }

    // ---------- La otra cara: línea de comandos ----------

    static string Terminal => Path.Combine(Path.GetDirectoryName(Environment.ProcessPath)!, "copia.exe");

    void AbrirTerminal(object s, RoutedEventArgs e) => Consola(sitio?.Ruta ?? ajustes.Proyectos.FirstOrDefault()?.Ruta ?? "");
    void Consola(string donde)
    {
        if (!File.Exists(Terminal)) { Decir(Mensajes.Nota("Falta copia.exe", "Tiene que estar en la misma carpeta que el programa.", Terminal)); return; }
        var i = new ProcessStartInfo("powershell.exe") { UseShellExecute = false, WorkingDirectory = Directory.Exists(donde) ? donde : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ArgumentList = { "-NoLogo", "-NoExit", "-Command", "copia ayuda" } };
        // Solo para esa terminal: no se cambia el PATH de Windows.
        i.Environment["PATH"] = Path.GetDirectoryName(Terminal) + ";" + i.Environment["PATH"];
        try { Process.Start(i)?.Dispose(); } catch (Win32Exception ex) { Decir(Mensajes.Problema("No se ha podido abrir la terminal", ex.Message)); }
    }

    void VerManual(object s, RoutedEventArgs e) => CrearManual().ShowDialog();
    Window CrearManual()
    {
        var texto = new FlowDocumentScrollViewer { Document = Papel(Manual.Texto), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, IsToolBarVisible = false };
        System.Windows.Automation.AutomationProperties.SetName(texto, "Manual de la línea de comandos");
        var v = new Window { Title = "Manual de la línea de comandos", Width = 1000, Height = 680, WindowStartupLocation = WindowStartupLocation.CenterOwner, Owner = this, ShowInTaskbar = false, Content = Aviso.Fondo(texto) };
        v.PreviewKeyDown += (_, k) => { if (k.Key == System.Windows.Input.Key.Escape) v.Close(); };
        return v;
    }

    // El mismo texto de copia.md, sin marcas: títulos, tablas, listas y `código`.
    FlowDocument Papel(string texto)
    {
        var d = new FlowDocument { FontFamily = FontFamily, FontSize = 13, PagePadding = new(18), TextAlignment = TextAlignment.Left };
        d.SetResourceReference(FlowDocument.ForegroundProperty, "TextFillColorPrimaryBrush");
        Paragraph P(string t, double arriba = 0)
        {
            var p = new Paragraph { Margin = new(0, arriba, 0, 6) };
            var trozos = t.Split('`');
            for (int i = 0; i < trozos.Length; i++) p.Inlines.Add(i % 2 == 1 ? new Run(trozos[i]) { FontFamily = new("Consolas"), FontWeight = FontWeights.SemiBold } : new Run(trozos[i]));
            return p;
        }
        TableRowGroup? filas = null;
        Paragraph? codigo = null;
        foreach (var l in texto.ReplaceLineEndings("\n").Split('\n'))
        {
            if (l.StartsWith("```"))
            {
                if (codigo != null) { codigo = null; continue; }
                codigo = new Paragraph { FontFamily = new("Consolas"), Padding = new(12, 8, 12, 8), Margin = new(0, 0, 0, 8) };
                codigo.SetResourceReference(Paragraph.BackgroundProperty, "ControlFillColorSecondaryBrush");
                d.Blocks.Add(codigo);
                continue;
            }
            if (codigo != null) { if (codigo.Inlines.Count > 0) codigo.Inlines.Add(new LineBreak()); codigo.Inlines.Add(new Run(l)); continue; }
            if (!l.StartsWith('|')) filas = null;
            if (l.Length == 0 || l.StartsWith("|---")) continue;
            if (l.StartsWith('#')) { var p = P(l.TrimStart('#', ' '), 12); p.FontSize = l.StartsWith("####") ? 15 : 20; p.FontWeight = FontWeights.SemiBold; d.Blocks.Add(p); continue; }
            if (!l.StartsWith('|')) { d.Blocks.Add(P(l)); continue; }
            var celdas = l.Trim('|').Split('|');
            bool cabecera = filas == null;
            if (filas == null)
            {
                var t = new Table { CellSpacing = 0, Margin = new(0, 0, 0, 8) };
                foreach (double ancho in celdas.Length == 3 ? new[] { 4.0, 5, 1.4 } : [4, 6.4]) t.Columns.Add(new() { Width = new(ancho, GridUnitType.Star) });
                t.RowGroups.Add(filas = new());
                d.Blocks.Add(t);
            }
            var fila = new TableRow { FontWeight = cabecera ? FontWeights.SemiBold : FontWeights.Normal };
            foreach (var x in celdas)
            {
                var celda = new TableCell(P(x.Trim())) { BorderThickness = new(0, 0, 0, 1), Padding = new(0, 5, 12, 0) };
                celda.SetResourceReference(TableCell.BorderBrushProperty, "ControlStrokeColorDefaultBrush");
                fila.Cells.Add(celda);
            }
            filas.Rows.Add(fila);
        }
        return d;
    }

    // ---------- Ajustes cambiados desde la terminal ----------

    FileSystemWatcher? vigia;
    void Vigilar()
    {
        Directory.CreateDirectory(Ajustes.Carpeta);
        vigia = new(Ajustes.Carpeta, Path.GetFileName(Ajustes.Ruta)) { NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite };
        FileSystemEventHandler f = (_, _) => Dispatcher.InvokeAsync(Recargar);
        vigia.Changed += f; vigia.Created += f;
        vigia.Renamed += (_, _) => Dispatcher.InvokeAsync(Recargar);
        vigia.Filters.Add(Programacion.Registro); vigia.Filters.Add(Programacion.Cerrojo);
        vigia.Deleted += f;
        vigia.EnableRaisingEvents = true;
    }

    void Recargar()
    {
        CambiaProgramadas();
        if (!ajustes.Releer()) return;
        PonerTema(ajustes.Tema, false);
        if (!raices.SequenceEqual(ajustes.Raices))
        {
            var nuevas = ajustes.Raices.ToList();
            cargandoRaices = true;
            raices.Clear();
            foreach (var x in nuevas) raices.Add(x);
            cargandoRaices = false;
        }
        if (proyectoActivo != null && !ajustes.Proyectos.Contains(proyectoActivo) && copia == null && comparando == null) Soltar();
        if (sitio != null && sitio != demo && !ajustes.Proyectos.Contains(sitio) && copia == null) PonerSitio(null);
        if (todos == null) Refrescar();
        if (NavHilos.IsChecked == true) PintarHilos();
    }
    bool cargandoRaices;
}
