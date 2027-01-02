using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CopiaInteligente.Motor;

// Cómo quedó cada archivo la última vez que los dos lados coincidieron.
public record Comun(string Huella, long TamLocal, DateTime FechaLocal, long TamRemoto, DateTime FechaRemota);
// Qué equipo subió la versión que hay en el destino. Solo vale mientras tamaño y fecha coincidan.
record Autor(string Equipo, long Tamano, DateTime Fecha);
class Estado { public Dictionary<string, Comun> Archivos { get; set; } = new(StringComparer.OrdinalIgnoreCase); public string? Config { get; set; } }
record Bloqueo(string Equipo, int Proceso, DateTime Inicio, DateTime Desde, string Id = "");

public class Sincronizador(string nombre, string carpetaLocal, IAlmacen remoto, string carpetaDatos, Exclusiones excluir, string? equipo = null)
{
    const string Control = "_copia-inteligente", Versiones = "_versiones";
    public static readonly TimeSpan Conservar = TimeSpan.FromDays(7);

    // Bloqueos que este mismo proceso tiene en uso: uno suyo que no esté aquí es de una copia que se cortó.
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> enUso = new();
    // Archivos que se copian a la vez.
    public int Hilos { get; set => field = Math.Clamp(value, 1, 32); } = 6;
    // Protege estado común, autores y resultado: los archivos se copian en paralelo.
    readonly Lock cerrojo = new();
    readonly string equipo = equipo ?? Environment.MachineName;
    readonly Carpeta local = new(carpetaLocal, "Este equipo");
    // Se comprueba aquí para que un nombre raro no acabe fuera de su carpeta ni sobre las del programa.
    readonly string proyecto = nombre.Length > 0 && nombre[0] is not ('_' or '.') && nombre.IndexOfAny(Path.GetInvalidFileNameChars()) < 0
        ? nombre : throw new ArgumentException("Nombre de proyecto no válido.", nameof(nombre));
    Carpeta Datos { get { Directory.CreateDirectory(carpetaDatos); return new(carpetaDatos, "Datos del programa"); } }
    string Rem(string ruta) => proyecto + "/" + ruta;

    // ---------- Comparar (solo lee) ----------

    // Lo que no se copia, según copia.md diga proyecto o carpeta normal.
    Exclusiones Filtro(Configuracion c) => (c.Carpeta ? Exclusiones.Ninguna : excluir).Con(c.Excluir);

    // «porContenido» lee todos los archivos de los dos lados esta vez, aunque copia.md no lo pida.
    public Comparacion Comparar(CancellationToken parar = default, Action<Mirada>? mira = null, bool porContenido = false)
    {
        var avisos = new List<string>();
        remoto.Comprobar();
        var estado = CargarEstado(IdAlmacen(), avisos);
        var comunes = estado.Archivos;
        var (config, choque, enDestino, pendiente, deAqui) = LeerConfig(estado.Config, avisos);
        porContenido |= config.PorContenido;
        var filtro = Filtro(config);
        var l = local.Listar("", filtro, parar, mira == null ? null : (n, x) => mira(new(Etapa.Aqui, x, null, n)));
        var r = remoto.Listar(proyecto, filtro, parar, mira == null ? null : (n, x) => mira(new(Etapa.Remoto, x, null, n)));
        avisos.AddRange(l.Avisos);
        avisos.AddRange(r.Avisos.Select(a => "Remoto: " + a));
        if (comunes.Count > 0 && r.Archivos.Count == 0) avisos.Add("El remoto está vacío y antes no lo estaba. Comprueba que es el destino correcto.");
        if (comunes.Count > 0 && l.Archivos.Count == 0) avisos.Add("La carpeta de este equipo está vacía y antes no lo estaba.");

        var lineas = new List<Linea>();
        var rutas = l.Archivos.Keys.Union(r.Archivos.Keys, StringComparer.OrdinalIgnoreCase).Where(x => !l.Ambiguos.Contains(x) && !r.Ambiguos.Contains(x)).Order(StringComparer.OrdinalIgnoreCase).ToList();
        mira?.Invoke(new(Etapa.Cruce, "", null, rutas.Count));
        foreach (var ruta in rutas)
        {
            parar.ThrowIfCancellationRequested();
            mira?.Invoke(new(Etapa.Cruce, ruta, null, rutas.Count));
            lineas.Add(Clasificar(ruta, l.Archivos.GetValueOrDefault(ruta), r.Archivos.GetValueOrDefault(ruta), comunes.GetValueOrDefault(ruta), porContenido, parar));
            mira?.Invoke(new(Etapa.Cruce, ruta, lineas[^1].Caso, rutas.Count));
        }
        if (lineas.Count(x => x.Caso == Caso.Ilegible) is > 0 and var ilegibles)
            avisos.Insert(0, lineas.Any(x => x.Nota == Motivos.Nube) ? $"OneDrive no está en marcha y {ilegibles:N0} de los archivos solo están en la nube: no se han podido comparar. Ábrelo y vuelve a comparar." : $"Archivos que no se han podido leer y no se copiarán: {ilegibles:N0}.");
        if (config.GanaPrioridad && config.Equipos.Count > 0)
        {
            var autores = CargarAutores();
            foreach (var x in lineas.Where(x => x.Caso == Caso.Conflicto))
            {
                var a = autores.GetValueOrDefault(x.Ruta);
                string? autor = a != null && a.Tamano == x.Remoto!.Tamano && a.Fecha == x.Remoto.FechaUtc ? a.Equipo : null;
                int manda = config.Manda(equipo, autor);
                if (manda != 0) x.Accion = manda > 0 ? Accion.Subir : Accion.Bajar;
                x.Nota = autor == null ? "No consta qué equipo subió la versión remota" : manda == 0 ? $"La versión remota es de {autor}, con la misma prioridad" : $"Manda {(manda > 0 ? equipo : autor)} según copia.md";
            }
        }
        if (config.ReservadoPorOtro(equipo) is { } dueno)
        {
            avisos.Add($"Reservado para {dueno}{(config.ReservaHasta is { } h ? $" hasta {h:dd/MM HH:mm}" : "")}. Desde este equipo solo se puede bajar.");
            foreach (var x in lineas.Where(x => x.TocaRemoto)) { x.Accion = Accion.NoTocar; x.Nota = $"Reservado para {dueno}"; }
        }
        // El límite del destino vale aunque aquí se haya quitado: se levanta sincronizando copia.md.
        bool traer = config.PermiteTraer && enDestino?.PermiteTraer != false, llevar = config.PermiteLlevar && enDestino?.PermiteLlevar != false;
        if (!traer || !llevar)
        {
            string motivo = traer ? "copia.md solo permite traer" : llevar ? "copia.md solo permite llevar" : "copia.md no permite copiar en ningún sentido";
            avisos.Add(motivo + ".");
            foreach (var x in lineas.Where(x => (!traer && x.TocaLocal) || (!llevar && x.TocaRemoto))) { x.Accion = Accion.NoTocar; x.Nota = motivo; }
        }
        foreach (var x in lineas) x.Propuesta = (x.Accion, x.Nota);
        return new Comparacion { PorContenido = porContenido, FichaPendiente = pendiente, PermiteTraer = traer, PermiteLlevar = llevar, Reservado = config.ReservadoPorOtro(equipo), ConfigRemota = enDestino?.Texto, ConfigLocal = deAqui, Lineas = lineas, Avisos = avisos, Local = l, Remoto = r, PrimeraVez = comunes.Count == 0, Config = config, ConfigEnConflicto = choque };
    }

    (Configuracion config, bool choque, Configuracion? remota, bool pendiente, string? local) LeerConfig(string? comun, List<string> avisos)
    {
        Configuracion? Una(IAlmacen a, string ruta) => a.Info(ruta) == null ? null : Configuracion.Leer(LeerTexto(a, ruta));
        var l = Una(local, Exclusiones.Ficha);
        var r = Una(remoto, Rem(Exclusiones.Ficha));
        Configuracion elegida;
        bool pendiente = l?.Texto != r?.Texto || l?.Notas != r?.Notas;
        // Con una reserva ajena manda el destino: editar el copia.md local no la quita.
        if (r?.ReservadoPorOtro(equipo) != null)
        {
            if (l != null && l.Texto != r.Texto && l.Texto != comun) avisos.Add("Los cambios de este copia.md no se aplican mientras dure la reserva, y se sustituirán por los del destino.");
            elegida = r;
        }
        else if (l == null || r == null) elegida = l ?? r ?? new Configuracion();
        // Primera vez en este equipo: un copia.md recién creado no contradice al que ya está configurado.
        else if (comun == null && l.DeSerie)
        {
            elegida = r;
            if (l.Carpeta != r.Carpeta) avisos.Add($"En el destino ya está como {(r.Carpeta ? "carpeta normal" : "proyecto")} y se usa eso. Para cambiarlo, sincroniza una vez y cámbialo en «Opciones».");
        }
        else if (l.Texto == r.Texto || r.Texto == comun || (comun == null && r.DeSerie)) elegida = l;
        else if (l.Texto == comun) elegida = r;
        else
        {
            avisos.Add("La configuración de copia.md es distinta en los dos lados. No se aplica la prioridad hasta que elijas cuál vale en «Opciones».");
            return (Configuracion.Prudente(l, r), true, r, false, l.Texto);
        }
        avisos.AddRange(elegida.Avisos);
        return (elegida, false, r, pendiente, l?.Texto);
    }

    // copia.md de inicio: solo si el proyecto aún no tiene ninguno. Devuelve si lo ha creado.
    public bool CrearFicha(bool comoCarpeta = false) => local.CrearNuevo(Exclusiones.Ficha, Fichas.Inicio(proyecto, comoCarpeta));

    string RutaAutores => $"{Control}/autores/{proyecto}.json";
    Dictionary<string, Autor> CargarAutores()
    {
        if (remoto.Info(RutaAutores) != null)
            try { return new(JsonSerializer.Deserialize<Dictionary<string, Autor>>(LeerTexto(remoto, RutaAutores)) ?? [], StringComparer.OrdinalIgnoreCase); }
            catch (Exception ex) when (ex is JsonException or ArgumentException) { }   // sin autoría conocida se conservan ambos
        return new(StringComparer.OrdinalIgnoreCase);
    }

    Linea Clasificar(string ruta, Entrada? l, Entrada? r, Comun? c, bool porContenido, CancellationToken parar)
    {
        // Tamaño y fecha iguales a los de la última vez: no hace falta leer el archivo.
        bool lIntacto = c != null && l != null && l.Tamano == c.TamLocal && l.FechaUtc == c.FechaLocal;
        bool rIntacto = c != null && r != null && r.Tamano == c.TamRemoto && r.FechaUtc == c.FechaRemota;
        string? hl = lIntacto && !porContenido ? c!.Huella : null, hr = rIntacto && !porContenido ? c!.Huella : null;
        try
        {
            // Con tamaños distintos y sin estado común ya se sabe que difieren; no se lee nada.
            bool leer = c != null || (l != null && r != null && l.Tamano == r.Tamano);
            if (leer && l != null && hl == null) using (var s = local.Leer(l.Ruta)) hl = Huellas.De(s, parar);
            if (leer && r != null && hr == null) using (var s = remoto.Leer(Rem(r.Ruta))) hr = Huellas.De(s, parar);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && ex is not DestinoNoDisponible)
        {
            remoto.Comprobar();
            return new Linea { Ruta = ruta, Caso = Caso.Ilegible, Local = l, Remoto = r, Nota = Motivos.De(ex) };
        }

        bool lCambio = c != null && hl != c.Huella, rCambio = c != null && hr != c.Huella;
        bool oculto = (lIntacto && lCambio) || (rIntacto && rCambio);
        string? nota = null;
        Caso caso;
        if (l != null && r != null)
            caso = hl != null && hl == hr ? Caso.Igual : c == null ? Caso.Conflicto : lCambio && rCambio ? Caso.Conflicto : lCambio ? Caso.NuevoAqui : Caso.NuevoRemoto;
        else if (l != null)
        {
            caso = c == null ? Caso.SoloAqui : Caso.BorradoRemoto;
            if (c != null && lCambio) nota = "Borrado en remoto, pero cambiado aquí después";
        }
        else
        {
            caso = c == null ? Caso.SoloRemoto : Caso.BorradoAqui;
            if (c != null && rCambio) nota = "Borrado aquí, pero cambiado en remoto después";
        }
        if (caso == Caso.Igual) oculto = false;
        if (oculto && l != null && r != null) nota = "Mismo tamaño y fecha que en la última copia, pero otro contenido";
        return new Linea
        {
            Oculto = oculto, Ruta = ruta, Caso = caso, Local = l, Remoto = r, HuellaLocal = hl, HuellaRemota = hr, Nota = nota,
            Accion = caso switch
            {
                Caso.NuevoAqui or Caso.SoloAqui => Accion.Subir,
                Caso.NuevoRemoto or Caso.SoloRemoto => Accion.Bajar,
                Caso.Conflicto => Accion.ConservarAmbos,
                _ => Accion.NoTocar,
            },
        };
    }

    static (Accion, string?) Planear(Linea x, Sentido s)
    {
        if (s == Sentido.Sincronizar || x.Caso is Caso.Igual or Caso.Ilegible) return x.Propuesta;
        bool traer = s == Sentido.Traer;
        return x.Caso switch
        {
            Caso.NuevoRemoto or Caso.SoloRemoto when traer => (Accion.Bajar, x.Propuesta.Nota),
            Caso.NuevoAqui or Caso.SoloAqui when !traer => (Accion.Subir, x.Propuesta.Nota),
            Caso.Conflicto => traer ? (Accion.Bajar, "Se trae la versión remota; la de este equipo se guarda 7 días") : (Accion.Subir, "Se lleva la versión de este equipo; la remota se guarda 7 días"),
            _ => (Accion.NoTocar, x.Propuesta.Nota),
        };
    }

    // Cambia el plan entero al sentido elegido. Se pierden los cambios hechos a mano en las líneas.
    public static void Orientar(Comparacion c, Sentido s)
    {
        if (c.Impide(s) is { } motivo) throw new SentidoNoPermitido(motivo);
        foreach (var x in c.Lineas) { (x.Accion, x.Nota) = Planear(x, s); x.AMano = false; }
        c.Sentido = s;
    }
    public static int Cuantos(Comparacion c, Sentido s) => c.Lineas.Count(x => x.Caso is not (Caso.Igual or Caso.Ilegible) && Planear(x, s).Item1 != Accion.NoTocar);

    // Deja listo un destino nuevo: identificador y explicación para la IA. No pisa nada que ya exista.
    public static void PrepararDestino(IAlmacen a)
    {
        a.CrearNuevo(Control + "/id.txt", Guid.NewGuid().ToString("N"));
        a.CrearNuevo(Archivo.Ficha, Fichas.Destino());
        a.CrearNuevo($"{Versiones}/{Archivo.Ficha}", $"{Fichas.Marca}\n# Versiones anteriores\n\nUna carpeta por proyecto, con los archivos que se sustituyeron en los últimos {Conservar.Days} días. Nada de esto es el estado actual. No edites ni borres nada aquí.\n");
    }

    public Recomendacion Recomendar(Comparacion c) => Recomendador.Pensar(c, (ruta, aqui) =>
    {
        try
        {
            using var r = new StreamReader(aqui ? local.Leer(ruta) : remoto.Leer(Rem(ruta)), Encoding.UTF8);
            var b = new char[300_000];
            return new string(b, 0, r.ReadBlock(b));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && ex is not DestinoNoDisponible) { return null; }
    });

    // Lo que se puede editar de copia.md en este equipo. Nulo si hay un copia.md que no es del programa.
    public static Configuracion? LeerOpciones(string carpetaLocal)
    {
        string f = Path.Combine(carpetaLocal, Exclusiones.Ficha);
        return File.Exists(f) ? Configuracion.Leer(File.ReadAllText(f)) : new Configuracion();
    }

    // Cambia las opciones y las notas, y conserva todo lo demás. «leida» es lo que se estaba editando.
    public void GuardarOpciones(Configuracion leida, Opciones nuevas, string notas)
    {
        local.Comprobar();
        CrearFicha();
        string texto = LeerTexto(local, Exclusiones.Ficha);
        var ahora = Configuracion.Leer(texto) ?? throw new IOException("Este copia.md no es del programa y no se toca.");
        if (Configuracion.Normal(ahora.Texto) != Configuracion.Normal(leida.Texto) || ahora.Notas != leida.Notas) throw new IOException("copia.md ha cambiado mientras lo editabas.");
        EscribirTexto(local, Exclusiones.Ficha, Fichas.Reescribir(texto, ahora.Con(nuevas), notas));
    }

    // Las opciones cambiaron en los dos lados: decide cuáles valen. Los archivos no se tocan; el cambio llega al otro lado al sincronizar.
    public void ResolverOpciones(bool lasDeAqui)
    {
        remoto.Comprobar();
        var r = Configuracion.Leer(LeerTexto(remoto, Rem(Exclusiones.Ficha))) ?? throw new IOException("El copia.md del destino no es del programa.");
        if (!lasDeAqui)
        {
            string texto = LeerTexto(local, Exclusiones.Ficha);
            EscribirTexto(local, Exclusiones.Ficha, Fichas.Reescribir(texto, r.Texto, Fichas.LeerNotas(texto)));
            return;
        }
        // Dar por conocidas las del destino hace que lo de aquí sea el cambio.
        string id = IdAlmacen() ?? CrearId();
        var estado = CargarEstado(id, []);
        estado.Config = r.Texto;
        GuardarEstado(id, estado);
    }

    // Historial de copia.md de este equipo, sin la cabecera de la tabla.
    public static List<string[]> Historial(string carpetaLocal)
    {
        string f = Path.Combine(carpetaLocal, Exclusiones.Ficha);
        return File.Exists(f) ? LeerHistorial(File.ReadAllText(f)) : [];
    }
    static List<string[]> LeerHistorial(string texto) => [.. Fichas.LeerHistorial(texto).Select(l => l.Trim('|', ' ').Split(" | ").Select(c => c.Trim(' ', '`')).ToArray()).Where(c => c.Length == 13)];

    // ---------- Lo que hay en un destino ----------

    // Las carpetas de un destino, sin las del programa ni las del servidor. Solo lee nombres y cada copia.md.
    public static (string? Id, List<FichaRemota> Hay) Inventario(IAlmacen a, CancellationToken parar = default)
    {
        a.Comprobar();
        var nombres = a.Subcarpetas("").Where(n => n[0] is not ('_' or '.' or '@' or '#' or '$') && n is not ("System Volume Information" or "lost+found")
            && n.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && !n.EndsWith('.') && !n.EndsWith(' ')).Order(StringComparer.CurrentCultureIgnoreCase).ToList();
        var hay = new FichaRemota[nombres.Count];
        Parallel.For(0, nombres.Count, new ParallelOptions { MaxDegreeOfParallelism = 6, CancellationToken = parar }, i =>
        {
            string f = nombres[i] + "/" + Exclusiones.Ficha;
            try
            {
                string? t = a.Info(f) == null ? null : LeerTexto(a, f);
                var c = t == null ? null : Configuracion.Leer(t);
                hay[i] = new(nombres[i], t != null, c, c == null ? null : LeerHistorial(t!).FirstOrDefault());
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && ex is not DestinoNoDisponible) { hay[i] = new(nombres[i], true, null, null); }
        });
        return (IdAlmacen(a), [.. hay]);
    }

    // Cuánto se traería de una carpeta del destino.
    public static (int Archivos, long Bytes) Medir(IAlmacen a, string nombre, Configuracion? c, CancellationToken parar = default)
    {
        var l = a.Listar(nombre, (c is { Carpeta: false } ? Exclusiones.Iniciales : Exclusiones.Ninguna).Con(c?.Excluir ?? []), parar).Archivos.Values;
        return (l.Count, l.Sum(x => x.Tamano));
    }

    // Al empezar en una carpeta vacía: lo recordado de otra época haría pasar por borrado todo lo que falta.
    public static void Olvidar(string carpetaLocal, string nombre, string id, string carpetaDatos)
    {
        string f = Path.Combine(carpetaDatos, RutaEstado(carpetaLocal, nombre, id));
        if (File.Exists(f)) File.Delete(f);
    }

    // ---------- Versiones ----------

    static bool Sello(string c, out DateTime cuando)
    {
        cuando = default;
        return c.Length > 23 && DateTime.TryParseExact(c[..17], "yyyy-MM-dd_HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out cuando);
    }
    string CarpetaVersion(string sello) => $"{Versiones}/{proyecto}/{sello}";

    public List<VersionGuardada> VerVersiones() => [.. VerVersiones(false).Concat(VerVersiones(true)).OrderByDescending(v => v.Sello, StringComparer.Ordinal).ThenBy(v => v.EnDestino)];
    public List<VersionGuardada> VerVersiones(bool destino)
    {
        var res = new List<VersionGuardada>();
        IAlmacen a = destino ? remoto : Datos;
        foreach (var c in a.Subcarpetas($"{Versiones}/{proyecto}"))
            if (Sello(c, out var cuando)) res.Add(new(c, destino, cuando, c[18..^5]));
        return res;
    }

    // Qué archivos tiene una versión, sin abrirlos.
    public List<Entrada> Contenido(VersionGuardada v, CancellationToken parar = default) =>
        [.. (v.EnDestino ? remoto : Datos).Listar(CarpetaVersion(v.Sello) + "/archivos", new Exclusiones([], []), parar).Archivos.Values.OrderBy(x => x.Ruta, StringComparer.OrdinalIgnoreCase)];

    // Los archivos de una versión, comparados con los que hay ahora en este equipo.
    public List<ArchivoGuardado> VerContenido(VersionGuardada v, CancellationToken parar = default)
    {
        IAlmacen a = v.EnDestino ? remoto : Datos;
        string raiz = CarpetaVersion(v.Sello) + "/archivos";
        var res = new List<ArchivoGuardado>();
        foreach (var g in Contenido(v, parar))
        {
            parar.ThrowIfCancellationRequested();
            var actual = local.Info(g.Ruta);
            bool igual = false;
            if (actual?.Tamano == g.Tamano)
                try
                {
                    using var uno = local.Leer(g.Ruta);
                    using var otro = a.Leer($"{raiz}/{g.Ruta}");
                    igual = Huellas.De(uno, parar) == Huellas.De(otro, parar);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && ex is not DestinoNoDisponible) { }   // sin poder leerlo se enseña como distinto
            res.Add(new(g, actual, igual));
        }
        return res;
    }

    // Recupera archivos en este equipo. Lo que hubiera se guarda antes como otra versión; el destino no se toca.
    public Resultado Restaurar(VersionGuardada v, IReadOnlyCollection<ArchivoGuardado> cuales, CancellationToken parar = default)
    {
        IAlmacen a = v.EnDestino ? remoto : Datos;
        a.Comprobar();
        local.Comprobar();
        var res = new Resultado();
        var ahora = DateTimeOffset.Now;
        string sello = NuevoSello(ahora);
        var antes = new Archivo(Datos, CarpetaVersion(sello), "Este equipo", carpetaLocal, proyecto, equipo, $"restauración de {v.Sello}", ahora);
        antes.Preparar(cuales.Any(x => x.Actual != null));
        var hechos = new List<string>();
        try
        {
            foreach (var x in cuales)
            {
                parar.ThrowIfCancellationRequested();
                string ruta = x.Actual?.Ruta ?? x.Guardado.Ruta;
                void SinCambios() { var hay = local.Info(ruta); if (!(x.Actual?.Igual(hay) ?? hay == null)) throw new CambioDuranteLaCopia(ruta); }
                try
                {
                    SinCambios();
                    // Con la fecha de ahora: los compiladores y la próxima comparación lo ven como un cambio.
                    var fecha = DateTime.UtcNow;
                    if (x.Actual != null) antes.Guardar(local, ruta, ruta, fecha, parar);
                    Copiar(a, $"{CarpetaVersion(v.Sello)}/archivos/{x.Guardado.Ruta}", local, ruta, fecha, SinCambios, parar);
                    hechos.Add(ruta);
                    res.Bajados++;
                    res.Bytes += x.Guardado.Tamano;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && ex is not DestinoNoDisponible) { res.Errores.Add($"{ruta}: {Motivos.De(ex)}"); }
            }
        }
        finally
        {
            antes.Cerrar();
            if (hechos.Count > 0)
                try { if (local.Info(Exclusiones.Ficha) != null) EscribirTexto(local, Exclusiones.Ficha, Fichas.AnadirRegistro(LeerTexto(local, Exclusiones.Ficha), Fichas.Restauracion(equipo, ahora, v.Sello, hechos))); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { res.Avisos.Add($"No se pudo anotar en {Exclusiones.Ficha}: {Motivos.De(ex)}"); }
        }
        return res;
    }
    string NuevoSello(DateTimeOffset ahora) => $"{ahora:yyyy-MM-dd_HHmmss}_{Limpio(equipo)}_{Guid.NewGuid().ToString("N")[..4]}";

    // ---------- Aplicar ----------

    public Resultado Aplicar(Comparacion comp, bool permitirBorrados = false, bool saltarReserva = false, bool forzarBloqueo = false, IProgress<Avance>? avance = null, CancellationToken parar = default)
    {
        if (!permitirBorrados && comp.Lineas.Any(x => x.EsBorrado)) throw new InvalidOperationException("Hay borrados en el plan y no se han autorizado.");
        remoto.Comprobar();
        local.Comprobar();
        var res = new Resultado();
        var reloj = Stopwatch.StartNew();
        string bloqueo = $"{Control}/bloqueos/{proyecto}.json";
        string idBloqueo = Guid.NewGuid().ToString("N");
        Bloquear(bloqueo, idBloqueo, forzarBloqueo);
        try
        {
            var ahoraConfig = remoto.Info(Rem(Exclusiones.Ficha)) == null ? null : Configuracion.Leer(LeerTexto(remoto, Rem(Exclusiones.Ficha)));
            if (ahoraConfig?.Texto != comp.ConfigRemota) throw new IOException("copia.md ha cambiado en el destino. Vuelve a comparar.");
            // Sin esto, lo que se acabe de cambiar aquí se perdería al escribir copia.md.
            if ((local.Info(Exclusiones.Ficha) == null ? null : Configuracion.Leer(LeerTexto(local, Exclusiones.Ficha))?.Texto) != comp.ConfigLocal) throw new IOException("copia.md ha cambiado en este equipo. Vuelve a comparar.");
            if (!saltarReserva && ahoraConfig?.ReservadoPorOtro(equipo) is { } dueno && comp.Lineas.Any(x => x.TocaRemoto)) throw new ProyectoReservado(dueno);
            if (!comp.PermiteLlevar && comp.Lineas.Any(x => x.TocaRemoto)) throw new SentidoNoPermitido("copia.md solo permite traer");
            if (!comp.PermiteTraer && comp.Lineas.Any(x => x.TocaLocal)) throw new SentidoNoPermitido("copia.md solo permite llevar");
            string id = IdAlmacen() ?? CrearId();
            var estado = CargarEstado(id, res.Avisos);
            var comunes = estado.Archivos;
            var autores = CargarAutores();
            var ahora = DateTimeOffset.Now;
            string sello = NuevoSello(ahora);
            var verLocal = new Archivo(Datos, $"{Versiones}/{proyecto}/{sello}", "Este equipo", carpetaLocal, proyecto, equipo, remoto.Nombre, ahora);
            var verRemota = new Archivo(remoto, $"{Versiones}/{proyecto}/{sello}", remoto.Nombre, $"{proyecto}/ en «{remoto.Nombre}»", proyecto, equipo, remoto.Nombre, ahora);
            verLocal.Preparar(comp.Lineas.Any(x => x.Local != null && x.Accion == Accion.Bajar));
            verRemota.Preparar(comp.Lineas.Any(x => x.Remoto != null && x.Caso != Caso.Igual && (x.Accion == Accion.Subir || (x.Accion == Accion.ConservarAmbos && x.Local != null))));

            LimpiarTemporales(local, "", comp.Local, res);
            LimpiarTemporales(remoto, proyecto + "/", comp.Remoto, res);
            var pendientes = comp.Lineas.Where(x => x.Caso is not (Caso.Igual or Caso.Ilegible) && x.Accion != Accion.NoTocar).ToList();
            try
            {
                foreach (var x in comp.Lineas.Where(x => x.Caso == Caso.Igual))
                    comunes[x.Ruta] = new Comun(x.HuellaLocal!, x.Local!.Tamano, x.Local.FechaUtc, x.Remoto!.Tamano, x.Remoto.FechaUtc);
                var vivos = comp.Lineas.Select(x => x.Ruta).ToHashSet(StringComparer.OrdinalIgnoreCase);
                // Borrado en los dos lados: ya no hay nada que recordar. Lo ambiguo se conserva.
                foreach (var ruta in comunes.Keys.Where(k => !vivos.Contains(k) && !comp.Local.Ambiguos.Contains(k) && !comp.Remoto.Ambiguos.Contains(k)).ToList()) comunes.Remove(ruta);

                int hechos = 0;
                try
                {
                    Parallel.ForEach(pendientes, new ParallelOptions { MaxDegreeOfParallelism = Hilos, CancellationToken = parar }, (x, bucle) =>
                    {
                        if (bucle.ShouldExitCurrentIteration) return;
                        avance?.Report(new(Fase.Empieza, x, Volatile.Read(ref hechos), pendientes.Count));
                        bool bien = true;
                        try { Ejecutar(x, comunes, autores, verLocal, verRemota, res, avance == null ? null : n => avance.Report(new(Fase.Avanza, x, Volatile.Read(ref hechos), pendientes.Count, n)), parar); }
                        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && ex is not DestinoNoDisponible)
                        {
                            bien = false;
                            lock (cerrojo) res.Errores.Add($"{x.Ruta}: {Motivos.De(ex)}");
                            remoto.Comprobar();   // si se ha perdido el destino no tiene sentido seguir
                        }
                        int van = Interlocked.Increment(ref hechos);
                        avance?.Report(new(bien ? Fase.Termina : Fase.Falla, x, van, pendientes.Count));
                        if (van % 1000 == 0) lock (cerrojo) GuardarEstado(id, estado);
                    });
                }
                catch (AggregateException ex) { System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(ex.Flatten().InnerExceptions.FirstOrDefault(e => e is DestinoNoDisponible) ?? ex.Flatten().InnerExceptions[0]); }
            }
            finally
            {
                // Aunque se corte: lo ya copiado queda anotado. Si ni esto llega a guardarse, la próxima comparación verá los dos lados iguales.
                GuardarEstado(id, estado);
                verLocal.Cerrar();
                try { EscribirTexto(remoto, RutaAutores, JsonSerializer.Serialize(autores)); verRemota.Cerrar(); } catch (IOException ex) { res.Avisos.Add("No se pudo cerrar el registro del destino: " + ex.Message); }
            }
            Caducar(Datos, res, ahora);
            Caducar(remoto, res, ahora);
            if (comp.ConfigEnConflicto) res.Avisos.Add("copia.md no se ha actualizado: su configuración es distinta en los dos lados.");
            else if (EscribirFichas(comp, res, ahora, reloj.Elapsed, verLocal.Usado || verRemota.Usado ? sello : null)) { estado.Config = comp.Config.Texto; GuardarEstado(id, estado); }
            return res;
        }
        finally
        {
            enUso.TryRemove(idBloqueo, out _);
            try { remoto.Borrar(bloqueo); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    void Ejecutar(Linea x, Dictionary<string, Comun> comunes, Dictionary<string, Autor> autores, Archivo verLocal, Archivo verRemota, Resultado res, Action<long>? contar, CancellationToken parar)
    {
        string rl = x.Local?.Ruta ?? x.Ruta, rr = x.Remoto?.Ruta ?? x.Ruta;
        void SinCambios()
        {
            var l = local.Info(rl);
            var r = remoto.Info(Rem(rr));
            if (!(x.Local?.Igual(l) ?? l == null) || !(x.Remoto == null ? r == null : r != null && r.Tamano == x.Remoto.Tamano && r.FechaUtc == x.Remoto.FechaUtc))
                throw new CambioDuranteLaCopia(x.Ruta);
        }
        SinCambios();
        bool subir = x.Accion == Accion.Subir;
        if (x.EsBorrado)
        {
            if (subir) { verRemota.Guardar(Rem(rr), rr, null, parar); SinCambios(); remoto.Borrar(Rem(rr)); }
            else { GuardarLocal(verLocal, rl, null, parar); SinCambios(); local.Borrar(rl); }
            lock (cerrojo)
            {
                if (subir) autores.Remove(x.Ruta);
                comunes.Remove(x.Ruta);
                res.Borrados++;
            }
            return;
        }
        if (x.Accion == Accion.ConservarAmbos)
        {
            if (x.Local != null && x.Remoto != null)
            {
                // La versión remota queda al lado en los dos equipos, con una extensión que ningún compilador recoge.
                string copia = $"{rl}.conflicto-remoto-{x.Remoto.FechaUtc:yyyyMMdd-HHmmss}";
                for (int n = 2; local.Info(copia) != null || remoto.Info(Rem(copia)) != null; n++) copia = $"{rl}.conflicto-remoto-{x.Remoto.FechaUtc:yyyyMMdd-HHmmss}-{n}";
                Copiar(remoto, Rem(rr), local, copia, x.Remoto.FechaUtc, SinCambios, parar);
                string h = Copiar(local, copia, remoto, Rem(copia), x.Remoto.FechaUtc, null, parar);
                var cc = Medir(copia, copia, h);
                lock (cerrojo)
                {
                    if (cc != null) comunes[copia] = cc;
                    if (cc != null && autores.GetValueOrDefault(x.Ruta) is { } previo) autores[copia] = previo with { Tamano = cc.TamRemoto, Fecha = cc.FechaRemota };
                    res.Conflictos++;
                }
                subir = true;
            }
            else subir = x.Local != null;   // solo existe en un lado: conservarlo es llevarlo al otro
        }
        string huella;
        if (subir)
        {
            if (x.Remoto != null) verRemota.Guardar(Rem(rr), rr, x.Local!.FechaUtc, parar);
            huella = Copiar(local, rl, remoto, Rem(rr), x.Local!.FechaUtc, SinCambios, parar, contar);
        }
        else
        {
            if (x.Local != null) GuardarLocal(verLocal, rl, x.Remoto!.FechaUtc, parar);
            huella = Copiar(remoto, Rem(rr), local, rl, x.Remoto!.FechaUtc, SinCambios, parar, contar);
        }
        var nuevo = Medir(rl, rr, huella);
        lock (cerrojo)
        {
            if (subir) res.Subidos++; else res.Bajados++;
            res.Bytes += (subir ? x.Local : x.Remoto)!.Tamano;
            if (nuevo == null) return;
            comunes[x.Ruta] = nuevo;
            if (subir) autores[x.Ruta] = new Autor(equipo, nuevo.TamRemoto, nuevo.FechaRemota);
        }
    }

    void GuardarLocal(Archivo ver, string ruta, DateTime? nueva, CancellationToken parar) => ver.Guardar(local, ruta, ruta, nueva, parar);

    static string Copiar(IAlmacen de, string origen, IAlmacen a, string destino, DateTime fecha, Action? antes, CancellationToken parar, Action<long>? contar = null)
    {
        using var s = de.Leer(origen);
        return a.Escribir(destino, contar == null ? s : new Contador(s, contar), fecha, antes, parar);
    }

    Comun? Medir(string rl, string rr, string huella)
    {
        var l = local.Info(rl);
        var r = remoto.Info(Rem(rr));
        return l != null && r != null ? new Comun(huella, l.Tamano, l.FechaUtc, r.Tamano, r.FechaUtc) : null;
    }

    static void LimpiarTemporales(IAlmacen a, string prefijo, Escaneo e, Resultado res)
    {
        foreach (var t in e.Temporales)
            try { a.Borrar(prefijo + t.Ruta); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { res.Avisos.Add($"Resto temporal sin borrar: {t.Ruta}"); }
    }

    // ---------- Bloqueo ----------

    void Bloquear(string ruta, string id, bool forzar)
    {
        enUso[id] = true;
        try { Tomar(ruta, id, forzar); } catch { enUso.TryRemove(id, out _); throw; }
    }

    void Tomar(string ruta, string id, bool forzar)
    {
        using var yo = Process.GetCurrentProcess();
        string texto = JsonSerializer.Serialize(new Bloqueo(equipo, Environment.ProcessId, yo.StartTime.ToUniversalTime(), DateTime.UtcNow, id));
        if (remoto.CrearNuevo(ruta, texto)) return;
        Bloqueo? b = null;
        try { b = JsonSerializer.Deserialize<Bloqueo>(LeerTexto(remoto, ruta)); } catch (Exception ex) when (ex is JsonException or IOException) { }
        if (!forzar && !(b != null && b.Equipo == equipo && !Vivo(b)))
            throw new ProyectoBloqueado(b == null ? "Otro equipo está sincronizando este proyecto." : $"{b.Equipo} está sincronizando este proyecto desde {b.Desde.ToLocalTime():dd/MM HH:mm}.");
        remoto.Borrar(ruta);
        if (!remoto.CrearNuevo(ruta, texto)) throw new ProyectoBloqueado("Otro equipo acaba de empezar a sincronizar este proyecto.");
    }

    static bool Vivo(Bloqueo b)
    {
        if (b.Proceso == Environment.ProcessId) return enUso.ContainsKey(b.Id);
        try { using var p = Process.GetProcessById(b.Proceso); return Math.Abs((p.StartTime.ToUniversalTime() - b.Inicio).TotalSeconds) < 2; }
        catch (ArgumentException) { return false; }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { return true; }
    }

    // ---------- Estado común ----------

    string? IdAlmacen() => IdAlmacen(remoto);
    static string? IdAlmacen(IAlmacen a)
    {
        if (a.Info(Control + "/id.txt") == null) return null;
        return Guid.TryParse(LeerTexto(a, Control + "/id.txt").Trim(), out var g) ? g.ToString("N") : throw new IOException("El identificador del destino está dañado.");
    }

    string CrearId()
    {
        PrepararDestino(remoto);
        return IdAlmacen()!;
    }

    // Una clave por carpeta local, proyecto y almacenamiento: cambiar cualquiera empieza de cero.
    string RutaEstado(string id) => RutaEstado(carpetaLocal, proyecto, id);
    static string RutaEstado(string carpetaLocal, string proyecto, string id) => "estado/" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{Path.GetFullPath(carpetaLocal).ToLowerInvariant()}|{proyecto.ToLowerInvariant()}|{id}")))[..32] + ".json";

    Estado CargarEstado(string? id, List<string> avisos)
    {
        if (id == null || Datos.Info(RutaEstado(id)) == null) return new();
        try
        {
            using var s = Datos.Leer(RutaEstado(id));
            var e = JsonSerializer.Deserialize<Estado>(s) ?? new();
            e.Archivos = new(e.Archivos, StringComparer.OrdinalIgnoreCase);
            return e;
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException)
        {
            avisos.Add("El estado de la última sincronización está dañado. Se compara como si fuera la primera vez.");
            return new();
        }
    }

    void GuardarEstado(string id, Estado estado) => EscribirTexto(Datos, RutaEstado(id), JsonSerializer.Serialize(estado));

    // ---------- Versiones y fichas ----------

    void Caducar(IAlmacen a, Resultado res, DateTimeOffset ahora)
    {
        string raiz = $"{Versiones}/{proyecto}";
        try
        {
            var quedan = new List<string>();
            foreach (var c in a.Subcarpetas(raiz))
            {
                // Solo se borra lo que tiene nombre y ficha del programa.
                bool nuestra = c.Length > 17 && DateTime.TryParseExact(c[..17], "yyyy-MM-dd_HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out _) && a.Info($"{raiz}/{c}/{Archivo.Ficha}") != null;
                if (nuestra && ahora.LocalDateTime - DateTime.ParseExact(c[..17], "yyyy-MM-dd_HHmmss", CultureInfo.InvariantCulture) > Conservar) a.BorrarCarpeta($"{raiz}/{c}");
                else quedan.Add(c);
            }
            if (quedan.Count > 0) EscribirTexto(a, $"{raiz}/{Archivo.Ficha}", Fichas.Indice(proyecto, quedan));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { res.Avisos.Add("No se pudieron revisar las versiones antiguas: " + ex.Message); }
    }

    // Verdadero si copia.md ha quedado igual en los dos lados.
    bool EscribirFichas(Comparacion comp, Resultado res, DateTimeOffset ahora, TimeSpan duracion, string? version)
    {
        var lados = new (IAlmacen a, string ruta)[] { (local, Exclusiones.Ficha), (remoto, Rem(Exclusiones.Ficha)) };
        try
        {
            var historial = new List<string> { Fichas.Traza(equipo, remoto.Nombre, ahora, duracion, res, version) };
            var registro = new List<string> { Fichas.Registro(equipo, ahora, comp, res) };
            string notas = "";
            foreach (var (a, ruta) in lados)
            {
                if (a.Info(ruta) == null) continue;
                string previo = LeerTexto(a, ruta);
                if (Configuracion.Leer(previo) == null) { res.Avisos.Add($"{Exclusiones.Ficha} ya existía y no es del programa; no se toca."); return false; }
                historial.AddRange(Fichas.LeerHistorial(previo));
                registro.AddRange(Fichas.LeerRegistro(previo));
                notas = Fichas.Unir(notas, Fichas.LeerNotas(previo));
            }
            var conflictos = local.Listar("", Filtro(comp.Config), default).Archivos.Keys.Where(k => k.Contains(".conflicto-remoto-")).Order().ToList();
            string texto = Fichas.Proyecto(proyecto, comp, res, Filtro(comp.Config), conflictos, $"{Versiones}/{proyecto}/", [.. historial.Distinct().OrderDescending()], [.. registro.Distinct().OrderDescending()], notas);
            foreach (var (a, ruta) in lados) EscribirTexto(a, ruta, texto);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { res.Avisos.Add($"No se pudo escribir {Exclusiones.Ficha}: {ex.Message}"); return false; }
    }

    internal static string Limpio(string s) => string.Concat(s.Select(c => char.IsLetterOrDigit(c) || c == '-' ? c : '-'));
    static string LeerTexto(IAlmacen a, string ruta) { using var r = new StreamReader(a.Leer(ruta), Encoding.UTF8); return r.ReadToEnd(); }
    internal static void EscribirTexto(IAlmacen a, string ruta, string texto) => a.Escribir(ruta, new MemoryStream(Encoding.UTF8.GetBytes(texto)), null, null, default);
}
