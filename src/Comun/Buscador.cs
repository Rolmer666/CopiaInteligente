using System.IO;

namespace CopiaInteligente;

// El color solo lo usa la ventana.
public record Etiqueta(string Nombre, string Color);

public class Hallazgo
{
    public required string Ruta { get; init; }
    public required List<Etiqueta> Etiquetas { get; init; }
    public required DateTime Fecha { get; init; }
    public bool Incluir { get; set; }
    public string Nombre => Path.GetFileName(Ruta.TrimEnd('\\'));
    public string Detalle => $"{Ruta}   ·   {Fecha:dd/MM/yyyy HH:mm}";
}

// Solo lee nombres y fechas: nunca abre archivos.
public static class Buscador
{
    const int Profundidad = 5;
    public static readonly HashSet<string> Saltar = new(StringComparer.OrdinalIgnoreCase)
        { "node_modules", "vendor", "bin", "obj", "dist", "packages", ".venv", "venv", "__pycache__", "AppData", "$RECYCLE.BIN" };

    static readonly Etiqueta Claude = new("Claude Code", "Ambar"), Codex = new("Codex / AGENTS.md", "Verde"), Code = new("VS Code", "Azul"),
        Cursor = new("Cursor", "Morado"), Open = new("OpenCode", "Morado"), Gemini = new("Gemini", "Morado"), Git = new("Git", "Rojo"),
        Net = new(".NET", "Neutro"), Node = new("Node", "Neutro"), Php = new("PHP", "Neutro"), Python = new("Python", "Neutro"),
        Rust = new("Rust", "Neutro"), Go = new("Go", "Neutro");

    public static Etiqueta? Senal(string nombre, bool carpeta) => carpeta
        ? nombre.ToLowerInvariant() switch { ".claude" => Claude, ".codex" => Codex, ".vscode" => Code, ".cursor" => Cursor, ".opencode" => Open, ".git" => Git, _ => null }
        : nombre.ToLowerInvariant() switch
        {
            "claude.md" => Claude, "agents.md" => Codex, "gemini.md" => Gemini, ".cursorrules" => Cursor, "opencode.json" => Open,
            "package.json" => Node, "composer.json" => Php, "pyproject.toml" or "requirements.txt" => Python, "cargo.toml" => Rust, "go.mod" => Go,
            _ => Path.GetExtension(nombre).ToLowerInvariant() switch { ".code-workspace" => Code, ".sln" or ".slnx" or ".csproj" => Net, _ => null },
        };

    public static List<Hallazgo> Buscar(IEnumerable<string> raices, CancellationToken parar, IProgress<int> avance)
    {
        var lista = new List<Hallazgo>();
        var vistas = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var cola = new Queue<(DirectoryInfo carpeta, int nivel)>(raices.Select(r => (new DirectoryInfo(r), 0)));
        while (cola.Count > 0)
        {
            parar.ThrowIfCancellationRequested();
            var (carpeta, nivel) = cola.Dequeue();
            if (!vistas.Add(carpeta.FullName)) continue;
            if (vistas.Count % 100 == 0) avance.Report(vistas.Count);

            var etiquetas = new List<Etiqueta>();
            var hijas = new List<DirectoryInfo>();
            var fecha = DateTime.MinValue;
            try
            {
                foreach (var x in carpeta.EnumerateFileSystemInfos())
                {
                    bool dir = x is DirectoryInfo;
                    // En la carpeta del usuario, .claude, .codex o .vscode son ajustes de la herramienta, no un proyecto.
                    if (Senal(x.Name, dir) is { } e && !etiquetas.Contains(e) && (nivel > 0 || !dir || e == Git)) etiquetas.Add(e);
                    if (!dir && x.LastWriteTime > fecha) fecha = x.LastWriteTime;
                    // LinkTarget y no el atributo ReparsePoint, que también tienen las carpetas normales de OneDrive.
                    if (x is DirectoryInfo d && d.Name[0] != '.' && !Saltar.Contains(d.Name) && (d.Attributes & FileAttributes.System) == 0 && d.LinkTarget == null) hijas.Add(d);
                }
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException) { continue; }

            if (etiquetas.Count > 0)
                lista.Add(new Hallazgo { Ruta = carpeta.FullName, Etiquetas = etiquetas, Fecha = fecha == DateTime.MinValue ? carpeta.LastWriteTime : fecha });
            // Dentro de un proyecto no se sigue: sus subcarpetas son parte de él. La carpeta elegida sí se recorre siempre.
            if (nivel < Profundidad && (etiquetas.Count == 0 || nivel == 0))
                foreach (var h in hijas) cola.Enqueue((h, nivel + 1));
        }
        avance.Report(vistas.Count);
        return lista.OrderByDescending(h => h.Fecha).ToList();
    }
}
