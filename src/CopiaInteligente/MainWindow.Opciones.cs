using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using CopiaInteligente.Motor;

namespace CopiaInteligente;

public record EquipoFila(string Nombre, int Puesto, int Total)
{
    public string Texto => $"{Puesto + 1}. {Nombre}" + (Nombre.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase) ? " (este equipo)" : "");
    public bool PuedeSubir => Puesto > 0;
    public bool PuedeBajar => Puesto < Total - 1;
    public string Subir => "Subir " + Nombre;
    public string Bajar => "Bajar " + Nombre;
    public string Quitar => "Quitar " + Nombre;
}
public record Sugerencia(string Patron, string Texto);
public record LineaPrevia(string Texto, Brush Fondo);

// Opciones de un proyecto o de una carpeta normal: la parte editable de copia.md.
public partial class MainWindow
{
    const string FormatoHasta = "dd/MM/yyyy HH:mm";
    Configuracion? leida;      // lo que hay en copia.md; nulo si no se puede editar
    Opciones op = new Configuracion().Opciones;
    bool pintandoOpc, recienGuardado;
    string? falloHasta;
    string? choque;            // opciones del destino, si son distintas y se cambiaron en los dos lados

    static string Aqui => Environment.MachineName;
    string NotasEscritas => CajaNotas.Text.ReplaceLineEndings("\n").Trim();
    bool OpcionesSinGuardar => leida != null && (leida.Con(op) != leida.Texto || NotasEscritas != leida.Notas || falloHasta != null);
    Sincronizador SoloAqui(ProyectoCfg p) => new(p.Nombre, p.Ruta, new Carpeta(p.Ruta, ""), DatosDe(p), Exclusiones.Iniciales);

    void CargarOpciones()
    {
        leida = null;
        falloHasta = null;
        recienGuardado = false;
        string? aviso = null;
        bool libre = true, choca = false;
        if (sitio is not { } p) aviso = "Elige un proyecto.";
        else if (!Directory.Exists(p.Ruta)) aviso = $"No existe la carpeta {p.Ruta}";
        else
            try
            {
                leida = Sincronizador.LeerOpciones(p.Ruta);
                if (leida == null) aviso = "Este proyecto tiene un copia.md que no es del programa. No se toca, así que aquí no se puede editar.";
                // También vale la reserva que se vio en el destino al comparar, aunque aquí no haya llegado.
                else if ((leida.ReservadoPorOtro(Aqui) ?? (EsActivo(p) ? comparacion?.Reservado : null)) is { } dueno)
                {
                    libre = false;
                    aviso = $"Lo tiene reservado {dueno}{(leida.ReservaHasta is { } h ? $" hasta el {h:dd/MM} a las {h:HH:mm}" : "")}. Puedes traer cambios, pero no llevarlos, y estas opciones no se pueden cambiar. La reserva la quita {dueno} o su hora de fin. Las notas sí puedes escribirlas.";
                }
                else if (EsActivo(p) && choque != null)
                {
                    (choca, libre) = (true, false);
                    var aqui = leida.Texto.Split('\n').Select(l => l.Trim()).ToHashSet();
                    var alli = choque.Split('\n').Select(l => l.Trim()).ToList();
                    static string Lista(IEnumerable<string> l) => string.Join("\n", l.Where(x => x.Length > 0).Select(x => "   " + x.TrimStart('-', ' ')).DefaultIfEmpty("   (sin esas líneas)"));
                    aviso = $"Estas opciones se cambiaron aquí y también en el destino. Elige cuáles valen.\n\nEn este equipo\n{Lista(aqui.Where(l => !alli.Contains(l)))}\n\nEn el destino\n{Lista(alli.Where(l => !aqui.Contains(l)))}";
                }
                else if (leida.Avisos.Count > 0) aviso = string.Join("\n", leida.Avisos);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { aviso = "No se ha podido leer copia.md: " + ex.Message; }
        op = (leida ?? new Configuracion()).Opciones;
        AvisoOpc.Text = aviso ?? "";
        CajaAvisoOpc.Visibility = aviso == null ? Visibility.Collapsed : Visibility.Visible;
        BotonesChoque.Visibility = choca ? Visibility.Visible : Visibility.Collapsed;
        FormOpc.IsEnabled = leida != null && libre;
        RolloOpc.Visibility = leida != null && !choca ? Visibility.Visible : Visibility.Collapsed;
        RolloOpc.ScrollToTop();
        CajaNotas.IsEnabled = leida != null;
        pintandoOpc = true;
        CajaNotas.Text = leida?.Notas ?? "";
        CajaExcluir.Text = "";
        pintandoOpc = false;
        PintarOpciones(true);
    }

    void PintarOpciones(bool hasta = false)
    {
        pintandoOpc = true;
        static Visibility Ver(bool si) => si ? Visibility.Visible : Visibility.Collapsed;
        (op.Carpeta ? ClaseCarpeta : ClaseProyecto).IsChecked = true;
        (op.PorContenido ? CompContenido : CompFecha).IsChecked = true;
        CajaContenido.Visibility = Ver(op.PorContenido);
        // Una carpeta normal no tiene lo propio de un proyecto. Las notas que ya hubiera se siguen viendo.
        PanelTipo.Visibility = PanelReserva.Visibility = Ver(!op.Carpeta);
        PanelNotas.Visibility = Ver(!op.Carpeta || leida?.Notas.Length > 0);
        CajaClase.Visibility = Ver(leida != null && leida.Carpeta != op.Carpeta);
        AvisoClase.Text = op.Carpeta ? "Ahora se copiará todo. La próxima comparación puede enseñar muchos archivos nuevos: node_modules, .git, .env y similares. Antes de copiar podrás revisarlos."
            : "Dejarán de copiarse lo regenerable, los temporales y las claves: node_modules, .git, .env y similares. Lo que ya esté en el destino no se borra.";
        PreguntaExcluir.Text = op.Carpeta ? "¿Qué no quieres copiar?" : "¿Qué más no quieres copiar?";
        SubExcluir.Text = op.Carpeta ? "Si no pones nada, se copia todo." : "Además de lo que nunca se copia en un proyecto: .git, node_modules, .env, claves privadas…";
        (op.Tipo switch { "trabajo" => TipoTrabajo, "personal" => TipoPersonal, _ => TipoNada }).IsChecked = true;
        bool mia = Aqui.Equals(op.Reserva, StringComparison.OrdinalIgnoreCase);
        (mia ? ResAqui : ResNadie).IsChecked = true;
        PanelHasta.Visibility = mia ? Visibility.Visible : Visibility.Collapsed;
        BotonHoy.Visibility = DateTime.Now < DateTime.Today.AddHours(20) ? Visibility.Visible : Visibility.Collapsed;
        if (hasta) CajaHasta.Text = op.ReservaHasta?.ToString(FormatoHasta, CultureInfo.InvariantCulture) ?? "";
        (op.Sentido switch { Sentido.Traer => DirTraer, Sentido.Llevar => DirLlevar, _ => DirAmbos }).IsChecked = true;
        (op.GanaPrioridad ? ConfGana : ConfAmbos).IsChecked = true;
        PanelEquipos.Visibility = op.GanaPrioridad ? Visibility.Visible : Visibility.Collapsed;
        ListaEquipos.ItemsSource = op.Equipos.Select((e, i) => new EquipoFila(e, i, op.Equipos.Count)).ToList();
        EquiposQueFaltan.ItemsSource = op.GanaPrioridad ? EquiposVistos().Where(e => !op.Equipos.Contains(e, StringComparer.OrdinalIgnoreCase)).ToList() : null;
        ListaExcluir.ItemsSource = op.Excluir.ToList();
        ListaSugerencias.ItemsSource = (op.Carpeta ? [new("*.tmp", "+ Temporales (*.tmp)"), new("Thumbs.db", "+ Miniaturas (Thumbs.db)"), new("*.kdbx", "+ Claves de KeePass (*.kdbx)"), new(".env", "+ Claves (.env)")] : new Sugerencia[] { new("dist/", "+ Compilados (dist/)"), new("*.log", "+ Registros (*.log)"), new("logs/", "+ Carpeta logs/"), new("*.zip", "+ Comprimidos (*.zip)") }).Where(x => !op.Excluir.Contains(x.Patron, StringComparer.OrdinalIgnoreCase)).ToList();
        NotaExcluir.Text = "Una carpeta acaba en /, por ejemplo datos/. Un tipo de archivo, *.bak";
        pintandoOpc = false;
        PintarEstadoOpc();
    }

    // Este equipo y los que aparecen en el historial.
    IEnumerable<string> EquiposVistos() => (sitio == null ? [] : Sincronizador.Historial(sitio.Ruta).Select(c => c[1])).Prepend(Aqui).Distinct(StringComparer.OrdinalIgnoreCase);

    void PintarEstadoOpc()
    {
        bool mia = PanelHasta.Visibility == Visibility.Visible && !op.Carpeta, tarde = mia && op.ReservaHasta <= DateTime.Now && op.ReservaHasta != leida?.ReservaHasta;
        NotaHasta.Text = falloHasta ?? (op.ReservaHasta <= DateTime.Now ? "Esa hora ya ha pasado: la reserva no tiene efecto." : op.ReservaHasta != null ? "Después, cualquier equipo podrá volver a llevar cambios." : "Seguirá reservado hasta que lo quites aquí y sincronices.");
        int n = 0;
        var previa = new List<LineaPrevia>();
        if (leida != null)
        {
            var antes = leida.Texto.Split('\n').ToHashSet();
            foreach (var l in leida.Con(op).Split('\n').Where(l => l.Trim().Length > 0)) { bool nueva = !antes.Contains(l); if (nueva) n++; previa.Add(new(l, nueva ? Tono.Verde.Fondo : Brushes.Transparent)); }
            bool notas = NotasEscritas != leida.Notas;
            if (notas) n++;
            if (PanelNotas.Visibility == Visibility.Visible) previa.Add(new("## Notas", Brushes.Transparent));
            if (PanelNotas.Visibility == Visibility.Visible) previa.Add(new(NotasEscritas.Length == 0 ? "(vacías)" : NotasEscritas, notas ? Tono.Verde.Fondo : Brushes.Transparent));
        }
        PreviaOpc.ItemsSource = previa;
        bool hay = OpcionesSinGuardar;
        EstadoOpc.Text = leida == null ? "" : hay ? (n <= 1 ? "1 cambio sin guardar" : $"{n} cambios sin guardar") : recienGuardado ? "Listo en este equipo. Compara y sincroniza para que llegue a los demás." : "Sin cambios";
        BotonOpcGuardar.IsEnabled = hay && falloHasta == null && !tarde;
        BotonOpcDescartar.IsEnabled = hay;
        BotonOpcComparar.Visibility = recienGuardado && !hay ? Visibility.Visible : Visibility.Collapsed;
        NavOpc.Content = hay ? "Opciones · sin guardar" : "Opciones";
    }

    void Elegir(Opciones nuevas, bool hasta = false) { op = nuevas; recienGuardado = false; PintarOpciones(hasta); }

    void CambiarOpcion(object s, RoutedEventArgs e)
    {
        if (pintandoOpc || leida == null) return;
        if (s == ClaseProyecto || s == ClaseCarpeta) { falloHasta = null; Elegir(op with { Carpeta = s == ClaseCarpeta }, true); }
        else if (s == CompFecha || s == CompContenido) Elegir(op with { PorContenido = s == CompContenido });
        else if (s == TipoTrabajo) Elegir(op with { Tipo = "trabajo" });
        else if (s == TipoPersonal) Elegir(op with { Tipo = "personal" });
        else if (s == TipoNada) Elegir(op with { Tipo = null });
        else if (s == ResNadie) { falloHasta = null; Elegir(op with { Reserva = null, ReservaHasta = null }, true); }
        // Con hora de fin de serie: una reserva olvidada deja a los demás equipos sin poder llevar cambios.
        else if (s == ResAqui) { falloHasta = null; Elegir(op with { Reserva = Aqui, ReservaHasta = Hasta(DateTime.Now < DateTime.Today.AddHours(20) ? "hoy" : "man") }, true); }
        else if (s == DirAmbos) Elegir(op with { Sentido = Sentido.Sincronizar });
        else if (s == DirTraer) Elegir(op with { Sentido = Sentido.Traer });
        else if (s == DirLlevar) Elegir(op with { Sentido = Sentido.Llevar });
        else if (s == ConfAmbos) Elegir(op with { GanaPrioridad = false });
        else if (s == ConfGana) Elegir(op with { GanaPrioridad = true, Equipos = op.Equipos.Count > 0 ? op.Equipos : [.. EquiposVistos()] });
    }

    static DateTime? Hasta(string cual)
    {
        var ya = DateTime.Now;
        return cual switch { "2" => new DateTime(ya.Year, ya.Month, ya.Day, ya.Hour, ya.Minute, 0).AddHours(2), "hoy" => DateTime.Today.AddHours(21), "man" => DateTime.Today.AddDays(1).AddHours(21), _ => null };
    }
    void PonerHasta(object s, RoutedEventArgs e) { falloHasta = null; Elegir(op with { ReservaHasta = Hasta((string)((Button)s).Tag) }, true); }

    void EscribirHasta(object s, TextChangedEventArgs e)
    {
        if (pintandoOpc || leida == null) return;
        string t = CajaHasta.Text.Trim();
        bool bien = DateTime.TryParseExact(t, ["d/M/yyyy H:mm", "d/M/yyyy"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var d);
        falloHasta = t.Length == 0 || bien ? null : "No se entiende. Escribe día/mes/año y hora, por ejemplo 31/12/2027 21:00.";
        // Un día sin hora vale hasta que acaba, igual que en copia.md.
        if (falloHasta == null) op = op with { ReservaHasta = t.Length == 0 ? null : t.Contains(' ') ? d : d.AddHours(23).AddMinutes(59) };
        recienGuardado = false;
        PintarEstadoOpc();
    }

    void EscribirNotas(object s, TextChangedEventArgs e) { if (pintandoOpc || leida == null) return; recienGuardado = false; PintarEstadoOpc(); }

    void MoverEquipo(object s, int pasos)
    {
        var f = (EquipoFila)((FrameworkElement)s).DataContext;
        var l = op.Equipos.ToList();
        (l[f.Puesto], l[f.Puesto + pasos]) = (l[f.Puesto + pasos], l[f.Puesto]);
        Elegir(op with { Equipos = l });
    }
    void SubirEquipo(object s, RoutedEventArgs e) => MoverEquipo(s, -1);
    void BajarEquipo(object s, RoutedEventArgs e) => MoverEquipo(s, 1);
    void QuitarEquipo(object s, RoutedEventArgs e) { int i = ((EquipoFila)((FrameworkElement)s).DataContext).Puesto; Elegir(op with { Equipos = [.. op.Equipos.Where((_, j) => j != i)] }); }
    void AnadirEquipo(object s, RoutedEventArgs e) => Elegir(op with { Equipos = [.. op.Equipos, (string)((Button)s).Tag] });

    void QuitarExclusion(object s, RoutedEventArgs e) { var x = (string)((Button)s).Tag; Elegir(op with { Excluir = [.. op.Excluir.Where(y => y != x)] }); }
    void AnadirSugerencia(object s, RoutedEventArgs e) => Elegir(op with { Excluir = [.. op.Excluir, (string)((Button)s).Tag] });
    void TeclaExcluir(object s, KeyEventArgs e) { if (e.Key == Key.Enter) AnadirExclusion(s, e); }
    void AnadirExclusion(object s, RoutedEventArgs e)
    {
        var nuevas = CajaExcluir.Text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(x => x.EndsWith('\\') ? x[..^1] + "/" : x).ToList();
        if (nuevas.Count == 0) return;
        // El motor compara nombres sueltos, no rutas; y «*» dejaría el proyecto sin copiar.
        if (nuevas.FirstOrDefault(x => !Exclusiones.Vale(x)) is { } mala) { NotaExcluir.Text = $"«{mala}» no vale: escribe solo un nombre, como datos/ o *.bak"; return; }
        Elegir(op with { Excluir = [.. op.Excluir.Union(nuevas, StringComparer.OrdinalIgnoreCase)] });
        CajaExcluir.Text = "";
    }

    async void UsarLasDeAqui(object s, RoutedEventArgs e) => await ResolverChoque(true);
    async void UsarLasDelDestino(object s, RoutedEventArgs e) => await ResolverChoque(false);
    async Task ResolverChoque(bool aqui)
    {
        if (activo is not { } motor || copia != null || comparando != null) return;
        CajaAvisoOpc.IsEnabled = false;
        Navegacion(false);
        string? error = null;
        try { await Task.Run(() => motor.ResolverOpciones(aqui)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { error = ex.Message; }
        Navegacion(true);
        CajaAvisoOpc.IsEnabled = true;
        if (error != null) { Decir(Mensajes.Problema("No se ha podido elegir", error)); return; }
        choque = null;
        YaNoVale();
        CargarOpciones();
        recienGuardado = true;
        PintarEstadoOpc();
    }

    void DescartarOpciones(object s, RoutedEventArgs e) => CargarOpciones();

    void GuardarOpciones(object s, RoutedEventArgs e)
    {
        if (leida == null || sitio is not { } p || copia != null || comparando != null) return;
        try { SoloAqui(p).GuardarOpciones(leida, op, NotasEscritas); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Decir(Mensajes.Problema("No se ha guardado", ex.Message + " Pulsa «Descartar» para ver lo que hay ahora.")); return; }
        if (EsActivo(p)) YaNoVale();
        CargarOpciones();
        recienGuardado = true;
        PintarEstadoOpc();
    }
}
