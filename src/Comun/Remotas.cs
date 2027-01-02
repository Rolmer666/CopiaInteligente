using System.Globalization;
using System.IO;
using CopiaInteligente.Motor;

namespace CopiaInteligente;

// Una carpeta que hay en uno o varios destinos. «Aqui» es el proyecto de este equipo que ya la usa; «Otro», uno que se llama igual con otro destino.
public record Remota(string Nombre, List<(DestinoCfg Cfg, string? Id)> Donde, FichaRemota Ficha, DateTime? Cuando, ProyectoCfg? Aqui, ProyectoCfg? Otro)
{
    public string Equipo => Ficha.Ultima?[1] ?? "";
    public string? Reserva => Ficha.Config?.ReservadoPorOtro(Environment.MachineName);
    public string Clase => Ficha.Config is { } c ? c.Carpeta ? "Carpeta normal" : "Proyecto" : "Sin identificar";

    // Por qué no se puede traer. Nulo si se puede.
    public string? No => Aqui != null ? "Ya está en este equipo" : Otro != null ? $"Ya tienes «{Otro.Nombre}», con otro destino" : Ficha is { Hay: true, Config: null } ? "No se entiende su copia.md" : Ficha.Config?.PermiteTraer == false ? "Su copia.md solo permite llevar" : null;

    public Estado Estado(string dentroDe) => Aqui != null ? new(9, "Ya en este equipo", "Está en tu lista", "Neutro")
        : Otro != null ? new(3, "Ya hay uno con ese nombre", "En tu lista, con otro destino", "Ambar")
        : No != null ? new(4, "No se puede traer", No, "Ambar")
        : !Remotas.Vacia(Path.Combine(dentroDe, Nombre)) ? new(1, "Ya hay una carpeta igual", Path.Combine(dentroDe, Nombre) + " existe sin añadir", "Ambar")
        : Ficha.Config == null ? new(2, "Sin copia.md", "No la creó este programa", "Ambar")
        : new(0, "No está en este equipo", Cuando is { } d ? $"Última copia: {DatosFicha.Dia(d).ToLower()}, {Equipo}" : "Sin copias anotadas", "Azul");
}

public record DestinoMirado(DestinoCfg Cfg, string? Id, List<FichaRemota> Hay, string? Error);

// Qué hay en los destinos que no esté en este equipo, y cómo añadirlo. Lo usan la ventana y la línea de comandos.
public static class Remotas
{
    // Solo lee. Un destino que falla se dice y no impide mirar los demás.
    public static async Task<List<DestinoMirado>> Mirar(IEnumerable<DestinoCfg> cuales, Conexiones conexiones, CancellationToken parar, Action<DestinoCfg>? empieza = null)
    {
        var res = new List<DestinoMirado>();
        conexiones.Rechazadas = [];
        try { foreach (var d in cuales) { parar.ThrowIfCancellationRequested(); empieza?.Invoke(d); res.Add(await Uno(d)); } }
        finally { conexiones.Rechazadas = null; }
        return res;

        async Task<DestinoMirado> Uno(DestinoCfg d)
        {
            DestinoMirado No(string motivo) => new(d, null, [], motivo);
            try { var (id, hay) = await Con(d, conexiones, a => Sincronizador.Inventario(a, parar), parar); return new(d, id, hay, null); }
            catch (Cancelado) { return No(Todos.FaltaClave); }
            catch (HuellaNoConfiada) { return No(Todos.OtraHuella); }
            catch (Exception ex) when (ex is not OperationCanceledException && Interior(ex) is IOException or UnauthorizedAccessException or ArgumentException) { return No(Interior(ex).Message.ReplaceLineEndings(" ")); }
        }
    }
    static Exception Interior(Exception ex) => ex is AggregateException a ? a.Flatten().InnerExceptions[0] : ex;

    // Abre, hace algo y cierra. Si se cancela no espera a un servidor que no contesta, pero la conexión se cierra igual.
    static async Task<T> Con<T>(DestinoCfg d, Conexiones conexiones, Func<IAlmacen, T> que, CancellationToken parar)
    {
        var a = await conexiones.Abrir(d, Ajustes.Carpeta);
        return await Task.Run(() => { try { return que(a); } finally { (a as IDisposable)?.Dispose(); } }, CancellationToken.None).WaitAsync(parar);
    }

    public static Task<(int Archivos, long Bytes)> Medir(Remota r, Conexiones conexiones, CancellationToken parar) => Con(r.Donde[0].Cfg, conexiones, a => Sincronizador.Medir(a, r.Nombre, r.Ficha.Config, parar), parar);

    // La misma carpeta en dos destinos es una sola línea. Si no están igual de al día, primero el más reciente: de ahí se trae.
    public static List<Remota> Juntar(Ajustes ajustes, IEnumerable<DestinoMirado> mirados) =>
        [.. mirados.SelectMany(m => m.Hay.Select(f => (m, f, cuando: Fecha(f)))).GroupBy(x => x.f.Nombre, StringComparer.OrdinalIgnoreCase).Select(g =>
        {
            var l = g.OrderByDescending(x => x.f.Config != null).ThenByDescending(x => x.cuando ?? DateTime.MinValue).ToList();
            var suyo = ajustes.Proyectos.FirstOrDefault(p => p.Nombre.Equals(g.Key, StringComparison.OrdinalIgnoreCase));
            bool aqui = suyo != null && suyo.Destinos.Any(d => d.Definido && l.Any(x => x.m.Cfg.Identidad == d.Identidad));
            return new Remota(l[0].f.Nombre, [.. l.Select(x => (x.m.Cfg, x.m.Id))], l[0].f, l[0].cuando, aqui ? suyo : null, aqui ? null : suyo);
        }).OrderBy(r => r.Aqui != null).ThenBy(r => r.Nombre, StringComparer.CurrentCultureIgnoreCase)];

    static DateTime? Fecha(FichaRemota f) => f.Ultima != null && DateTime.TryParseExact(f.Ultima[0], "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var t) ? t : null;

    public static bool Vacia(string ruta)
    {
        try { return !File.Exists(ruta) && (!Directory.Exists(ruta) || !Directory.EnumerateFileSystemEntries(ruta).Any()); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    // Nulo si caben o no se puede saber.
    public static string? NoCaben(string ruta, long bytes)
    {
        try
        {
            if (Libre(ruta) is not { } libre || bytes <= libre) return null;
            return $"No queda sitio: hacen falta {bytes / 1048576.0:N0} MB y hay {libre / 1048576.0:N0} MB libres";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }
    public static long? Libre(string ruta)
    {
        try { return Path.GetPathRoot(Path.GetFullPath(ruta)) is { Length: > 0 } r && !r.StartsWith(@"\\") ? new DriveInfo(r).AvailableFreeSpace : null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return null; }
    }

    // La deja en la lista, con su carpeta y sus destinos. No copia nada. «YaTenia» es verdadero si la carpeta tenía archivos: hay que comparar antes de copiar.
    public static (ProyectoCfg Proyecto, bool YaTenia) Anadir(Ajustes ajustes, Remota r, string ruta, bool? carpeta = null)
    {
        if (r.No is { } no) throw new IOException($"{r.Nombre}: {char.ToLower(no[0])}{no[1..]}.");
        ruta = Path.TrimEndingDirectorySeparator(Path.GetFullPath(ruta));
        if (ajustes.Proyectos.FirstOrDefault(x => x.Ruta.Equals(ruta, StringComparison.OrdinalIgnoreCase)) is { } otro) throw new IOException($"{ruta} ya es la carpeta de «{otro.Nombre}».");
        var destinos = r.Donde.Take(2).Select(x => x.Cfg.Copia()).ToList();
        if (destinos.Any(d => Conexiones.Anidados(d, ruta))) throw new IOException("El destino y el proyecto no pueden estar uno dentro del otro.");
        bool vacia = Vacia(ruta);
        Directory.CreateDirectory(ruta);
        if (vacia) foreach (var id in r.Donde.Select(x => x.Id).OfType<string>().Distinct()) Sincronizador.Olvidar(ruta, r.Nombre, id, Ajustes.Carpeta);
        while (destinos.Count < 2) destinos.Add(new());
        var p = ajustes.Anadir(ruta, r.Nombre)!;
        try
        {
            p.Destinos = destinos;
            // Con copia.md en el destino manda ese. Sin él no se sabe qué es: se trae todo, salvo que se diga otra cosa.
            if (r.Ficha.Config == null && !File.Exists(Path.Combine(ruta, Exclusiones.Ficha))) Alta.Anotar(p, carpeta ?? true, []);
            ajustes.Guardar();
        }
        catch { ajustes.Proyectos.Remove(p); throw; }
        return (p, !vacia);
    }
}
