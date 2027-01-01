using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using CopiaInteligente.Motor;

namespace CopiaInteligente;

public enum Cada { Dia, Horas, Sesion }

public record Horario(Cada Cada, TimeOnly Hora = default, int Horas = 0)
{
    public string Texto => Cada switch { Cada.Dia => $"Cada día a las {Hora:HH\\:mm}", Cada.Horas => Horas == 1 ? "Cada hora" : $"Cada {Horas} horas", _ => "Al iniciar sesión en Windows" };
    public static TimeOnly? LeerHora(string t) => TimeOnly.TryParseExact(t.Trim(), ["H:mm", "HH:mm"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var h) ? h : null;
}

// Una tarea de Windows de este programa. Sin ruta, son todos los proyectos. «Perdida»: el programa ya no está donde la tarea lo busca.
public record Programada(string? Ruta, Horario Horario, bool Activa, DateTime? Proxima, string Tarea, bool Perdida);

// Lo que alguien tiene que mirar tras una copia programada. «Destinos»: se arregla ahí; si no, comparando.
public record Pega(string Nombre, string Ruta, string Motivo, bool Destinos);
public record Ejecucion(DateTime Fecha, string? Ruta, string Nombre, bool Bien, string Texto, List<Pega> Pegas, bool Avisada = false);

// Copias a una hora. El horario lo guarda el Programador de tareas de Windows; aquí solo queda el registro de lo que ha pasado.
public static class Programacion
{
    public const string Orden = "--programada", Todos = "Todos los proyectos y carpetas";
    const string CarpetaTareas = "Copia inteligente";

    static string Exe => Path.Combine(Actualizador.Programa, Instalador.Archivos[0]);
    public static string Nombre(Ajustes a, string? ruta) => ruta == null ? Todos : Busca(a, ruta)?.Nombre ?? Path.GetFileName(ruta);
    public static ProyectoCfg? Busca(Ajustes a, string ruta) => a.Proyectos.FirstOrDefault(p => Igual(p.Ruta, ruta));
    public static bool Igual(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    public static string Cuando(DateTime d) => (d.Date - DateTime.Today).Days switch { 0 => "Hoy", 1 => "Mañana", -1 => "Ayer", _ => $"El {d:dd/MM/yyyy}" } + $" a las {d:HH:mm}";

    // Por qué no se podría copiar sin nadie delante. Nulo si está todo.
    public static string? Falta(ProyectoCfg p) => !p.Listo ? "falta elegir el destino"
        : p.Destinos.Where(d => d.Definido).All(d => d.Tipo == "sftp" && d.Boveda.Length == 0) ? "falta guardar la contraseña del servidor"
        : p.Destinos.Where(d => d.Definido).All(d => d.Tipo == "sftp" && d.Huella == null) ? "falta confirmar el servidor" : null;

    // ---------- Tareas de Windows ----------

    static object? Llama(object o, string que, BindingFlags como, params object?[] con)
    {
        try { return o.GetType().InvokeMember(que, como, null, o, con, CultureInfo.InvariantCulture); }
        catch (TargetInvocationException ex) when (ex.InnerException != null) { throw ex.InnerException; }
    }
    static object? Haz(object o, string que, params object?[] con) => Llama(o, que, BindingFlags.InvokeMethod, con);
    static object? Dato(object o, string que, params object?[] con) => Llama(o, que, BindingFlags.GetProperty, con);

    static T Windows<T>(Func<object, T> que)
    {
        try
        {
            object s = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", true)!)!;
            Haz(s, "Connect");
            return que(s);
        }
        catch (Exception ex) when (ex is COMException or UnauthorizedAccessException or FileNotFoundException or DirectoryNotFoundException)
        {
            throw new IOException("Windows no permite programar copias en este equipo. En uno de empresa lo decide el administrador. Respuesta de Windows: " + ex.Message.ReplaceLineEndings(" ").Trim(), ex);
        }
    }

    static object? Carpeta(object s)
    {
        try { return Haz(s, "GetFolder", "\\" + CarpetaTareas); } catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { return null; }
    }

    static string Argumentos(string? ruta) => ruta == null ? Orden : $"{Orden} \"{ruta}{(ruta.EndsWith('\\') ? "\\" : "")}\"";   // «"D:\"» se leería mal

    public static List<Programada> Lista() => Windows(s =>
    {
        var l = new List<Programada>();
        if (Carpeta(s) is not { } c) return l;
        object tareas = Haz(c, "GetTasks", 1)!;
        for (int i = 1, n = Convert.ToInt32(Dato(tareas, "Count")); i <= n; i++)
        {
            object t = Dato(tareas, "Item", i)!;
            if (Leer((string)Dato(t, "Xml")!) is not { } x) continue;
            bool perdida = !File.Exists(x.Exe);
            if (!Igual(x.Exe, Exe) && !perdida) continue;   // de otra copia del programa
            bool activa = (bool)Dato(t, "Enabled")!;
            var d = (DateTime)Dato(t, "NextRunTime")!;
            l.Add(new(x.Ruta, x.Horario, activa, activa && d > DateTime.Now ? d : null, (string)Dato(t, "Name")!, perdida));
        }
        return [.. l.OrderBy(x => x.Ruta != null).ThenBy(x => x.Ruta, StringComparer.OrdinalIgnoreCase)];
    });

    static readonly XNamespace N = "http://schemas.microsoft.com/windows/2004/02/mit/task";

    public static (string Exe, string? Ruta, Horario Horario)? Leer(string xml)
    {
        var r = XDocument.Parse(xml).Root!;
        string exe = r.Descendants(N + "Command").FirstOrDefault()?.Value ?? "", a = r.Descendants(N + "Arguments").FirstOrDefault()?.Value ?? "";
        if (!a.StartsWith(Orden)) return null;
        string ruta = a[Orden.Length..].Trim().Trim('"');
        if (ruta.EndsWith("\\\\")) ruta = ruta[..^1];
        var t = r.Element(N + "Triggers");
        Horario? h = null;
        if (t?.Element(N + "CalendarTrigger")?.Element(N + "StartBoundary") is { } dia) h = new(Cada.Dia, TimeOnly.FromDateTime(DateTime.Parse(dia.Value, CultureInfo.InvariantCulture)));
        else if (t?.Element(N + "TimeTrigger")?.Descendants(N + "Interval").FirstOrDefault() is { } cada) h = new(Cada.Horas, Horas: (int)System.Xml.XmlConvert.ToTimeSpan(cada.Value).TotalHours);
        else if (t?.Element(N + "LogonTrigger") != null) h = new(Cada.Sesion);
        return h == null ? null : (exe.Trim('"'), ruta.Length == 0 ? null : ruta, h);
    }

    public static string Xml(string exe, string? ruta, Horario h, bool activa, string usuario, DateTime ahora)
    {
        XElement E(string n, params object[] c) => new(N + n, c);
        string F(DateTime d) => d.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture);
        var hoy = ahora.Date + h.Hora.ToTimeSpan();
        var cuando = h.Cada switch
        {
            Cada.Dia => E("CalendarTrigger", E("StartBoundary", F(hoy > ahora ? hoy : hoy.AddDays(1))), E("ScheduleByDay", E("DaysInterval", 1))),
            Cada.Horas => E("TimeTrigger", E("Repetition", E("Interval", $"PT{h.Horas}H")), E("StartBoundary", F(ahora.AddHours(h.Horas)))),
            // Un minuto, para que la red y OneDrive hayan arrancado.
            _ => E("LogonTrigger", E("UserId", usuario), E("Delay", "PT1M")),
        };
        return new XElement(N + "Task", new XAttribute("version", "1.2"),
            E("RegistrationInfo", E("Description", $"Copia {(ruta ?? "todos los proyectos")}. Se cambia en Copia inteligente, en «Copias programadas».")),
            E("Triggers", cuando),
            E("Principals", E("Principal", new XAttribute("id", "A"), E("UserId", usuario), E("LogonType", "InteractiveToken"), E("RunLevel", "LeastPrivilege"))),
            E("Settings", E("MultipleInstancesPolicy", "IgnoreNew"), E("DisallowStartIfOnBatteries", "false"), E("StopIfGoingOnBatteries", "false"), E("StartWhenAvailable", "true"), E("Enabled", activa ? "true" : "false"), E("ExecutionTimeLimit", "PT12H")),
            E("Actions", new XAttribute("Context", "A"), E("Exec", E("Command", exe), E("Arguments", Argumentos(ruta)), E("WorkingDirectory", Path.GetDirectoryName(exe)!)))).ToString();
    }

    // Sustituye la que ya hubiera para lo mismo.
    public static void Guardar(Ajustes a, string? ruta, Horario h, bool activa = true)
    {
        if (!File.Exists(Exe)) throw new IOException($"Falta {Instalador.Archivos[0]} junto a este programa: es quien hace las copias programadas.");
        if (h.Cada == Cada.Horas && h.Horas is < 1 or > 23) throw new ArgumentException("Las horas van de 1 a 23.");
        var viejas = Lista().Where(x => Igual(x.Ruta, ruta)).Select(x => x.Tarea).ToList();
        string usuario = WindowsIdentity.GetCurrent().User!.Value;
        // El resto del nombre evita chocar con otra copia del programa u otro usuario del equipo.
        string resto = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{usuario}|{Exe}|{ruta}".ToLowerInvariant())))[..6];
        string nombre = $"{(ruta == null ? "Todos" : Ajustes.Limpiar(Nombre(a, ruta)))} ({resto})";
        Windows(s =>
        {
            object c = Carpeta(s) ?? Haz(Haz(s, "GetFolder", "\\")!, "CreateFolder", CarpetaTareas, null)!;
            Haz(c, "RegisterTask", nombre, Xml(Exe, ruta, h, activa, usuario, DateTime.Now), 6, null, null, 3, null);   // crear o cambiar, con la sesión iniciada
            foreach (var v in viejas.Where(v => !Igual(v, nombre))) Haz(c, "DeleteTask", v, 0);
            return 0;
        });
    }

    public static void Activar(Programada p, bool si) => Windows(s => { Llama(Haz(Carpeta(s)!, "GetTask", p.Tarea)!, "Enabled", BindingFlags.SetProperty, si); return 0; });

    public static void Quitar(Programada p) => Windows(s =>
    {
        var c = Carpeta(s)!;
        Haz(c, "DeleteTask", p.Tarea, 0);
        // Sin tareas, tampoco queda la carpeta.
        if (Convert.ToInt32(Dato(Haz(c, "GetTasks", 1)!, "Count")) == 0) try { Haz(Haz(s, "GetFolder", "\\")!, "DeleteFolder", CarpetaTareas, 0); } catch (Exception ex) when (ex is COMException or IOException or UnauthorizedAccessException) { }
        return 0;
    });

    // Al quitar un proyecto de la lista. Falso si tenía una y no se ha podido quitar.
    public static bool Olvidar(string ruta)
    {
        try { foreach (var p in Lista().Where(x => Igual(x.Ruta, ruta))) Quitar(p); return true; } catch (IOException) { return false; }
    }

    // La misma orden que lanza Windows, sin esperar a que acabe.
    public static void Lanzar(string? ruta) => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Exe, Argumentos(ruta)) { UseShellExecute = true, WorkingDirectory = Actualizador.Programa })?.Dispose();

    // ---------- Registro ----------

    public const string Registro = "programadas.json", Cerrojo = "programada.lock";
    static readonly JsonSerializerOptions Formato = new() { WriteIndented = true };

    // De la más reciente a la más antigua.
    public static List<Ejecucion> Ultimas()
    {
        for (int i = 0; ; i++)
            try { return JsonSerializer.Deserialize<List<Ejecucion>>(File.ReadAllText(Path.Combine(Ajustes.Carpeta, Registro))) ?? []; }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException or JsonException) { return []; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { if (i == 10) return []; Thread.Sleep(25); }
    }
    static void Anotar(Ejecucion e)
    {
        string f = Path.Combine(Ajustes.Carpeta, Registro);
        File.WriteAllText(f + ".tmp", JsonSerializer.Serialize(Ultimas().Prepend(e).Take(60), Formato));
        for (int i = 0; ; i++)
            try { File.Move(f + ".tmp", f, true); return; }
            catch (Exception ex) when (i < 20 && ex is IOException or UnauthorizedAccessException) { Thread.Sleep(25); }
    }

    // Lo que se está copiando ahora: la ruta, o vacío si son todos. Nulo si nada. El archivo se borra solo al terminar o si el programa se corta.
    public static string? EnMarcha()
    {
        try
        {
            using var f = new FileStream(Path.Combine(Ajustes.Carpeta, Cerrojo), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return new StreamReader(f).ReadToEnd();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    static async Task<FileStream> Turno(string? ruta)
    {
        Directory.CreateDirectory(Ajustes.Carpeta);
        for (int i = 0; ; i++)
            try
            {
                var f = new FileStream(Path.Combine(Ajustes.Carpeta, Cerrojo), FileMode.CreateNew, FileAccess.Write, FileShare.Read, 4096, FileOptions.DeleteOnClose);
                f.Write(Encoding.UTF8.GetBytes(ruta ?? ""));
                f.Flush();
                return f;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Un corte de corriente puede dejar el archivo: si nadie lo tiene abierto, se borra.
                try { File.Delete(Path.Combine(Ajustes.Carpeta, Cerrojo)); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
                if (i == 7200) throw new IOException("Otra copia programada lleva más de dos horas en marcha.");
                await Task.Delay(1000);
            }
    }

    // ---------- Copiar ----------

    // Sin nadie delante: no pregunta, no borra, no toca conflictos y respeta copia.md. Devuelve lo que ha pasado; «Avisada», si hay que avisar.
    public static async Task<Ejecucion> Ejecutar(string? ruta, TimeSpan? espera = null)
    {
        var inicio = DateTime.Now;
        var a = Ajustes.Cargar();
        string nombre = Nombre(a, ruta);
        FileStream? turno = null;
        try
        {
            string texto; List<Pega> pegas;
            try { turno = await Turno(ruta); a.Releer(); (texto, pegas) = await Copiar(a, ruta, espera ?? TimeSpan.FromMinutes(1)); }
            catch (Exception ex) { (texto, pegas) = ("No se ha podido copiar", [new(nombre, ruta ?? "", ex.Message.ReplaceLineEndings(" "), false)]); }   // pase lo que pase, queda anotado
            // El mismo problema se repite en cada copia: se avisa una vez al día.
            bool dicho = Ultimas().Where(x => Igual(x.Ruta, ruta)).TakeWhile(x => !x.Bien).Any(x => x.Avisada && x.Fecha > inicio.AddHours(-23) && x.Pegas.Select(p => p.Nombre + p.Motivo).SequenceEqual(pegas.Select(p => p.Nombre + p.Motivo)));
            var e = new Ejecucion(inicio, ruta, nombre, pegas.Count == 0, texto, pegas, pegas.Count > 0 && !dicho);
            Anotar(e);
            return e;
        }
        finally { turno?.Dispose(); }
    }

    static async Task<(string, List<Pega>)> Copiar(Ajustes a, string? ruta, TimeSpan espera)
    {
        var cuales = ruta == null ? a.Proyectos.ToList() : a.Proyectos.Where(p => Igual(p.Ruta, ruta)).ToList();
        if (cuales.Count == 0) return ruta == null ? ("No hay proyectos", []) : ("No se ha copiado", [new(Path.GetFileName(ruta), ruta, "ya no está en la lista de proyectos", false)]);
        var conexiones = new Conexiones((_, _) => null, (_, _) => false, a.Confirmar) { ConfiarCambio = (_, _) => false, CrearCarpeta = _ => false };
        var fin = new Dictionary<string, FinProyecto>(StringComparer.OrdinalIgnoreCase);
        Task Pasada(List<ProyectoCfg> l) => CopiaInteligente.Todos.Sincronizar(l, conexiones, a.HilosDe, false, (_, _) => { }, (p, f) => { if (f.No == null) a.Anotar(p, f.Errores.Count == 0); fin[p.Ruta] = f; }, default);
        await Pasada(cuales);
        // Al encender o volver de la suspensión, la red tarda; y la ventana puede estar copiando ese proyecto.
        var otra = cuales.Where(p => p.Listo && fin[p.Ruta] is { No: { } no, Queda: null } && no is not (CopiaInteligente.Todos.FaltaClave or CopiaInteligente.Todos.OtraHuella) && Directory.Exists(p.Ruta)).ToList();
        if (otra.Count > 0) { await Task.Delay(espera); await Pasada(otra); }

        static string N(int n, string uno, string varios) => n == 1 ? "1 " + uno : $"{n:N0} {varios}";
        var pegas = new List<Pega>();
        foreach (var p in cuales)
        {
            var f = fin[p.Ruta];
            string? m = !p.Listo ? "falta elegir el destino" : f.No != null ? f.Queda == null || PlanProyecto.De(p, f.Queda, false).Pendiente ? f.No : null
                : f.Errores.Count > 0 ? $"{N(f.Errores.Count, "archivo", "archivos")} sin copiar. {f.Errores[0]}"
                : f.Queda?.Borrados > 0 ? $"{N(f.Queda.Borrados, "borrado", "borrados")} sin propagar: decídelo tú" : null;
            if (m != null) pegas.Add(new(p.Nombre, p.Ruta, m, !p.Listo || m is CopiaInteligente.Todos.FaltaClave or CopiaInteligente.Todos.OtraHuella));
        }
        int copiados = fin.Values.Sum(f => f.Llevados + f.Traidos);
        string hecho = copiados > 0 ? N(copiados, "archivo copiado", "archivos copiados") : "";
        if (pegas.Count > 0) return ((hecho.Length > 0 ? hecho + ". " : "") + (ruta != null ? pegas[0].Motivo : $"{(pegas.Count == 1 ? "1 proyecto necesita que lo revises" : $"{pegas.Count:N0} proyectos necesitan que los revises")}"), pegas);
        if (hecho.Length > 0) return (hecho, pegas);
        return (ruta != null && fin[ruta] is { No: { } motivo, Queda.Situacion: not Situacion.AlDia } ? motivo : "Ya estaba al día", pegas);
    }
}
