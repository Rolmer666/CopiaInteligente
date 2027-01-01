using System.IO;
using CopiaInteligente.Motor;

namespace CopiaInteligente;

// Lo que se ve en el primer nivel de una carpeta antes de añadirla. Solo lee nombres: no abre archivos ni entra en subcarpetas.
public record Vistazo(List<string> Senales, List<string> Fuera, List<string> Claves, bool? YaCarpeta)
{
    // Si su copia.md ya dice qué es, manda eso.
    public bool PareceCarpeta => YaCarpeta ?? Senales.Count == 0;
    public string Motivo => YaCarpeta != null ? $"Su copia.md dice que es {(YaCarpeta == true ? "una carpeta normal" : "un proyecto")}." : Senales.Count == 0 ? "No se ven señales de proyecto." : $"Parece un proyecto porque tiene {Lista(Senales)}.";
    public static string Lista(List<string> l) => string.Join(", ", l.Take(6)) + (l.Count > 6 ? $" y {l.Count - 6} más" : "");
}

// Añadir algo a la lista diciendo si es un proyecto o una carpeta normal.
public static class Alta
{
    public static Vistazo Mirar(string ruta)
    {
        List<string> senales = [], fuera = [], claves = [];
        bool? ya = null;
        try
        {
            var deSerie = Exclusiones.Iniciales;
            foreach (var x in new DirectoryInfo(ruta).EnumerateFileSystemInfos())
            {
                bool dir = x is DirectoryInfo;
                if (Buscador.Senal(x.Name, dir) != null) senales.Add(x.Name);
                if (dir ? deSerie.Carpeta(x.Name) : x.Name != Exclusiones.Ficha && deSerie.Archivo(x.Name, x.Name)) fuera.Add(dir ? x.Name + "/" : x.Name);
                if (!dir && Exclusiones.EsClave(x.Name)) claves.Add(x.Name);
            }
            string f = Path.Combine(ruta, Exclusiones.Ficha);
            if (File.Exists(f)) ya = Configuracion.Leer(File.ReadAllText(f))?.Carpeta;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return new(senales, fuera, claves, ya);
    }

    // Anota en copia.md qué es. Un proyecto nuevo no lo necesita todavía: se crea al ponerle destino.
    public static void Anotar(ProyectoCfg p, bool carpeta, IEnumerable<string> excluir)
    {
        var motor = new Sincronizador(p.Nombre, p.Ruta, new Carpeta(p.Ruta, ""), Ajustes.Carpeta, Exclusiones.Iniciales);
        if (carpeta) motor.CrearFicha(true);
        var c = Sincronizador.LeerOpciones(p.Ruta);
        if (c == null) { if (carpeta) throw new IOException($"{p.Nombre} ya tiene un copia.md que no es del programa. Cámbiale el nombre para añadirla como carpeta normal."); return; }
        var o = c.Opciones with { Carpeta = carpeta, Excluir = [.. c.Excluir.Union(excluir, StringComparer.OrdinalIgnoreCase)] };
        if (c.Con(o) != c.Texto) motor.GuardarOpciones(c, o, c.Notas);
    }
}
