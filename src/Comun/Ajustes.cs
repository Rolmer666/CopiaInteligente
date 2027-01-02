using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using CopiaInteligente.Motor;

namespace CopiaInteligente;

public class DestinoCfg
{
    public string Tipo { get; set; } = "";          // "", "carpeta" (local o SMB) o "sftp"
    public string Carpeta { get; set; } = "";
    public string Servidor { get; set; } = "";
    public int Puerto { get; set; } = 22;
    public string Usuario { get; set; } = "";
    public string Boveda { get; set; } = "";        // contraseña cifrada con DPAPI; vacía si se pide en cada sesión
    public string? Huella { get; set; }

    [JsonIgnore] public bool Definido => Tipo.Length > 0;
    [JsonIgnore] public string Nombre => Tipo switch { "carpeta" => Carpeta.StartsWith(@"\\") ? "Red local" : "Carpeta local", "sftp" => "SFTP remoto", _ => "sin definir" };
    // Tipo de conexión, para elegir los hilos. Una unidad de red con letra también es SMB.
    [JsonIgnore] public string Via => Tipo == "sftp" ? "sftp" : Carpeta.StartsWith(@"\\") || DeRed(Carpeta) ? "smb" : "local";
    static bool DeRed(string ruta) { try { return Path.GetPathRoot(ruta) is { Length: > 1 } r && new DriveInfo(r).DriveType == DriveType.Network; } catch (ArgumentException) { return false; } }
    public string Donde(string proyecto) => Tipo == "sftp" ? $"{Texto.TrimEnd('/')}/{proyecto}" : Path.Combine(Carpeta, proyecto);
    // Como se enseña y como se escribe en la línea de comandos.
    [JsonIgnore] public string Texto => Tipo == "sftp" ? $"{Usuario}@{Servidor}{(Puerto == 22 ? "" : "#" + Puerto)}:{Carpeta}" : Carpeta;
    [JsonIgnore] public string Clase => Tipo switch { "sftp" => "SFTP", "carpeta" => Via == "smb" ? "Carpeta compartida" : "Carpeta local o USB", _ => "Sin definir" };
    // Para reconocerla de un vistazo: el tipo, el servidor o la carpeta, y el resto.
    [JsonIgnore] public string Sigla => Tipo == "sftp" ? "SFTP" : Via == "smb" ? "SMB" : "Local";
    [JsonIgnore] public string Principal => Tipo == "sftp" ? Servidor + (Puerto == 22 ? "" : $", puerto {Puerto}") : Carpeta;
    [JsonIgnore] public string Detalle => Tipo == "sftp" ? $"{Carpeta} · {Usuario}" : "";
    // Dos destinos con la misma identidad son la misma conexión, aunque los usen proyectos distintos.
    [JsonIgnore] public string Identidad => Tipo == "sftp" ? $"{Cuenta}|{Carpeta.TrimEnd('/')}" : Carpeta.TrimEnd('\\', '/').ToLowerInvariant();
    public DestinoCfg Copia() => (DestinoCfg)MemberwiseClone();
    public void Tomar(DestinoCfg d) => (Tipo, Carpeta, Servidor, Puerto, Usuario, Boveda, Huella) = (d.Tipo, d.Carpeta, d.Servidor, d.Puerto, d.Usuario, d.Boveda, d.Huella);

    // Entiende \\servidor\recurso, D:\Copias, sftp://usuario@servidor:22/carpeta y usuario@servidor:/carpeta. Nulo si no es ninguna.
    public static DestinoCfg? Leer(string t)
    {
        t = t.Trim().Trim('"');
        var m = System.Text.RegularExpressions.Regex.Match(t, @"^sftp://([^@/:]+)@([^/:]+)(?::(\d+))?(/.*)$");
        if (!m.Success) m = System.Text.RegularExpressions.Regex.Match(t, @"^([^@\\/:]+)@([^/\\:#]+)(?:#(\d+))?:(.+)$");
        if (m.Success) return int.TryParse(m.Groups[3].Success ? m.Groups[3].Value : "22", out int p) && p is > 0 and < 65536 ? new() { Tipo = "sftp", Usuario = m.Groups[1].Value, Servidor = m.Groups[2].Value, Puerto = p, Carpeta = m.Groups[4].Value } : null;
        return Path.IsPathFullyQualified(t) ? new() { Tipo = "carpeta", Carpeta = t } : null;
    }
    [JsonIgnore] public string Cuenta => $"{Usuario}@{Servidor}:{Puerto}".ToLowerInvariant();
}

public class ProyectoCfg
{
    static readonly string[] Colores = ["#5B6785", "#A8451A", "#2E7D5B", "#7B3FB3", "#0067C0"];
    public string Nombre { get; set; } = "";
    public string Ruta { get; set; } = "";
    public List<DestinoCfg> Destinos { get; set; } = [new(), new()];   // por prioridad
    public string Ultima { get; set; } = "";

    [JsonIgnore] public string Siglas => Nombre[..Math.Min(2, Nombre.Length)].ToUpper();
    [JsonIgnore] public string Color => Colores[Nombre.Sum(c => c) % Colores.Length];
    [JsonIgnore] public bool Listo => Destinos.Any(d => d.Definido);
    [JsonIgnore] public string Estado => Ultima.Length > 0 ? Ultima : "Sin sincronizar todavía";
}

public class Ajustes
{
    public List<string> Raices { get; set; } = [];
    public List<ProyectoCfg> Proyectos { get; set; } = [];
    // Conexiones que aún no usa ningún proyecto: para mirar qué hay en ellas.
    public List<DestinoCfg> Sueltas { get; set; } = [];
    // Dónde se guarda lo que se trae de los destinos.
    public string TraerA { get; set; } = "";
    [JsonIgnore] public string BaseParaTraer => TraerA.Length > 0 ? TraerA : Proyectos.Select(p => Path.GetDirectoryName(p.Ruta)).OfType<string>().GroupBy(x => x, StringComparer.OrdinalIgnoreCase).OrderByDescending(g => g.Count()).FirstOrDefault()?.Key
        ?? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
    // windows, claro u oscuro.
    public string Tema { get; set; } = "windows";
    // Hasta la 0.1.8. Solo se lee, para conservar lo elegido.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? Claro { get; set; }
    public static readonly string[] Temas = ["windows", "claro", "oscuro"];
    void PonerTema() { if (Claro is { } c) (Tema, Claro) = (c ? "claro" : "oscuro", null); if (!Temas.Contains(Tema)) Tema = "windows"; }
    public Dictionary<string, int> Hilos { get; set; } = [];   // por tipo de conexión; sin valor o 0, el recomendado
    public int HilosDe(string via) => Hilos.GetValueOrDefault(via) is > 0 and var n ? n : Mejor(via);
    // Medidos el 2027-01-01 en un equipo (TESTING.md): a partir de aquí casi no se gana. SMB y SFTP, sin una red real de por medio.
    public static int Mejor(string via) => via == "local" ? 8 : 6;

    // ---------- Conexiones ----------

    public List<(DestinoCfg Cfg, List<ProyectoCfg> Usan)> YaConfiguradas() => [.. Proyectos.SelectMany(p => p.Destinos.Where(d => d.Definido).Select(d => (d, p: (ProyectoCfg?)p))).Concat(Sueltas.Select(d => (d, p: (ProyectoCfg?)null)))
        .GroupBy(x => x.d.Identidad).Select(g => (g.Select(x => x.d).OrderByDescending(d => d.Boveda.Length > 0).First(), g.Select(x => x.p).OfType<ProyectoCfg>().Distinct().ToList()))];
    IEnumerable<DestinoCfg> TodosLosDestinos => Proyectos.SelectMany(p => p.Destinos).Concat(Sueltas);
    // Una conexión escrita de nuevo con un servidor y usuario conocidos hereda su huella y su contraseña.
    public void Completar(DestinoCfg d)
    {
        if (d.Tipo != "sftp" || (d.Huella != null && d.Boveda.Length > 0)) return;
        if (TodosLosDestinos.Where(x => x.Tipo == "sftp" && x.Cuenta == d.Cuenta).OrderByDescending(x => x.Boveda.Length > 0).FirstOrDefault() is not { } otra) return;
        d.Huella ??= otra.Huella;
        if (d.Boveda.Length == 0) d.Boveda = otra.Boveda;
    }
    // Lo confirmado para un servidor vale en todos los proyectos que lo usan con la misma cuenta.
    public void Propagar(DestinoCfg d)
    {
        foreach (var x in TodosLosDestinos.Where(x => x != d && x.Tipo == "sftp" && x.Cuenta == d.Cuenta)) { x.Huella = d.Huella; if (d.Boveda.Length > 0) x.Boveda = d.Boveda; }
    }
    // Un servidor recién confirmado: se guarda sin perder lo que haya cambiado el otro programa.
    public void Confirmar(DestinoCfg d)
    {
        var c = d.Copia();
        Releer();
        d.Tomar(c);
        Propagar(d);
        Guardar();
    }
    public void CambiarEnTodos(string identidad, DestinoCfg nueva) { foreach (var x in TodosLosDestinos.Where(x => x.Definido && x.Identidad == identidad)) x.Tomar(nueva); }

    // Anota la última copia sin perder lo que haya cambiado el otro programa.
    public void Anotar(ProyectoCfg p, bool bien)
    {
        Releer();
        if (Proyectos.FirstOrDefault(x => x.Ruta.Equals(p.Ruta, StringComparison.OrdinalIgnoreCase)) is not { } q) return;
        q.Ultima = $"{(bien ? "Sincronizado" : "Con problemas")} el {DateTime.Now:dd/MM/yyyy} a las {DateTime.Now:HH:mm}";
        Guardar();
    }

    // Nulo si ya estaba en la lista.
    public ProyectoCfg? Anadir(string ruta, string? nombre = null)
    {
        ruta = Path.TrimEndingDirectorySeparator(Path.GetFullPath(ruta));
        if (Proyectos.Any(p => p.Ruta.Equals(ruta, StringComparison.OrdinalIgnoreCase))) return null;
        var p = new ProyectoCfg { Nombre = nombre ?? NombreLibre(ruta), Ruta = ruta };
        Proyectos.Add(p);
        return p;
    }

    // La ventana y la línea de comandos pueden estar abiertas a la vez: trae lo que haya guardado la otra sin cambiar los objetos en uso.
    string? visto;
    public static string Ruta => Archivo;
    public bool Releer()
    {
        string t;
        try { if (!File.Exists(Archivo)) return false; t = File.ReadAllText(Archivo); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
        if (t == visto) return false;
        Ajustes? n;
        try { n = JsonSerializer.Deserialize<Ajustes>(t); } catch (JsonException) { return false; }
        if (n == null) return false;
        visto = t;
        n.PonerTema();
        (Raices, Tema, Hilos, Sueltas, TraerA) = (n.Raices, n.Tema, n.Hilos ?? [], n.Sueltas ?? [], n.TraerA ?? "");
        var nuevos = new List<ProyectoCfg>();
        foreach (var x in n.Proyectos)
        {
            while (x.Destinos.Count < 2) x.Destinos.Add(new());
            if (Proyectos.FirstOrDefault(p => p.Ruta.Equals(x.Ruta, StringComparison.OrdinalIgnoreCase)) is not { } viejo) { nuevos.Add(x); continue; }
            (viejo.Nombre, viejo.Ultima) = (x.Nombre, x.Ultima);
            for (int i = 0; i < 2; i++) viejo.Destinos[i].Tomar(x.Destinos[i]);
            nuevos.Add(viejo);
        }
        Proyectos = nuevos;
        return true;
    }


    static readonly JsonSerializerOptions Formato = new() { WriteIndented = true };

    // Junto al .exe, para que sea portable. Si ahí no se puede escribir, en la carpeta local del usuario.
    public static string Carpeta { get; set; } = Elegir();
    static string Archivo => Path.Combine(Carpeta, "ajustes.json");

    static string Elegir()
    {
        string junto = Path.Combine(Path.GetDirectoryName(Environment.ProcessPath)!, "datos");
        try
        {
            Directory.CreateDirectory(junto);
            string p = Path.Combine(junto, ".prueba-" + Guid.NewGuid().ToString("N"));
            File.WriteAllText(p, "");
            File.Delete(p);
            return junto;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CopiaInteligente", "datos"); }
    }

    public static Ajustes Cargar()
    {
        if (!File.Exists(Archivo)) return new() { Raices = [Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)] };
        try
        {
            string texto = File.ReadAllText(Archivo);
            var a = JsonSerializer.Deserialize<Ajustes>(texto) ?? new();
            a.visto = texto;
            a.PonerTema();
            a.Hilos ??= [];
            a.Sueltas ??= [];
            a.TraerA ??= "";
            foreach (var p in a.Proyectos) while (p.Destinos.Count < 2) p.Destinos.Add(new());
            return a;
        }
        catch (JsonException)
        {
            File.Copy(Archivo, Archivo + $".danado-{DateTime.Now:yyyyMMdd-HHmmss}", true);   // no se pierde lo que hubiera
            return new();
        }
    }

    public void Guardar()
    {
        Directory.CreateDirectory(Carpeta);
        string t = $"{Archivo}.{Environment.ProcessId}.tmp", texto = JsonSerializer.Serialize(this, Formato);
        File.WriteAllText(t, texto);
        visto = texto;
        // El otro programa puede estar leyéndolo justo ahora.
        for (int i = 0; ; i++)
            try { File.Move(t, Archivo, true); return; }
            catch (Exception ex) when (i < 20 && ex is IOException or UnauthorizedAccessException) { Thread.Sleep(25); }
    }

    // Dos proyectos con el mismo nombre acabarían en la misma carpeta del destino.
    public string NombreLibre(string ruta)
    {
        string n = Limpiar(Path.GetFileName(ruta.TrimEnd('\\', '/')));
        if (!Usado(n, null)) return n;
        string con = $"{n} ({Limpiar(Path.GetFileName(Path.GetDirectoryName(ruta.TrimEnd('\\', '/')) ?? ""))})";
        string libre = con;
        for (int i = 2; Usado(libre, null); i++) libre = $"{con} {i}";
        return libre;
    }
    public bool Usado(string nombre, ProyectoCfg? salvo) => Proyectos.Any(p => p != salvo && p.Nombre.Equals(nombre, StringComparison.OrdinalIgnoreCase));
    public static string Limpiar(string n)
    {
        n = string.Concat(n.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '-' : c)).Trim().TrimEnd('.').TrimStart('_', '.');
        return n.Length == 0 ? "Proyecto" : n;
    }

    public static string Cifrar(string clave) => Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(clave), null, DataProtectionScope.CurrentUser));
    // Nulo si la cifró otro usuario u otro equipo: se vuelve a pedir.
    public static string? Descifrar(string boveda)
    {
        if (boveda.Length == 0) return null;
        try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(boveda), null, DataProtectionScope.CurrentUser)); }
        catch (Exception ex) when (ex is CryptographicException or FormatException) { return null; }
    }
}

public class Cancelado : Exception;

// Abre el primer destino disponible, por prioridad. Lo que haya que preguntar lo hace quien llama.
public class Conexiones(Func<DestinoCfg, bool, (string clave, bool recordar)?> pedirClave, Func<DestinoCfg, string, bool> confiar, Action<DestinoCfg> guardar)
{
    // No nulo al comparar varios proyectos: lo que se rechace una vez no se vuelve a preguntar, y no se crean carpetas.
    public HashSet<string>? Rechazadas { get; set; }

    readonly Dictionary<string, string> sesion = [];

    public DestinoCfg? Usado { get; private set; }   // el último destino que respondió
    public required Func<DestinoCfg, string, bool> ConfiarCambio { get; init; }
    public required Func<DestinoCfg, bool> CrearCarpeta { get; init; }

    public async Task<(IAlmacen almacen, List<string> avisos)> Abrir(ProyectoCfg p)
    {
        var avisos = new List<string>();
        for (int i = 0; i < p.Destinos.Count; i++)
        {
            var d = p.Destinos[i];
            if (!d.Definido) continue;
            try { var a = await Abrir(d, p.Ruta); Usado = d; return (a, avisos); }
            catch (DestinoNoDisponible ex) { avisos.Add($"Destino {i + 1} ({d.Nombre}): {ex.Message}"); }
        }
        throw new DestinoNoDisponible(avisos.Count == 0 ? "Este proyecto no tiene destinos." : string.Join("\n", avisos));
    }

    public async Task<IAlmacen> Abrir(DestinoCfg d, string proyecto)
    {
        if (d.Tipo == "carpeta")
        {
            if (Anidados(d, proyecto)) throw new IOException("El destino y el proyecto no pueden estar uno dentro del otro.");
            var c = new Carpeta(d.Carpeta, d.Nombre);
            // Una carpeta de red apagada puede tardar mucho en responder.
            var t = Task.Run(c.Comprobar);
            if (await Task.WhenAny(t, Task.Delay(8000)) != t) throw new DestinoNoDisponible($"«{d.Nombre}» no responde.");
            try { await t; }
            catch (FaltaCarpeta) when (Rechazadas == null && CrearCarpeta(d)) { await Task.Run(() => { c.Crear(); Sincronizador.PrepararDestino(c); }); }
            return c;
        }
        bool fallo = false, crear = false, estrena = false;
        while (true)
        {
            string? clave = fallo ? null : sesion.GetValueOrDefault(d.Cuenta) ?? Ajustes.Descifrar(d.Boveda);
            bool recordar = false, nueva = clave == null;
            if (clave == null)
            {
                if (Rechazadas?.Contains(d.Cuenta) == true) throw new Cancelado();
                if (pedirClave(d, fallo) is not { } r) { Rechazadas?.Add(d.Cuenta); throw new Cancelado(); }
                (clave, recordar) = r;
            }
            try
            {
                var s = await Task.Run(() => new Sftp(d.Nombre, d.Servidor, d.Puerto, d.Usuario, clave, d.Carpeta, d.Huella, crear));
                if (crear) await Task.Run(() => Sincronizador.PrepararDestino(s));
                sesion[d.Cuenta] = clave;
                if (nueva) d.Boveda = recordar ? Ajustes.Cifrar(clave) : "";
                if (nueva || estrena) guardar(d);
                return s;
            }
            catch (HuellaNoConfiada h) when (!h.Cambiada)
            {
                if (!confiar(d, h.Huella)) { Rechazadas?.Add(d.Cuenta); throw new Cancelado(); }
                d.Huella = h.Huella;
                if (nueva) sesion[d.Cuenta] = clave;   // aún sin comprobar: si falla se vuelve a pedir
                if (nueva) d.Boveda = recordar ? Ajustes.Cifrar(clave) : "";
                estrena = true;   // se guarda cuando la contraseña haya valido
            }
            catch (FaltaCarpeta) when (!crear && Rechazadas == null && CrearCarpeta(d))
            {
                // La contraseña ya ha valido: no se vuelve a pedir.
                crear = true;
                sesion[d.Cuenta] = clave;
                if (nueva) { d.Boveda = recordar ? Ajustes.Cifrar(clave) : ""; estrena = true; }
            }
            catch (AccesoDenegado) { sesion.Remove(d.Cuenta); fallo = true; }
        }
    }

    public static bool Anidados(DestinoCfg d, string proyecto)
    {
        if (d.Tipo != "carpeta") return false;
        string a = Barra(d.Carpeta), b = Barra(proyecto);
        return a.StartsWith(b, StringComparison.OrdinalIgnoreCase) || b.StartsWith(a, StringComparison.OrdinalIgnoreCase);
    }
    static string Barra(string r) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(r)) + "\\";
}
