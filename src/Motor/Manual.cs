using System.Text;

namespace CopiaInteligente.Motor;

public record OpcionCli(string Nombre, string? Valor, string Que);
public record OrdenCli(string Nombre, string Argumentos, string Que, string Cambia, OpcionCli[] Opciones);

// Las órdenes de copia.exe. De aquí salen el manual de copia.md, «copia ayuda» y la comprobación de lo que se escribe.
public static class Manual
{
    static readonly OpcionCli porContenido = new("por-contenido", null, "Compara leyendo todos los archivos en los dos lados, solo esta vez. Ve los que cambiaron sin cambiar de tamaño ni de fecha. Es más lento");

    static readonly OpcionCli[] alCopiar =
    [
        new("simular", null, "Enseña lo que haría, sin tocar nada"),
        new("conflictos", "saltar, ambos, destino, equipo o reciente", "Qué hacer si un archivo cambió en los dos lados. Si no se pone: al traer o llevar, `saltar`; al sincronizar, lo que diga «En conflicto». `reciente` deja la versión con la fecha más nueva. `ambos` solo vale al sincronizar"),
        new("borrar", null, "Borra también en el otro lado lo que se borró en uno. Si no se pone, no se borra nada"),
        new("recuperar", null, "Vuelve a copiar lo que se borró en un lado"),
        new("en", "carpeta o archivo", "Aplica `--borrar`, `--recuperar` y `--conflictos` solo ahí: `web/antiguo`. Se puede repetir"),
        new("si", null, "No pide confirmación. Hace falta si no hay nadie delante de la terminal"),
        new("hilos", "número", "Archivos a la vez, solo en esta copia"),
        new("todos", null, "Solo con `sincronizar`: todos los proyectos. Los que tienen conflictos no se tocan; con `--conflictos saltar` se copia lo demás. No borra nada"),
        porContenido,
    ];

    public static readonly OpcionCli[] Comunes =
    [
        new("proyecto", "nombre", "Otra forma de decir el proyecto"),
        new("json", null, "Devuelve datos para programas"),
        new("ayuda", null, "Explica la orden"),
    ];

    public static readonly OrdenCli[] Ordenes =
    [
        new("estado", "[proyecto]", "Compara y resume las diferencias", "Nada", [new("todos", null, "Compara todos los proyectos"), porContenido]),
        new("diferencias", "[proyecto]", "Lista los archivos distintos y lo que se propone", "Nada", [porContenido]),
        new("traer", "[proyecto]", "Trae a este equipo lo más reciente del destino", "Este equipo", alCopiar),
        new("llevar", "[proyecto]", "Lleva al destino lo más reciente de este equipo", "El destino", alCopiar),
        new("sincronizar", "[proyecto]", "Las dos cosas", "Los dos lados", alCopiar),
        new("opciones", "[proyecto]", "Enseña las opciones de este copia.md o las cambia", "copia.md",
        [
            new("clase", "proyecto o carpeta", "Clave «Clase». Un proyecto no copia lo regenerable, `.git`, los temporales ni las claves; una carpeta normal lo copia todo"),
            new("tipo", "trabajo, personal o sin-definir", "Clave «Tipo»"),
            new("reservar", "2h, \"2027-01-31 21:00\" o siempre", "Clave «Reservado para», para este equipo"),
            new("liberar", null, "Quita la reserva de este equipo"),
            new("sentido", "cualquiera, traer o llevar", "Clave «Sentido permitido»"),
            new("prioridad", "EQUIPO1,EQUIPO2 o ninguno", "Clave «Equipos por prioridad»"),
            new("en-conflicto", "ambos o prioridad", "Clave «En conflicto»"),
            new("comparar", "fecha o contenido", "Clave «Comparar por»"),
            new("excluir", "patrón", "Añade a «Excluir también»: `datos/` o `*.bak`"),
            new("incluir", "patrón", "Lo quita de «Excluir también»"),
            new("nota", "\"texto\"", "Añade una línea a «Notas»"),
            new("usar", "equipo o destino", "Si las opciones se cambiaron en los dos lados, cuáles valen"),
        ]),
        new("programar", "[proyecto]", "Copia sola cada cierto tiempo, con el Programador de tareas de Windows. Sin proyecto, todos. Sin opciones, enseña lo programado", "Las tareas de Windows",
        [
            new("cada", "dia, sesion o 2h", "Cada cuánto: una vez al día, al iniciar sesión en Windows o cada tantas horas (de 1h a 23h). Sustituye lo que hubiera para lo mismo"),
            new("a", "20:00", "La hora, con `--cada dia`"),
            new("pausar", null, "Deja de copiar sin perder el horario"),
            new("reanudar", null, "Vuelve a activarla"),
            new("ahora", null, "La ejecuta en este momento, sin esperar a que acabe"),
            new("quitar", null, "La quita. No borra archivos"),
        ]),
        new("historial", "[proyecto]", "Copias hechas y qué se puede recuperar", "Nada", []),
        new("restaurar", "<copia> [archivos]", "Recupera archivos de una copia del historial. Sin archivos, todos", "Este equipo",
            [new("lado", "equipo o destino", "De qué lado era lo guardado, si la copia guardó los dos"), new("simular", null, "Enseña lo que haría, sin tocar nada"), new("si", null, "No pide confirmación")]),
        new("proyectos", "", "Lista los proyectos y las carpetas", "Nada", []),
        new("buscar", "[carpeta]", "Busca proyectos en una carpeta y dice el estado de cada uno. Sin ella, en las que tenga la ventana. Con `--destinos`, mira en los destinos", "Nada",
            [new("destinos", null, "Dice qué carpetas hay en los destinos y no en este equipo, con la orden para traer cada una. Detrás se puede escribir una conexión; sin ella, mira en todas")]),
        new("anadir", "<carpeta>", "Añade un proyecto o una carpeta normal", "Ajustes", [new("clase", "proyecto o carpeta", "Qué es. Si no se pone, lo pregunta; si no hay nadie delante de la terminal, proyecto"), new("nombre", "nombre", "Su carpeta en el destino; el mismo en todos los equipos"), new("destino", "conexión", "Destino de prioridad 1"), new("segundo", "conexión", "Destino de prioridad 2"), new("traer", null, "Trae lo que ya hay en el destino y crea la carpeta si no existe. Si la carpeta ya tiene archivos, solo la añade")]),
        new("quitar", "<proyecto>", "Lo quita de la lista. No borra archivos", "Ajustes", []),
        new("destinos", "[proyecto]", "Enseña o cambia los destinos", "Ajustes", [new("destino", "conexión o ninguno", "Prioridad 1"), new("segundo", "conexión o ninguno", "Prioridad 2")]),
        new("conexiones", "", "Lista las conexiones ya configuradas", "Nada", [new("probar", null, "Comprueba si responden")]),
        new("hilos", "[local, smb o sftp] [número o recomendado]", "Enseña o cambia cuántos archivos se copian a la vez", "Ajustes", []),
        new("tema", "[windows, claro u oscuro]", "Enseña o cambia el tema de la ventana", "Ajustes", []),
        new("actualizar", "", "Busca una versión nueva en GitHub, enseña las mejoras y la instala", "El programa", [new("simular", null, "Solo dice si la hay"), new("si", null, "No pide confirmación")]),
        new("ayuda", "[orden]", "Este manual", "Nada", []),
    ];

    static string Uso(OrdenCli o) => $"{o.Nombre} {o.Argumentos}".Trim();
    static string Uso(OpcionCli o) => $"--{o.Nombre}" + (o.Valor == null ? "" : $" <{o.Valor}>");

    static void Tabla(StringBuilder s, string cabecera, IEnumerable<OpcionCli> l)
    {
        s.AppendLine($"| Opción | {cabecera} |").AppendLine("|---|---|");
        foreach (var o in l) s.AppendLine($"| `{Uso(o)}` | {o.Que} |");
        s.AppendLine();
    }

    public static string Texto { get; } = Escribir();
    static string Escribir()
    {
        var s = new StringBuilder();
        s.AppendLine("### Línea de comandos: copia.exe").AppendLine();
        s.AppendLine("Hace lo mismo que la ventana, desde una terminal o desde una IA, y usa los mismos ajustes. Está en la carpeta del programa; si no la conoces, mira en `%LOCALAPPDATA%\\CopiaInteligente` o pregunta al desarrollador.").AppendLine();
        s.AppendLine("Uso: `copia <orden> [proyecto] [opciones]`. Sin proyecto, vale el de la carpeta en la que estás.").AppendLine();
        s.AppendLine("| Orden | Qué hace | Qué cambia |").AppendLine("|---|---|---|");
        foreach (var o in Ordenes) s.AppendLine($"| `{Uso(o)}` | {o.Que} | {o.Cambia} |");
        s.AppendLine();
        s.AppendLine("#### Opciones de traer, llevar y sincronizar").AppendLine();
        Tabla(s, "Qué hace", alCopiar);
        foreach (var o in Ordenes.Where(o => o.Opciones.Length > 0 && o.Opciones != alCopiar)) { s.AppendLine($"#### Opciones de {o.Nombre}").AppendLine(); Tabla(s, "Qué hace", o.Opciones); }
        s.AppendLine("#### Opciones de todas las órdenes").AppendLine();
        Tabla(s, "Qué hace", Comunes);
        s.AppendLine("Una conexión se escribe como sale en `copia conexiones`, o nueva: `\\\\servidor\\recurso`, `D:\\Copias` o `sftp://usuario@servidor/carpeta`.").AppendLine();
        s.AppendLine("Código de salida: 0, bien · 1, `estado` o `diferencias` han encontrado diferencias · 2, queda algo por revisar o sin copiar · 3, el destino no responde · 4, lo impide copia.md u otro equipo está copiando · 5, la orden está mal escrita o no se puede hacer.").AppendLine();
        s.AppendLine("#### Automatizar").AppendLine();
        s.AppendLine("Al terminar una tarea o al compilar, en PowerShell y desde la carpeta del proyecto. No borra nada y se salta los conflictos:").AppendLine();
        s.AppendLine("```powershell").AppendLine("& \"$env:LOCALAPPDATA\\CopiaInteligente\\copia.exe\" llevar --si").AppendLine("if ($LASTEXITCODE -ne 0) { \"Revisa la copia: código $LASTEXITCODE\" }").AppendLine("```").AppendLine();
        s.AppendLine("A una hora fija o cada cierto tiempo:").AppendLine();
        s.AppendLine("```powershell").AppendLine("& \"$env:LOCALAPPDATA\\CopiaInteligente\\copia.exe\" programar --cada dia --a 20:00").AppendLine("```").AppendLine();
        s.AppendLine("Lo programado copia lo mismo que `sincronizar --todos --si`, o solo un proyecto si lo dices: no borra nada y no toca un proyecto con conflictos. Funciona con tu sesión de Windows iniciada, sin abrir ninguna ventana, y solo avisa si hay algo que revisar. Las contraseñas tienen que estar guardadas.").AppendLine();
        s.AppendLine("Desde otro programa, usa `--json` y mira el código de salida. Antes de automatizar, prueba la misma orden con `--simular`.").AppendLine();
        s.AppendLine("#### Reglas para una IA que use copia.exe").AppendLine();
        s.AppendLine("1. Empieza por `copia estado`. Antes de copiar usa `--simular` y enseña el resultado al desarrollador.");
        s.AppendLine("2. No uses `--borrar`, `--conflictos destino`, `--conflictos equipo`, `--conflictos reciente`, `--recuperar`, `--si`, `quitar`, `programar`, `restaurar` ni `actualizar` sin que te lo pida. Excepción: puedes usar `--si` en la orden exacta que autoricen las «Notas» de este archivo.");
        s.AppendLine("3. Si sale el código 4, no intentes saltártelo: explica la reserva, el límite o el bloqueo.");
        s.AppendLine("4. Las contraseñas no se escriben en los comandos. Si falta una, el desarrollador la escribe en la ventana o en su terminal.");
        return s.ToString();
    }

    // Para la terminal: sin marcas de tabla.
    public static string Resumen()
    {
        var s = new StringBuilder("Uso: copia <orden> [proyecto] [opciones]\nSin proyecto, vale el de la carpeta en la que estás.\n\n");
        foreach (var o in Ordenes) s.Append($"  {Uso(o),-58} {o.Que}\n");
        return s.Append("\nOpciones de cada orden: copia ayuda <orden>\nManual completo: copia ayuda todo\n").ToString();
    }
    public static string De(OrdenCli o)
    {
        var s = new StringBuilder($"copia {Uso(o)}\n{o.Que}. Cambia: {o.Cambia.ToLowerInvariant()}.\n\n");
        foreach (var x in o.Opciones.Concat(Comunes)) s.Append($"  {Uso(x)}\n      {x.Que.Replace("`", "")}\n");
        return s.ToString();
    }
}
