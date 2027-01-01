using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace CopiaInteligente;

public record PegaVista(Pega Pega) { public string Nombre => Pega.Nombre; public string Motivo => ": " + Pega.Motivo; public string Boton => Pega.Destinos ? "Destinos…" : "Revisar"; public Visibility Ver => Pega.Ruta.Length > 0 ? Visibility.Visible : Visibility.Collapsed; }

public record ProgVista(Programada P, string Nombre, Ejecucion? U, bool Copiando)
{
    static Visibility Ver(bool si) => si ? Visibility.Visible : Visibility.Collapsed;
    public string Cuando => P.Horario.Texto;
    public bool Activa => P.Activa;
    public string Proxima => !P.Activa ? "En pausa" : P.Horario.Cada == Cada.Sesion ? "Al iniciar sesión" : P.Proxima is { } d ? Programacion.Cuando(d) : "—";
    public string Ultima => Copiando ? "Ahora" : U == null ? "Todavía ninguna" : Programacion.Cuando(U.Fecha);
    public string Resultado => Copiando ? "Copiando…" : U?.Texto ?? "—";
    public Tono Tono => Copiando ? Tono.Azul : U == null ? Tono.Neutro : U.Bien ? Tono.Verde : Tono.Ambar;
    public List<PegaVista> Pegas => Copiando || U == null ? [] : [.. U.Pegas.Select(x => new PegaVista(x))];
    public Visibility VerPerdida => Ver(P.Perdida);
    public bool Libre => !Copiando && !P.Perdida;
    public string Lectura => $"Activa: {Nombre}";
}
public record EjecucionVista(Ejecucion E)
{
    public string Cuando => Programacion.Cuando(E.Fecha);
    public string Nombre => E.Ruta == null ? "Todos" : E.Nombre;
    public string Texto => E.Texto;
    public string Etiqueta => E.Bien ? "Bien" : "Revisar";
    public Tono Tono => E.Bien ? Tono.Verde : Tono.Ambar;
}

public partial class MainWindow
{
    List<Programada> programadas = [];

    void PintarProgramadas()
    {
        string? mal = null;
        try { programadas = Programacion.Lista(); } catch (IOException ex) { (programadas, mal) = ([], ex.Message); }
        var ultimas = Programacion.Ultimas();
        string? marcha = Programacion.EnMarcha();
        ListaProg.ItemsSource = programadas.Select(p => new ProgVista(p, Programacion.Nombre(ajustes, p.Ruta), ultimas.FirstOrDefault(u => Programacion.Igual(u.Ruta, p.Ruta)), marcha != null && Programacion.Igual(marcha, p.Ruta ?? ""))).ToList();
        ListaEjec.ItemsSource = ultimas.Take(12).Select(u => new EjecucionVista(u)).ToList();
        static Visibility Ver(bool si) => si ? Visibility.Visible : Visibility.Collapsed;
        BotonProgramar.Visibility = Ver(programadas.Count > 0);
        SinProg.Visibility = Ver(programadas.Count == 0);
        bool hay = ajustes.Proyectos.Count > 0;
        SinProgTitulo.Text = mal != null ? "No se pueden ver las copias programadas" : "No hay ninguna copia programada";
        SinProgTexto.Text = mal ?? (hay ? "Elige cada cuánto copiar y Windows lo hará aunque esta ventana esté cerrada." : "Primero añade un proyecto o una carpeta.");
        SinProgBoton.Visibility = Ver(mal == null && hay);
        TituloEjec.Visibility = CajaEjec.Visibility = Ver(ultimas.Count > 0);
        MarcarProgramadas(ultimas);
    }

    // En el menú, si lo último de algo programado salió mal.
    void MarcarProgramadas(List<Ejecucion>? ultimas = null)
    {
        ultimas ??= Programacion.Ultimas();
        bool mal = ultimas.GroupBy(x => x.Ruta?.ToLowerInvariant() ?? "").Any(g => !g.First().Bien && (programadas.Count == 0 || programadas.Any(p => Programacion.Igual(p.Ruta ?? "", g.Key))));
        NavProg.Content = mal ? "Copias programadas  ·  revisar" : "Copias programadas";
    }

    void CambiaProgramadas() { if (NavProg.IsChecked == true) PintarProgramadas(); else MarcarProgramadas(); }

    void Programar(object s, RoutedEventArgs e) => Programar(null);
    void CambiarProg(object s, RoutedEventArgs e) => Programar(Prog(s).P);
    static ProgVista Prog(object s) => (ProgVista)((FrameworkElement)s).DataContext;

    void Programar(Programada? p)
    {
        var v = new ProgramarWindow(ajustes, programadas, p) { Owner = this };
        Raiz.Opacity = 0.45;
        bool si;
        try { si = v.ShowDialog() == true; } finally { Raiz.Opacity = 1; }
        if (si) GuardarProg(p, v.Ruta, v.Horario!);
    }

    void GuardarProg(Programada? p, string? ruta, Horario h) => HacerProg(() =>
    {
        Programacion.Guardar(ajustes, ruta, h, p?.Activa ?? true);
        if (p != null && !Programacion.Igual(p.Ruta, ruta)) Programacion.Quitar(p);   // se ha cambiado qué copia
    });

    void HacerProg(Action que)
    {
        try { que(); } catch (IOException ex) { Decir(Mensajes.Problema("No se ha podido cambiar", "Puedes seguir copiando a mano con «Sincronizar todos…».", ex.Message)); }
        PintarProgramadas();
    }

    void ActivarProg(object s, RoutedEventArgs e) { var v = Prog(s); bool si = ((CheckBox)s).IsChecked == true; HacerProg(() => Programacion.Activar(v.P, si)); }
    void EjecutarProg(object s, RoutedEventArgs e) { var v = Prog(s); HacerProg(() => { try { Programacion.Lanzar(v.P.Ruta); } catch (System.ComponentModel.Win32Exception ex) { throw new IOException(ex.Message); } }); }
    void QuitarProg(object s, RoutedEventArgs e) { var v = Prog(s); if (Preguntar(Mensajes.QuitarProg(v.Nombre, v.Cuando))) HacerProg(() => Programacion.Quitar(v.P)); }

    async void ArreglarPega(object s, RoutedEventArgs e)
    {
        var x = ((PegaVista)((FrameworkElement)s).DataContext).Pega;
        if (copia != null || comparando != null || todos != null) return;
        if (Programacion.Busca(ajustes, x.Ruta) is not { } p) { Decir(Mensajes.Nota("Ya no está en la lista", $"«{x.Nombre}» no está en «Proyectos y carpetas».")); return; }
        if (x.Destinos) EditarDestinos(p); else await Abrir(p);
    }

    // Autoprueba: --programadas <resultados>. Crea tareas de Windows para esta copia del programa y las quita al acabar.
    async Task ProbarProgramadas(string salida)
    {
        var log = new List<string>();
        void Di(string que, bool bien) => log.Add($"{(bien ? "BIEN" : "FALLO")} {que}");
        try
        {
            string docs = Path.Combine(salida, "docs"), destino = Path.Combine(salida, "destino"), uno = Path.Combine(docs, "Proyecto web"), dos = Path.Combine(docs, "Año nuevo"), d2 = Path.Combine(destino, "Año nuevo");
            void Pon(string f, string t) { Directory.CreateDirectory(Path.GetDirectoryName(f)!); File.WriteAllText(f, t); }
            async Task Ver(string n) { await Task.Delay(300); Foto(Path.Combine(salida, n + ".png")); }
            Directory.CreateDirectory(destino); Pon(Path.Combine(uno, "a.txt"), "uno"); Pon(Path.Combine(dos, "b.txt"), "uno");
            NavProg.IsChecked = true; Di("sin proyectos no ofrece programar", SinProgBoton.Visibility != Visibility.Visible);
            foreach (var r in new[] { uno, dos }) { var p = AnadirComo(r, false, [])!; p.Destinos = [new() { Tipo = "carpeta", Carpeta = destino }, new()]; CrearFicha(p); }
            ajustes.Proyectos.Add(new() { Nombre = "App de pedidos", Ruta = Path.Combine(docs, "pedidos"), Destinos = [new() { Tipo = "sftp", Servidor = "nas.ejemplo", Usuario = "yo", Carpeta = "/x" }, new()] });
            ajustes.Guardar(); Refrescar(); PintarProgramadas(); await Ver("1-vacio");
            async Task<ProgramarWindow> Dialogo(string n, Programada? p, Action<ProgramarWindow>? toca = null) { var v = new ProgramarWindow(ajustes, programadas, p) { Owner = this }; v.Show(); toca?.Invoke(v); await Task.Delay(250); Foto(Path.Combine(salida, n + ".png"), v.Cuerpo); v.Close(); return v; }
            var v = await Dialogo("2-programar", null); Di("propone todos a las 20:00", v.Ruta == null && v.Horario == new Horario(Cada.Dia, new(20, 0)));
            v = await Dialogo("2b-hora-mala", null, x => x.Hora.Text = "25:00"); Di("una hora mala no se guarda", !v.Si.IsEnabled);
            GuardarProg(null, null, new(Cada.Dia, new(20, 0))); Di("crea todos", programadas is [{ Ruta: null, Activa: true, Perdida: false, Proxima: not null }]);
            v = await Dialogo("3-uno", null, x => { x.CadaHoras.IsChecked = true; }); Di("con todos ya programado propone uno", v.Ruta == uno && v.Horario == new Horario(Cada.Horas, Horas: 2));
            GuardarProg(null, dos, v.Horario!); Di("ruta con acentos y espacios", programadas.Count == 2 && programadas[1].Ruta == dos && programadas[1].Horario.Horas == 2);
            v = await Dialogo("4-sustituye", null, x => { x.Uno.IsChecked = true; x.Cual.SelectedIndex = 1; x.Sesion.IsChecked = true; }); GuardarProg(null, v.Ruta, v.Horario!); Di("sustituye, no duplica", programadas.Count == 2 && programadas[1].Horario.Cada == Cada.Sesion);
            HacerProg(() => Programacion.Activar(programadas[1], false)); Di("pausa", !programadas[1].Activa);
            GuardarProg(programadas[1], dos, new(Cada.Horas, Horas: 3)); Di("al cambiar sigue en pausa", !programadas[1].Activa && programadas[1].Horario.Horas == 3);
            GuardarProg(programadas[1], uno, programadas[1].Horario); Di("cambia de proyecto", programadas.Count == 2 && programadas[1].Ruta == uno); await Ver("5-lista");
            ajustes.Proyectos.RemoveAll(p => p.Nombre == "App de pedidos"); ajustes.Guardar();
            var e = await Programacion.Ejecutar(null, TimeSpan.Zero); Di("copia: " + e.Texto, e.Bien && File.Exists(Path.Combine(d2, "b.txt")));
            e = await Programacion.Ejecutar(uno, TimeSpan.Zero); Di("al día: " + e.Texto, e.Bien);
            Pon(Path.Combine(dos, "b.txt"), "aquí"); Pon(Path.Combine(d2, "b.txt"), "allí!!"); File.SetLastWriteTime(Path.Combine(d2, "b.txt"), DateTime.Now.AddMinutes(1));
            e = await Programacion.Ejecutar(null, TimeSpan.Zero); Di("conflicto: " + e.Texto, !e.Bien && e.Avisada && File.ReadAllText(Path.Combine(dos, "b.txt")) == "aquí" && File.ReadAllText(Path.Combine(d2, "b.txt")) == "allí!!");
            log.Add("aviso: " + string.Join(" / ", Notificacion.Texto(e).Titulo, Notificacion.Texto(e).Texto));
            e = await Programacion.Ejecutar(null, TimeSpan.Zero); Di("el mismo problema no avisa otra vez", !e.Bien && !e.Avisada);
            await Task.Delay(400); Di("lo marca en el menú", ((string)NavProg.Content).Contains("revisar")); await Ver("6-revisar");
            CambiarTema(this, new()); await Ver("7-claro"); CambiarTema(this, new());
            QuitarProyecto(new FrameworkElement { DataContext = new ProyectoVista(Programacion.Busca(ajustes, uno)!, null, true) }, new()); PintarProgramadas(); Di("quitar el proyecto quita su copia", programadas is [{ Ruta: null }]);
            await Abrir(Programacion.Busca(ajustes, dos)!); Di("revisar abre las diferencias", NavDiff.IsChecked == true);
        }
        catch (Exception ex) { log.Add("FALLO " + ex); }
        try { foreach (var p in Programacion.Lista().Where(p => !p.Perdida)) Programacion.Quitar(p); Di("no quedan tareas", Programacion.Lista().All(p => p.Perdida)); } catch (IOException ex) { log.Add("FALLO " + ex.Message); }
        File.WriteAllLines(Path.Combine(salida, "programadas.txt"), log);
        Close();
    }
}
