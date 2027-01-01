using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using CopiaInteligente.Motor;

namespace CopiaInteligente;

// Lo que dice el copia.md de un proyecto, para enseñarlo en las listas. «Cuando» es la última copia de cualquier equipo.
public record DatosFicha(string? Tipo, string? Reserva, Sentido Sentido, DateTime? Cuando, string Equipo, int Llevados, int Traidos, int Errores, bool Carpeta, bool PorContenido)
{
    static readonly ConcurrentDictionary<string, (DateTime fecha, DatosFicha? datos)> vistas = new(StringComparer.OrdinalIgnoreCase);

    // Solo se vuelve a leer si el archivo ha cambiado. Nulo si no hay, no es del programa o solo está en la nube.
    public static DatosFicha? De(string proyecto)
    {
        try
        {
            var f = new FileInfo(Path.Combine(proyecto, Exclusiones.Ficha));
            if (!f.Exists || (f.Attributes & (FileAttributes.Offline | (FileAttributes)0x400000)) != 0) return null;
            if (vistas.TryGetValue(proyecto, out var v) && v.fecha == f.LastWriteTimeUtc) return v.datos;
            var d = Leer(proyecto);
            vistas[proyecto] = (f.LastWriteTimeUtc, d);
            return d;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }

    static DatosFicha? Leer(string proyecto)
    {
        if (Sincronizador.LeerOpciones(proyecto) is not { } c) return null;
        var o = c.Opciones;
        var h = Sincronizador.Historial(proyecto).FirstOrDefault();
        DateTime? cuando = h != null && DateTime.TryParseExact(h[0], "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var t) ? t : null;
        int N(int i) => h != null && int.TryParse(h[i], out int n) ? n : 0;
        return new(o.Tipo, o.Reserva != null && !(o.ReservaHasta <= DateTime.Now) ? o.Reserva : null, o.Sentido, cuando, h?[1] ?? "", N(5), N(6), N(9), o.Carpeta, o.PorContenido);
    }

    public string Que
    {
        get
        {
            if (Cuando == null) return "";
            var l = new List<string>();
            if (Llevados > 0) l.Add(Llevados == 1 ? "1 llevado" : $"{Llevados:N0} llevados");
            if (Traidos > 0) l.Add(Traidos == 1 ? "1 traído" : $"{Traidos:N0} traídos");
            if (Errores > 0) l.Add($"{Errores:N0} con error");
            return l.Count == 0 ? "Sin archivos que copiar" : string.Join(" · ", l);
        }
    }

    public static string Dia(DateTime d)
    {
        int dias = (DateTime.Today - d.Date).Days;
        string dia = dias switch { 0 => "Hoy", 1 => "Ayer", > 1 and < 7 => d.ToString("dddd"), _ => d.ToString("dd/MM/yyyy") };
        return $"{char.ToUpper(dia[0])}{dia[1..]}, {d:HH:mm}";
    }
}
