namespace CopiaInteligente.Motor;

public enum Caso { Igual, NuevoAqui, NuevoRemoto, Conflicto, SoloAqui, SoloRemoto, BorradoAqui, BorradoRemoto, Ilegible }

// Subir deja el remoto como este equipo; Bajar, al revés. Si el lado de origen no existe, equivale a borrar en el otro.
public enum Accion { Subir, Bajar, ConservarAmbos, NoTocar }

// Ruta siempre relativa y con «/».
public record Entrada(string Ruta, long Tamano, DateTime FechaUtc)
{
    public bool Igual(Entrada? otra) => otra != null && Tamano == otra.Tamano && FechaUtc == otra.FechaUtc;
}

// Traer y Llevar solo tocan un lado; en un conflicto gana el lado de origen. Ninguno propaga borrados.
public enum Sentido { Sincronizar, Traer, Llevar }

public class Linea
{
    public required string Ruta { get; init; }
    public required Caso Caso { get; init; }
    public Entrada? Local { get; init; }
    public Entrada? Remoto { get; init; }
    public string? HuellaLocal { get; init; }
    public string? HuellaRemota { get; init; }
    public string? Nota { get; set; }
    // Cambió sin que cambiaran su tamaño ni su fecha: solo se ve al comparar por contenido.
    public bool Oculto { get; init; }
    public Accion Accion { get; set; } = Accion.NoTocar;
    // Elegida por quien copia, no por el programa.
    public bool AMano { get; set; }
    // Lo propuesto al comparar, para volver a ello al cambiar de sentido.
    internal (Accion Accion, string? Nota) Propuesta { get; set; }
    // Escribe o borra en este equipo.
    public bool TocaLocal => Caso is not (Caso.Igual or Caso.Ilegible) && (Accion == Accion.Bajar || (Accion == Accion.ConservarAmbos && Remoto != null));
    public bool Sube => Accion == Accion.Subir || (Accion == Accion.ConservarAmbos && Local != null);
    // Tamaño del archivo que viaja; un borrado no mueve nada.
    public long Tamano => Caso is Caso.Igual or Caso.Ilegible || Accion == Accion.NoTocar || EsBorrado ? 0 : (Sube ? Local : Remoto)?.Tamano ?? 0;
    // Escribe o borra en el destino.
    public bool TocaRemoto => Caso is not (Caso.Igual or Caso.Ilegible) && (Accion == Accion.Subir || (Accion == Accion.ConservarAmbos && Local != null));
    public bool EsBorrado => (Accion == Accion.Subir && Local == null && Remoto != null) || (Accion == Accion.Bajar && Remoto == null && Local != null);
}

public enum Fase { Empieza, Avanza, Termina, Falla }
// Un aviso por archivo al empezar y otro al acabar; entre medias, los bytes que lleva. Llegan desde varios hilos.
public record Avance(Fase Fase, Linea Linea, int Hechos, int Total, long Bytes = 0);

// Avance de una comparación. Caso es nulo antes de decidir; Cuenta son los archivos leídos o, en el cruce, el total.
public enum Etapa { Aqui, Remoto, Cruce }
public readonly record struct Mirada(Etapa Etapa, string Ruta, Caso? Caso, int Cuenta);

public class Escaneo
{
    public Dictionary<string, Entrada> Archivos { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string> Excluidos { get; } = [];
    public List<string> Avisos { get; } = [];
    public List<Entrada> Temporales { get; } = [];
    public HashSet<string> Ambiguos { get; } = new(StringComparer.OrdinalIgnoreCase);

    public void Anadir(Entrada e)
    {
        if (Ambiguos.Contains(e.Ruta)) return;
        if (Archivos.TryAdd(e.Ruta, e)) return;
        Archivos.Remove(e.Ruta);
        Ambiguos.Add(e.Ruta);
        Avisos.Add($"Hay varios archivos que solo se diferencian en mayúsculas: {e.Ruta}. No se tocan.");
    }
}

public class Comparacion
{
    public required List<Linea> Lineas { get; init; }
    public required List<string> Avisos { get; init; }
    public required Escaneo Local { get; init; }
    public required Escaneo Remoto { get; init; }
    public required bool PrimeraVez { get; init; }
    public required Configuracion Config { get; init; }
    // copia.md cambió en los dos lados: no se reescribe hasta que el usuario lo resuelva.
    public required bool ConfigEnConflicto { get; init; }
    // copia.md del destino al comparar; si cambia antes de copiar, hay que volver a comparar.
    public required string? ConfigRemota { get; init; }
    public required string? ConfigLocal { get; init; }
    // copia.md no es igual en los dos lados: aunque no haya archivos que copiar, hay que actualizarlo.
    public required bool FichaPendiente { get; init; }
    // Lo que permite «Sentido permitido» de copia.md, y quién tiene la reserva si no es este equipo.
    public required bool PermiteTraer { get; init; }
    public required bool PermiteLlevar { get; init; }
    public required string? Reservado { get; init; }
    public required bool PorContenido { get; init; }
    public int Ocultos => Lineas.Count(x => x.Oculto);
    public Sentido Sentido { get; internal set; }
    public int Ilegibles => Lineas.Count(x => x.Caso == Caso.Ilegible);
    public int EnLaNube => Lineas.Count(x => x.Caso == Caso.Ilegible && x.Nota == Motivos.Nube);
    // Nulo si se puede elegir ese sentido.
    public string? Impide(Sentido s) => s == Sentido.Traer && !PermiteTraer ? "copia.md solo permite llevar" : s != Sentido.Llevar ? null : !PermiteLlevar ? "copia.md solo permite traer" : Reservado != null ? $"Reservado para {Reservado}" : null;
}

// Explica un fallo con un archivo sin repetir su ruta, para poder agrupar los iguales.
public static class Motivos
{
    public const string Nube = "solo está en la nube y OneDrive no está en marcha";
    public static bool EsNube(Exception ex) => (ex.HResult & 0xFFFF) == 362 && (uint)ex.HResult >> 16 == 0x8007;
    public static string De(Exception ex) => EsNube(ex) ? Nube : ex.HResult switch
    {
        unchecked((int)0x80070020) or unchecked((int)0x80070021) => "otro programa lo tiene abierto",
        unchecked((int)0x80070005) when ex is UnauthorizedAccessException => "sin permiso para leerlo o cambiarlo",
        unchecked((int)0x80070070) or unchecked((int)0x80070027) => "no queda espacio en el disco",
        _ => System.Text.RegularExpressions.Regex.Replace(ex.Message, @"\s*:?\s*'[^']*[\\/][^']*'\.?$", "").Trim(),
    };
}

// Una carpeta de _versiones: lo que se sustituyó en una copia o una restauración.
public record VersionGuardada(string Sello, bool EnDestino, DateTime Cuando, string Equipo) { public DateTime Caduca => Cuando + Sincronizador.Conservar; }
// Una carpeta de un destino. Con Hay y sin Config, su copia.md no se puede leer o no es del programa.
public record FichaRemota(string Nombre, bool Hay, Configuracion? Config, string[]? Ultima);
public record ArchivoGuardado(Entrada Guardado, Entrada? Actual, bool Igual);

public class Resultado
{
    public int Subidos, Bajados, Borrados, Conflictos;
    public long Bytes;
    public List<string> Errores { get; } = [];
    public List<string> Avisos { get; } = [];
    public bool Correcto => Errores.Count == 0;
}

public class DestinoNoDisponible(string mensaje) : IOException(mensaje);
// El servidor o el disco responden, pero la carpeta base no existe: se puede ofrecer crearla.
public class FaltaCarpeta(string mensaje) : DestinoNoDisponible(mensaje);
public class SentidoNoPermitido(string motivo) : IOException($"No se puede copiar en ese sentido: {motivo}.");
public class ProyectoReservado(string equipo) : IOException($"El proyecto está reservado para {equipo}: desde aquí solo se puede bajar.");
public class ProyectoBloqueado(string mensaje) : IOException(mensaje);
public class CambioDuranteLaCopia(string ruta) : IOException($"{ruta} ha cambiado desde la comparación; no se ha tocado.");

// Lo cumplen las carpetas locales y SMB (Carpeta) y lo cumplirá SFTP.
public interface IAlmacen
{
    string Nombre { get; }
    void Comprobar();
    // «visto» recibe cuántos archivos van y el último, para enseñar el avance.
    // Si una carpeta no se puede leer, lanza: darla por vacía haría pasar sus archivos por borrados.
    Escaneo Listar(string carpeta, Exclusiones excluir, CancellationToken parar, Action<int, string>? visto = null);
    Entrada? Info(string ruta);
    Stream Leer(string ruta);
    // Escribe con nombre temporal, comprueba lo escrito, llama a antesDeSustituir y renombra. Devuelve la huella SHA-256.
    string Escribir(string ruta, Stream origen, DateTime? fechaUtc, Action? antesDeSustituir, CancellationToken parar);
    // Falso si ya existía.
    bool CrearNuevo(string ruta, string contenido);
    void Borrar(string ruta);
    List<string> Subcarpetas(string ruta);
    void BorrarCarpeta(string ruta);
}
