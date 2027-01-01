using System.IO.Enumeration;

namespace CopiaInteligente.Motor;

public class Exclusiones(IEnumerable<string> carpetas, IEnumerable<string> archivos)
{
    public const string PrefijoTemporal = ".copia-tmp-";
    public const string Ficha = "copia.md";

    public static readonly string[] CarpetasIniciales = [".git", "node_modules", "vendor", "bin", "obj", ".vs", ".venv", "venv", "__pycache__"];
    static readonly string[] Claves = [".env", ".env.*", "*.pem", "*.key", "*.pfx", "*.p12", "*.ppk", "*.kdbx", "id_rsa*", "id_ed25519*", "id_ecdsa*", ".credentials.json"];
    public static readonly string[] ArchivosIniciales =
        [.. Claves, "*.tmp", "~$*", "Thumbs.db", "desktop.ini", ".git"];   // .git puede ser también un archivo (submódulos y worktrees)
    // Plantillas sin secretos: sí viajan.
    static readonly string[] Permitidos = [".env.example", ".env.sample", ".env.template"];

    public static Exclusiones Iniciales => new(CarpetasIniciales, ArchivosIniciales);
    // Para una carpeta normal: solo queda fuera lo que diga el usuario, y siempre el copia.md de su raíz.
    public static Exclusiones Ninguna => new([], []);
    public static bool EsClave(string nombre) => new Exclusiones([], Claves).Archivo("x/" + nombre, nombre);

    readonly string[] carpetas = [.. carpetas], archivos = [.. archivos];
    public IEnumerable<string> Todas => carpetas.Select(c => c + "/").Concat(archivos);

    // Un nombre suelto, no una ruta; y Â«*Â» dejarÃ­a el proyecto sin copiar.
    public static bool Vale(string patron) => !patron.TrimEnd('/').Any(c => c is '/' or '\\' or '`' or ',') && patron.Trim('*', '.', '/', '?', ' ').Length > 0;

    public bool Carpeta(string nombre) => carpetas.Any(p => FileSystemName.MatchesSimpleExpression(p, nombre));

    public Exclusiones Con(IEnumerable<string> extra) => new(carpetas.Concat(extra.Where(x => x.EndsWith('/')).Select(x => x.TrimEnd('/'))), archivos.Concat(extra.Where(x => !x.EndsWith('/'))));

    public bool Archivo(string ruta, string nombre) => ruta.Equals(Ficha, StringComparison.OrdinalIgnoreCase)
        || (!Permitidos.Contains(nombre, StringComparer.OrdinalIgnoreCase) && archivos.Any(p => FileSystemName.MatchesSimpleExpression(p, nombre)));
}
