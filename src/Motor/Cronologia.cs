using System.Globalization;
using System.Text.RegularExpressions;

namespace CopiaInteligente.Motor;

public enum Hizo { Copiar, Sincronizar, Traer, Llevar, Restaurar, SinTerminar }

// Una copia o una restauración, con las versiones que guardó y que todavía existen.
public record Hecho(DateTime Cuando, string Equipo, Hizo Que, string? Sello, int Subidos, int Bajados, int Borrados, int Conflictos, int Errores, List<VersionGuardada> Versiones)
{
    public DateTime Caduca => Cuando + Sincronizador.Conservar;
}

// Une lo que cuenta copia.md con las versiones guardadas que se encuentran.
public static partial class Cronologia
{
    public static List<Hecho> Unir(string carpetaLocal, IReadOnlyCollection<VersionGuardada> versiones)
    {
        string f = Path.Combine(carpetaLocal, Exclusiones.Ficha), texto = File.Exists(f) ? File.ReadAllText(f) : "";
        var libres = versiones.ToLookup(v => v.Sello);
        var usados = new HashSet<string>();
        var res = new List<Hecho>();

        // El sentido y las restauraciones solo constan en el registro; una fecha y un equipo identifican la copia.
        var sentidos = new Dictionary<(string, string), Hizo>();
        foreach (var l in Fichas.LeerRegistro(texto))
        {
            if (LineaRegistro().Match(l) is not { Success: true } m || !Fecha(m.Groups[1].Value, out var cuando)) continue;
            string equipo = m.Groups[2].Value;
            if (!m.Groups[3].Value.StartsWith("restaurar")) { sentidos[(m.Groups[1].Value, equipo)] = m.Groups[3].Value switch { "traer" => Hizo.Traer, "llevar" => Hizo.Llevar, _ => Hizo.Sincronizar }; continue; }
            // Una restauración anota de dónde recupera, no dónde guardó lo que había: se reconoce por la hora.
            var suya = versiones.Where(v => !v.EnDestino && v.Cuando == cuando && v.Equipo == Sincronizador.Limpio(equipo)).ToList();
            foreach (var v in suya) usados.Add(v.Sello);
            _ = int.TryParse(m.Groups[4].Value, out int n);
            res.Add(new(cuando, equipo, Hizo.Restaurar, suya.Count > 0 ? suya[0].Sello : null, 0, n, 0, 0, 0, suya));
        }
        foreach (var c in Sincronizador.Historial(carpetaLocal))
        {
            if (!Fecha(c[0], out var cuando)) continue;
            int N(int i) => int.TryParse(c[i], out int n) ? n : 0;
            string? sello = c[12] == "—" ? null : c[12];
            if (sello != null) usados.Add(sello);
            res.Add(new(cuando, c[1], sentidos.GetValueOrDefault((c[0], c[1]), Hizo.Copiar), sello, N(5), N(6), N(7), N(8), N(9), sello == null ? [] : [.. libres[sello]]));
        }
        // Lo guardado por una copia que se cortó no llegó a anotarse, pero se puede recuperar igual.
        foreach (var g in libres.Where(g => !usados.Contains(g.Key))) res.Add(new(g.First().Cuando, g.First().Equipo, Hizo.SinTerminar, g.Key, 0, 0, 0, 0, 0, [.. g]));
        return [.. res.OrderByDescending(x => x.Cuando)];
    }

    static bool Fecha(string utc, out DateTime local)
    {
        bool bien = DateTime.TryParseExact(utc, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out local);
        return bien;
    }

    [GeneratedRegex(@"^- (\d{4}-\d\d-\d\d \d\d:\d\d:\d\d) · `([^`]*)` · (sincronizar|traer|llevar|restaurar desde `[^`]*` \((\d+)\))")]
    private static partial Regex LineaRegistro();
}
