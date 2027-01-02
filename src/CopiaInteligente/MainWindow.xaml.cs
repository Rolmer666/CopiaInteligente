using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using CopiaInteligente.Motor;

namespace CopiaInteligente;

public partial class MainWindow : Window
{
    const int Total = 20_000;

    public MainWindow()
    {
        // Sin GPU: medido el 2026-12-31, baja la RAM de 154 a 102 MB sin perder velocidad (PLAN.md).
        RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
        InitializeComponent();
        var args = Environment.GetCommandLineArgs();
        prueba = args.Length > 1 && args[1].StartsWith("--");
        // Las autopruebas nunca usan los ajustes del usuario.
        if (prueba) Ajustes.Carpeta = Path.Combine(Path.GetTempPath(), "copia-inteligente-ui-" + Guid.NewGuid().ToString("N")[..8]);
        ajustes = Ajustes.Cargar();
        conexiones = new((d, fallo) => prueba ? fallo ? null : (Environment.GetEnvironmentVariable("CI_CLAVE") ?? "", true) : ClaveWindow.Pedir(this, d, fallo),
            (d, huella) => Preguntar(Mensajes.Huella($"{d.Servidor}:{d.Puerto}", huella)), ajustes.Confirmar)
        {
            CrearCarpeta = d => prueba ? !d.Carpeta.EndsWith("no-existe") : Preguntar(Mensajes.CrearCarpeta(d.Tipo == "sftp" ? $"{d.Servidor}: {d.Carpeta}" : d.Carpeta)),
            ConfiarCambio = (d, huella) => Preguntar(Mensajes.HuellaCambiada($"{d.Servidor}:{d.Puerto}", d.Huella, huella)),
        };
        foreach (var x in ajustes.Raices) raices.Add(x);
        raices.CollectionChanged += (_, _) => { if (cargandoRaices) return; ajustes.Raices = [.. raices]; ajustes.Guardar(); };
        ListaRaices.ItemsSource = raices;
        Refrescar();
        Vigilar();
        VersionTexto.Text = $"versión {typeof(MainWindow).Assembly.GetName().Version?.ToString(3)} · portable";
        if (prueba) ajustes.Tema = "oscuro";
        PonerTema(ajustes.Tema, false);
        Closed += (_, _) => { vigia?.Dispose(); SoltarHistorial(); (almacen as IDisposable)?.Dispose(); if (prueba && Directory.Exists(Ajustes.Carpeta)) Directory.Delete(Ajustes.Carpeta, true); };
        Escena.Cambio += PintarAvance;
        Vista.Cambio += () => EstadoComp.Text = Vista.Estado;
        Closing += (_, e) => { if (copia == null && OpcionesSinGuardar && !Preguntar(Mensajes.SinGuardar("Cerrar sin guardar"))) e.Cancel = true; };
        Closing += AlCerrar;
        Closing += (_, e) => { if (!e.Cancel) { comparando?.Cancel(); todos?.Cancel(); } };
        Closing += (_, e) => { if (copia != null) { copia.Cancel(); e.Cancel = true; Decir(Mensajes.Nota("Se está parando la copia", "Cierra la ventana cuando termine el archivo en curso.")); } };
        Closed += (_, _) => InstalarAlSalir();
        MarcarProgramadas();
        if (args.Length == 2 && args[1] == App.VerProgramadas) NavProg.IsChecked = true;
        if (!prueba) ContentRendered += async (_, _) => await AlEmpezar();
        if (args.Length == 3 && args[1] == "--bloque") ContentRendered += async (_, _) => await ProbarBloque(args[2]);
        if (args.Length is 3 or 5 && args[1] == "--flujo") ContentRendered += async (_, _) => await ProbarFlujo(args[2], args.Length == 5 ? args[3] : null, args.Length == 5 ? args[4] : null);
        if (args.Length == 3 && args[1] == "--sincronizar") ContentRendered += async (_, _) => await ProbarSync(args[2]);
        if (args.Length == 4 && args[1] == "--buscar") ContentRendered += async (_, _) => await ProbarBusqueda(args[2], args[3]);
        if (args.Length == 3 && args[1] == "--dialogos") ContentRendered += async (_, _) => await ProbarDialogos(args[2]);
        if (args.Length == 3 && args[1] == "--destinos") ContentRendered += async (_, _) => await ProbarDestinos(args[2]);
        if (args.Length == 3 && args[1] == "--carpetas") ContentRendered += async (_, _) => await ProbarCarpetas(args[2]);
        if (args.Length == 3 && args[1] == "--programadas") ContentRendered += async (_, _) => await ProbarProgramadas(args[2]);
        if (args.Length == 3 && args[1] == "--medir") ContentRendered += async (_, _) => await Medir(args[2]);
    }

    // Se ejecuta también durante InitializeComponent, cuando las vistas aún no existen.
    void Navegar(object s, RoutedEventArgs e)
    {
        if (VistaHilos == null) return;
        bool diff = NavDiff.IsChecked == true;
        if (NavSync.IsChecked == true) PrepararSync();
        if (NavHist.IsChecked == true) { PintarSitios(); _ = CargarHistorial(); }
        if (NavOpc.IsChecked == true) { PintarSitios(); if (!OpcionesSinGuardar) CargarOpciones(); }
        if (NavHilos.IsChecked == true) PintarHilos();
        if (NavProg.IsChecked == true) PintarProgramadas();
        VistaProg.Visibility = NavProg.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        VistaComp.Visibility = VistaRest.Visibility = Visibility.Collapsed;
        VistaHist.Visibility = NavHist.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        VistaOpc.Visibility = NavOpc.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        VistaHilos.Visibility = NavHilos.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        VistaSync.Visibility = NavSync.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        VistaDiff.Visibility = diff ? Visibility.Visible : Visibility.Collapsed;
        VistaBuscar.Visibility = NavBuscar.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        VistaProj.Visibility = NavProj.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        if (NavBuscar.IsChecked == true) PintarRemotas();
    }

    void IrABuscar(object s, RoutedEventArgs e) => NavBuscar.IsChecked = true;

    void VerProteccion(object s, RoutedEventArgs e) => Decir(Mensajes.Protege());
    void VerConsumo(object s, RoutedEventArgs e) => Consumo.Text = Memoria();

    static string Memoria()
    {
        using var p = Process.GetCurrentProcess();
        return $"RAM {p.WorkingSet64 / 1048576} MB · privada {p.PrivateMemorySize64 / 1048576} MB";
    }

    async Task Medir(string carpeta)
    {
        using var p = Process.GetCurrentProcess();
        var log = new List<string> { $"arranque_ms={(DateTime.Now - p.StartTime).TotalMilliseconds:0}" };
        await Task.Delay(3000);
        log.Add("proyectos: " + Memoria());
        await Reposo(p, "cpu_reposo_ms_en_10s=", log);

        var t = Stopwatch.StartNew();
        MostrarFilas(Fila.Ejemplos(Total));
        NavDiff.IsChecked = true;
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
        log.Add($"abrir_lista_ms={t.ElapsedMilliseconds}");
        t.Restart();
        for (int i = 0; i < 40; i++)
        {
            Lista.ScrollIntoView(Lista.Items[(i + 1) * Total / 40 - 1]);
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
        }
        log.Add($"40_saltos_ms={t.ElapsedMilliseconds}");
        var fila = (Fila)Lista.Items[Total - 2];
        ElegirAccion(new Button { DataContext = fila }, new RoutedEventArgs());
        ((MenuItem)menu!.Items[0]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        menu.IsOpen = false;
        log.Add($"menu_cambia_accion={fila.Accion == 0}");
        log.Add($"filas_dibujadas={Contar(Lista)}");
        Aplicar(((Filtro[])Filtros.ItemsSource)[4]);
        log.Add($"filtro_conflictos={Lista.Items.Count}");
        Aplicar(((Filtro[])Filtros.ItemsSource)[0]);
        log.Add($"filtro_todo={Lista.Items.Count}");
        await Task.Delay(3000);
        log.Add("lista: " + Memoria());
        await Reposo(p, "cpu_reposo_lista_ms_en_10s=", log);

        Directory.CreateDirectory(carpeta);
        File.WriteAllLines(Path.Combine(carpeta, "medidas.txt"), log);
        Foto(Path.Combine(carpeta, "lista.png"));
        NavProj.IsChecked = true;
        await Task.Delay(300);
        Foto(Path.Combine(carpeta, "proyectos.png"));
        CambiarTema(this, new RoutedEventArgs());
        await Task.Delay(500);
        Foto(Path.Combine(carpeta, "claro.png"));
        NavDiff.IsChecked = true;
        await Task.Delay(300);
        Foto(Path.Combine(carpeta, "lista-claro.png"));
        Close();
    }

    static async Task Reposo(Process p, string nombre, List<string> log)
    {
        p.Refresh();
        var antes = p.TotalProcessorTime;
        await Task.Delay(10_000);
        p.Refresh();
        log.Add(nombre + $"{(p.TotalProcessorTime - antes).TotalMilliseconds:0}");
    }

    static int Contar(DependencyObject o)
    {
        int n = o is ListBoxItem ? 1 : 0;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++) n += Contar(VisualTreeHelper.GetChild(o, i));
        return n;
    }

    // Autoprueba: --dialogos <carpeta>. Enseña cada aviso un momento y lo fotografía.
    async Task ProbarDialogos(string salida)
    {
        Directory.CreateDirectory(salida);
        var rutas = Enumerable.Range(1, 12).Select(i => $"src/modulo/archivo{i:00}.cs").ToList();
        var d = new DestinoCfg { Tipo = "sftp", Servidor = "nas.ejemplo", Usuario = "usuario" };
        var todos = new (string, Window)[]
        {
            ("01-quitar", new Aviso(Mensajes.Quitar("MiProyecto"))), ("02-borrar", new Aviso(Mensajes.Borrar(rutas, ["docs/nota.md"]))), ("03-traer", new Aviso(Mensajes.Pisados(rutas, true))), ("04-reserva", new Aviso(Mensajes.Reserva("PORTATIL"))),
            ("05-bloqueo", new Aviso(Mensajes.Bloqueo("PORTATIL está sincronizando «MiProyecto» desde las 10:15."))), ("06-huella", new Aviso(Mensajes.Huella("nas.ejemplo:22", "SHA256:ejemplo"))), ("07-huella-cambiada", new Aviso(Mensajes.HuellaCambiada("nas.ejemplo:22", "SHA256:una", "SHA256:otra"))),
            ("08-crear-carpeta", new Aviso(Mensajes.CrearCarpeta(@"\\servidor\proyectos"))), ("09-sin-leer", new Aviso(Mensajes.SinLeer(3154, true))), ("10-restaurar", new Aviso(Mensajes.Restaurar(3, 2, DateTime.Now))), ("11-restaurado", new Aviso(Mensajes.Restaurado(3))),
            ("12-errores", new Aviso(Mensajes.Problema("3 archivos con error", "No se han copiado y siguen como estaban en los dos lados.", Mensajes.Errores([$"a.txt: {Motivos.Nube}", $"b.txt: {Motivos.Nube}", "c.txt: Sin permiso"])))), ("17-otra-vez", new Aviso(Mensajes.OtraVez(2))), ("16-compartida", new Aviso(Mensajes.Compartida(["Proyecto web", "Documentación"]))), ("15-sin-guardar", new Aviso(Mensajes.SinGuardar("Descartar los cambios"))), ("19-nueva", new Aviso(Mensajes.HayNueva(new(0, 1, 9), new(0, 1, 10), "• Una mejora.\n• Otra mejora, explicada en una línea.", 93_000_000))), ("20-actualizado", new Aviso(Mensajes.Actualizado(new(0, 1, 9), "• Una mejora.\n• Otra mejora."))), ("21-descargando", new Aviso(Mensajes.Descargando())), ("22-sustituir", new Aviso(Mensajes.Sustituir(["a.txt", "b.txt"], ["c.txt"]))), ("18-protege", new Aviso(Mensajes.Protege())), ("13-clave", new ClaveWindow(d, false)), ("14-clave-mal", new ClaveWindow(d, true)),
        };
        foreach (var (nombre, v) in todos)
        {
            v.Owner = this; v.Show(); await Task.Delay(180);
            Foto(Path.Combine(salida, nombre + ".png"), v is Aviso a ? a.Cuerpo : ((ClaveWindow)v).Cuerpo);
            v.Close();
        }
        Close();
    }

    void Foto(string ruta, FrameworkElement? que = null)
    {
        que ??= Raiz;
        var b = new RenderTargetBitmap((int)(que.ActualWidth + que.Margin.Left * 2), (int)(que.ActualHeight + que.Margin.Top * 2), 96, 96, PixelFormats.Pbgra32);
        b.Render(que);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(b));
        using var f = File.Create(ruta);
        png.Save(f);
        File.AppendAllText(Path.Combine(Path.GetDirectoryName(ruta)!, "pasos.txt"), $"{DateTime.Now:HH:mm:ss.fff} {Path.GetFileName(ruta)}\n");
    }
}
