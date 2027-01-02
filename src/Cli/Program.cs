using System.Globalization;
using System.Text;
using System.Text.Json;
using CopiaInteligente;
using CopiaInteligente.Motor;

// La misma lógica que la ventana, en una terminal. Aquí solo se lee la orden y se escribe el resultado.
return Cli.Ejecutar(args);

class Mal(string m) : Exception(m);

static class Cli
{
    static readonly bool salidaLibre = !Console.IsOutputRedirected, hayAlguien = !Console.IsInputRedirected && !Console.IsOutputRedirected;
    static readonly bool color = salidaLibre && Environment.GetEnvironmentVariable("NO_COLOR") == null;
    static readonly CancellationTokenSource fin = new();
    static Ajustes ajustes = new();
    static Conexiones conexiones = null!;
    static Dictionary<string, string> op = [];
    static List<string> sueltos = [];
    static bool json;

    static string Pinta(int c, string t) => color ? $"\x1b[{c}m{t}\x1b[0m" : t;
    static string Rojo(string t) => Pinta(91, t);
    static string Ambar(string t) => Pinta(93, t);
    static string Verde(string t) => Pinta(92, t);
    static string Gris(string t) => Pinta(90, t);
    static void Di(string t = "") { if (!json) Console.WriteLine(t); }
    static void Datos(object o) { if (json) Console.WriteLine(JsonSerializer.Serialize(o, new JsonSerializerOptions { WriteIndented = true })); }
    static bool Hay(string k) => op.ContainsKey(k);
    static string N(int n, string uno, string varios) => n == 1 ? $"1 {uno}" : $"{n:N0} {varios}";
    static string Archivos(int n) => N(n, "archivo", "archivos");

    public static int Ejecutar(string[] args)
    {
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("es-ES");
        var antes = salidaLibre ? Console.OutputEncoding : null;
        if (salidaLibre) Console.OutputEncoding = Encoding.UTF8;
        else Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true });
        if (Console.IsErrorRedirected) Console.SetError(new StreamWriter(Console.OpenStandardError(), new UTF8Encoding(false)) { AutoFlush = true });
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; fin.Cancel(); };
        try { return Lanzar(args); }
        catch (Mal ex) { return Fallo(5, ex.Message); }
        catch (OperationCanceledException) { return Fallo(2, "Parado. Lo que ya se había copiado está completo; al repetir se sigue desde ahí."); }
        catch (Cancelado) { return Fallo(3, hayAlguien ? "Cancelado: no se ha conectado." : "Falta la contraseña o confirmar el servidor. Hazlo en la ventana («Destinos…» > «Probar conexión») o repite la orden en una terminal."); }
        catch (HuellaNoConfiada ex) { return Fallo(3, $"La huella del servidor ha cambiado y no se ha enviado la contraseña. Recibida: {ex.Huella}. Revísala en la ventana, en «Destinos…»."); }
        catch (DestinoNoDisponible ex) { return Fallo(3, ex.Message); }
        catch (Exception ex) when (ex is ProyectoBloqueado or SentidoNoPermitido or ProyectoReservado) { return Fallo(4, ex.Message); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException) { return Fallo(5, ex.Message); }
        finally { if (antes != null) try { Console.OutputEncoding = antes; } catch (IOException) { } }
    }

    static int Fallo(int codigo, string texto)
    {
        if (json) Datos(new { error = texto, codigo });
        Console.Error.WriteLine(Console.IsErrorRedirected ? texto : Rojo(texto));
        return codigo;
    }

    static int Lanzar(string[] args)
    {
        if (args.Length == 0 || args[0] is "-h" or "--help" or "/?" or "--ayuda") { Console.Write(Manual.Resumen()); return 0; }
        if (args[0] is "--version") { Console.WriteLine(typeof(Cli).Assembly.GetName().Version?.ToString(3)); return 0; }
        string nombre = args[0].ToLowerInvariant().Replace("añadir", "anadir");
        var orden = Manual.Ordenes.FirstOrDefault(o => o.Nombre == nombre) ?? throw new Mal($"No existe la orden «{args[0]}». Mira las que hay con: copia ayuda");
        var todas = orden.Opciones.Concat(Manual.Comunes).ToList();
        for (int i = 1; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--")) { sueltos.Add(args[i]); continue; }
            string k = args[i][2..].ToLowerInvariant(); string? pegado = null;
            if (k.IndexOf('=') is > 0 and var igual) { pegado = args[i][(igual + 3)..]; k = k[..igual]; }
            if (todas.FirstOrDefault(x => x.Nombre == k) is not { } o)
                throw new Mal(k.Contains("clave") || k.Contains("contra") || k.Contains("pass") ? "Las contraseñas no se escriben en los comandos: quedan en el historial de la terminal. Guárdala en la ventana, en «Destinos…»." : $"«--{k}» no vale para {orden.Nombre}. Mira: copia ayuda {orden.Nombre}");
            if (o.Valor == null) { if (pegado != null) throw new Mal($"«--{k}» no lleva valor."); op[k] = ""; continue; }
            string valor = pegado ?? (i + 1 < args.Length && !args[i + 1].StartsWith("--") ? args[++i] : throw new Mal($"Falta el valor de «--{k}»: {o.Valor}."));
            // --excluir, --incluir, --nota y --en se pueden repetir.
            op[k] = op.TryGetValue(k, out var previo) ? k is "excluir" or "incluir" or "nota" or "en" ? previo + "\n" + valor : throw new Mal($"«--{k}» está repetido.") : valor;
        }
        json = Hay("json");
        if (Hay("ayuda")) { Console.Write(Manual.De(orden)); return 0; }
        if (nombre == "ayuda")
        {
            if (sueltos.Count == 0) Console.Write(Manual.Resumen());
            else if (sueltos[0] == "todo") Console.Write(Manual.Texto);
            else Console.Write(Manual.De(Manual.Ordenes.FirstOrDefault(o => o.Nombre == sueltos[0].ToLowerInvariant()) ?? throw new Mal($"No existe la orden «{sueltos[0]}».")));
            return 0;
        }
        ajustes = Ajustes.Cargar();
        conexiones = new(PedirClave, Confiar, ajustes.Confirmar)
        {
            ConfiarCambio = (_, _) => false,   // una huella cambiada solo se acepta en la ventana, viendo las dos
            CrearCarpeta = d => Confirma($"No existe {d.Texto}. ¿Crearla y prepararla?"),
        };
        return nombre switch
        {
            "estado" => Hay("todos") ? EstadoTodos() : Estado(), "diferencias" => Diferencias(),
            "traer" => Copiar(Sentido.Traer), "llevar" => Copiar(Sentido.Llevar), "sincronizar" => Copiar(Sentido.Sincronizar),
            "opciones" => VerOpciones(), "historial" => Historial(), "restaurar" => Restaurar(), "proyectos" => Proyectos(), "buscar" => Buscar(),
            "programar" => Programar(), "anadir" => Anadir(), "quitar" => Quitar(), "destinos" => Destinos(), "conexiones" => VerConexiones(), "hilos" => Hilos(), "tema" => Tema(), "actualizar" => Actualizar(), _ => 5,
        };
    }

    // ---------- Preguntas ----------

    static bool Confirma(string que)
    {
        if (!hayAlguien || json) return false;
        Console.Write($"{que} (s/n) ");
        return Console.ReadLine()?.Trim().ToLowerInvariant() is "s" or "si" or "sí";
    }
    static bool Confiar(DestinoCfg d, string huella)
    {
        if (!hayAlguien || json) return false;
        Console.WriteLine($"Es la primera vez que te conectas a {d.Servidor}:{d.Puerto}. Comprueba su huella con quien lo administra:\n{huella}");
        return Confirma("¿Confiar y conectar?");
    }
    static (string, bool)? PedirClave(DestinoCfg d, bool fallo)
    {
        if (!hayAlguien || json) return null;
        Console.Write(fallo ? $"La contraseña no vale. Otra vez, {d.Cuenta}: " : $"Contraseña de {d.Cuenta}: ");
        var s = new StringBuilder();
        while (true)
        {
            var k = Console.ReadKey(true);
            if (k.Key == ConsoleKey.Enter) break;
            if (k.Key == ConsoleKey.Escape) { Console.WriteLine(); return null; }
            if (k.Key == ConsoleKey.Backspace) { if (s.Length > 0) s.Length--; } else if (!char.IsControl(k.KeyChar)) s.Append(k.KeyChar);
        }
        Console.WriteLine();
        return s.Length == 0 ? null : (s.ToString(), Confirma("¿Guardarla cifrada para tu usuario de Windows?"));
    }

    // ---------- Proyecto y conexión ----------

    static ProyectoCfg Proyecto(string? cual)
    {
        cual ??= op.GetValueOrDefault("proyecto");
        if (cual != null)
        {
            string ruta = Path.TrimEndingDirectorySeparator(Path.GetFullPath(cual));
            return ajustes.Proyectos.FirstOrDefault(p => p.Nombre.Equals(cual, StringComparison.OrdinalIgnoreCase)) ?? ajustes.Proyectos.FirstOrDefault(p => p.Ruta.Equals(ruta, StringComparison.OrdinalIgnoreCase))
                ?? throw new Mal($"No hay ningún proyecto que se llame «{cual}». Mira los que hay con: copia proyectos");
        }
        string aqui = Path.TrimEndingDirectorySeparator(Environment.CurrentDirectory) + "\\";
        return ajustes.Proyectos.Where(p => aqui.StartsWith(Path.TrimEndingDirectorySeparator(p.Ruta) + "\\", StringComparison.OrdinalIgnoreCase)).OrderByDescending(p => p.Ruta.Length).FirstOrDefault()
            ?? throw new Mal("Esta carpeta no es de ningún proyecto. Di cuál, o añádela con: copia anadir .");
    }
    static ProyectoCfg Proyecto()
    {
        if (sueltos.Count > 1) throw new Mal($"Sobra «{sueltos[1]}». Si el nombre lleva espacios, ponlo entre comillas.");
        return Proyecto(sueltos.FirstOrDefault());
    }

    static (Sincronizador motor, IAlmacen almacen, DestinoCfg usado) Conectar(ProyectoCfg p)
    {
        if (!p.Listo) throw new Mal($"«{p.Nombre}» no tiene destinos. Ponlos en la ventana o con: copia destinos --destino <conexión>");
        if (!Directory.Exists(p.Ruta)) throw new Mal($"No existe la carpeta {p.Ruta}");
        var (a, avisos) = conexiones.Abrir(p).GetAwaiter().GetResult();
        foreach (var x in avisos) if (!json) Console.Error.WriteLine(x);
        return (new Sincronizador(p.Nombre, p.Ruta, a, Ajustes.Carpeta, Exclusiones.Iniciales), a, conexiones.Usado!);
    }

    static DestinoCfg Conexion(string t)
    {
        if (t.Equals("ninguno", StringComparison.OrdinalIgnoreCase)) return new();
        var hechas = ajustes.YaConfiguradas().Select(x => x.Cfg).ToList();
        if (hechas.FirstOrDefault(d => d.Texto.Equals(t, StringComparison.OrdinalIgnoreCase)) is { } igual) return igual.Copia();
        var d = DestinoCfg.Leer(t) ?? throw new Mal($"No se entiende la conexión «{t}». Ejemplos: \\\\servidor\\proyectos, D:\\Copias, sftp://usuario@servidor/carpeta");
        ajustes.Completar(d);
        return d;
    }

    // ---------- Comparar ----------

    static object Json(ProyectoCfg p, Resumen r) => new { proyecto = p.Nombre, situacion = r.Situacion.ToString(), masRecienteAqui = r.Aqui, masRecienteDestino = r.Destino, conflictos = r.Conflictos, borradosEnUnLado = r.Borrados, sinLeer = r.SinLeer, reservadoPara = r.Reservado, motivo = r.Motivo };
    static string Tinta(Resumen r, string t) => r.Situacion switch { Situacion.Conflictos => Rojo(t), Situacion.Cambios => Pinta(96, t), Situacion.SinConexion => Ambar(t), Situacion.AlDia => Verde(t), _ => Gris(t) };
    static void Cabecera(ProyectoCfg p, DestinoCfg d) => Di(Gris($"{p.Nombre} · {d.Texto}"));

    static Comparacion Comparar(Sincronizador motor)
    {
        if (Hay("por-contenido") && hayAlguien && !json) Di(Gris("Leyendo todos los archivos en los dos lados…"));
        return motor.Comparar(fin.Token, porContenido: Hay("por-contenido"));
    }
    static void Ocultos(Comparacion c) { if (c.Ocultos > 0) Di(Ambar(c.Ocultos == 1 ? "1 ha cambiado sin cambiar de tamaño ni de fecha." : $"{c.Ocultos:N0} han cambiado sin cambiar de tamaño ni de fecha.")); }

    static int Estado()
    {
        var p = Proyecto();
        var (motor, almacen, usado) = Conectar(p);
        using var _ = almacen as IDisposable;
        var c = Comparar(motor);
        var r = Resumen.De(c);
        Datos(Json(p, r));
        Cabecera(p, usado);
        foreach (var a in c.Avisos) Di(Ambar(a));
        Di(Tinta(r, r.Texto));
        Ocultos(c);
        if (r.Situacion != Situacion.AlDia) Di("No se ha cambiado nada. Para ver los archivos: copia diferencias");
        return r.Situacion == Situacion.AlDia ? 0 : 1;
    }

    static int EstadoTodos()
    {
        if (sueltos.Count > 0) throw new Mal("Con --todos no se dice el proyecto.");
        var res = new Dictionary<ProyectoCfg, Resumen>();
        Todos.Comparar(ajustes.Proyectos, conexiones, (_, _) => { }, (p, r) => { lock (res) res[p] = r; }, fin.Token, Hay("por-contenido")).GetAwaiter().GetResult();
        var l = ajustes.Proyectos.Select(p => (p, r: res[p])).ToList();
        Datos(l.Select(x => Json(x.p, x.r)));
        int ancho = l.Select(x => x.p.Nombre.Length).DefaultIfEmpty(0).Max() + 2;
        foreach (var (p, r) in l.OrderBy(x => x.r.Situacion)) Di($"{Tinta(r, r.Titulo.PadRight(16))}{p.Nombre.PadRight(ancho)}{r.Texto}");
        if (l.Count == 0) Di("No hay proyectos. Añade uno con: copia anadir <carpeta>");
        return l.Any(x => x.r.Situacion is Situacion.Conflictos or Situacion.Cambios) ? 1 : l.Any(x => x.r.Situacion == Situacion.SinConexion) ? 3 : 0;
    }

    static string Nombre(Caso c) => c switch
    {
        Caso.NuevoAqui => "más reciente aquí", Caso.NuevoRemoto => "más reciente en el destino", Caso.Conflicto => "conflicto", Caso.SoloAqui => "solo aquí", Caso.SoloRemoto => "solo en el destino",
        Caso.BorradoAqui => "borrado aquí", Caso.BorradoRemoto => "borrado en el destino", Caso.Ilegible => "no se puede leer", _ => "igual",
    };
    static string Nombre(Linea x) => x.EsBorrado ? x.Accion == Accion.Subir ? "borrar en el destino" : "borrar aquí" : x.Accion switch { Accion.Subir => "llevar", Accion.Bajar => "traer", Accion.ConservarAmbos => "guardar los dos", _ => "no tocar" };

    static void Listar(IEnumerable<Linea> l) { foreach (var x in l) Di($"{(x.Caso == Caso.Conflicto ? Rojo(Nombre(x.Caso).PadRight(28)) : Nombre(x.Caso).PadRight(28))}{Nombre(x),-22}{x.Ruta}{(x.Nota == null ? "" : Gris("  " + x.Nota))}"); }
    static object Json(Linea x) => new { archivo = x.Ruta, caso = x.Caso.ToString(), accion = Nombre(x), nota = x.Nota };

    static int Diferencias()
    {
        var p = Proyecto();
        var (motor, almacen, usado) = Conectar(p);
        using var _ = almacen as IDisposable;
        var c = Comparar(motor);
        var l = c.Lineas.Where(x => x.Caso != Caso.Igual).ToList();
        Datos(new { proyecto = p.Nombre, avisos = c.Avisos, porContenido = c.PorContenido, recomendacion = motor.Recomendar(c).Texto, archivos = l.Select(Json) });
        Cabecera(p, usado);
        foreach (var a in c.Avisos) Di(Ambar(a));
        Listar(l);
        Ocultos(c);
        if (!json) Di(l.Count == 0 ? Verde("No hay archivos distintos.") : motor.Recomendar(c).Texto);
        return l.Count == 0 ? 0 : 1;
    }

    // ---------- Copiar ----------

    static int SincronizarTodos(string conflictos, int? hilos)
    {
        if (sueltos.Count > 0 || Hay("proyecto")) throw new Mal("Con --todos no se dice el proyecto.");
        if (conflictos is not ("" or "saltar")) throw new Mal("Con --todos, --conflictos solo puede ser saltar. Los conflictos se resuelven proyecto a proyecto.");
        if (Hay("borrar")) throw new Mal("--borrar no vale con --todos: los borrados se revisan proyecto a proyecto.");
        if (Hay("recuperar") || Hay("en")) throw new Mal("--recuperar y --en no valen con --todos: los borrados y conflictos se revisan proyecto a proyecto.");
        var res = new Dictionary<ProyectoCfg, Resumen>();
        Todos.Comparar(ajustes.Proyectos, conexiones, (_, _) => { }, (p, r) => { lock (res) res[p] = r; }, fin.Token, Hay("por-contenido")).GetAwaiter().GetResult();
        var plan = ajustes.Proyectos.Select(p => PlanProyecto.De(p, res[p], conflictos == "saltar")).ToList();
        var si = plan.Where(x => x.No == null).ToList();
        int falta = plan.Any(x => x.Pendiente) ? 2 : 0;
        foreach (var x in plan.OrderBy(x => x.No != null)) Di(x.No == null ? $"{Pinta(96, "se copia    ")}{x.Proyecto.Nombre}: {(x.Llevar + x.Traer == 0 ? "igualar copia.md" : $"{x.Llevar:N0} por llevar · {x.Traer:N0} por traer · {x.Bytes / 1048576.0:0.0} MB")}{(x.Conflictos > 0 ? $" · {N(x.Conflictos, "conflicto", "conflictos")} sin tocar" : "")}" : $"{Gris("no se toca  ")}{x.Proyecto.Nombre}: {x.No}");
        object Json(PlanProyecto x) => new { proyecto = x.Proyecto.Nombre, seCopia = x.No == null, motivo = x.No, porLlevar = x.No == null ? x.Llevar : 0, porTraer = x.No == null ? x.Traer : 0, conflictos = x.Conflictos };
        if (si.Count == 0 || Hay("simular"))
        {
            Datos(new { simulacion = Hay("simular"), pendienteDeRevisar = falta != 0, proyectos = plan.Select(Json) });
            Di(si.Count == 0 ? "No hay nada que copiar." : Ambar("Simulación.") + " No se ha copiado nada.");
            return falta;
        }
        if (!Hay("si") && !Confirma($"¿Sincronizar {N(si.Count, "proyecto", "proyectos")}?")) return Fallo(2, hayAlguien ? "No se ha copiado nada." : "No se ha copiado nada: falta la confirmación. Repite con --si.");
        var finales = new List<object>();
        Todos.Sincronizar(si.Select(x => x.Proyecto).ToList(), conexiones, v => hilos ?? ajustes.HilosDe(v), conflictos == "saltar", (_, _) => { }, (p, f) =>
        {
            if (f.No == null) ajustes.Anotar(p, f.Errores.Count == 0);
            if (f.No != null && f.Queda?.Situacion != Situacion.AlDia || f.Errores.Count > 0) falta = 2;
            finales.Add(new { proyecto = p.Nombre, copiado = f.No == null, motivo = f.No, llevados = f.Llevados, traidos = f.Traidos, errores = f.Errores });
            Di(f.No != null ? $"{Ambar("sin copiar  ")}{p.Nombre}: {f.No}" : $"{(f.Errores.Count == 0 ? Verde("copiado     ") : Rojo("con errores "))}{p.Nombre}: {f.Llevados:N0} llevados · {f.Traidos:N0} traídos");
            foreach (var x in f.Errores) Di(Rojo("  " + x));
        }, fin.Token, Hay("por-contenido")).GetAwaiter().GetResult();
        Datos(new { simulacion = false, pendienteDeRevisar = falta != 0, proyectos = finales, sinTocar = plan.Where(x => x.No != null).Select(Json) });
        if (falta != 0) Di("Quedan proyectos por revisar: copia estado --todos");
        return falta;
    }

    static int Copiar(Sentido sentido)
    {
        string conflictos = op.GetValueOrDefault("conflictos", "").ToLowerInvariant();
        if (conflictos is not ("" or "saltar" or "ambos" or "destino" or "equipo" or "reciente")) throw new Mal("--conflictos puede ser saltar, ambos, destino, equipo o reciente.");
        if (conflictos == "ambos" && sentido != Sentido.Sincronizar) throw new Mal("Guardar los dos cambia los dos lados: solo vale al sincronizar.");
        if (Hay("borrar") && Hay("recuperar")) throw new Mal("--borrar y --recuperar se contradicen. Usa cada una en su carpeta, con --en, en dos órdenes.");
        string[]? en = op.TryGetValue("en", out var donde) ? donde.Split('\n') : null;
        if (en != null && !Hay("borrar") && !Hay("recuperar") && conflictos.Length == 0) throw new Mal("--en dice dónde se aplican --borrar, --recuperar o --conflictos. Falta alguna de ellas.");
        int? hilos = null;
        if (op.TryGetValue("hilos", out var h)) hilos = int.TryParse(h, out int nh) && nh is > 0 and <= 32 ? nh : throw new Mal("--hilos va de 1 a 32.");
        bool simular = Hay("simular");
        if (Hay("todos")) return sentido == Sentido.Sincronizar ? SincronizarTodos(conflictos, hilos) : throw new Mal("--todos solo vale con sincronizar.");

        var p = Proyecto();
        var (motor, almacen, usado) = Conectar(p);
        using var _ = almacen as IDisposable;
        motor.Hilos = hilos ?? ajustes.HilosDe(usado.Via);
        var c = Comparar(motor);
        Cabecera(p, usado);
        foreach (var a in c.Avisos) Di(Ambar(a));
        Sincronizador.Orientar(c, sentido);

        bool traer = sentido != Sentido.Llevar && c.PermiteTraer, llevar = sentido != Sentido.Traer && c.PermiteLlevar && c.Reservado == null;
        bool Aqui(Linea x) => en == null || en.Any(d => Decisiones.Dentro(x.Ruta, d));
        if (en?.FirstOrDefault(d => !c.Lineas.Any(x => Decisiones.Dentro(x.Ruta, d))) is { } vacia) throw new Mal($"No hay nada en «{vacia}». Escríbelo desde la carpeta del proyecto, como sale en copia diferencias.");
        foreach (var x in c.Lineas.Where(x => x.Caso == Caso.Conflicto))
        {
            string que = Aqui(x) ? conflictos : "";
            if (que.Length == 0 && sentido == Sentido.Sincronizar) continue;
            x.Accion = Decisiones.EnBloque(x, que switch { "destino" => Decision.Destino, "equipo" => Decision.Equipo, "reciente" => Decision.Reciente, "ambos" => Decision.Ambos, _ => Decision.NoTocar }, traer, llevar) ?? Accion.NoTocar;
            x.Nota = x.Accion switch { Accion.Bajar => "gana el destino", Accion.Subir => "gana este equipo", _ => null };
        }
        int quedanBorrados = 0;
        foreach (var x in c.Lineas.Where(x => x.Caso is Caso.BorradoAqui or Caso.BorradoRemoto))
        {
            // Borrado en un lado y cambiado después en el otro: no se borra aunque se pida.
            x.Accion = (Aqui(x) ? Decisiones.EnBloque(x, Hay("borrar") ? Decision.Propagar : Hay("recuperar") ? Decision.Recuperar : Decision.NoTocar, traer, llevar) : null) ?? Accion.NoTocar;
            if (x.Accion == Accion.NoTocar) quedanBorrados++;
        }

        var plan = c.Lineas.Where(x => x.Caso is not (Caso.Igual or Caso.Ilegible) && x.Accion != Accion.NoTocar).ToList();
        int saltados = c.Lineas.Count(x => x.Caso == Caso.Conflicto && x.Accion == Accion.NoTocar), borrados = plan.Count(x => x.EsBorrado), ambos = plan.Count(x => x.Caso == Caso.Conflicto && x.Accion == Accion.ConservarAmbos);
        int suben = plan.Count(x => !x.EsBorrado && x.Caso != Caso.Conflicto && x.Sube), bajan = plan.Count(x => !x.EsBorrado && x.Caso != Caso.Conflicto && !x.Sube), ganan = plan.Count(x => x.Caso == Caso.Conflicto) - ambos;
        string texto = string.Join(" · ", new[]
        {
            suben > 0 ? $"{suben:N0} por llevar" : "", bajan > 0 ? $"{bajan:N0} por traer" : "", ambos > 0 ? $"{N(ambos, "conflicto", "conflictos")}: se guardan los dos" : "",
            ganan > 0 ? $"{N(ganan, "conflicto", "conflictos")}: {(conflictos switch { "destino" => "gana el destino", "equipo" => "gana este equipo", "reciente" => "gana el más reciente", _ => "gana la prioridad" })}" : "", saltados > 0 ? N(saltados, "conflicto sin tocar", "conflictos sin tocar") : "",
            borrados > 0 ? $"{borrados:N0} por borrar" : "", quedanBorrados > 0 ? N(quedanBorrados, "borrado sin propagar", "borrados sin propagar") : "", c.Ilegibles > 0 ? $"{c.Ilegibles:N0} sin poder leer" : "",
        }.Where(x => x.Length > 0));
        int falta = saltados + c.Ilegibles > 0 || c.ConfigEnConflicto ? 2 : 0;
        bool ficha = plan.Count == 0 && c.FichaPendiente;
        if (plan.Count == 0 && !ficha)
        {
            Datos(new { proyecto = p.Nombre, copiado = false, pendienteDeRevisar = falta != 0, resumen = texto });
            Di("No hay nada que copiar." + (texto.Length > 0 ? " " + texto : ""));
            return falta;
        }
        if (ficha) texto = "Solo falta igualar copia.md." + (texto.Length > 0 ? " " + texto : "");
        if (simular)
        {
            Datos(new { proyecto = p.Nombre, simulacion = true, pendienteDeRevisar = falta != 0, resumen = texto, archivos = plan.Select(Json) });
            Di($"{Ambar("Simulación.")} {texto}");
            Listar(plan);
            return falta;
        }
        if (!Hay("si"))
        {
            Di(texto);
            if (borrados > 0 || ganan > 0) Listar(plan.Where(x => x.EsBorrado || x.Caso == Caso.Conflicto));
            if (!Confirma("¿Seguir?")) return Fallo(2, hayAlguien ? "No se ha copiado nada." : "No se ha copiado nada: falta la confirmación. Repite con --si.");
        }
        int hechos = 0;
        IProgress<Avance>? avance = hayAlguien && !json ? new Directo(a => { if (a.Fase is Fase.Termina or Fase.Falla) { int v = Interlocked.Increment(ref hechos); if (v % 10 == 0 || v == a.Total) lock (fin) Console.Write($"\r{v:N0} de {a.Total:N0} "); } }) : null;
        var r = motor.Aplicar(c, borrados > 0, avance: avance, parar: fin.Token);
        if (hechos > 0) Console.Write("\r" + new string(' ', 30) + "\r");
        if (r.Errores.Count + r.Conflictos > 0) falta = 2;
        ajustes.Anotar(p, r.Correcto);
        Datos(new { proyecto = p.Nombre, copiado = true, llevados = r.Subidos, traidos = r.Bajados, borrados = r.Borrados, conflictosGuardados = r.Conflictos, conflictosSinTocar = saltados, errores = r.Errores, avisos = r.Avisos, pendienteDeRevisar = falta != 0 });
        Di($"{(r.Correcto ? Verde("Terminado.") : Rojo("Terminado con errores."))} {r.Subidos:N0} llevados · {r.Bajados:N0} traídos · {r.Borrados:N0} borrados · {N(r.Conflictos, "conflicto guardado", "conflictos guardados")} al lado{(saltados > 0 ? $" · {N(saltados, "conflicto sin tocar", "conflictos sin tocar")}" : "")}");
        foreach (var x in r.Errores) Di(Rojo("  " + x));
        foreach (var x in r.Avisos) Di(Ambar("  " + x));
        if (r.Subidos + r.Bajados + r.Borrados > 0) Di("Lo sustituido se guarda 7 días. Para recuperarlo: copia historial");
        return falta;
    }
    class Directo(Action<Avance> a) : IProgress<Avance> { public void Report(Avance v) => a(v); }

    // ---------- Opciones ----------

    static int VerOpciones()
    {
        var p = Proyecto();
        string yo = Environment.MachineName;
        if (op.TryGetValue("usar", out var usar))
        {
            if (usar is not ("equipo" or "destino")) throw new Mal("--usar puede ser equipo o destino.");
            var (m, a, _) = Conectar(p);
            using var _a = a as IDisposable;
            if (!m.Comparar(fin.Token).ConfigEnConflicto) throw new Mal("Las opciones no chocan: no hay nada que elegir.");
            m.ResolverOpciones(usar == "equipo");
        }
        var c = Sincronizador.LeerOpciones(p.Ruta) ?? throw new Mal("El copia.md de este proyecto no es del programa. No se toca.");
        var o = c.Opciones;
        string notas = c.Notas;
        T Una<T>(string k, string vale, params (string, T)[] valores) { foreach (var (t, v) in valores) if (t == op[k].ToLowerInvariant()) return v; throw new Mal($"--{k} puede ser {vale}."); }
        bool cambia = op.Keys.Any(k => k is not ("json" or "proyecto" or "usar"));
        if (cambia && op.Keys.Any(k => k is not ("json" or "proyecto" or "usar" or "nota")) && c.ReservadoPorOtro(yo) is { } dueno) throw new ProyectoReservado(dueno);
        if (Hay("clase")) o = o with { Carpeta = EsCarpeta() };
        if (Hay("comparar")) o = o with { PorContenido = Una("comparar", "fecha o contenido", ("fecha", false), ("contenido", true)) };
        // Una carpeta normal no tiene lo propio de un proyecto.
        if (o.Carpeta && new[] { "tipo", "reservar", "liberar", "nota" }.FirstOrDefault(Hay) is { } deProyecto) throw new Mal($"--{deProyecto} es solo para proyectos, y «{p.Nombre}» es una carpeta normal.");
        bool otraClase = o.Carpeta != c.Carpeta;
        if (Hay("tipo")) o = o with { Tipo = Una("tipo", "trabajo, personal o sin-definir", ("trabajo", (string?)"trabajo"), ("personal", "personal"), ("sin-definir", null)) };
        if (Hay("sentido")) o = o with { Sentido = Una("sentido", "cualquiera, traer o llevar", ("cualquiera", Sentido.Sincronizar), ("traer", Sentido.Traer), ("llevar", Sentido.Llevar)) };
        if (Hay("en-conflicto")) o = o with { GanaPrioridad = Una("en-conflicto", "ambos o prioridad", ("ambos", false), ("prioridad", true)) };
        if (Hay("prioridad")) o = o with { Equipos = op["prioridad"].Equals("ninguno", StringComparison.OrdinalIgnoreCase) ? [] : [.. op["prioridad"].Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)] };
        if (o.GanaPrioridad && o.Equipos.Count == 0) throw new Mal("Para que gane la prioridad faltan los equipos: --prioridad EQUIPO1,EQUIPO2");
        if (Hay("reservar") && Hay("liberar")) throw new Mal("--reservar y --liberar se contradicen.");
        if (Hay("reservar")) o = o with { Reserva = yo, ReservaHasta = Hasta(op["reservar"]) };
        if (Hay("liberar")) o = o with { Reserva = null, ReservaHasta = null };
        if (Hay("incluir")) { var l = op["incluir"].Split('\n'); o = o with { Excluir = [.. o.Excluir.Where(x => !l.Contains(x, StringComparer.OrdinalIgnoreCase))] }; }
        if (Hay("excluir"))
        {
            var l = op["excluir"].Split('\n');
            if (l.FirstOrDefault(x => !Exclusiones.Vale(x)) is { } mala) throw new Mal($"«{mala}» no vale: escribe solo un nombre, como datos/ o *.bak");
            o = o with { Excluir = [.. o.Excluir.Union(l, StringComparer.OrdinalIgnoreCase)] };
        }
        if (Hay("nota")) notas = (notas + "\n" + op["nota"]).Trim();
        if (otraClase) Di(Ambar(o.Carpeta ? "Ahora se copiará todo, también node_modules, .git y las claves (.env…), si los hay. Revisa la próxima comparación antes de copiar." : "Dejarán de copiarse lo regenerable, los temporales y las claves. Lo que ya esté en el destino no se borra."));
        if (cambia)
        {
            new Sincronizador(p.Nombre, p.Ruta, new Carpeta(p.Ruta, ""), Ajustes.Carpeta, Exclusiones.Iniciales).GuardarOpciones(c, o, notas);
            c = Sincronizador.LeerOpciones(p.Ruta)!;
            o = c.Opciones;
        }
        Datos(new { proyecto = p.Nombre, clase = o.Carpeta ? "carpeta" : "proyecto", compararPor = o.PorContenido ? "contenido" : "fecha", tipo = o.Tipo, reservadoPara = o.Reserva, reservadoHasta = o.ReservaHasta, sentido = o.Sentido == Sentido.Sincronizar ? "cualquiera" : o.Sentido.ToString().ToLowerInvariant(), equiposPorPrioridad = o.Equipos, enConflicto = o.GanaPrioridad ? "prioridad" : "ambos", excluirTambien = o.Excluir, notas = c.Notas, guardado = cambia || usar != null });
        Di(Gris(p.Nombre));
        foreach (var l in c.Texto.Split('\n').Where(l => l.TrimStart().StartsWith('-'))) Di(l.TrimStart('-', ' '));
        if (c.Notas.Length > 0) Di("Notas:\n  " + c.Notas.Replace("\n", "\n  "));
        foreach (var a in c.Avisos) Di(Ambar(a));
        if (cambia || usar != null) Di(Verde("Guardado en el copia.md de este equipo.") + " Sincroniza para que llegue a los demás.");
        return 0;
    }

    static DateTime? Hasta(string t)
    {
        t = t.Trim();
        if (t.Equals("siempre", StringComparison.OrdinalIgnoreCase)) return null;
        var ya = DateTime.Now;
        DateTime d;
        if (t.EndsWith('h') && double.TryParse(t[..^1], NumberStyles.Float, CultureInfo.InvariantCulture, out double horas) && horas is > 0 and < 24 * 366) d = new DateTime(ya.Year, ya.Month, ya.Day, ya.Hour, ya.Minute, 0).AddHours(horas);
        else if (!DateTime.TryParseExact(t, ["yyyy-MM-dd HH:mm", "d/M/yyyy H:mm"], CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) throw new Mal("--reservar se escribe como 2h, \"2027-01-31 21:00\" o siempre.");
        return d > ya ? d : throw new Mal("Esa hora ya ha pasado.");
    }

    // ---------- Historial y restaurar ----------

    static int Historial()
    {
        var p = Proyecto();
        var motor = new Sincronizador(p.Nombre, p.Ruta, new Carpeta(p.Ruta, ""), Ajustes.Carpeta, Exclusiones.Iniciales);
        var v = motor.VerVersiones(false);
        string? sin = p.Listo ? null : "El proyecto no tiene destinos.";
        IAlmacen? a = null;
        var tam = new Dictionary<VersionGuardada, int>();
        try
        {
            if (p.Listo) try { (motor, a, _) = Conectar(p); v.AddRange(motor.VerVersiones(true)); } catch (Exception ex) when (ex is Cancelado or IOException or HuellaNoConfiada) { sin = ex is Cancelado ? "Falta la contraseña o confirmar el servidor." : ex.Message; }
            foreach (var x in v) tam[x] = motor.Contenido(x).Count;
        }
        finally { (a as IDisposable)?.Dispose(); }
        var l = Cronologia.Unir(p.Ruta, v);
        int Hay2(Hecho h) => h.Versiones.Sum(x => tam[x]);
        Datos(new { proyecto = p.Nombre, destinoConectado = sin == null, copias = l.Select(h => new { copia = h.Sello, cuando = h.Cuando, equipo = h.Equipo, que = h.Que.ToString(), llevados = h.Subidos, traidos = h.Bajados, borrados = h.Borrados, conflictos = h.Conflictos, errores = h.Errores, recuperables = Hay2(h), hasta = Hay2(h) > 0 ? h.Caduca : (DateTime?)null }) });
        Di(Gris($"{p.Nombre} · {p.Ruta}"));
        // Basta con la fecha y la hora, salvo que haya dos copias en el mismo segundo.
        string? Id(Hecho h) => h.Sello == null ? null : l.Count(x => x.Sello != null && x.Sello != h.Sello && x.Sello[..17] == h.Sello[..17]) > 0 ? h.Sello : h.Sello[..17];
        foreach (var h in l.Take(50)) Di($"{Id(h) ?? h.Cuando.ToString("yyyy-MM-dd HH:mm:ss"),-20}{(Id(h)?.Length >= 20 ? " " : "")}{h.Que,-13}{h.Equipo,-16}{(h.Que == Hizo.Restaurar ? $"{h.Bajados:N0} recuperados" : $"{h.Subidos:N0} llevados, {h.Bajados:N0} traídos"),-28}{(Hay2(h) > 0 ? Verde($"se puede recuperar: {Archivos(Hay2(h))}, hasta el {h.Caduca:dd/MM}") : Gris("solo registro"))}");
        if (l.Count > 50) Di($"… y {l.Count - 50:N0} más. Con --json salen todas.");
        if (l.Count == 0) Di("Este proyecto todavía no se ha sincronizado.");
        if (sin != null) Di(Ambar("Falta lo guardado en el destino. " + sin));
        if (l.Any(h => Hay2(h) > 0)) Di("No está el proyecto entero: solo lo que se sustituyó o borró. Para recuperar: copia restaurar <copia>");
        return 0;
    }

    static int Restaurar()
    {
        if (sueltos.Count == 0) throw new Mal("Falta la copia. Sale en la primera columna de: copia historial");
        var p = Proyecto(null);
        string lado = op.GetValueOrDefault("lado", "").ToLowerInvariant();
        if (lado is not ("" or "equipo" or "destino")) throw new Mal("--lado puede ser equipo o destino.");
        var motor = new Sincronizador(p.Nombre, p.Ruta, new Carpeta(p.Ruta, ""), Ajustes.Carpeta, Exclusiones.Iniciales);
        IAlmacen? a = null;
        try
        {
            var v = lado == "destino" ? [] : motor.VerVersiones(false).Where(x => x.Sello.StartsWith(sueltos[0], StringComparison.Ordinal)).ToList();
            if (lado == "destino" || (lado == "" && p.Listo))
                try { (motor, a, _) = Conectar(p); v.AddRange(motor.VerVersiones(true).Where(x => x.Sello.StartsWith(sueltos[0], StringComparison.Ordinal))); }
                catch (Exception ex) when (v.Count > 0 && ex is Cancelado or IOException) { }   // lo de este equipo se puede recuperar sin el destino
            if (v.Count == 0) throw new Mal($"No hay nada guardado de la copia «{sueltos[0]}».");
            if (v.Select(x => x.Sello).Distinct().Count() > 1) throw new Mal($"Hay varias copias que empiezan por «{sueltos[0]}». Escríbela entera.");
            if (v.Count > 1) throw new Mal("Esa copia guardó archivos de los dos lados. Di cuál quieres: --lado equipo o --lado destino");
            var hay = motor.VerContenido(v[0], fin.Token);
            var pedidos = sueltos.Skip(1).Select(x => x.Replace('\\', '/')).ToList();
            if (pedidos.FirstOrDefault(x => !hay.Any(y => y.Guardado.Ruta.Equals(x, StringComparison.OrdinalIgnoreCase))) is { } no) throw new Mal($"Esa copia no guardó «{no}».");
            var cuales = hay.Where(x => !x.Igual && (pedidos.Count == 0 || pedidos.Contains(x.Guardado.Ruta, StringComparer.OrdinalIgnoreCase))).ToList();
            Di(Gris($"{p.Nombre} · lo que había {(v[0].EnDestino ? "en el destino" : "en este equipo")} antes del {v[0].Cuando:dd/MM/yyyy HH:mm:ss}"));
            if (cuales.Count == 0) { Datos(new { proyecto = p.Nombre, recuperados = 0 }); Di("Todo está igual que en esa copia: no hay nada que recuperar."); return 0; }
            if (Hay("simular") || !Hay("si")) foreach (var x in cuales) Di($"{(x.Actual == null ? "se recupera" : "sustituye al actual"),-22}{x.Guardado.Ruta}");
            if (Hay("simular")) { Datos(new { proyecto = p.Nombre, simulacion = true, archivos = cuales.Select(x => new { archivo = x.Guardado.Ruta, sustituye = x.Actual != null }) }); return 0; }
            if (!Hay("si") && !Confirma($"¿Recuperar {Archivos(cuales.Count)} en este equipo?")) return Fallo(2, hayAlguien ? "No se ha recuperado nada." : "No se ha recuperado nada: falta la confirmación. Repite con --si.");
            var r = motor.Restaurar(v[0], cuales, fin.Token);
            Datos(new { proyecto = p.Nombre, recuperados = r.Bajados, errores = r.Errores });
            Di($"{Verde($"Recuperados: {r.Bajados:N0}.")} Lo que había se guarda 7 días. El destino no ha cambiado.");
            foreach (var x in r.Errores) Di(Rojo("  " + x));
            return r.Correcto ? 0 : 2;
        }
        finally { (a as IDisposable)?.Dispose(); }
    }

    // ---------- Ajustes ----------

    static bool EsCarpeta() => op["clase"].ToLowerInvariant() switch { "carpeta" => true, "proyecto" => false, _ => throw new Mal("--clase puede ser proyecto o carpeta.") };
    static object Json(ProyectoCfg p) => new { nombre = p.Nombre, carpeta = p.Ruta, clase = DatosFicha.De(p.Ruta)?.Carpeta == true ? "carpeta" : "proyecto", destinos = p.Destinos.Where(d => d.Definido).Select(d => d.Texto), ultima = p.Estado, tipo = DatosFicha.De(p.Ruta)?.Tipo, reservadoPara = DatosFicha.De(p.Ruta)?.Reserva };
    static int Proyectos()
    {
        Datos(ajustes.Proyectos.Select(Json));
        foreach (var p in ajustes.Proyectos) Di($"{p.Nombre}  {Pinta(DatosFicha.De(p.Ruta)?.Carpeta == true ? 95 : 96, DatosFicha.De(p.Ruta)?.Carpeta == true ? "Carpeta normal" : "Proyecto")}\n  {Gris(p.Ruta)}\n  {(p.Listo ? string.Join("   ", p.Destinos.Select((d, i) => d.Definido ? $"{i + 1} · {d.Texto}" : "").Where(x => x.Length > 0)) : Ambar("sin destinos"))}   {Gris(p.Estado)}{(DatosFicha.De(p.Ruta) is { } f ? Gris((f.Tipo == null ? "" : " · " + f.Tipo) + (f.Reserva == null ? "" : " · reservado para " + f.Reserva)) : "")}");
        if (ajustes.Proyectos.Count == 0) Di("No hay proyectos. Añade uno con: copia anadir <carpeta>");
        return 0;
    }

    static int Buscar()
    {
        if (Hay("destinos")) return BuscarEnDestinos();
        var raices = sueltos.Count > 0 ? sueltos.Select(Path.GetFullPath).ToList() : ajustes.Raices;
        if (raices.FirstOrDefault(r => !Directory.Exists(r)) is { } falta) throw new Mal($"No existe la carpeta {falta}");
        var l = Buscador.Buscar(raices, fin.Token, new Progress<int>());
        var con = l.Select(h => (h, e: global::CopiaInteligente.Estado.De(ajustes.Proyectos.FirstOrDefault(p => p.Ruta.Equals(h.Ruta, StringComparison.OrdinalIgnoreCase)), null))).OrderBy(x => x.e.Orden).ToList();
        Datos(con.Select(x => new { nombre = x.h.Nombre, carpeta = x.h.Ruta, pistas = x.h.Etiquetas.Select(y => y.Nombre), yaAnadido = x.e.EnApp, estado = x.e.Titulo, detalle = x.e.Texto }));
        foreach (var (h, e) in con) Di($"{(e.Color == "Ambar" ? Ambar(e.Titulo.PadRight(18)) : !e.EnApp ? e.Titulo.PadRight(18) : Verde(e.Titulo.PadRight(18)))}{h.Ruta}  {Gris(string.Join(", ", h.Etiquetas.Select(x => x.Nombre)) + " · " + e.Texto)}");
        Di(N(l.Count, "proyecto", "proyectos") + (con.Any(x => x.e.EnApp) ? ". Para saber si los añadidos tienen cambios: copia estado --todos" : ""));
        return 0;
    }

    static int BuscarEnDestinos()
    {
        if (sueltos.Count > 1) throw new Mal($"Sobra «{sueltos[1]}». Si la conexión lleva espacios, ponla entre comillas.");
        var cuales = sueltos.Count == 1 ? [Conexion(sueltos[0])] : ajustes.YaConfiguradas().Select(x => x.Cfg).ToList();
        if (cuales.Count == 0 || !cuales[0].Definido) throw new Mal("No hay ninguna conexión configurada. Di cuál: copia buscar --destinos <conexión>");
        var mirados = Remotas.Mirar(cuales, conexiones, fin.Token).GetAwaiter().GetResult();
        var l = Remotas.Juntar(ajustes, mirados);
        string dentro = ajustes.BaseParaTraer;
        string Orden(Remota r) => $"copia anadir \"{Path.Combine(dentro, r.Nombre)}\" {string.Join(" ", r.Donde.Take(2).Select((x, i) => $"{(i == 0 ? "--destino" : "--segundo")} \"{x.Cfg.Texto}\""))} --nombre \"{r.Nombre}\" --traer";
        var nuevas = l.Where(r => r.Aqui == null).ToList();
        Datos(new
        {
            destinos = mirados.Select(m => new { conexion = m.Cfg.Texto, responde = m.Error == null, motivo = m.Error }),
            carpetas = l.Select(r => new { nombre = r.Nombre, clase = r.Clase, conexiones = r.Donde.Select(x => x.Cfg.Texto), ultimaCopia = r.Cuando, equipo = r.Equipo, reservadoPara = r.Reserva, enEsteEquipo = r.Aqui?.Ruta, estado = r.Estado(dentro).Titulo, sePuedeTraer = r.No == null, orden = r.No == null ? Orden(r) : null }),
        });
        foreach (var m in mirados.Where(m => m.Error != null)) Di(Ambar($"{m.Cfg.Texto}: {m.Error}. Lo que haya allí no sale en la lista."));
        foreach (var r in nuevas)
        {
            var e = r.Estado(dentro);
            Di($"{Pinta(96, r.Nombre)}  {r.Clase} · {(e.Color == "Ambar" ? Ambar($"{e.Titulo}: {e.Texto}") : e.Texto)}{(r.Reserva == null ? "" : $" · reservado para {r.Reserva}")}");
            if (r.No == null) Di($"  {Orden(r)}");
        }
        bool falla = mirados.Any(m => m.Error != null);
        Di(nuevas.Count > 0 ? $"{N(nuevas.Count, "carpeta que no está", "carpetas que no están")} en este equipo. No se ha copiado nada." : falla ? "No hay nada nuevo en los destinos que responden." : "No hay nada nuevo en los destinos.");
        return falla ? 3 : 0;
    }

    static List<DestinoCfg> Destinos(List<DestinoCfg> actuales)
    {
        var a = Hay("destino") ? Conexion(op["destino"]) : actuales[0];
        var b = Hay("segundo") ? Conexion(op["segundo"]) : actuales[1];
        if (!a.Definido && b.Definido) (a, b) = (b, a);
        return a.Definido && b.Definido && a.Identidad == b.Identidad ? throw new Mal("Los dos destinos son el mismo.") : [a, b];
    }
    static void Ficha(ProyectoCfg p) { if (p.Listo) new Sincronizador(p.Nombre, p.Ruta, new Carpeta(p.Ruta, ""), Ajustes.Carpeta, Exclusiones.Iniciales).CrearFicha(); }

    static int Anadir()
    {
        if (sueltos.Count != 1) throw new Mal("Falta la carpeta, o sobra algo: copia anadir <carpeta>");
        string ruta = Path.GetFullPath(sueltos[0]);
        if (!Directory.Exists(ruta) && !Hay("traer")) throw new Mal($"No existe la carpeta {ruta}");
        string? nombre = op.GetValueOrDefault("nombre");
        if (nombre != null && (nombre.Length == 0 || Ajustes.Limpiar(nombre) != nombre)) throw new Mal("El nombre no puede empezar por punto o guion bajo ni llevar signos como / : * ?");
        if (nombre != null && ajustes.Usado(nombre, null)) throw new Mal("Ya hay otro proyecto con ese nombre. Los dos acabarían en la misma carpeta del destino.");
        var destinos = Destinos([new(), new()]);
        bool? carpeta = Hay("clase") ? EsCarpeta() : null;
        if (Hay("traer")) return Traer(ruta, nombre ?? Ajustes.Limpiar(Path.GetFileName(Path.TrimEndingDirectorySeparator(ruta))), [.. destinos.Where(d => d.Definido)], carpeta);
        var p = ajustes.Anadir(ruta, nombre) ?? throw new Mal("Esa carpeta ya está en la lista.");
        var v = Alta.Mirar(ruta);
        if (carpeta == null && hayAlguien && !json) carpeta = PreguntarClase(p.Nombre, v);
        // Sin decirlo y sin nadie delante vale lo que ponga su copia.md; si no tiene, es un proyecto.
        if (carpeta is { } si) Alta.Anotar(p, si, []);
        bool esCarpeta = carpeta ?? v.YaCarpeta ?? false;
        if (esCarpeta && v.Claves.Count > 0) Di($"{Ambar($"Aquí hay archivos con claves: {Vistazo.Lista(v.Claves)}. También se copiarán.")}\nPara excluirlos: copia opciones \"{p.Nombre}\" {string.Join(" ", v.Claves.Take(6).Select(x => $"--excluir \"{x}\""))}");
        p.Destinos = destinos;
        ajustes.Guardar();
        Ficha(p);
        Datos(Json(p));
        Di($"{Verde(esCarpeta ? "Añadida:" : "Añadido:")} {p.Nombre}, {(esCarpeta ? "carpeta normal. Copia todo" : "proyecto")}{(p.Listo ? "" : ". Falta el destino: copia destinos --destino <conexión>")}");
        return 0;
    }

    // Añade algo que ya está en el destino y lo trae. Si la carpeta de aquí ya tiene archivos no copia nada: primero hay que ver las diferencias.
    static int Traer(string ruta, string nombre, List<DestinoCfg> destinos, bool? carpeta)
    {
        if (destinos.Count == 0) throw new Mal("--traer necesita saber de dónde: --destino <conexión>");
        var mirados = Remotas.Mirar(destinos, conexiones, fin.Token).GetAwaiter().GetResult();
        foreach (var m in mirados.Where(m => m.Error != null)) Console.Error.WriteLine($"{m.Cfg.Texto}: {m.Error}");
        if (mirados.All(m => m.Error != null)) throw new DestinoNoDisponible("No se ha añadido nada: no responde ningún destino.");
        var r = Remotas.Juntar(ajustes, mirados).FirstOrDefault(x => x.Nombre.Equals(nombre, StringComparison.OrdinalIgnoreCase)) ?? throw new Mal($"No hay ninguna carpeta «{nombre}» en {string.Join(" ni en ", destinos.Select(d => d.Texto))}. Mira las que hay con: copia buscar --destinos");
        if (carpeta != null && r.Ficha.Config != null) throw new Mal("--clase no hace falta: lo dice el copia.md del destino. Para cambiarlo, usa después: copia opciones --clase");
        var (p, tenia) = Remotas.Anadir(ajustes, r, ruta, carpeta);
        if (tenia)
        {
            Datos(new { proyecto = p.Nombre, carpeta = p.Ruta, copiado = false, motivo = "La carpeta ya tenía archivos" });
            Di($"{Verde("Añadido:")} {p.Nombre}. La carpeta ya tenía archivos y no se ha copiado nada. Mira antes las diferencias: copia diferencias \"{p.Nombre}\"");
            return 2;
        }
        FinProyecto? f = null;
        Todos.Sincronizar([p], conexiones, ajustes.HilosDe, false, (_, _) => { }, (_, x) => f = x, fin.Token).GetAwaiter().GetResult();
        if (f!.No == null) ajustes.Anotar(p, f.Errores.Count == 0);
        // Una carpeta vacía en el destino no tiene nada que copiar: está al día.
        bool bien = f.No == null ? f.Errores.Count == 0 : f.Queda?.Situacion == Situacion.AlDia;
        Datos(new { proyecto = p.Nombre, carpeta = p.Ruta, copiado = f.No == null, motivo = f.No, traidos = f.Traidos, errores = f.Errores });
        Di(f.No != null ? $"{(bien ? Verde("Añadido:") : Ambar("Añadido, pero sin copiar:"))} {p.Nombre}. {f.No}" : $"{(bien ? Verde("Traído:") : Rojo("Traído con errores:"))} {p.Nombre}, {Archivos(f.Traidos)} en {p.Ruta}");
        foreach (var x in f.Errores) Di(Rojo("  " + x));
        return bien ? 0 : 2;
    }

    static bool PreguntarClase(string nombre, Vistazo v)
    {
        string serie = v.PareceCarpeta ? "2" : "1";
        Console.WriteLine($"¿Qué es «{nombre}»? {v.Motivo}\n  1. Proyecto        No copia lo regenerable, .git, los temporales ni las claves\n  2. Carpeta normal  Copia todo, salvo lo que tú digas");
        while (true)
        {
            Console.Write($"Elige 1 o 2 ({serie}): ");
            string? t = Console.ReadLine()?.Trim();
            if (t == null) throw new OperationCanceledException();
            if (t.Length == 0) t = serie;
            if (t is "1" or "2") return t == "2";
        }
    }

    // ---------- Copias programadas ----------

    static int Programar()
    {
        string? cual = sueltos.FirstOrDefault() ?? op.GetValueOrDefault("proyecto");
        // Sin decir proyecto son todos, aunque la terminal esté dentro de uno.
        string? ruta = cual == null ? null : Proyecto().Ruta;
        string nombre = Programacion.Nombre(ajustes, ruta);
        var pide = new[] { "cada", "pausar", "reanudar", "ahora", "quitar" }.Where(Hay).ToList();
        if (pide.Count > 1) throw new Mal($"--{pide[0]} y --{pide[1]} no van juntas.");
        if (Hay("a") && !Hay("cada")) throw new Mal("--a va con --cada dia.");
        if (Hay("cada"))
        {
            string c = op["cada"].ToLowerInvariant().Replace('í', 'i').Replace('ó', 'o');
            if (c != "dia" && Hay("a")) throw new Mal("--a solo vale con --cada dia.");
            Horario h = c switch
            {
                "dia" => new(Cada.Dia, Horario.LeerHora(op.GetValueOrDefault("a") ?? throw new Mal("Falta la hora: --cada dia --a 20:00")) ?? throw new Mal("--a es una hora, como 20:00.")),
                "sesion" => new(Cada.Sesion),
                _ => c.EndsWith('h') && int.TryParse(c[..^1], out int n) && n is > 0 and < 24 ? new(Cada.Horas, Horas: n) : throw new Mal("--cada puede ser dia, sesion o unas horas, de 1h a 23h."),
            };
            Programacion.Guardar(ajustes, ruta, h);
        }
        var l = Programacion.Lista();
        if (pide.Count == 1 && pide[0] != "cada")
        {
            var p = l.FirstOrDefault(x => Programacion.Igual(x.Ruta, ruta)) ?? throw new Mal($"No hay ninguna copia programada para {(ruta == null ? "todos los proyectos. Si es de uno, dilo" : $"«{nombre}»")}. Mira las que hay con: copia programar");
            if (Hay("ahora")) { Programacion.Lanzar(ruta); Datos(new { lanzado = nombre }); Di($"{nombre}: en marcha. Para ver el resultado: copia programar"); return 0; }
            if (Hay("quitar")) Programacion.Quitar(p); else Programacion.Activar(p, Hay("reanudar"));
            l = Programacion.Lista();
        }
        var ver = l.Where(x => cual == null || Programacion.Igual(x.Ruta, ruta)).ToList();
        var ultimas = Programacion.Ultimas();
        string? marcha = Programacion.EnMarcha();
        var filas = ver.Select(x => (x, u: ultimas.FirstOrDefault(u => Programacion.Igual(u.Ruta, x.Ruta)), ya: marcha != null && Programacion.Igual(marcha, x.Ruta ?? ""))).ToList();
        Datos(filas.Select(f => new { proyecto = f.x.Ruta == null ? null : Programacion.Nombre(ajustes, f.x.Ruta), todos = f.x.Ruta == null, horario = f.x.Horario.Texto, activa = f.x.Activa, proxima = f.x.Proxima, copiando = f.ya, programaPerdido = f.x.Perdida,
            ultima = f.u == null ? null : new { fecha = f.u.Fecha, bien = f.u.Bien, resultado = f.u.Texto, porRevisar = f.u.Pegas.Select(y => new { proyecto = y.Nombre, motivo = y.Motivo }) } }));
        if (Hay("quitar")) Di($"{nombre}: ya no se copia sola. No se ha borrado ningún archivo.");
        foreach (var (x, u, ya) in filas)
        {
            Di(Pinta(96, Programacion.Nombre(ajustes, x.Ruta)));
            Di("  " + x.Horario.Texto + (!x.Activa ? " · " + Ambar("en pausa") : x.Proxima is { } d ? $" · próxima: {Programacion.Cuando(d).ToLowerInvariant()}" : ""));
            if (x.Perdida) Di(Ambar("  El programa ya no está donde estaba: no se copia. Vuelve a programarla."));
            if (ya) Di("  Copiando ahora");
            else if (u != null) Di($"  Última: {Programacion.Cuando(u.Fecha).ToLowerInvariant()} · {(u.Bien ? Verde(u.Texto) : Ambar(u.Texto))}");
            if (!ya && u is { Ruta: null }) foreach (var y in u.Pegas) Di(Ambar($"    {y.Nombre}: {y.Motivo}"));
        }
        if (l.Count == 0 && !Hay("quitar")) Di("No hay ninguna copia programada. Por ejemplo: copia programar --cada dia --a 20:00");
        else if (ver.Count == 0 && !Hay("quitar")) Di($"«{nombre}» no está programado por separado.");
        if (Hay("cada")) foreach (var (p, falta) in ajustes.Proyectos.Where(p => ruta == null || p.Ruta == ruta).Select(p => (p, Programacion.Falta(p))).Where(y => y.Item2 != null)) Di(Ambar($"{p.Nombre}: {falta}. Hasta entonces no se copiará."));
        return 0;
    }

    static int Quitar()
    {
        if (sueltos.Count == 0 && !Hay("proyecto")) throw new Mal("Di qué proyecto: copia quitar <proyecto>");
        var p = Proyecto();
        ajustes.Proyectos.Remove(p);
        ajustes.Guardar();
        Datos(new { quitado = p.Nombre });
        Di($"{p.Nombre} ya no está en la lista. No se ha borrado ningún archivo.");
        if (!Programacion.Olvidar(p.Ruta)) Di(Ambar("No se ha podido quitar su copia programada: bórrala en el Programador de tareas de Windows."));
        return 0;
    }

    static int Destinos()
    {
        var p = Proyecto();
        if (Hay("destino") || Hay("segundo")) { p.Destinos = Destinos(p.Destinos); ajustes.Guardar(); Ficha(p); }
        Datos(Json(p));
        Di(Gris(p.Nombre));
        for (int i = 0; i < 2; i++) Di($"{i + 1} · {(p.Destinos[i].Definido ? $"{p.Destinos[i].Sigla,-7}{p.Destinos[i].Texto}" : "sin definir")}");
        return 0;
    }

    static int VerConexiones()
    {
        var l = ajustes.YaConfiguradas().Select(x => (x.Cfg, x.Usan, Prueba: Hay("probar") ? Probar(x.Cfg) : null)).ToList();
        Datos(l.Select(x => new { conexion = x.Cfg.Texto, tipo = x.Cfg.Sigla, clase = x.Cfg.Clase, proyectos = x.Usan.Select(p => p.Nombre), contrasenaGuardada = x.Cfg.Boveda.Length > 0, prueba = x.Prueba }));
        foreach (var x in l) Di($"{x.Cfg.Sigla,-7}{x.Cfg.Texto}\n       {Gris($"{(x.Usan.Count == 0 ? "todavía sin proyectos" : string.Join(", ", x.Usan.Select(p => p.Nombre)))}{(x.Cfg.Boveda.Length > 0 ? " · contraseña guardada" : "")}")}{(x.Prueba == null ? "" : x.Prueba == "responde" ? "\n       " + Verde("Responde") : "\n       " + Ambar(x.Prueba))}");
        if (l.Count == 0) Di("Todavía no hay ninguna.");
        return l.Any(x => x.Prueba is not (null or "responde")) ? 3 : 0;
    }
    static string Probar(DestinoCfg d)
    {
        conexiones.Rechazadas = [];
        try { (conexiones.Abrir(d, Ajustes.Carpeta).GetAwaiter().GetResult() as IDisposable)?.Dispose(); return "responde"; }
        catch (Cancelado) { return "Falta la contraseña o confirmar el servidor"; }
        catch (HuellaNoConfiada) { return "La huella del servidor ha cambiado"; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return ex.Message; }
        finally { conexiones.Rechazadas = null; }
    }

    static int Hilos()
    {
        string[] vias = ["local", "smb", "sftp"];
        if (sueltos.Count > 0)
        {
            string via = sueltos[0].ToLowerInvariant();
            if (!vias.Contains(via)) throw new Mal("La conexión puede ser local, smb o sftp.");
            if (sueltos.Count > 1)
            {
                if (sueltos[1].Equals("recomendado", StringComparison.OrdinalIgnoreCase)) ajustes.Hilos.Remove(via);
                else ajustes.Hilos[via] = int.TryParse(sueltos[1], out int n) && n is > 0 and <= 32 ? n : throw new Mal("El número va de 1 a 32, o recomendado.");
                ajustes.Guardar();
            }
        }
        Datos(vias.Select(v => new { conexion = v, hilos = ajustes.HilosDe(v), recomendado = Ajustes.Mejor(v), fijo = ajustes.Hilos.GetValueOrDefault(v) > 0 }));
        foreach (var v in vias) Di($"{v,-7}{ajustes.HilosDe(v),3}  {Gris(ajustes.Hilos.GetValueOrDefault(v) > 0 ? $"elegido; el recomendado es {Ajustes.Mejor(v)}" : "recomendado")}");
        return 0;
    }

    static int Tema()
    {
        if (sueltos.Count > 0)
        {
            string t = sueltos[0].ToLowerInvariant();
            ajustes.Tema = Ajustes.Temas.Contains(t) ? t : throw new Mal("El tema puede ser windows, claro u oscuro.");
            ajustes.Guardar();
        }
        Datos(new { tema = ajustes.Tema });
        Di(ajustes.Tema == "windows" ? "Como Windows" : ajustes.Tema);
        return 0;
    }

    static int Actualizar()
    {
        Nueva? n;
        try { n = Actualizador.Buscar(fin.Token).GetAwaiter().GetResult(); } catch (IOException ex) { return Fallo(3, ex.Message); }
        if (n == null || Hay("simular"))
        {
            Datos(new { version = Actualizador.Actual.ToString(), nueva = n?.Version.ToString(), mejoras = n?.Mejoras });
            Di(n == null ? Verde($"La {Actualizador.Actual} es la última versión.") : $"Hay una versión nueva: {n.Version}. Tienes la {Actualizador.Actual}.\n\n{n.Mejoras}");
            return 0;
        }
        Di($"Hay una versión nueva: {n.Version}. Tienes la {Actualizador.Actual}.\n\n{n.Mejoras}\n");
        if (Actualizador.OtrosAbiertos()) throw new Mal("El programa está abierto. Actualiza desde la ventana o ciérrala y repite.");
        if (!Hay("si") && !Confirma("¿Instalarla?")) return Fallo(2, hayAlguien ? "No se ha cambiado nada." : "No se ha cambiado nada: falta la confirmación. Repite con --si.");
        int antes = -1;
        string carpeta = Actualizador.Preparar(n, b => { int p = (int)(b * 100 / Math.Max(n.Tamano, 1)); if (hayAlguien && !json && p != antes) Console.Write($"\rDescargando… {antes = p} %"); }, fin.Token).GetAwaiter().GetResult();
        if (antes >= 0) Console.WriteLine();
        Actualizador.Instalar(carpeta, false);
        Datos(new { version = Actualizador.Actual.ToString(), nueva = n.Version.ToString(), mejoras = n.Mejoras, instalando = true });
        Di(Verde("Descargada y comprobada.") + " Se instala en unos segundos, al terminar esta orden.");
        return 0;
    }
}
