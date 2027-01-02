using CopiaInteligente.Motor;

namespace CopiaInteligente;

public enum Situacion { Conflictos, Cambios, SinConexion, SinDestinos, AlDia }

// Cómo está un proyecto, sin guardar la comparación entera.
public record Resumen(Situacion Situacion, int Aqui = 0, int Destino = 0, int Conflictos = 0, int Borrados = 0, int SinLeer = 0, string? Reservado = null, string? Motivo = null)
{
    public int Archivos { get; init; }
    // Lo que se copiaría sin tocar conflictos ni borrados, respetando la reserva y el sentido de copia.md.
    public int Llevar { get; init; }
    public int Traer { get; init; }
    public long Bytes { get; init; }
    public bool OpcionesChocan { get; init; }
    public bool FaltaFicha { get; init; }

    static bool Limpia(Linea x) => x.Caso is Caso.NuevoAqui or Caso.SoloAqui or Caso.NuevoRemoto or Caso.SoloRemoto;
    public static Resumen De(Comparacion c)
    {
        int N(params Caso[] casos) => c.Lineas.Count(x => casos.Contains(x.Caso));
        int conflictos = N(Caso.Conflicto);
        bool igual = c.Lineas.All(x => x.Caso == Caso.Igual);
        return new(conflictos > 0 || c.ConfigEnConflicto ? Situacion.Conflictos : igual && !c.FichaPendiente ? Situacion.AlDia : Situacion.Cambios,
            N(Caso.NuevoAqui, Caso.SoloAqui), N(Caso.NuevoRemoto, Caso.SoloRemoto), conflictos, N(Caso.BorradoAqui, Caso.BorradoRemoto), c.Ilegibles, c.Reservado,
            c.ConfigEnConflicto ? "las opciones son distintas en los dos lados" : igual && c.FichaPendiente ? "Archivos iguales. Falta igualar copia.md" : null)
        {
            Archivos = c.Lineas.Count, OpcionesChocan = c.ConfigEnConflicto, FaltaFicha = c.FichaPendiente,
            Llevar = c.Lineas.Count(x => Limpia(x) && x.Accion == Accion.Subir), Traer = c.Lineas.Count(x => Limpia(x) && x.Accion == Accion.Bajar), Bytes = c.Lineas.Where(Limpia).Sum(x => x.Tamano),
        };
    }

    // No se ha podido copiar al intentarlo.
    public static Resumen Falla(string motivo) => new(Situacion.SinConexion, Motivo: motivo) { Fallo = true };
    public bool Fallo { get; init; }

    // Cómo queda tras copiar bien ese plan: solo lo que no se ha tocado.
    public static Resumen Tras(Comparacion c)
    {
        int N(params Caso[] casos) => c.Lineas.Count(x => x.Accion == Accion.NoTocar && casos.Contains(x.Caso));
        int aqui = N(Caso.NuevoAqui, Caso.SoloAqui), destino = N(Caso.NuevoRemoto, Caso.SoloRemoto), conflictos = N(Caso.Conflicto), borrados = N(Caso.BorradoAqui, Caso.BorradoRemoto);
        return new(conflictos > 0 ? Situacion.Conflictos : aqui + destino + borrados + c.Ilegibles > 0 ? Situacion.Cambios : Situacion.AlDia, aqui, destino, conflictos, borrados, c.Ilegibles, c.Reservado) { Archivos = c.Lineas.Count };
    }

    public string Titulo => Fallo ? "Sin copiar" : Situacion switch { Situacion.Conflictos => "Con conflictos", Situacion.Cambios => "Con cambios", Situacion.SinConexion => "Sin conexión", Situacion.AlDia => "Al día", _ => "Falta el destino" };
    public string Texto
    {
        get
        {
            if (Situacion == Situacion.AlDia) return "Al día: los dos lados son iguales";
            if (Situacion == Situacion.SinDestinos) return "No se compara: le faltan los destinos";
            static string N(int n, string uno, string varios) => n == 0 ? "" : n == 1 ? "1 " + uno : $"{n:N0} {varios}";
            return string.Join(" · ", new[] { N(Aqui, "más reciente aquí", "más recientes aquí"), N(Destino, "más reciente en el destino", "más recientes en el destino"), N(Conflictos, "conflicto", "conflictos"),
                N(Borrados, "borrado en un lado", "borrados en un lado"), N(SinLeer, "sin poder leer", "sin poder leer"), Motivo ?? "", Reservado == null ? "" : "reservado para " + Reservado }.Where(x => x.Length > 0));
        }
    }
}

// Qué haría «Sincronizar todos» con un proyecto. «No» es el motivo por el que no se toca.
public record PlanProyecto(ProyectoCfg Proyecto, string? No, int Llevar, int Traer, long Bytes, int Conflictos, string? Reservado)
{
    // Lo que otro tiene que revisar o arreglar, no lo que ya está bien.
    public bool Pendiente { get; init; }
    public static PlanProyecto De(ProyectoCfg p, Resumen? r, bool copiarLoDemas)
    {
        static string N(int n, string uno, string varios) => n == 1 ? "1 " + uno : $"{n:N0} {varios}";
        bool hay = r != null && (r.Llevar + r.Traer > 0 || r.FaltaFicha);
        var (no, pendiente) = !p.Listo ? ("Falta el destino", true) : r == null ? ("Sin comparar", true) : r.Situacion switch
        {
            Situacion.SinConexion => (r.Fallo ? r.Motivo : "Sin conexión: " + r.Motivo, true),
            Situacion.SinDestinos => ("Falta el destino", true),
            Situacion.AlDia => ("Ya está al día", false),
            _ when r.OpcionesChocan => ("Sus opciones son distintas en los dos lados: elige cuáles valen", true),
            _ when r.SinLeer > 0 => ($"{N(r.SinLeer, "archivo no se puede", "archivos no se pueden")} leer: revísalo antes", true),
            _ when r.Conflictos > 0 && !copiarLoDemas => ($"{N(r.Conflictos, "conflicto", "conflictos")}: revísalo antes", true),
            _ when hay => ((string?)null, r.Conflictos + r.Borrados > 0),
            _ when r.Conflictos > 0 => ("Solo tiene conflictos", true),
            _ when r.Borrados > 0 => ($"{N(r.Borrados, "borrado", "borrados")} sin propagar: decídelo tú", true),
            _ => (r.Reservado != null ? "Reservado para " + r.Reservado : "copia.md no permite copiarlo", false),
        };
        return new(p, no, r?.Llevar ?? 0, r?.Traer ?? 0, r?.Bytes ?? 0, r?.Conflictos ?? 0, r?.Reservado) { Pendiente = pendiente };
    }
}

// Lo que ha pasado con un proyecto al sincronizar todos. «Queda» es nulo si hay que volver a comparar.
public record FinProyecto(int Llevados, int Traidos, List<string> Errores, string? No, Resumen? Queda);

// Compara varios proyectos sin copiar nada. Lo usan la ventana y la línea de comandos.
public static class Todos
{
    public const int ALaVez = 2;
    public const string FaltaClave = "Falta la contraseña o confirmar el servidor", OtraHuella = "La huella del servidor ha cambiado: revísala en los destinos";

    public static async Task Comparar(IEnumerable<ProyectoCfg> proyectos, Conexiones conexiones, Action<ProyectoCfg, Mirada> mira, Action<ProyectoCfg, Resumen> listo, CancellationToken parar, bool porContenido = false)
    {
        using var turno = new SemaphoreSlim(ALaVez);
        // Las conexiones, de una en una: pueden preguntar una contraseña, y así solo se pide una vez por servidor.
        using var puerta = new SemaphoreSlim(1);
        conexiones.Rechazadas = [];
        try
        {
            await Task.WhenAll(proyectos.Select(async p =>
            {
                if (!p.Listo) { listo(p, new(Situacion.SinDestinos)); return; }
                await turno.WaitAsync(parar);
                try { listo(p, await Uno(p)); } finally { turno.Release(); }
            }));
        }
        finally { conexiones.Rechazadas = null; }

        async Task<Resumen> Uno(ProyectoCfg p)
        {
            IAlmacen? a = null;
            try
            {
                if (!Directory.Exists(p.Ruta)) return new(Situacion.SinConexion, Motivo: $"No existe la carpeta {p.Ruta}");
                await puerta.WaitAsync(parar);
                try { (a, _) = await conexiones.Abrir(p); } finally { puerta.Release(); }
                var s = new Sincronizador(p.Nombre, p.Ruta, a, Ajustes.Carpeta, Exclusiones.Iniciales);
                return await Task.Run(() => Resumen.De(s.Comparar(parar, m => mira(p, m), porContenido)), parar);
            }
            catch (Cancelado) { return new(Situacion.SinConexion, Motivo: FaltaClave); }
            catch (HuellaNoConfiada) { return new(Situacion.SinConexion, Motivo: OtraHuella); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return new(Situacion.SinConexion, Motivo: ex.Message.ReplaceLineEndings(" ")); }
            finally { (a as IDisposable)?.Dispose(); }
        }
    }

    // Copia varios proyectos, uno detrás de otro. Cada uno se compara otra vez justo antes, por si ha cambiado algo desde que se aceptó.
    // No borra, no toca conflictos y no se salta reservas ni bloqueos. Un fallo en uno no para los demás.
    public static async Task Sincronizar(IEnumerable<ProyectoCfg> proyectos, Conexiones conexiones, Func<string, int> hilos, bool copiarLoDemas, Action<ProyectoCfg, Avance> avance, Action<ProyectoCfg, FinProyecto> listo, CancellationToken parar, bool porContenido = false)
    {
        conexiones.Rechazadas = [];
        try { foreach (var p in proyectos) { parar.ThrowIfCancellationRequested(); listo(p, await Uno(p)); } }
        finally { conexiones.Rechazadas = null; }

        async Task<FinProyecto> Uno(ProyectoCfg p)
        {
            IAlmacen? a = null;
            FinProyecto No(string motivo, Resumen? queda = null) => new(0, 0, [], motivo, queda);
            try
            {
                if (!Directory.Exists(p.Ruta)) return No($"No existe la carpeta {p.Ruta}");
                (a, _) = await conexiones.Abrir(p);
                var s = new Sincronizador(p.Nombre, p.Ruta, a, Ajustes.Carpeta, Exclusiones.Iniciales) { Hilos = hilos(conexiones.Usado!.Via) };
                return await Task.Run(() =>
                {
                    var c = s.Comparar(parar, porContenido: porContenido);
                    var r = Resumen.De(c);
                    if (PlanProyecto.De(p, r, copiarLoDemas) is { No: { } no }) return No(no, r);
                    foreach (var x in c.Lineas.Where(x => x.Caso is Caso.Conflicto or Caso.BorradoAqui or Caso.BorradoRemoto)) x.Accion = Accion.NoTocar;
                    if (Remotas.NoCaben(p.Ruta, c.Lineas.Where(x => x.TocaLocal).Sum(x => x.Tamano)) is { } llena) return No(llena, r);
                    var f = s.Aplicar(c, avance: new Al(v => avance(p, v)), parar: parar);
                    return new FinProyecto(f.Subidos, f.Bajados, f.Errores, null, f.Correcto ? Resumen.Tras(c) : null);
                }, parar);
            }
            catch (Cancelado) { return No(FaltaClave); }
            catch (HuellaNoConfiada) { return No(OtraHuella); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return No(ex.Message.ReplaceLineEndings(" ")); }
            finally { (a as IDisposable)?.Dispose(); }
        }
    }
    class Al(Action<Avance> a) : IProgress<Avance> { public void Report(Avance v) => a(v); }
}
