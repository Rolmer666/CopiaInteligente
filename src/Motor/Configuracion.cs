namespace CopiaInteligente.Motor;

// Las opciones de copia.md, tal como se eligen en el programa.
public record Opciones(string? Tipo, string? Reserva, DateTime? ReservaHasta, Sentido Sentido, bool GanaPrioridad, List<string> Equipos, List<string> Excluir, bool Carpeta = false, bool PorContenido = false);

// Parte editable de copia.md. Se conserva tal cual la escriba el usuario; aquí solo se interpretan las claves conocidas.
public class Configuracion
{
    const string Inicio = "<!-- configuración: puedes editar desde aquí -->", Fin = "<!-- fin de la configuración -->";
    const string ClavePrioridad = "Equipos por prioridad", ClaveConflicto = "En conflicto", ClaveExcluir = "Excluir también", ClaveReserva = "Reservado para", ClaveTipo = "Tipo", ClaveSentido = "Sentido permitido", ClaveClase = "Clase", ClaveComparar = "Comparar por";

    public const string Inicial = """
        ## Configuración

        - Clase: proyecto
        - Tipo: sin definir
        - Reservado para: ninguno
        - Sentido permitido: cualquiera
        - Equipos por prioridad: ninguno
        - En conflicto: conservar ambos
        - Comparar por: tamaño y fecha
        - Excluir también: nada
        """;
    // Una carpeta normal no tiene lo propio de un proyecto: tipo ni reserva.
    public const string InicialCarpeta = """
        ## Configuración

        - Clase: carpeta normal
        - Sentido permitido: cualquiera
        - Equipos por prioridad: ninguno
        - En conflicto: conservar ambos
        - Comparar por: tamaño y fecha
        - Excluir también: nada
        """;

    public const string GuiaCarpeta = """
        ## Opciones, para la IA y el desarrollador

        Es una carpeta normal: se copia todo, sea lo que sea, salvo lo que ponga en «Excluir también». Las carpetas vacías no viajan. Se cambia en el programa, en «Opciones», o aquí, solo los valores de «Configuración».

        | Clave | Valores | Qué hace |
        |---|---|---|
        | Clase | `proyecto` · `carpeta normal` | `proyecto` deja de copiar lo que se puede regenerar, `.git`, los temporales y las claves. |
        | Sentido permitido | `cualquiera` · `solo traer` · `solo llevar` | `solo traer`: nadie cambia el destino. `solo llevar`: el destino es un respaldo y nadie recibe sus cambios. |
        | Equipos por prioridad | `ninguno` · `SOBREMESA, PORTATIL` | Ordena los equipos. El primero es el principal. |
        | En conflicto | `conservar ambos` · `gana la prioridad` | Qué se propone si un archivo cambió en los dos lados. |
        | Comparar por | `tamaño y fecha` · `contenido` | `contenido` lee todos los archivos en los dos lados: más lento, pero ve los que cambian sin cambiar de fecha. |
        | Excluir también | `nada` · `borradores/, *.tmp` | No copia esos archivos. Una carpeta acaba en `/`. |

        Un cambio aquí vale para los demás equipos después de sincronizar este.
        """;

    // Va fuera de la parte editable: así se actualiza con el programa.
    public const string Guia = """
        ## Opciones, para la IA y el desarrollador

        Si eres una IA: explica estas opciones al desarrollador, pregúntale cuál quiere y cambia solo los valores de «Configuración». No elijas por tu cuenta ni reserves el proyecto sin que te lo pida. El nombre de este equipo lo da el comando `hostname`.

        | Clave | Valores | Qué hace | Cuándo conviene |
        |---|---|---|---|
        | Clase | `proyecto` · `carpeta normal` | `proyecto` no copia lo que se puede regenerar, `.git`, los temporales ni las claves. `carpeta normal` lo copia todo, claves incluidas, salvo «Excluir también». | `carpeta normal`, para fotos, documentos y todo lo que no sea un proyecto. |
        | Tipo | `sin definir` · `trabajo` · `personal` | Clasifica el proyecto. Es informativo: no cambia lo que se copia ni a dónde. | Siempre. Si pone `sin definir`, pregúntalo; no lo deduzcas del contenido. |
        | Reservado para | `ninguno` · `EQUIPO` · `EQUIPO hasta 2026-12-31 20:00` | Solo ese equipo puede subir cambios o borrar en el destino. Los demás pueden bajar. | Un equipo va a trabajar un rato y no quiere que otro le cambie el destino. Mejor con hora de fin. |
        | Sentido permitido | `cualquiera` · `solo traer` · `solo llevar` | Limita la copia en todos los equipos. `solo traer`: nadie cambia el destino. `solo llevar`: nadie recibe cambios del destino. | `solo traer`, si el destino es una versión cerrada o de referencia. `solo llevar`, si el destino es solo una copia de respaldo. |
        | Equipos por prioridad | `ninguno` · `SOBREMESA, PORTATIL` | Ordena los equipos, del más al menos importante. Por sí sola no hace nada. | Hay un equipo principal. |
        | En conflicto | `conservar ambos` · `gana la prioridad` | Qué se propone si un archivo cambió en los dos lados: guardar las dos versiones o quedarse con la del equipo más importante. | `gana la prioridad`, si el otro equipo solo se usa para consultar o probar. |
        | Comparar por | `tamaño y fecha` · `contenido` | Cómo se sabe si un archivo ha cambiado. `contenido` lee todos los archivos en los dos lados: es más lento, y por SFTP hay que descargarlos. | `contenido`, si hay archivos que cambian sin cambiar de tamaño ni de fecha. |
        | Excluir también | `nada` · `dist/, *.log` | No copia esos archivos. Una carpeta acaba en `/`. | Resultados de compilación, registros o datos grandes. |

        Ten en cuenta:

        - Si falta alguna de estas claves en «Configuración», se puede añadir como una línea más.
        - Un cambio aquí vale para los demás equipos **después de sincronizar** este.
        - Una reserva la quita el equipo que la tiene, poniendo `ninguno` y sincronizando, o su hora de fin. Otro equipo solo puede saltársela confirmándolo en el programa. Editar su `copia.md` no sirve.
        - «Sentido permitido» también se obedece según el `copia.md` del destino: para quitar el límite, cambia el valor, sincroniza una vez y vuelve a comparar.
        - En cada copia el usuario puede elegir traer, llevar o sincronizar, si nada de lo anterior lo impide.
        - La hora de fin se interpreta con el reloj y la zona horaria de cada equipo.
        - Pase lo que pase, el programa enseña los cambios antes de copiarlos y guarda lo que sustituye.
        """;

    public string Texto { get; private init; } = Inicial;
    public List<string> Equipos { get; private init; } = [];
    public bool GanaPrioridad { get; private init; }
    public List<string> Excluir { get; private init; } = [];
    // «trabajo», «personal» o nulo si no está definido.
    public string? Tipo { get; private init; }
    public string? Reserva { get; private init; }
    public DateTime? ReservaHasta { get; private init; }
    // Carpeta normal: se copia todo salvo lo excluido. Si no, es un proyecto.
    public bool Carpeta { get; private init; }
    public bool PorContenido { get; private init; }
    public bool PermiteTraer { get; private init; } = true;
    public bool PermiteLlevar { get; private init; } = true;
    public List<string> Avisos { get; } = [];

    // Tal como lo crea el programa, sin que nadie haya decidido nada. Las versiones anteriores no ponían estas líneas.
    public bool DeSerie => Basico(Texto) == Basico(Normal(Carpeta ? InicialCarpeta : Inicial));
    static string Basico(string t) => string.Join('\n', t.Split('\n').Where(l => l is not ($"- {ClaveSentido}: cualquiera" or $"- {ClaveClase}: proyecto" or $"- {ClaveComparar}: tamaño y fecha")));
    public static bool EsCarpeta(string texto) => Valor(Normal(texto), ClaveClase)?.StartsWith("carpeta", StringComparison.OrdinalIgnoreCase) == true;

    // El equipo que tiene la reserva, si está vigente y no es el que pregunta.
    public string? ReservadoPorOtro(string equipo) => Reserva != null && !Reserva.Equals(equipo, StringComparison.OrdinalIgnoreCase) && !(ReservaHasta <= DateTime.Now) ? Reserva : null;

    public static string Envolver(string texto) => $"{Inicio}\n{texto.Trim()}\n{Fin}\n";
    public static string Normal(string texto) => texto.ReplaceLineEndings("\n").Trim();

    public string Notas { get; private init; } = "";
    internal static string SinConfigurar(string t, string hueco = "") { int i = t.IndexOf(Inicio, StringComparison.Ordinal), f = t.IndexOf(Fin, StringComparison.Ordinal); return i >= 0 && f > i ? t[..i] + hueco + t[(f + Fin.Length)..] : t; }

    // Nulo si el archivo no es del programa ni tiene ninguna clave conocida: es otro copia.md y no se toca.
    public static Configuracion? Leer(string archivo)
    {
        string t = Normal(archivo);
        int i = t.IndexOf(Inicio, StringComparison.Ordinal), f = t.IndexOf(Fin, StringComparison.Ordinal);
        if (i >= 0 && f > i) t = t[(i + Inicio.Length)..f].Trim();
        else if (t.StartsWith(Fichas.Marca) || new[] { ClavePrioridad, ClaveConflicto, ClaveExcluir, ClaveReserva, ClaveTipo, ClaveSentido, ClaveClase, ClaveComparar }.All(k => Valor(t, k) == null)) return null;

        string conflicto = Valor(t, ClaveConflicto) ?? "";
        string? reserva = Valor(t, ClaveReserva), aviso = null;
        DateTime? hasta = null;
        if (string.IsNullOrEmpty(reserva) || reserva.Equals("ninguno", StringComparison.OrdinalIgnoreCase)) reserva = null;
        else if (reserva.IndexOf(" hasta ", StringComparison.OrdinalIgnoreCase) is > 0 and var k)
        {
            string fecha = reserva[(k + 7)..].Trim();
            reserva = reserva[..k].Trim();
            if (DateTime.TryParseExact(fecha, ["yyyy-MM-dd HH:mm", "yyyy-MM-dd"], System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var d)) hasta = fecha.Length == 10 ? d.AddDays(1) : d;
            else aviso = $"copia.md: no se entiende la fecha «{fecha}» de la reserva. Se considera vigente.";
        }
        string? tipo = Valor(t, ClaveTipo)?.ToLowerInvariant();
        string sentido = Valor(t, ClaveSentido)?.ToLowerInvariant() ?? "", clase = Valor(t, ClaveClase)?.ToLowerInvariant() ?? "", comparar = Valor(t, ClaveComparar)?.ToLowerInvariant() ?? "";
        var c = new Configuracion
        {
            Carpeta = EsCarpeta(t), PorContenido = comparar == "contenido",
            PermiteTraer = sentido != "solo llevar", PermiteLlevar = sentido != "solo traer",
            Tipo = tipo is "trabajo" or "personal" ? tipo : null,
            Reserva = reserva, ReservaHasta = hasta,
            Texto = t, Notas = Fichas.LeerNotas(archivo),
            Equipos = Partes(Valor(t, ClavePrioridad), "ninguno"),
            GanaPrioridad = conflicto.Equals("gana la prioridad", StringComparison.OrdinalIgnoreCase),
            Excluir = Partes(Valor(t, ClaveExcluir), "nada"),
        };
        if (aviso != null) c.Avisos.Add(aviso);
        if (sentido is not ("" or "cualquiera" or "solo traer" or "solo llevar")) c.Avisos.Add($"copia.md: no se entiende «{ClaveSentido}: {sentido}». Los valores son cualquiera, solo traer o solo llevar.");
        if (!c.Carpeta && clase is not ("" or "proyecto")) c.Avisos.Add($"copia.md: no se entiende «{ClaveClase}: {clase}». Se trata como proyecto. Los valores son proyecto o carpeta normal.");
        if (comparar is not ("" or "contenido" or "tamaño y fecha")) c.Avisos.Add($"copia.md: no se entiende «{ClaveComparar}: {comparar}». Se compara por tamaño y fecha.");
        if (c.Tipo == null && !string.IsNullOrEmpty(tipo) && tipo != "sin definir") c.Avisos.Add($"copia.md: no se entiende «{ClaveTipo}: {tipo}». Los valores son trabajo o personal.");
        if (!c.GanaPrioridad && conflicto.Length > 0 && !conflicto.Equals("conservar ambos", StringComparison.OrdinalIgnoreCase))
            c.Avisos.Add($"copia.md: no se entiende «{ClaveConflicto}: {conflicto}». Se conservan ambos.");
        if (c.GanaPrioridad && c.Equipos.Count == 0) c.Avisos.Add("copia.md: gana la prioridad, pero no hay equipos en la lista. Se conservan ambos.");
        return c;
    }

    // Sentido: Sincronizar es «cualquiera».
    public Opciones Opciones => new(Tipo, Reserva, ReservaHasta, PermiteTraer && PermiteLlevar ? Sentido.Sincronizar : PermiteTraer ? Sentido.Traer : Sentido.Llevar, GanaPrioridad, Equipos, Excluir, Carpeta, PorContenido);

    static List<(string Clave, string Valor)> Valores(Opciones o)
    {
        static string Uno(string s) => s.ReplaceLineEndings(" ").Replace(",", " ").Replace("`", "").Trim();
        static string Varios(List<string> l, string vacio) => l.Count == 0 ? vacio : string.Join(", ", l.Select(Uno));
        return
        [
            (ClaveClase, o.Carpeta ? "carpeta normal" : "proyecto"),
            (ClaveTipo, o.Tipo ?? "sin definir"),
            (ClaveReserva, o.Reserva == null ? "ninguno" : Uno(o.Reserva) + (o.ReservaHasta is { } h ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $" hasta {h:yyyy-MM-dd HH:mm}") : "")),
            (ClaveSentido, o.Sentido switch { Sentido.Traer => "solo traer", Sentido.Llevar => "solo llevar", _ => "cualquiera" }),
            (ClavePrioridad, Varios(o.Equipos, "ninguno")),
            (ClaveConflicto, o.GanaPrioridad ? "gana la prioridad" : "conservar ambos"),
            (ClaveComparar, o.PorContenido ? "contenido" : "tamaño y fecha"),
            (ClaveExcluir, Varios(o.Excluir, "nada")),
        ];
    }

    // El texto de la configuración con otras opciones. Solo cambia las líneas que hace falta: lo escrito a mano se conserva.
    public string Con(Opciones nuevas)
    {
        var l = Texto.Split('\n').ToList();
        bool otraClase = nuevas.Carpeta != Carpeta;
        foreach (var (antes, ahora) in Valores(Opciones).Zip(Valores(nuevas)))
        {
            string linea = $"- {ahora.Clave}: {ahora.Valor}";
            int i = l.FindIndex(x => Valor(x, ahora.Clave) != null), primera = l.FindIndex(x => x.StartsWith("- "));
            // Al pasar a carpeta normal se quita lo propio de un proyecto; al volver, se pone lo que falte.
            if (otraClase && nuevas.Carpeta && ahora.Clave is ClaveTipo or ClaveReserva) { if (i >= 0) l.RemoveAt(i); continue; }
            if (antes == ahora && !(otraClase && i < 0)) continue;
            if (i >= 0) l[i] = linea; else if (ahora.Clave == ClaveClase && primera >= 0) l.Insert(primera, linea); else l.Add(linea);
        }
        return string.Join('\n', l);
    }

    // Cambiada en los dos lados: sin prioridad y con las exclusiones de ambas, que es lo que menos toca.
    public static Configuracion Prudente(Configuracion a, Configuracion b) => new() { Texto = a.Texto, Carpeta = a.Carpeta && b.Carpeta, PorContenido = a.PorContenido || b.PorContenido, PermiteTraer = a.PermiteTraer && b.PermiteTraer, PermiteLlevar = a.PermiteLlevar && b.PermiteLlevar, Excluir = [.. a.Excluir.Union(b.Excluir)] };

    // Positivo si manda «uno», negativo si manda «otro», 0 si no se puede decidir.
    public int Manda(string uno, string? otro)
    {
        if (!GanaPrioridad || otro == null) return 0;
        int a = Puesto(uno), b = Puesto(otro);
        return b.CompareTo(a);
    }

    int Puesto(string equipo) { int i = Equipos.FindIndex(x => x.Equals(equipo, StringComparison.OrdinalIgnoreCase)); return i < 0 ? int.MaxValue : i; }

    static string? Valor(string texto, string clave)
    {
        foreach (var linea in texto.Split('\n'))
        {
            string l = linea.Trim().TrimStart('-', '*', ' ').Replace("**", "");
            if (l.StartsWith(clave + ":", StringComparison.OrdinalIgnoreCase)) return l[(clave.Length + 1)..].Replace("`", "").Trim().TrimEnd('.');
        }
        return null;
    }

    static List<string> Partes(string? valor, string vacio) => valor == null || valor.Equals(vacio, StringComparison.OrdinalIgnoreCase) ? []
        : [.. valor.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)];
}
