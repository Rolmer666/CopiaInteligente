using System.Diagnostics;
using System.IO;
using System.Windows;
using CopiaInteligente.Motor;

namespace CopiaInteligente;

public partial class MainWindow
{
    Sincronizador? activo;
    Comparacion? comparacion;
    CancellationTokenSource? copia;
    readonly Stopwatch relojCopia = new();

    async void ProbarDemo(object s, RoutedEventArgs e) => await AbrirDemo();

    async Task AbrirDemo()
    {
        BotonDemo.IsEnabled = false;
        await Examinar("Destino de prueba", async () =>
        {
            Soltar();
            Vista.Espera = "Creando los archivos inventados de la demostración…";
            await Task.Run(Demo.Preparar);
            activo = Demo.Abrir();
            await Comparar();
            DestinoActivo.Text = "Destino de prueba, a velocidad de red simulada";
        });
        BotonDemo.IsEnabled = true;
    }

    CancellationTokenSource? comparando;

    void CancelarComparacion(object s, RoutedEventArgs e) { comparando?.Cancel(); BotonComp.IsEnabled = false; BotonComp.Content = "Cancelando…"; }

    // Enseña la pantalla de comparación mientras dura el trabajo; si sale bien, pasa a las diferencias.
    async Task<bool> Examinar(string destino, Func<Task> trabajo, bool conservar = false)
    {
        if (copia != null || comparando != null || todos != null) return false;
        comparando = new CancellationTokenSource();
        recado = null;
        NavDiff.IsEnabled = NavSync.IsEnabled = false;
        Navegacion(false);
        foreach (var v in new FrameworkElement[] { VistaBuscar, VistaProj, VistaDiff, VistaSync, VistaHist, VistaRest, VistaOpc, VistaHilos }) v.Visibility = Visibility.Collapsed;
        VistaComp.Visibility = Visibility.Visible;
        BotonComp.IsEnabled = true;
        BotonComp.Content = "Cancelar";
        Vista.NombreRemoto = destino;
        Vista.Espera = "Conectando con el destino…";
        Vista.Empezar();
        bool bien = false, cancelado = false;
        Mensaje? error = null;
        try { await trabajo(); bien = true; }
        catch (Exception ex) when (ex is OperationCanceledException or Cancelado) { cancelado = true; }
        catch (HuellaNoConfiada ex) { error = Mensajes.Problema("La huella del servidor ha cambiado", "No se ha enviado la contraseña. Si sabes que el servidor ha cambiado de verdad, abre «Destinos…» y pulsa «Probar conexión» para revisar la huella nueva.", "Recibida\n" + ex.Huella); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { error = Mensajes.Problema("No se ha podido comparar", ex.Message); }
        Vista.Parar();
        comparando.Dispose();
        comparando = null;
        bool queda = !bien && conservar && cancelado;
        if (queda) NavDiff.IsEnabled = NavSync.IsEnabled = comparacion != null;
        else if (!bien) Soltar();
        Navegacion(true);
        (bien || queda ? NavDiff : NavProj).IsChecked = true;
        Navegar(this, new RoutedEventArgs());   // aunque ya estuviera marcada
        if (error != null) Decir(error);
        return bien;
    }

    async Task Comparar()
    {
        var s = activo!;
        var parar = comparando!.Token;
        parar.ThrowIfCancellationRequested();
        bool contenido = porContenido;
        var c = await Task.Run(() => s.Comparar(parar, Vista.Avisar, contenido));
        var recomendar = Task.Run(() => s.Recomendar(c));
        await Vista.Completar();
        var rec = await recomendar;
        parar.ThrowIfCancellationRequested();
        comparacion = c;
        if (proyectoActivo != null) { resumenes[proyectoActivo] = Resumen.De(c); PintarProyectos(); }
        choque = c.ConfigEnConflicto ? c.ConfigRemota : null;
        PintarSentidos();
        string nombre = proyectoActivo?.Nombre ?? "Demostración";
        SubtituloDiff.Text = $"{nombre} · {c.Lineas.Count:N0} archivos · {c.Local.Excluidos.Count} elementos excluidos en este equipo";
        hora = DateTime.Now;
        HoraDiff.Text = $"Comparado a las {hora:HH:mm}{(c.PorContenido ? " por contenido" : "")}{(c.Ocultos == 0 ? "" : c.Ocultos == 1 ? " · 1 archivo ha cambiado sin cambiar de tamaño ni de fecha" : $" · {c.Ocultos:N0} archivos han cambiado sin cambiar de tamaño ni de fecha")}";
        BotonContenido.Visibility = c.PorContenido ? Visibility.Collapsed : Visibility.Visible;
        foreach (var x in new[] { EmblemaActivo, EmblemaDiff }) (x.Ruta, x.Nombre, x.Visibility) = (proyectoActivo?.Ruta ?? Demo.Local, nombre, Visibility.Visible);
        NombreActivo.Text = nombre + (c.Config.Carpeta ? " (carpeta normal)" : c.Config.Tipo is { } tipo ? $" ({tipo})" : "");
        TextoRec.Text = rec.Texto + (rec.Confianza == "alta" ? "" : $" Confianza {rec.Confianza}.");
        PistasRec.Text = string.Join("\n", c.Avisos.Select(a => "⚠ " + a).Take(6).Concat(rec.Indicios.Select(i => $"{i.Que}: aquí {i.Aqui} · remoto {i.Remoto}")));
        PistasRec.Visibility = PistasRec.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        var tono = rec.Confianza == "alta" ? Tono.Verde : rec.Confianza == "media" ? Tono.Azul : Tono.Ambar;
        (CajaRec.Background, CajaRec.BorderBrush, CajaRec.Visibility) = (tono.Fondo, tono.Marco, Visibility.Visible);
        NavDiff.IsEnabled = NavSync.IsEnabled = true;
        if (!OpcionesSinGuardar) PonerSitio(proyectoActivo ?? demo);
        PrepararSync();
    }

    static string Verbo(Sentido s) => s switch { Sentido.Traer => "Traer", Sentido.Llevar => "Llevar", _ => "Sincronizar" };
    bool pintando;

    void CambiarSentido(object s, RoutedEventArgs e)
    {
        if (pintando || comparacion == null || copia != null) return;
        Sincronizador.Orientar(comparacion, s == SenTraer ? Sentido.Traer : s == SenLlevar ? Sentido.Llevar : Sentido.Sincronizar);
        PintarSentidos();
        PrepararSync();
    }

    void PintarSentidos()
    {
        var c = comparacion!;
        pintando = true;
        foreach (var (boton, texto, sentido, tono) in new[] { (SenTraer, TextoTraer, Sentido.Traer, Tono.Morado), (SenAmbos, TextoAmbos, Sentido.Sincronizar, Tono.Verde), (SenLlevar, TextoLlevar, Sentido.Llevar, Tono.Azul) })
        {
            string? motivo = c.Impide(sentido);
            int n = Sincronizador.Cuantos(c, sentido);
            string cuantos = n == 1 ? "1 archivo" : $"{n:N0} archivos";
            (boton.Background, boton.BorderBrush) = (tono.Fondo, tono.Marco);
            boton.IsEnabled = motivo == null;
            boton.Opacity = motivo == null ? 1 : 0.45;
            boton.IsChecked = c.Sentido == sentido;
            texto.Text = motivo ?? sentido switch { Sentido.Traer => $"{cuantos} del destino a este equipo", Sentido.Llevar => $"{cuantos} de este equipo al destino", _ => $"{cuantos}, en los dos sentidos" };
            boton.ToolTip = motivo ?? sentido switch
            {
                Sentido.Traer => "Solo cambia este equipo. En un conflicto gana el destino; lo de aquí se guarda 7 días. No borra nada.",
                Sentido.Llevar => "Solo cambia el destino. En un conflicto gana este equipo; lo del destino se guarda 7 días. No borra nada.",
                _ => "Cada archivo va hacia donde falte o esté atrasado. En un conflicto se conservan los dos, salvo que copia.md diga otra cosa.",
            };
        }
        Sentidos.IsEnabled = true;
        BotonIr.Content = Verbo(c.Sentido) + "…";
        pintando = false;
        MostrarFilas([.. c.Lineas.Select(Fila.De)]);
    }

    void PrepararSync()

    {
        if (comparacion == null || copia != null) return;
        var l = comparacion.Lineas;
        Escena.NombreRemoto = almacen?.Nombre ?? "Destino";
        Escena.Preparar(l);
        int Hay(Accion a) => l.Count(x => x.Accion == a && x.Caso is not (Caso.Igual or Caso.Ilegible));
        TituloSync.Text = Verbo(comparacion.Sentido);
        bool soloFicha = Escena.Total == 0 && comparacion.FichaPendiente;
        EstadoSync.Text = soloFicha ? "No hay archivos que copiar. Solo falta igualar copia.md en los dos lados." : Escena.Total == 0 ? "No hay nada que copiar." : $"{Escenario.Tamano(Escena.BytesTotal)} en {Escena.Total:N0} archivos: {Hay(Accion.Subir)} suben · {Hay(Accion.Bajar)} bajan · {Hay(Accion.ConservarAmbos)} conflictos, se conservan ambos · {Hay(Accion.NoTocar)} sin tocar.\nAntes de sustituir se guarda la versión anterior.";
        if (comparacion.Ilegibles > 0) EstadoSync.Text += $" Sin poder leer: {comparacion.Ilegibles:N0}.";
        BotonErrores.Visibility = Visibility.Collapsed;
        BotonSync.Content = "Empezar";
        BotonSync.IsEnabled = Escena.Total > 0 || soloFicha;
    }

    async void PulsarSync(object s, RoutedEventArgs e)
    {
        if (copia != null) { copia.Cancel(); BotonSync.IsEnabled = false; return; }
        await Copiar();
    }

    async Task Copiar()
    {
        if (comparacion == null || activo == null || copia != null) return;
        List<string> Rutas(Func<Linea, bool> cuales) => [.. comparacion.Lineas.Where(cuales).Select(x => x.Ruta)];
        int borrados = comparacion.Lineas.Count(x => x.EsBorrado);
        if (borrados > 0 && !Preguntar(Mensajes.Borrar(Rutas(x => x.EsBorrado && x.Accion == Accion.Subir), Rutas(x => x.EsBorrado && x.Accion == Accion.Bajar)))) return;
        if (comparacion.Ilegibles > 0 && !Preguntar(Mensajes.SinLeer(comparacion.Ilegibles, comparacion.EnLaNube > 0))) return;
        // Lo elegido a mano se confirma siempre; lo que trae el sentido, también. Lo que propone copia.md al sincronizar, no.
        List<string> Gana(Accion a, bool aMano) => Rutas(x => x.Caso == Caso.Conflicto && x.Accion == a && x.AMano == aMano);
        List<string> queda = Gana(Accion.Subir, true), viene = Gana(Accion.Bajar, true);
        if (queda.Count + viene.Count > 0 && !Preguntar(Mensajes.Sustituir(queda, viene))) return;
        var pisados = comparacion.Sentido == Sentido.Sincronizar ? [] : Gana(comparacion.Sentido == Sentido.Traer ? Accion.Bajar : Accion.Subir, false);
        if (pisados.Count > 0 && !Preguntar(Mensajes.Pisados(pisados, comparacion.Sentido == Sentido.Traer))) return;
        bool saltar = false;
        if (comparacion.Config.ReservadoPorOtro(Environment.MachineName) is { } dueno && comparacion.Lineas.Any(x => x.TocaRemoto))
        {
            if (!Preguntar(Mensajes.Reserva(dueno))) return;
            saltar = true;
        }
        erroresCopia = [];
        BotonErrores.Visibility = Visibility.Collapsed;
        copia = new CancellationTokenSource();
        NavDiff.IsEnabled = false;
        Navegacion(false);
        TituloSync.Text = comparacion.Sentido switch { Sentido.Traer => "Trayendo", Sentido.Llevar => "Llevando", _ => "Sincronizando" };
        BotonSync.Content = "Parar";
        var (motor, plan, parar) = (activo, comparacion, copia.Token);
        motor.Hilos = ajustes.HilosDe(usado?.Via ?? "local");
        relojCopia.Restart();
        Escena.Empezar();
        bool bien = false;
        int pendientes = 0;
        string final;
        try
        {
            Task<Resultado> Lanzar(bool forzar) => Task.Run(() => motor.Aplicar(plan, borrados > 0, saltar, forzar, new Directo(Escena.Avisar), parar));
            Resultado r;
            try { r = await Lanzar(false); }
            catch (ProyectoBloqueado ex) when (Preguntar(Mensajes.Bloqueo(ex.Message))) { r = await Lanzar(true); }
            bien = r.Correcto;
            erroresCopia = r.Errores;
            pendientes = r.Conflictos + plan.Lineas.Count(x => x.Caso != Caso.Igual && x.Accion == Accion.NoTocar);
            final = $"{r.Subidos} subidos · {r.Bajados} bajados · {r.Conflictos} conflictos guardados al lado · {r.Borrados} borrados · {r.Bytes / 1048576.0:0.0} MB en {relojCopia.Elapsed.TotalSeconds:0} s"
                + (pendientes == 0 ? "" : $"\nPor revisar: {r.Conflictos} conflictos y {pendientes - r.Conflictos} archivos sin tocar (en gris).")
                + (bien ? "" : $"\n{Mensajes.Archivos(r.Errores.Count)} con error: siguen como estaban.{(r.Errores.Any(x => x.EndsWith(Motivos.Nube)) ? " OneDrive no está en marcha: ábrelo y vuelve a comparar." : "")}") + string.Concat(r.Avisos.Select(a => "\n" + a));
        }
        catch (OperationCanceledException) { final = "Parado. Lo que ya se había copiado está completo; al comparar de nuevo se sigue desde ahí."; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { final = ex.Message; }
        Escena.Terminar(bien);
        if (proyectoActivo is { } pa) { resumenes.Remove(pa); pa.Ultima = $"{(bien ? "Sincronizado" : "Con problemas")} el {DateTime.Now:dd/MM/yyyy} a las {DateTime.Now:HH:mm}"; ajustes.Guardar(); Refrescar(); }
        TituloSync.Text = bien ? (pendientes == 0 ? "¡Todo en su sitio!" : "¡Copia terminada!") : parar.IsCancellationRequested ? "Copia parada" : "Terminado con problemas";
        EstadoSync.Text = final;
        BotonErrores.Visibility = erroresCopia.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        copia.Dispose();
        copia = null;
        Sentidos.IsEnabled = false;
        CajaBloque.IsEnabled = Herramientas.IsEnabled = false;
        comparacion = null;   // ya no vale: para seguir hay que comparar otra vez
        NavDiff.IsEnabled = true;
        Navegacion(true);
        BotonSync.Content = "Empezar";
        BotonSync.IsEnabled = false;
    }

    List<string> erroresCopia = [];
    void VerErrores(object s, RoutedEventArgs e) => Decir(Mensajes.Problema($"{Mensajes.Archivos(erroresCopia.Count)} con error", "No se han copiado y siguen como estaban en los dos lados.", Mensajes.Errores(erroresCopia)));

    async void VolverAComparar(object s, RoutedEventArgs e)
    {
        if (activo == null || copia != null) return;
        if (proyectoActivo is { } p) { await Abrir(p); return; }   // reconecta y vuelve a mirar las prioridades
        await Examinar("Destino de prueba", Comparar);
    }

    void IrASincronizar(object s, RoutedEventArgs e) { if (comparacion != null) NavSync.IsChecked = true; }

    void PintarAvance()
    {
        if (copia == null) return;
        double seg = Math.Max(relojCopia.Elapsed.TotalSeconds, 0.1), ritmo = Escena.Bytes / seg, resto = ritmo < 1 ? 0 : (Escena.BytesTotal - Escena.Bytes - Escena.BytesFallidos) / ritmo;
        EstadoSync.Text = $"{Escenario.Tamano(Escena.Bytes)} de {Escenario.Tamano(Escena.BytesTotal)}  ·  {Escena.Hechos:N0} de {Escena.Total:N0} archivos{(Escena.Fallos > 0 ? $"  ·  {Escena.Fallos:N0} con error" : "")}  ·  {Escenario.Tamano((long)ritmo)}/s  ·  quedan unos {Math.Ceiling(resto):0} s";
    }

    class Directo(Action<Avance> a) : IProgress<Avance> { public void Report(Avance v) => a(v); }

    // Autoprueba: --sincronizar <carpeta de resultados>
    async Task ProbarSync(string salida)
    {
        Directory.CreateDirectory(salida);
        using var pc = Process.GetCurrentProcess();
        var cpuC = pc.TotalProcessorTime;
        var tc = Stopwatch.StartNew();
        var comparar = AbrirDemo();
        while (Vista.Estado.StartsWith("Leyendo los archivos de Dest") == false && !comparar.IsCompleted) await Task.Delay(10);
        await Task.Delay(500);
        Foto(Path.Combine(salida, "0a-leyendo.png"));
        while (!Vista.Estado.StartsWith("Comparando") && !comparar.IsCompleted) await Task.Delay(10);
        await Task.Delay(450);
        Foto(Path.Combine(salida, "0b-comparando.png"));
        while (!Vista.Estado.EndsWith("comparados") && !comparar.IsCompleted) await Task.Delay(10);
        await Task.Delay(150);
        Foto(Path.Combine(salida, "0c-comparado.png"));
        await comparar;
        pc.Refresh();
        string medida = $"comparar_s={tc.Elapsed.TotalSeconds:0.0} (con preparar la demostración) cpu_nucleos={(pc.TotalProcessorTime - cpuC).TotalSeconds / tc.Elapsed.TotalSeconds:0.00} diferencias_visibles={VistaDiff.Visibility}";
        await Task.Delay(400);
        Foto(Path.Combine(salida, "1-diferencias.png"));
        int esperados = comparacion!.Lineas.Count(x => x.Accion == Accion.NoTocar && x.Caso != Caso.Igual);
        NavSync.IsChecked = true;
        await Task.Delay(300);
        Foto(Path.Combine(salida, "2-antes.png"));
        using var p = Process.GetCurrentProcess();
        var cpu = p.TotalProcessorTime;
        var t = Stopwatch.StartNew();
        // Dos archivos en uso por otro programa: tienen que salir como error y quedarse como estaban.
        var ocupados = comparacion!.Lineas.Where(x => x.Caso == Caso.NuevoAqui).Take(2).Select(x => new FileStream(Path.Combine(Demo.Local, x.Ruta), FileMode.Open, FileAccess.Read, FileShare.None)).ToList();
        esperados += ocupados.Count;
        var tarea = Copiar();
        while (Escena.Hechos < Escena.Total * 0.3 && !tarea.IsCompleted) await Task.Delay(20);
        Foto(Path.Combine(salida, "3-en-marcha.png"));
        while (Escena.Hechos < Escena.Total * 0.75 && !tarea.IsCompleted) await Task.Delay(20);
        Foto(Path.Combine(salida, "4-mas-tarde.png"));
        await tarea;
        foreach (var o in ocupados) o.Dispose();
        p.Refresh();
        var log = new List<string> { medida, $"copia_s={t.Elapsed.TotalSeconds:0.0}", $"cpu_nucleos={(p.TotalProcessorTime - cpu).TotalSeconds / t.Elapsed.TotalSeconds:0.00}", Memoria(), TituloSync.Text, EstadoSync.Text, $"errores: botón={BotonErrores.Visibility} {Mensajes.Errores(erroresCopia).Replace("\n", " / ")}" };
        await Task.Delay(550);
        Foto(Path.Combine(salida, "5-ola.png"));
        await Task.Delay(2500);
        Foto(Path.Combine(salida, "6-final.png"));
        await Reposo(p, "cpu_reposo_ms_en_10s=", log);
        var c = await Task.Run(() => activo!.Comparar());
        log.Add($"quedan_distintos={c.Lineas.Count(x => x.Caso != Caso.Igual)} (esperados {esperados})");
        File.WriteAllLines(Path.Combine(salida, "resultado.txt"), log);
        Close();
    }
}
