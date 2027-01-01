using System.Diagnostics;
using System.IO;
using System.Windows;
using CopiaInteligente.Motor;

namespace CopiaInteligente;

public partial class MainWindow
{
    readonly Ajustes ajustes;
    readonly Conexiones conexiones;
    ProyectoCfg? proyectoActivo;   // nulo: el de prueba
    IAlmacen? almacen;

    void Refrescar() { PintarProyectos(); if (copia == null && comparando == null && todos == null) Navegacion(true); }

    // ---------- Proyecto elegido en «Historial» y «Opciones» ----------

    static readonly ProyectoCfg demo = new() { Nombre = "Demo", Ruta = Demo.Local };
    ProyectoCfg? sitio;
    DestinoCfg? usado;             // el destino del proyecto activo
    bool pintandoSitios;
    bool EsActivo(ProyectoCfg? p) => activo != null && p != null && (p == demo ? proyectoActivo == null : p == proyectoActivo);
    static string DatosDe(ProyectoCfg p) => p == demo ? Demo.Datos : Ajustes.Carpeta;
    List<ProyectoCfg> Sitios => [.. ajustes.Proyectos, .. activo != null && proyectoActivo == null ? new[] { demo } : []];

    void Navegacion(bool libre)
    {
        NavBuscar.IsEnabled = NavProj.IsEnabled = NavProg.IsEnabled = NavHilos.IsEnabled = libre;
        NavHist.IsEnabled = NavOpc.IsEnabled = libre && Sitios.Count > 0;
    }

    void PonerSitio(ProyectoCfg? p)
    {
        if (sitio == p) return;
        SoltarHistorial();
        (sitio, leida) = (p, null);
        NavOpc.Content = "Opciones";
    }

    void PintarSitios()
    {
        var hay = Sitios;
        if (sitio == null || !hay.Contains(sitio)) PonerSitio(activo == null ? hay.FirstOrDefault() : proyectoActivo ?? demo);
        pintandoSitios = true;
        foreach (var c in new[] { ComboHist, ComboOpc }) { c.ItemsSource = hay; c.SelectedItem = sitio; }
        pintandoSitios = false;
    }

    void CambiarSitio(object s, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (pintandoSitios || ((System.Windows.Controls.ComboBox)s).SelectedItem is not ProyectoCfg p || p == sitio) return;
        if (OpcionesSinGuardar && !Preguntar(Mensajes.SinGuardar("Descartar los cambios"))) { PintarSitios(); return; }
        PonerSitio(p);
        Navegar(s, e);
    }

    async void CompararSitio(object s, RoutedEventArgs e)
    {
        if (sitio is not { } p || copia != null || comparando != null) return;
        if (p == demo) { if (EsActivo(p)) await Examinar("Destino de prueba", Comparar); return; }
        if (p.Listo || (EditarDestinos(p) && p.Listo)) await Abrir(p);
    }

    // Lo comparado ya no sirve: hay que volver a comparar antes de copiar.
    void YaNoVale()
    {
        comparacion = null;
        if (proyectoActivo != null) { resumenes.Remove(proyectoActivo); PintarProyectos(); }
        Sentidos.IsEnabled = NavDiff.IsEnabled = NavSync.IsEnabled = false;
    }
    static ProyectoCfg De(object s) => ((ProyectoVista)((FrameworkElement)s).DataContext).Cfg;
    void Decir(Mensaje m) { if (!prueba) Aviso.Abrir(this, m); }
    readonly bool prueba;
    bool Preguntar(Mensaje m) => prueba || Aviso.Abrir(this, m);

    ProyectoCfg? Anadir(string ruta) { recado = null; return ajustes.Anadir(ruta); }

    void AnadirCarpeta(object s, RoutedEventArgs e)
    {
        var d = new Microsoft.Win32.OpenFolderDialog { Title = "Proyecto o carpeta que quieres copiar", Multiselect = true };
        if (d.ShowDialog(this) != true) return;
        int i = 0;
        string? dicho = null;
        foreach (var f in d.FolderNames)
        {
            i++;
            if (ajustes.Proyectos.Any(p => p.Ruta.Equals(Path.TrimEndingDirectorySeparator(f), StringComparison.OrdinalIgnoreCase))) { dicho = $"«{Path.GetFileName(f)}» ya estaba en la lista."; continue; }
            var v = new ClaseWindow(f, Alta.Mirar(f), i, d.FolderNames.Length) { Owner = this };
            Raiz.Opacity = 0.45;
            try { if (v.ShowDialog() != true) continue; } finally { Raiz.Opacity = 1; }
            if (AnadirComo(f, v.EsCarpeta, v.Excluir) is { } p) dicho = $"Añadid{(v.EsCarpeta ? "a" : "o")} «{p.Nombre}» como {(v.EsCarpeta ? "carpeta normal" : "proyecto")}. Falta elegir su destino.";
        }
        Refrescar();
        if (dicho != null) EstadoProj.Text = recado = dicho;
    }

    // Nulo si ya estaba o si no se ha podido anotar qué es: entonces no se añade.
    ProyectoCfg? AnadirComo(string ruta, bool carpeta, List<string> excluir)
    {
        if (Anadir(ruta) is not { } p) return null;
        try { Alta.Anotar(p, carpeta, excluir); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { ajustes.Proyectos.Remove(p); Decir(Mensajes.Problema($"No se ha añadido «{p.Nombre}»", ex.Message)); return null; }
        ajustes.Guardar();
        return p;
    }

    void QuitarProyecto(object s, RoutedEventArgs e)
    {
        var p = De(s);
        if (copia != null || !Preguntar(Mensajes.Quitar(p.Nombre))) return;
        ajustes.Proyectos.Remove(p);
        if (!Programacion.Olvidar(p.Ruta)) Decir(Mensajes.Problema("No se ha podido quitar su copia programada", "Bórrala en el Programador de tareas de Windows, en la carpeta «Copia inteligente»."));
        recado = null;
        ajustes.Guardar();
        if (proyectoActivo == p) Soltar();
        if (sitio == p) PonerSitio(null);
        Refrescar();
    }

    void Soltar()
    {
        SoltarHistorial();
        (usado, choque) = (null, null);
        (almacen as IDisposable)?.Dispose();
        (almacen, activo, comparacion, proyectoActivo) = (null, null, null, null);
        NavDiff.IsEnabled = NavSync.IsEnabled = false;
        NombreActivo.Text = "Ninguno";
        EmblemaActivo.Visibility = EmblemaDiff.Visibility = Visibility.Collapsed;
        DestinoActivo.Text = "Elige uno y compara";
    }

    void EditarDestinos(object s, RoutedEventArgs e) => EditarDestinos(De(s));

    bool EditarDestinos(ProyectoCfg p)
    {
        if (copia != null) return false;
        if (new DestinosWindow(p, ajustes, conexiones) { Owner = this }.ShowDialog() != true) return false;
        CrearFicha(p);
        recado = null;
        resumenes.Clear();   // una conexión compartida ha podido cambiar en varios proyectos
        if (proyectoActivo != null) Soltar();
        Refrescar();
        return true;
    }

    void CrearFicha(ProyectoCfg p)
    {
        if (!p.Listo) return;
        try { new Sincronizador(p.Nombre, p.Ruta, new Carpeta(p.Ruta, ""), Ajustes.Carpeta, Exclusiones.Iniciales).CrearFicha(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Decir(Mensajes.Problema("No se ha podido crear copia.md", ex.Message)); }
    }

    async void CompararProyecto(object s, RoutedEventArgs e)
    {
        var p = De(s);
        if (!p.Listo && !(EditarDestinos(p) && p.Listo)) return;
        await CompararUno(p);
    }

    Task CompararUno(ProyectoCfg p) => resumenes.GetValueOrDefault(p)?.Situacion == Situacion.SinConexion ? CompararVarios([p], false) : Abrir(p);

    async void CompararOtraVez(object s, RoutedEventArgs e)
    {
        int cambiadas = filas.Count(f => f.Cambiada);
        if (comparacion == null || (cambiadas > 0 && !Preguntar(Mensajes.OtraVez(cambiadas)))) return;
        await OtraVez();
    }

    // Repite la comparación con la conexión abierta. Si se cancela, sigue valiendo la anterior.
    async Task<bool> OtraVez(bool contenido = false)
    {
        if (comparacion == null || activo == null) return false;
        porContenido = contenido || comparacion.PorContenido;
        try { return await Repetir(); } finally { porContenido = false; }
    }
    bool porContenido;         // solo en la comparación en marcha
    async void CompararContenido(object s, RoutedEventArgs e)
    {
        int cambiadas = filas.Count(f => f.Cambiada);
        if (comparacion == null || (cambiadas > 0 && !Preguntar(Mensajes.OtraVez(cambiadas)))) return;
        await OtraVez(true);
    }

    async Task<bool> Repetir()
    {
        if (comparacion == null) return false;
        var (antes, sentido) = (comparacion, comparacion.Sentido);
        bool bien = await Examinar(almacen?.Nombre ?? "Destino de prueba", async () =>
        {
            if (almacen != null && proyectoActivo is { } p)
                try { await Task.Run(almacen.Comprobar); }
                catch (IOException)
                {
                    // Se ha perdido la conexión: se abre otra, también por la segunda prioridad.
                    var (a, avisos) = await conexiones.Abrir(p);
                    (almacen as IDisposable)?.Dispose();
                    (almacen, usado, activo) = (a, conexiones.Usado, new Sincronizador(p.Nombre, p.Ruta, a, Ajustes.Carpeta, Exclusiones.Iniciales));
                    DestinoActivo.Text = a.Nombre + (avisos.Count > 0 ? ". La prioridad 1 no responde" : "");
                }
            await Comparar();
        }, true);
        if (!bien) { if (comparacion != null) HoraDiff.Text = $"Cancelado: se ve la comparación de las {hora:HH:mm}"; return false; }
        if (sentido != comparacion.Sentido && comparacion.Impide(sentido) == null) { Sincronizador.Orientar(comparacion, sentido); PintarSentidos(); PrepararSync(); }
        static HashSet<(string, Caso)> Distintos(Comparacion c) => [.. c.Lineas.Where(x => x.Caso != Caso.Igual).Select(x => (x.Ruta, x.Caso))];
        var (a1, a2) = (Distintos(antes), Distintos(comparacion));
        int nuevas = a2.Except(a1).Count(), fuera = a1.Except(a2).Count();
        HoraDiff.Text += nuevas + fuera == 0 ? " · Sin novedades desde la anterior" : " · Desde la anterior: " + string.Join(", ", new[] { nuevas > 0 ? nuevas == 1 ? "1 diferencia nueva" : $"{nuevas:N0} diferencias nuevas" : "", fuera > 0 ? fuera == 1 ? "1 ya no está" : $"{fuera:N0} ya no están" : "" }.Where(x => x.Length > 0));
        return true;
    }
    DateTime hora;

    // Conecta por prioridad, compara y enseña las diferencias.
    Task<bool> Abrir(ProyectoCfg p) => Examinar(p.Destinos.First(d => d.Definido).Nombre, async () =>
    {
        if (!Directory.Exists(p.Ruta)) throw new IOException($"No existe la carpeta {p.Ruta}");
        Soltar();
        DestinoActivo.Text = "Conectando…";
        var (a, avisos) = await conexiones.Abrir(p);
        (almacen, usado) = (a, conexiones.Usado);
        Vista.NombreRemoto = a.Nombre;
        activo = new Sincronizador(p.Nombre, p.Ruta, a, Ajustes.Carpeta, Exclusiones.Iniciales);
        proyectoActivo = p;
        DestinoActivo.Text = "Comparando…";
        await Comparar();
        DestinoActivo.Text = a.Nombre + (avisos.Count > 0 ? ". La prioridad 1 no responde" : "");
    });

    void AbrirVersiones(object s, RoutedEventArgs e)
    {
        if (sitio is not { } p) return;
        string v = Path.Combine(DatosDe(p), "_versiones", p.Nombre);
        if (Directory.Exists(v)) Explorador(v); else Decir(Mensajes.Nota("No hay versiones en este equipo", "Aparecen cuando una copia sustituye o borra algo aquí."));
    }
    void AbrirVersionesRemotas(object s, RoutedEventArgs e)
    {
        if (sitio is not { } p) return;
        string? raiz = p == demo ? Demo.Destino : ((EsActivo(p) ? usado : usadoHist) ?? p.Destinos.FirstOrDefault(d => d.Definido)) is { Tipo: "carpeta" } u ? u.Carpeta : null;
        if (raiz == null) { Decir(Mensajes.Nota("Están en el servidor", "No se pueden abrir en el Explorador, pero puedes verlas y restaurarlas desde esta pantalla.", $"_versiones/{p.Nombre}")); return; }
        string v = Path.Combine(raiz, "_versiones", p.Nombre);
        if (Directory.Exists(v)) Explorador(v); else Decir(Mensajes.Nota("No hay versiones en el destino", "Aparecen cuando una copia sustituye o borra algo allí."));
    }
    void AbrirFicha(object s, RoutedEventArgs e)
    {
        if (sitio == null) return;
        string f = Path.Combine(sitio.Ruta, Exclusiones.Ficha);
        if (File.Exists(f)) Process.Start(new ProcessStartInfo("notepad.exe") { ArgumentList = { f } }); else Decir(Mensajes.Nota("Este proyecto todavía no tiene copia.md", "Se crea al guardar sus destinos o en la primera copia."));
    }
    static void Explorador(string carpeta) => Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { carpeta } });

    // Espera a que el historial termine de leer los archivos de cada versión.
    async Task Listo()
    {
        for (int i = 0; i < 200 && (PuedesHist.Text == "Buscando…" || copias.Any(c => c.Puede && c.Archivos == null)); i++) await Task.Delay(30);
        await Task.Delay(200);
    }

    // Autoprueba con carpetas temporales: --flujo <resultados> [puerto carpetaSftp], con la contraseña en CI_CLAVE.
    async Task ProbarFlujo(string salida, string? puerto, string? rutaSftp)
    {
        var log = new List<string>();
        try
        {
            string uno = Path.Combine(salida, "docs", "uno", "MiProyecto"), dos = Path.Combine(salida, "docs", "dos", "MiProyecto"), smb = Path.Combine(salida, "destino");
            foreach (var d in new[] { uno, dos }) Directory.CreateDirectory(d);
            File.WriteAllText(Path.Combine(uno, "CHANGELOG.md"), "## [1.0.0] - 2026-12-01\n");
            File.WriteAllText(Path.Combine(uno, "a.txt"), "v1");
            File.WriteAllText(Path.Combine(dos, "b.txt"), "b");
            var p = Anadir(uno)!; var q = Anadir(dos)!;
            log.Add($"nombres: {p.Nombre} | {q.Nombre} | repetido={Anadir(uno) != null}");
            ajustes.Guardar(); Refrescar();
            var v = new DestinosWindow(p, ajustes, conexiones) { Owner = this };
            v.A.Tipo = 1; v.A.Carpeta = Path.Combine(salida, "no-existe"); v.B.Tipo = 1; v.B.Carpeta = @"\\localhost\" + smb.Replace(':', '$'); v.A.Avisar(null); v.B.Avisar(null);
            v.Show(); await v.Probar(v.A); await v.Probar(v.B); await Task.Delay(300);
            log.Add($"probar: {v.A.Resultado} | {v.B.Resultado}"); Foto(Path.Combine(salida, "destinos.png"), v.Raiz);
            log.Add("guardar: " + (v.Aplicar() ?? "bien")); v.Close(); CrearFicha(p);
            await Task.Delay(200); Foto(Path.Combine(salida, "proyectos.png"));
            log.Add($"abre por prioridad 2: {await Abrir(p)} · {DestinoActivo.Text} · {comparacion!.Lineas.Count} archivos");
            await Copiar(); log.Add($"{TituloSync.Text} {EstadoSync.Text}");
            File.WriteAllText(Path.Combine(uno, "CHANGELOG.md"), "## [1.0.1] - 2026-12-02\n"); File.WriteAllText(Path.Combine(smb, "MiProyecto", "CHANGELOG.md"), "## [1.0.0] - 2026-12-01\notra nota\n");
            var cancelada = Abrir(p); while (Vista.Estado.StartsWith("Conectando") && !cancelada.IsCompleted) await Task.Delay(5);
            CancelarComparacion(this, new RoutedEventArgs()); log.Add($"cancelar: abre={await cancelada} · en Elegir proyectos={VistaProj.IsVisible} · activo={NombreActivo.Text}");
            log.Add($"recompara: {await Abrir(p)}"); await Task.Delay(300); log.Add(TextoRec.Text + " " + PistasRec.Text.Replace("\n", " / ")); Foto(Path.Combine(salida, "recomendacion.png"));
            // Volver a comparar.
            File.WriteAllText(Path.Combine(uno, "otro.txt"), "1"); log.Add($"volver a comparar: {await OtraVez()} · {HoraDiff.Text} · en diferencias={VistaDiff.IsVisible}"); await Task.Delay(200); Foto(Path.Combine(salida, "otra-vez.png"));
            log.Add($"sin novedades: {await OtraVez()} · {HoraDiff.Text}"); var f0 = filas.First(f => f.Editable); f0.Accion = 3; int cambiadas = filas.Count(f => f.Cambiada); f0.Accion = (int)Accion.Subir;
            var c0 = comparacion; var otra = OtraVez(); CancelarComparacion(this, new()); log.Add($"cambiadas a mano: {cambiadas} · cancelar: {await otra} · {HoraDiff.Text} · sigue la misma={c0 == comparacion} · en diferencias={VistaDiff.IsVisible}, sincronizar={NavSync.IsEnabled}");
            File.Delete(Path.Combine(uno, "otro.txt")); SenTraer.IsChecked = true; await OtraVez(); log.Add($"conserva el sentido: {comparacion!.Sentido} · {HoraDiff.Text}"); SenAmbos.IsChecked = true;
            string cl = Path.Combine(uno, "CHANGELOG.md"), cr = Path.Combine(smb, "MiProyecto", "CHANGELOG.md");
            SenLlevar.IsChecked = true; string llevar = $"{comparacion!.Sentido}/{comparacion.Lineas.First(x => x.Caso != Caso.Igual).Accion}/{BotonIr.Content}"; SenTraer.IsChecked = true; await Task.Delay(200); Foto(Path.Combine(salida, "sentido.png"));
            await Copiar(); log.Add($"base creada: id={File.Exists(Path.Combine(smb, "_copia-inteligente", "id.txt"))} leeme={File.Exists(Path.Combine(smb, "LEEME-IA.md"))} · llevar={llevar} · {TituloSync.Text} {EstadoSync.Text} · trae el remoto={File.ReadAllText(cl) == File.ReadAllText(cr) && File.ReadAllText(cl).Contains("otra nota")}");
            foreach (var x in new[] { p.Ruta, Path.GetDirectoryName(cr)! }) { string f = Path.Combine(x, "copia.md"); File.WriteAllText(f, File.ReadAllText(f).Replace("permitido: cualquiera", "permitido: solo traer")); }
            File.WriteAllText(Path.Combine(uno, "a.txt"), "v2"); await Abrir(p); await Task.Delay(200); log.Add($"copia.md limita: llevar activo={SenLlevar.IsEnabled} · {TextoLlevar.Text} · {Sincronizador.Cuantos(comparacion!, Sentido.Sincronizar)} que copiar"); Foto(Path.Combine(salida, "limitado.png"));
            NavHist.IsChecked = true; await Listo(); log.Add($"historial: {ComboHist.Text} · {(string)RutaHist.ToolTip == p.Ruta} · {(string)DestinoHist.ToolTip == Path.Combine(p.Destinos[1].Carpeta, "MiProyecto")} · {PuedesHist.Text} · {HistTodo.Content} · {copias[0].Etiqueta} · {copias[^1].Etiqueta}"); Foto(Path.Combine(salida, "historial.png"));
            HistPuede.IsChecked = true; log.Add($"solo lo recuperable: {ListaHist.Items.Count}"); HistTodo.IsChecked = true; string antesR = File.ReadAllText(cl);
            await VerVersion(copias.First(c => c.Puede).Cajas[0].Dato); MarcarRest(this, new RoutedEventArgs()); await Task.Delay(200); Foto(Path.Combine(salida, "restaurar.png"));
            string boton = $"{BotonRest.Content}"; await RestaurarMarcados(); log.Add($"restaurar: {ListaRest.Items.Count} archivo, «{boton}» · cambia={File.ReadAllText(cl) != antesR} · recupera 1.0.1={File.ReadAllText(cl).Contains("1.0.1")} · {EstadoRest.Text} · hay que volver a comparar={!NavSync.IsEnabled}");
            VolverAHistorial(this, new RoutedEventArgs()); await Listo(); log.Add($"tras restaurar: {copias[0].Verbo} · {copias[0].Detalle} · {copias[0].Etiqueta}");
            // Otro proyecto: sin copias, y luego el primero sin estar conectado.
            ComboHist.SelectedItem = q; await Listo(); log.Add($"otro proyecto: {EstadoHist.Text}"); Foto(Path.Combine(salida, "historial-vacio.png"));
            Soltar(); ComboHist.SelectedItem = p; await Listo(); log.Add($"sin conectar: {CajaConectar.IsVisible} · {PuedesHist.Text} · {string.Join(" | ", copias.Select(c => c.Etiqueta))}"); Foto(Path.Combine(salida, "historial-sin-conectar.png"));
            await ConectarHistorial(); await Listo(); log.Add($"conectado: {!CajaConectar.IsVisible} · {PuedesHist.Text}");
            // Opciones.
            NavOpc.IsChecked = true; await Task.Delay(150); log.Add($"opciones: {ComboOpc.Text} · {EstadoOpc.Text} · traer={DirTraer.IsChecked}"); Foto(Path.Combine(salida, "opciones.png"));
            TipoTrabajo.IsChecked = true; ResAqui.IsChecked = true; ConfGana.IsChecked = true; DirAmbos.IsChecked = true; CajaExcluir.Text = "src/malo/"; AnadirExclusion(this, new RoutedEventArgs()); string mala = NotaExcluir.Text; CajaExcluir.Text = "datos/, *.bak"; AnadirExclusion(this, new RoutedEventArgs()); CajaNotas.Text = "Nota de prueba\r\ncon dos líneas";
            CajaHasta.Text = "mañana"; log.Add($"{mala} · fecha mala: guardar={BotonOpcGuardar.IsEnabled} · {NotaHasta.Text}"); CajaHasta.Text = "1/2/2020 10:00"; log.Add($"fecha pasada: guardar={BotonOpcGuardar.IsEnabled} · {NotaHasta.Text}"); CajaHasta.Text = "31/12/2099 21:00";
            await Task.Delay(150); log.Add($"{EstadoOpc.Text} · {NavOpc.Content}"); Foto(Path.Combine(salida, "opciones-cambiadas.png")); RolloOpc.ScrollToEnd(); await Task.Delay(150); Foto(Path.Combine(salida, "opciones-abajo.png"));
            NavHilos.IsChecked = true; NavOpc.IsChecked = true; await Task.Delay(100); log.Add($"al volver sigue: {EstadoOpc.Text}");
            GuardarOpciones(this, new RoutedEventArgs()); var g = Sincronizador.LeerOpciones(uno)!; log.Add($"{EstadoOpc.Text} · {g.Texto.Replace("\n", " ")} · notas={g.Notas.Contains("con dos líneas")} · historial={Sincronizador.Historial(uno).Count}");
            log.Add($"choca: {await Abrir(p)}"); NavOpc.IsChecked = true; await Task.Delay(150); log.Add($"choque: {BotonesChoque.IsVisible}, editable={FormOpc.IsEnabled}"); Foto(Path.Combine(salida, "opciones-choque.png")); await ResolverChoque(true); log.Add($"elegido: {BotonesChoque.IsVisible} · {EstadoOpc.Text}");
            log.Add($"compara con lo nuevo: {await Abrir(p)} · {NombreActivo.Text} · pendiente={comparacion!.FichaPendiente}");
            // El destino sigue diciendo «solo traer»: al sincronizar llega el cambio.
            NavSync.IsChecked = true; await Copiar(); log.Add($"{TituloSync.Text} · en el destino={File.ReadAllText(Path.Combine(smb, "MiProyecto", "copia.md")).Contains("Tipo: trabajo")}");
            File.WriteAllText(Path.Combine(uno, "copia.md"), File.ReadAllText(Path.Combine(uno, "copia.md")).Replace($"Reservado para: {Aqui}", "Reservado para: PORTATIL")); NavOpc.IsChecked = true; await Task.Delay(150); log.Add($"reserva ajena: editable={FormOpc.IsEnabled} · {AvisoOpc.Text[..40]}"); Foto(Path.Combine(salida, "opciones-reservado.png"));
            // Hilos.
            NavHilos.IsChecked = true; await Task.Delay(150); Foto(Path.Combine(salida, "hilos.png")); Buscar(ListaVias, "sftp", 12)!.IsChecked = true; Buscar(ListaVias, "smb", 2)!.IsChecked = true; await Task.Delay(200); Foto(Path.Combine(salida, "hilos-cambiados.png"));
            var aj = Ajustes.Cargar(); log.Add($"hilos: local={aj.HilosDe("local")} smb={aj.HilosDe("smb")} sftp={aj.HilosDe("sftp")} · en uso={usado?.Via}"); UsarRecomendados(this, new RoutedEventArgs()); log.Add($"recomendados: {Ajustes.Cargar().HilosDe("sftp")}, botón={BotonRecomendados.IsEnabled}");
            CambiarTema(this, new RoutedEventArgs()); await Task.Delay(300); Foto(Path.Combine(salida, "hilos-claro.png")); NavHist.IsChecked = true; await Listo(); await Task.Delay(200); Foto(Path.Combine(salida, "historial-claro.png")); CambiarTema(this, new RoutedEventArgs());
            if (puerto != null)
            {
                q.Destinos = [new() { Tipo = "sftp", Servidor = "127.0.0.1", Puerto = int.Parse(puerto), Usuario = "prueba", Carpeta = rutaSftp! }, new()];
                log.Add($"sftp: {await Abrir(q)} · {DestinoActivo.Text}"); await Copiar(); log.Add($"{TituloSync.Text} {EstadoSync.Text}");
                var vq = new DestinosWindow(q, ajustes, conexiones) { Owner = this };
                vq.A.Huella = "SHA256:otra"; vq.Show(); await Task.Delay(200); await vq.Probar(vq.A); await Task.Delay(300);
                log.Add($"huella cambiada: {vq.A.Resultado} · {vq.Aplicar() ?? "bien"} · corregida={q.Destinos[0].Huella != "SHA256:otra"}"); Foto(Path.Combine(salida, "destinos-sftp.png"), vq.Raiz); vq.Close();
                string json = File.ReadAllText(Path.Combine(Ajustes.Carpeta, "ajustes.json")), clave = Environment.GetEnvironmentVariable("CI_CLAVE")!;
                log.Add($"huella guardada={q.Destinos[0].Huella != null}, cifrada={q.Destinos[0].Boveda.Length > 0 && Ajustes.Descifrar(q.Destinos[0].Boveda) == clave}, en claro={json.Contains(clave)}");
                log.Add($"se recuperan: {Ajustes.Cargar().Proyectos.Count} proyectos, segundo por {Ajustes.Cargar().Proyectos[1].Destinos[0].Nombre}");
            }
            await ProbarTodos(salida, p, q, log);
            log.Add(Memoria());
        }
        catch (Exception ex) { log.Add("FALLO " + ex); }
        File.WriteAllLines(Path.Combine(salida, "flujo.txt"), log);
        Close();
    }
}
