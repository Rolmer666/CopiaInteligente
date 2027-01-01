namespace CopiaInteligente.Motor;

public enum Grupo { Borrado, Conflicto, Copiar }

// Lo que se quiere conseguir. En un borrado, la dirección de la copia depende del lado en el que se borró; la decisión, no.
public enum Decision { Propagar, Recuperar, Equipo, Destino, Reciente, Ambos, Copiar, NoTocar }

// Decidir sobre muchas líneas a la vez. Lo usan la ventana y copia.exe.
public static class Decisiones
{
    public static Grupo? GrupoDe(Linea x) => x.Caso switch
    {
        Caso.Igual or Caso.Ilegible => null,
        Caso.BorradoAqui or Caso.BorradoRemoto => Grupo.Borrado,
        Caso.Conflicto => Grupo.Conflicto,
        _ => Grupo.Copiar,
    };
    public static Decision[] De(Grupo g) => g switch
    {
        Grupo.Borrado => [Decision.Propagar, Decision.Recuperar, Decision.NoTocar],
        Grupo.Conflicto => [Decision.Equipo, Decision.Destino, Decision.Reciente, Decision.Ambos, Decision.NoTocar],
        _ => [Decision.Copiar, Decision.NoTocar],
    };
    public static string Texto(Decision d) => d switch
    {
        Decision.Propagar => "Borrar también en el otro lado", Decision.Recuperar => "Recuperar", Decision.Equipo => "Queda el de este equipo", Decision.Destino => "Queda el del remoto",
        Decision.Reciente => "Queda el más reciente", Decision.Ambos => "Conservar ambos", Decision.Copiar => "Copiar", _ => "No tocar",
    };

    // Nulo si la decisión no vale para esa línea. SFTP solo da segundos: con menos de uno de diferencia no se sabe cuál es más reciente.
    public static Accion? AccionDe(Linea x, Decision d) => (d, GrupoDe(x)) switch
    {
        (_, null) => null,
        (Decision.NoTocar, _) => Accion.NoTocar,
        (Decision.Propagar, Grupo.Borrado) => x.Caso == Caso.BorradoAqui ? Accion.Subir : Accion.Bajar,
        (Decision.Recuperar, Grupo.Borrado) => x.Caso == Caso.BorradoAqui ? Accion.Bajar : Accion.Subir,
        (Decision.Equipo, Grupo.Conflicto) => Accion.Subir,
        (Decision.Destino, Grupo.Conflicto) => Accion.Bajar,
        (Decision.Ambos, Grupo.Conflicto) => Accion.ConservarAmbos,
        (Decision.Reciente, Grupo.Conflicto) => (x.Local!.FechaUtc - x.Remoto!.FechaUtc).Duration() < TimeSpan.FromSeconds(1) ? null : x.Local.FechaUtc > x.Remoto.FechaUtc ? Accion.Subir : Accion.Bajar,
        (Decision.Copiar, Grupo.Copiar) => x.Caso is Caso.NuevoAqui or Caso.SoloAqui ? Accion.Subir : Accion.Bajar,
        _ => null,
    };

    // Borrado en un lado y cambiado después en el otro: en bloque no se borra, hay que elegirlo en su línea.
    public static bool CambioDespues(Linea x) => GrupoDe(x) == Grupo.Borrado && x.Nota != null;

    // Nulo si no se puede: entonces la línea se queda como estaba.
    public static Accion? EnBloque(Linea x, Decision d, bool traer, bool llevar)
    {
        if (d == Decision.Propagar && CambioDespues(x)) return null;
        return AccionDe(x, d) switch
        {
            Accion.Subir when !llevar => null,
            Accion.Bajar when !traer => null,
            Accion.ConservarAmbos when !traer || !llevar => null,
            var a => a,
        };
    }

    // «web/antiguo» vale para esa carpeta y todo lo de dentro, y para un archivo con esa ruta.
    public static bool Dentro(string ruta, string donde)
    {
        donde = donde.Replace('\\', '/').Trim('/');
        if (donde.StartsWith("./")) donde = donde[2..];
        return donde is "" or "." || ruta.Equals(donde, StringComparison.OrdinalIgnoreCase) || ruta.StartsWith(donde + "/", StringComparison.OrdinalIgnoreCase);
    }
}
