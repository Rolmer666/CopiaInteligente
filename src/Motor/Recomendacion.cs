using System.Globalization;
using System.Text.RegularExpressions;

namespace CopiaInteligente.Motor;

public record Indicio(string Que, string Aqui, string Remoto, int Lado);   // Lado: 1 aquí va por delante, -1 el remoto, 0 no se sabe
public record Recomendacion(string Texto, string Confianza, List<Indicio> Indicios);

// Orienta a partir de los .md del proyecto con reglas fijas. Su texto son datos: nunca cambia por sí sola la acción de un archivo.
public static partial class Recomendador
{
    static readonly string[] Meses = ["enero", "febrero", "marzo", "abril", "mayo", "junio", "julio", "agosto", "septiembre", "octubre", "noviembre", "diciembre"];

    public static Recomendacion Pensar(Comparacion c, Func<string, bool, string?> leer)
    {
        var l = c.Lineas;
        int suben = l.Count(x => x.Caso is Caso.NuevoAqui or Caso.SoloAqui), bajan = l.Count(x => x.Caso is Caso.NuevoRemoto or Caso.SoloRemoto),
            choques = l.Count(x => x.Caso == Caso.Conflicto), borrados = l.Count(x => x.Caso is Caso.BorradoAqui or Caso.BorradoRemoto);
        var indicios = new List<Indicio>();
        bool Distinto(string n) => l.Any(x => x.Ruta.Equals(n, StringComparison.OrdinalIgnoreCase) && x.Caso is not (Caso.Igual or Caso.Ilegible) && x.Local != null && x.Remoto != null);
        (string? a, string? r) Dos(string n) { var x = l.First(x => x.Ruta.Equals(n, StringComparison.OrdinalIgnoreCase)); return (leer(x.Local!.Ruta, true), leer(x.Remoto!.Ruta, false)); }

        if (Distinto("CHANGELOG.md"))
        {
            var (a, r) = Dos("CHANGELOG.md");
            Version? va = VersionDe(a), vr = VersionDe(r);
            if (va != null || vr != null) indicios.Add(new("Versión en CHANGELOG.md", va?.ToString() ?? "desconocida", vr?.ToString() ?? "desconocida", va != null && vr != null ? Math.Sign(va.CompareTo(vr)) : 0));
            Fecha("Fecha en CHANGELOG.md", a, r);
        }
        if (Distinto("PROGRESS.md")) { var (a, r) = Dos("PROGRESS.md"); Fecha("Fecha en PROGRESS.md", a, r); }
        if (Distinto("TODO.md"))
        {
            var (a, r) = Dos("TODO.md");
            var (aa, ah) = Tareas(a); var (ra, rh) = Tareas(r);
            // Más tareas hechas suele ser ir por delante, pero también se archivan: solo informa.
            if (aa + ah + ra + rh > 0) indicios.Add(new("Tareas en TODO.md", $"{aa} abiertas, {ah} hechas", $"{ra} abiertas, {rh} hechas", 0));
        }
        foreach (var n in new[] { "AGENTS.md", "CLAUDE.md" }) if (Distinto(n)) indicios.Add(new(n, "distinto", "distinto", 0));

        void Fecha(string que, string? a, string? r)
        {
            DateTime? fa = FechaDe(a), fr = FechaDe(r);
            if (fa != null || fr != null) indicios.Add(new(que, fa?.ToString("dd/MM/yyyy") ?? "desconocida", fr?.ToString("dd/MM/yyyy") ?? "desconocida", fa != null && fr != null ? fa.Value.CompareTo(fr.Value) : 0));
        }

        bool aqui = indicios.Any(i => i.Lado > 0), alli = indicios.Any(i => i.Lado < 0);
        string texto, confianza = "alta";
        if (suben + bajan + choques == 0) texto = "Los dos lados tienen lo mismo.";
        else if (choques > 0)
        {
            (texto, confianza) = (aqui, alli) switch
            {
                (true, false) => ("Los .md apuntan a que lo más avanzado está en este equipo.", "media"),
                (false, true) => ("Los .md apuntan a que lo más avanzado está en el remoto.", "media"),
                (true, true) => ("Los .md se contradicen: hay avances en los dos lados.", "baja"),
                _ => ("Los .md no aclaran qué lado va por delante.", "baja"),
            };
            texto = $"Hay {choques} {(choques == 1 ? "archivo cambiado" : "archivos cambiados")} en los dos lados: {(choques == 1 ? "revísalo" : "revísalos")} antes de copiar. {texto}";
        }
        else if (bajan == 0) texto = "Llevar: solo hay cambios en este equipo.";
        else if (suben == 0) texto = "Traer: solo hay cambios en el remoto.";
        else (texto, confianza) = ("Sincronizar en los dos sentidos: hay cambios en ambos lados, en archivos distintos.", "media");
        if (choques == 0 && ((bajan == 0 && alli) || (suben == 0 && aqui)) && suben + bajan > 0) (texto, confianza) = (texto + " Pero los .md indican que el otro lado va por delante: revísalo.", "baja");
        if (c.PrimeraVez && c.Remoto.Archivos.Count > 0 && c.Local.Archivos.Count > 0) (texto, confianza) = ("Es la primera vez y en el destino ya hay un proyecto con este nombre. Comprueba que es el mismo. " + texto, "baja");
        if (borrados > 0) texto += $" {borrados} {(borrados == 1 ? "borrado queda" : "borrados quedan")} a tu decisión.";
        string? impide = choques > 0 ? null : bajan == 0 && suben > 0 ? c.Impide(Sentido.Llevar) : suben == 0 && bajan > 0 ? c.Impide(Sentido.Traer) : null;
        if (impide != null) (texto, confianza) = ($"Solo hay cambios {(bajan == 0 ? "en este equipo" : "en el remoto")}, pero no se pueden copiar: {char.ToLowerInvariant(impide[0])}{impide[1..]}.", "baja");
        return new(texto, confianza, indicios);
    }

    // La primera versión que aparezca en un título: las entradas nuevas van arriba.
    public static Version? VersionDe(string? t) => t == null ? null : Titulos().Matches(t).Select(m => NumeroVersion().Match(m.Value)).Where(m => m.Success).Select(m => Version.TryParse(m.Groups[1].Value, out var v) ? v : null).FirstOrDefault(v => v != null);

    // La fecha más reciente de la cabecera, sin contar las futuras.
    public static DateTime? FechaDe(string? t)
    {
        if (t == null) return null;
        string cabeza = string.Join('\n', t.ReplaceLineEndings("\n").Split('\n').Take(40));
        var fechas = FechaIso().Matches(cabeza).Select(m => DateTime.TryParseExact(m.Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : (DateTime?)null)
            .Concat(FechaLarga().Matches(cabeza).Select(m =>
            {
                int mes = Array.IndexOf(Meses, m.Groups[2].Value.ToLowerInvariant()) + 1, dia = int.Parse(m.Groups[1].Value), ano = int.Parse(m.Groups[3].Value);
                return mes > 0 && ano > 1 && dia >= 1 && dia <= DateTime.DaysInMonth(ano, mes) ? new DateTime(ano, mes, dia) : (DateTime?)null;
            })).Where(d => d <= DateTime.Today.AddDays(1)).ToList();
        return fechas.Count == 0 ? null : fechas.Max();
    }

    public static (int abiertas, int hechas) Tareas(string? t) => t == null ? (0, 0) : (Abierta().Count(t), Hecha().Count(t));

    [GeneratedRegex(@"^#{1,3} .*$", RegexOptions.Multiline)] private static partial Regex Titulos();
    [GeneratedRegex(@"(?<![\d.\-])v?(\d+\.\d+(?:\.\d+)?)(?![\d.])", RegexOptions.IgnoreCase)] private static partial Regex NumeroVersion();
    [GeneratedRegex(@"\b\d{4}-\d{2}-\d{2}\b")] private static partial Regex FechaIso();
    [GeneratedRegex(@"\b(\d{1,2}) de ([a-záéíóú]+) de (\d{4})\b", RegexOptions.IgnoreCase)] private static partial Regex FechaLarga();
    [GeneratedRegex(@"^\s*[-*] \[ \]", RegexOptions.Multiline)] private static partial Regex Abierta();
    [GeneratedRegex(@"^\s*[-*] \[[xX]\]", RegexOptions.Multiline)] private static partial Regex Hecha();
}
