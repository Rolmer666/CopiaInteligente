using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using CopiaInteligente.Motor;

// Todo ocurre dentro de una carpeta temporal nueva que se borra al final.
if (args is ["--victima", var bl0, var br0, var bd0]) { var v0 = new Sincronizador("p", bl0, new Carpeta(br0, "NAS"), bd0, Exclusiones.Iniciales, "PC1"); var c0 = v0.Comparar(); Console.WriteLine("listo"); v0.Aplicar(c0); return 0; }

Console.OutputEncoding = Encoding.UTF8;
ThreadPool.SetMinThreads(300, 300);   // servidor y clientes comparten proceso: sin esto se esperan unos a otros
string raiz = Path.Combine(Path.GetTempPath(), "copia-inteligente-pruebas-" + Guid.NewGuid().ToString("N")[..8]);
Directory.CreateDirectory(raiz);
if (args is ["--servidor"]) { using var se = new ServidorSftp(); Console.WriteLine($"{se.Puerto} {se.Clave}"); Console.In.ReadLine(); return 0; }
if (args is ["--cli", var exeCli]) { try { return PruebasCli.Probar(raiz, exeCli); } finally { Thread.Sleep(300); Directory.Delete(raiz, true); } }
if (args is ["--programadas", var exeProg]) { try { return PruebasProgramadas.Probar(raiz, exeProg); } finally { Thread.Sleep(300); Directory.Delete(raiz, true); } }
if (args is ["--rendimiento-sftp", var cuantosS])
{
    using var sr = new ServidorSftp(); string? hs = null;
    try { new Sftp("x", "127.0.0.1", sr.Puerto, ServidorSftp.Usuario, sr.Clave, "/", null); } catch (HuellaNoConfiada h) { hs = h.Huella; }
    try { Rendimiento.Medir(raiz, int.Parse(cuantosS), sr, hs); } finally { sr.Cortar(); Thread.Sleep(500); Directory.Delete(raiz, true); }
    return 0;
}
if (args is ["--hilos", var via, var cuantosH])
{
    using var sh = via == "sftp" ? new ServidorSftp() : null; string? hh = null;
    if (sh != null) try { new Sftp("x", "127.0.0.1", sh.Puerto, ServidorSftp.Usuario, sh.Clave, "/", null); } catch (HuellaNoConfiada h) { hh = h.Huella; }
    try { Rendimiento.Hilos(raiz, via, int.Parse(cuantosH), sh, hh); } finally { sh?.Cortar(); Thread.Sleep(500); Directory.Delete(raiz, true); }
    return 0;
}
if (args is ["--rendimiento", var cuantos]) { try { Rendimiento.Medir(raiz, int.Parse(cuantos)); } finally { Directory.Delete(raiz, true); } return 0; }

var pruebas = new (string nombre, Action<Banco> hacer)[]
{
    ("Primera vez: lo de aquí sube y lo de allí baja", b =>
    {
        b.L("a.txt", "uno"); b.R("sub/b.txt", "dos"); b.L("igual.txt", "x"); b.R("igual.txt", "x");
        var c = b.Comparar();
        b.Caso(c, "a.txt", Caso.SoloAqui, Accion.Subir); b.Caso(c, "sub/b.txt", Caso.SoloRemoto, Accion.Bajar); b.Caso(c, "igual.txt", Caso.Igual, Accion.NoTocar);
        b.Aplicar(c); b.EsR("a.txt", "uno"); b.EsL("sub/b.txt", "dos"); b.TodoIgual();
    }),
    ("Primera vez con contenidos distintos: conflicto", b => { b.L("a.txt", "uno"); b.R("a.txt", "otro"); b.Caso(b.Comparar(), "a.txt", Caso.Conflicto, Accion.ConservarAmbos); }),
    ("Comparar no escribe nada en ningún lado", b =>
    {
        b.L("a.txt", "1"); b.R("a.txt", "2"); b.Comparar();
        b.Si(Directory.GetFileSystemEntries(b.Local, "*", SearchOption.AllDirectories).Length == 1, "local tocado");
        b.Si(Directory.GetFiles(b.Remoto, "*", SearchOption.AllDirectories).Length == 1, "remoto tocado");
    }),
    ("Cambio solo aquí", b => { b.Base("a.txt", "v1"); b.L("a.txt", "v2"); var c = b.Comparar(); b.Caso(c, "a.txt", Caso.NuevoAqui, Accion.Subir); b.Aplicar(c); b.EsR("a.txt", "v2"); b.TodoIgual(); }),
    ("Cambio solo en remoto", b => { b.Base("a.txt", "v1"); b.R("a.txt", "v2"); var c = b.Comparar(); b.Caso(c, "a.txt", Caso.NuevoRemoto, Accion.Bajar); b.Aplicar(c); b.EsL("a.txt", "v2"); b.TodoIgual(); }),
    ("Manda el estado común, no la fecha", b =>
    {
        b.Base("a.txt", "v1"); b.L("a.txt", "v2"); File.SetLastWriteTimeUtc(Path.Combine(b.Local, "a.txt"), new DateTime(2001, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        b.Caso(b.Comparar(), "a.txt", Caso.NuevoAqui, Accion.Subir);
    }),
    ("Fecha nueva con el mismo contenido: igual", b => { b.Base("a.txt", "v1"); File.SetLastWriteTimeUtc(Path.Combine(b.Local, "a.txt"), DateTime.UtcNow.AddHours(1)); b.Caso(b.Comparar(), "a.txt", Caso.Igual, Accion.NoTocar); }),
    ("Mismo cambio en los dos: igual", b => { b.Base("a.txt", "v1"); b.L("a.txt", "v2"); b.R("a.txt", "v2"); b.Caso(b.Comparar(), "a.txt", Caso.Igual, Accion.NoTocar); }),
    ("Conflicto: se conservan ambos y los lados quedan iguales", b =>
    {
        b.Base("a.cs", "v1"); b.L("a.cs", "mío"); b.R("a.cs", "suyo"); b.Aplicar(b.Comparar());
        b.EsL("a.cs", "mío"); b.EsR("a.cs", "mío");
        var copia = Directory.GetFiles(b.Local, "a.cs.conflicto-remoto-*").Single();
        b.Si(File.ReadAllText(copia) == "suyo" && !copia.EndsWith(".cs"), "copia del conflicto"); b.TodoIgual();
        b.Si(b.Ficha().Contains(Path.GetFileName(copia)), "copia.md no cita el conflicto");
    }),
    ("Borrado aquí: no se toca; solo se propaga con permiso y queda guardado", b =>
    {
        b.Base("a.txt", "v1"); File.Delete(Path.Combine(b.Local, "a.txt"));
        var c = b.Comparar(); b.Caso(c, "a.txt", Caso.BorradoAqui, Accion.NoTocar); b.Aplicar(c); b.EsR("a.txt", "v1");
        c = b.Comparar(); b.Linea(c, "a.txt").Accion = Accion.Subir;
        b.Lanza<InvalidOperationException>(() => b.S.Aplicar(c)); b.EsR("a.txt", "v1");
        b.Si(b.S.Aplicar(c, permitirBorrados: true).Borrados == 1, "no borró"); b.NoR("a.txt"); b.Guardado(b.Destino, "a.txt", "v1");
        b.Si(b.Comparar().Lineas.Count == 0, "queda rastro");
    }),
    ("Borrado en remoto: se puede restaurar desde aquí", b =>
    {
        b.Base("a.txt", "v1"); File.Delete(Path.Combine(b.Remoto, "a.txt")); var c = b.Comparar(); b.Caso(c, "a.txt", Caso.BorradoRemoto, Accion.NoTocar);
        b.Linea(c, "a.txt").Accion = Accion.Subir; b.Aplicar(c); b.EsR("a.txt", "v1"); b.TodoIgual();
    }),
    ("Borrado en remoto y cambiado aquí: avisa", b => { b.Base("a.txt", "v1"); File.Delete(Path.Combine(b.Remoto, "a.txt")); b.L("a.txt", "v2"); b.Si(b.Linea(b.Comparar(), "a.txt").Nota != null, "sin nota"); }),
    ("Antes de sustituir se guarda la versión, con ficha", b =>
    {
        b.Base("a.txt", "v1"); b.L("a.txt", "v2"); b.Aplicar(b.Comparar()); b.Guardado(b.Destino, "a.txt", "v1");
        b.R("a.txt", "v3"); b.Aplicar(b.Comparar()); b.Guardado(b.Datos, "a.txt", "v2");
        foreach (var f in Directory.GetFiles(b.Destino, "LEEME-IA.md", SearchOption.AllDirectories).Where(f => f.Contains("PC1")))
            b.Si(File.ReadAllText(f).Contains("Estado: completa") && File.ReadAllText(f).Contains("`a.txt`"), "ficha mal");
    }),
    ("Versiones: caducan a los 7 días y no se borra nada ajeno", b =>
    {
        b.Base("a.txt", "v1"); string v = Path.Combine(b.Destino, "_versiones", "p");
        string Crear(int dias, bool ficha) { string d = Path.Combine(v, $"{DateTime.Now.AddDays(-dias):yyyy-MM-dd_HHmmss}_PC1_abcd"); Directory.CreateDirectory(d); if (ficha) File.WriteAllText(Path.Combine(d, "LEEME-IA.md"), "x"); return d; }
        string vieja = Crear(8, true), reciente = Crear(6, true), sinFicha = Crear(9, false), ajena = Path.Combine(v, "mis cosas"); Directory.CreateDirectory(ajena);
        b.L("a.txt", "v2"); b.Aplicar(b.Comparar());
        b.Si(!Directory.Exists(vieja), "no caducó"); b.Si(Directory.Exists(reciente) && Directory.Exists(sinFicha) && Directory.Exists(ajena), "borró de más");
    }),
    ("Exclusiones: .git, claves y node_modules no viajan; .env.example sí", b =>
    {
        foreach (var f in new[] { ".git/config", "node_modules/x/i.js", "sub/.env", ".env.local", "clave.pem", ".env.example", "ok.txt" }) b.L(f, "z");
        b.Aplicar(b.Comparar()); b.EsR(".env.example", "z"); b.EsR("ok.txt", "z");
        foreach (var f in new[] { ".git/config", "node_modules/x/i.js", "sub/.env", ".env.local", "clave.pem" }) b.NoR(f);
    }),
    ("Carpeta normal: viaja todo, menos copia.md y lo que diga el usuario", b =>
    {
        string[] todo = [".git/config", ".git/objects/ab", "sub/.git", "node_modules/x/i.js", "bin/a.dll", ".env", "claves.kdbx", "x.tmp", "Thumbs.db", "foto.jpg", "sub/copia.md"];
        b.S.CrearFicha(true); foreach (var f in todo.Append("borradores/b.txt")) b.L(f, "z");
        var c0 = Sincronizador.LeerOpciones(b.Local)!; b.Si(c0.Carpeta && c0.DeSerie, "no es carpeta"); b.S.GuardarOpciones(c0, c0.Opciones with { Excluir = ["borradores/"] }, "");
        b.Aplicar(b.Comparar()); foreach (var f in todo) b.EsR(f, "z"); b.NoR("borradores/b.txt"); b.TodoIgual();
        string t = b.Ficha(); b.Si(t.Contains("- Clase: carpeta normal") && !t.Contains("Reservado para:") && !t.Contains("- Tipo") && !t.Contains("copia.exe") && !t.Contains("## Notas"), "copia.md no es la sencilla: " + t);
        var o = b.Otro("PC2"); o.S.CrearFicha(); var c = o.Comparar(); b.Si(c.Config.Carpeta && c.Avisos.Any(a => a.Contains("carpeta normal")), "el otro equipo no se entera"); o.Aplicar(c); o.EsL(".env", "z"); o.EsL(".git/config", "z"); o.TodoIgual();
    }),
    ("Carpeta normal: el equipo principal decide los conflictos", b =>
    {
        b.S.CrearFicha(true); var c = Sincronizador.LeerOpciones(b.Local)!; b.S.GuardarOpciones(c, c.Opciones with { GanaPrioridad = true, Equipos = ["PC1", "PC2"] }, "");
        b.Base("a.txt", "v1"); var o = b.Otro("PC2"); o.Aplicar(o.Comparar()); o.L("a.txt", "de PC2"); o.Aplicar(o.Comparar()); b.L("a.txt", "de PC1"); b.Caso(b.Comparar(), "a.txt", Caso.Conflicto, Accion.Subir);
    }),
    ("De carpeta normal a proyecto y al revés: no se borra nada", b =>
    {
        b.S.CrearFicha(true); b.L(".env", "z"); b.L("a.txt", "z"); b.Aplicar(b.Comparar()); b.EsR(".env", "z");
        var c = Sincronizador.LeerOpciones(b.Local)!; b.S.GuardarOpciones(c, c.Opciones with { Carpeta = false }, ""); string t = b.Ficha(); b.Si(t.Contains("- Clase: proyecto") && t.Contains("- Tipo: sin definir") && t.Contains("- Reservado para: ninguno") && t.Contains("copia.exe"), "falta lo del proyecto");
        var p = b.Comparar(); b.Si(p.Lineas.All(x => x.Ruta != ".env"), "sigue .env"); b.Aplicar(p); b.EsR(".env", "z"); b.EsL(".env", "z");
        c = Sincronizador.LeerOpciones(b.Local)!; b.S.GuardarOpciones(c, c.Opciones with { Carpeta = true }, ""); t = b.Ficha(); b.Si(!t.Contains("- Tipo:") && !t.Contains("- Reservado para:"), "sobra lo del proyecto"); b.Aplicar(b.Comparar()); b.TodoIgual(); b.EsR(".env", "z");
    }),
    ("Un copia.md de la 0.1.7 sigue siendo un proyecto y de serie", b =>
    {
        b.S.CrearFicha(); string f = Path.Combine(b.Local, "copia.md"); File.WriteAllText(f, string.Join("\n", File.ReadAllLines(f).Where(l => !l.StartsWith("- Clase:") && !l.StartsWith("- Comparar por:"))));
        var c = Sincronizador.LeerOpciones(b.Local)!; b.Si(!c.Carpeta && !c.PorContenido && c.DeSerie && c.Avisos.Count == 0, "no se entiende"); b.Si(c.Con(c.Opciones) == c.Texto, "cambia sola");
        b.Si(c.Con(c.Opciones with { Carpeta = true }).Contains("- Clase: carpeta normal"), "no se puede pasar a carpeta");
    }),
    ("Por contenido: ve lo que cambia sin cambiar de tamaño ni de fecha", b =>
    {
        void Callado(string raiz, string texto) { string f = Path.Combine(raiz, "a.txt"); var d = File.GetLastWriteTimeUtc(f); File.WriteAllText(f, texto); File.SetLastWriteTimeUtc(f, d); }
        b.Base("a.txt", "v1"); b.Base("b.txt", "x"); Callado(b.Local, "v2"); b.Caso(b.Comparar(), "a.txt", Caso.Igual, Accion.NoTocar);
        var c = b.S.Comparar(porContenido: true); b.Caso(c, "a.txt", Caso.NuevoAqui, Accion.Subir); b.Si(c.Ocultos == 1 && b.Linea(c, "a.txt").Nota != null && !b.Linea(c, "b.txt").Oculto, "no lo señala"); b.Aplicar(c); b.EsR("a.txt", "v2");
        Callado(b.Remoto, "v3"); var o = Sincronizador.LeerOpciones(b.Local)!; b.S.GuardarOpciones(o, o.Opciones with { PorContenido = true }, ""); c = b.Comparar(); b.Caso(c, "a.txt", Caso.NuevoRemoto, Accion.Bajar); b.Aplicar(c); b.EsL("a.txt", "v3");
        Callado(b.Local, "v4"); Callado(b.Remoto, "v5"); b.Caso(b.Comparar(), "a.txt", Caso.Conflicto, Accion.ConservarAmbos);
    }),
    ("Si cambia entre comparar y copiar, no se toca", b =>
    {
        b.Base("a.txt", "v1"); b.L("a.txt", "v2"); var c = b.Comparar(); b.R("a.txt", "de otro"); var r = b.S.Aplicar(c);
        b.Si(r.Errores.Count == 1, "sin error"); b.EsR("a.txt", "de otro"); b.Caso(b.Comparar(), "a.txt", Caso.Conflicto, Accion.ConservarAmbos);
    }),
    ("Archivo abierto en exclusiva: ilegible, y el resto sigue", b =>
    {
        b.Base("a.txt", "v1"); b.L("a.txt", "v2!"); b.L("b.txt", "b");
        using var f = new FileStream(Path.Combine(b.Local, "a.txt"), FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var c = b.Comparar(); b.Caso(c, "a.txt", Caso.Ilegible, Accion.NoTocar); b.Aplicar(c); b.EsR("b.txt", "b"); b.EsR("a.txt", "v1");
    }),
    ("Destino ausente: falla sin tratarlo como borrado", b =>
    {
        b.Base("a.txt", "v1"); Directory.Move(b.Destino, b.Destino + "-fuera"); b.Lanza<DestinoNoDisponible>(() => b.Comparar()); b.EsL("a.txt", "v1");
        b.Si(!Directory.Exists(b.Destino), "creó el destino");
    }),
    ("Remoto vaciado: avisa y no borra aquí", b => { b.Base("a.txt", "v1"); Directory.Delete(b.Remoto, true); var c = b.Comparar(); b.Si(c.Avisos.Count > 0, "sin aviso"); b.Caso(c, "a.txt", Caso.BorradoRemoto, Accion.NoTocar); b.Aplicar(c); b.EsL("a.txt", "v1"); }),
    ("Bloqueo: otro equipo espera; el mío caducado se recupera", b =>
    {
        b.Base("a.txt", "v1"); b.L("a.txt", "v2"); string bl = Path.Combine(b.Destino, "_copia-inteligente", "bloqueos", "p.json"); Directory.CreateDirectory(Path.GetDirectoryName(bl)!);
        string Texto(string pc) => $$"""{"Equipo":"{{pc}}","Proceso":999999,"Inicio":"2026-01-01T00:00:00Z","Desde":"2026-01-01T00:00:00Z"}""";
        File.WriteAllText(bl, Texto("PC2")); var c = b.Comparar(); b.Lanza<ProyectoBloqueado>(() => b.S.Aplicar(c)); b.EsR("a.txt", "v1"); b.Si(File.Exists(bl), "quitó el bloqueo ajeno");
        File.WriteAllText(bl, Texto("PC1")); b.Aplicar(c); b.EsR("a.txt", "v2"); b.Si(!File.Exists(bl), "bloqueo sin soltar");
    }),
    ("Dos equipos: lo de uno llega al otro", b =>
    {
        b.Base("a.txt", "v1"); var dos = b.Otro("PC2"); dos.Aplicar(dos.Comparar()); dos.EsL("a.txt", "v1");
        dos.L("a.txt", "v2"); dos.Aplicar(dos.Comparar()); var c = b.Comparar(); b.Caso(c, "a.txt", Caso.NuevoRemoto, Accion.Bajar); b.Aplicar(c); b.EsL("a.txt", "v2");
    }),
    ("copia.md: gana el equipo con prioridad, en los dos sentidos", b =>
    {
        b.L("copia.md", "- Equipos por prioridad: PC1, PC2\n- En conflicto: gana la prioridad\n"); b.Base("a.txt", "v1");
        var dos = b.Otro("PC2"); dos.Aplicar(dos.Comparar());
        dos.L("a.txt", "de dos"); dos.Aplicar(dos.Comparar()); b.L("a.txt", "de uno");
        var c = b.Comparar(); b.Caso(c, "a.txt", Caso.Conflicto, Accion.Subir); b.Aplicar(c); b.EsR("a.txt", "de uno"); b.Guardado(b.Destino, "a.txt", "de dos");
        dos.L("a.txt", "otra de dos"); c = dos.Comparar(); dos.Caso(c, "a.txt", Caso.Conflicto, Accion.Bajar); dos.Aplicar(c); dos.EsL("a.txt", "de uno"); dos.Guardado(dos.Datos, "a.txt", "otra de dos");
    }),
    ("copia.md: si nadie sabe quién subió el remoto, se conservan ambos", b =>
    {
        b.L("copia.md", "- Equipos por prioridad: PC1\n- En conflicto: gana la prioridad\n"); b.Base("a.txt", "v1"); b.L("a.txt", "x1"); b.R("a.txt", "a mano");
        b.Caso(b.Comparar(), "a.txt", Caso.Conflicto, Accion.ConservarAmbos);
    }),
    ("copia.md: traza de los dos equipos, igual en ambos lados, y conserva mis notas", b =>
    {
        b.L("copia.md", "Nota mía\n- Excluir también: dist/, *.log\n"); b.L("dist/x.js", "x"); b.L("a.log", "x"); b.Base("a.txt", "v1"); b.NoR("dist/x.js"); b.NoR("a.log");
        var dos = b.Otro("PC2"); dos.Aplicar(dos.Comparar()); string t = dos.Ficha();
        b.Si(t.Contains("Nota mía") && t.Contains("| `PC1` |") && t.Contains("| `PC2` |"), "traza incompleta"); b.Si(File.ReadAllText(Path.Combine(b.Remoto, "copia.md")) == t, "lados distintos");
        dos.L("copia.md", t.Replace("*.log", "*.bak")); dos.Aplicar(dos.Comparar()); b.Aplicar(b.Comparar()); b.Si(b.Ficha().Contains("*.bak"), "no llegó la configuración");
    }),
    ("copia.md acumula: historial sin límite, registro y notas de los dos equipos", b =>
    {
        b.S.CrearFicha(); b.Base("a.txt", "v0"); var dos = b.Otro("PC2"); dos.Aplicar(dos.Comparar());
        string fila = b.Ficha().ReplaceLineEndings("\n").Split('\n').First(x => x.StartsWith("| 2")); string viejas = string.Join("\n", Enumerable.Range(0, 80).Select(i => fila.Replace(fila[..21], $"| 2020-01-01 00:{i / 60:00}:{i % 60:00}")));
        b.R("copia.md", dos.Ficha().ReplaceLineEndings("\n").Replace(fila, fila + "\n" + viejas));
        b.L("copia.md", b.Ficha().ReplaceLineEndings("\n").Replace("quieras conservar -->\n", "quieras conservar -->\nnota de uno\n") + "\n## Apartado de mi IA\n\ntexto suelto\n");
        dos.L("copia.md", dos.Ficha().ReplaceLineEndings("\n").Replace("quieras conservar -->\n", "quieras conservar -->\nnota de dos\n"));
        b.L("a.txt", "mio"); b.R("a.txt", "suyo"); var c = b.Comparar(); b.Si(c.FichaPendiente && !c.ConfigEnConflicto, "pendiente"); Sincronizador.Orientar(c, Sentido.Traer); b.Aplicar(c); dos.Aplicar(dos.Comparar()); b.Aplicar(b.Comparar());
        string t = b.Ficha(); foreach (var x in new[] { "nota de uno", "nota de dos", "## Apartado de mi IA", "texto suelto" }) b.Si(t.Split(x).Length == 2, $"«{x}» falta o está repetido");
        b.Si(Sincronizador.Historial(b.Local).Count == 85, $"historial {Sincronizador.Historial(b.Local).Count}"); b.Si(t.Contains("· traer · conflictos (1): `a.txt`"), "registro"); b.Si(t == File.ReadAllText(Path.Combine(b.Remoto, "copia.md")), "lados distintos"); b.Si(!b.Comparar().FichaPendiente, "sigue pendiente");
    }),
    ("Restaurar: recupera, guarda lo actual, no toca el destino y se puede deshacer", b =>
    {
        b.S.CrearFicha(); b.Base("d/a.txt", "v1"); b.L("d/a.txt", "v2"); b.L("b.txt", "b"); b.Aplicar(b.Comparar()); b.R("d/a.txt", "v3"); b.Aplicar(b.Comparar()); b.EsL("d/a.txt", "v3");
        var vs = b.S.VerVersiones(); b.Si(vs.Count == 2 && vs.Count(v => v.EnDestino) == 1 && vs.All(v => v.Equipo == "PC1" && v.Caduca > DateTime.Now.AddDays(6)), $"versiones {vs.Count}");
        var remota = vs.Single(v => v.EnDestino); var c = b.S.VerContenido(remota); b.Si(c.Single().Guardado.Ruta == "d/a.txt" && !c[0].Igual && c[0].Actual != null, "contenido");
        Thread.Sleep(1100);   // dos versiones del mismo segundo no tienen orden entre sí
        b.Si(b.S.Restaurar(remota, c).Correcto, "falla"); b.EsL("d/a.txt", "v1"); b.EsR("d/a.txt", "v3"); b.Guardado(b.Datos, "a.txt", "v3"); b.Si(b.S.VerContenido(remota)[0].Igual, "no sale igual"); b.Si(b.Ficha().Contains("· restaurar desde `") && !b.Comparar().FichaPendiente, "registro");
        b.Caso(b.Comparar(), "d/a.txt", Caso.NuevoAqui, Accion.Subir); var nueva = b.S.VerVersiones().First(v => !v.EnDestino); c = b.S.VerContenido(nueva); File.Delete(Path.Combine(b.Local, "d", "a.txt")); b.Si(b.S.Restaurar(nueva, c).Errores.Count == 1, "no ve que ha cambiado");
        c = b.S.VerContenido(nueva); b.Si(c[0].Actual == null, "sigue"); b.Si(b.S.Restaurar(nueva, c).Correcto, "deshacer"); b.EsL("d/a.txt", "v3"); b.Aplicar(b.Comparar()); b.TodoIgual(); b.Si(File.ReadAllText(Path.Combine(b.Remoto, "copia.md")).Contains("· restaurar desde `"), "no llega al destino");
    }),
    ("Archivos que no se pueden leer: se dicen y no se tocan", b =>
    {
        b.L("a.txt", "uno"); b.R("a.txt", "dos"); b.L("b.txt", "b"); using (new FileStream(Path.Combine(b.Local, "a.txt"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        { var c = b.Comparar(); b.Si(c.Ilegibles == 1 && c.EnLaNube == 0 && c.Avisos[0].StartsWith("Archivos que no se han podido leer y no se copiarán: 1"), string.Join("|", c.Avisos)); b.Si(b.S.Aplicar(c).Correcto, "falla"); } b.EsL("a.txt", "uno"); b.EsR("a.txt", "dos"); b.Si(b.Ficha().Contains("no se pudieron leer (1): `a.txt`"), "registro");
        b.Si(Motivos.De(new IOException("El proveedor. : 'C:\\x\\y.txt'.", unchecked((int)0x8007016A))) == Motivos.Nube && Motivos.De(new IOException("Está en uso 'C:\\x\\y.txt'.")) == "Está en uso", "motivos: " + Motivos.De(new IOException("Está en uso 'C:\\x\\y.txt'.")));
    }),
    ("copia.md: configurado distinto en los dos lados, no se pisa ninguno", b =>
    {
        b.Base("a.txt", "v1"); string t = b.Ficha(), uno = t.Replace("prioridad: ninguno", "prioridad: PC1"), dos = t.Replace("prioridad: ninguno", "prioridad: PC2");
        b.L("copia.md", uno); b.R("copia.md", dos); var c = b.Comparar(); b.Si(c.ConfigEnConflicto && c.Avisos.Count > 0, "sin aviso"); b.S.Aplicar(c); b.EsL("copia.md", uno); b.EsR("copia.md", dos);
    }),
    ("copia.md de inicio: explica las opciones y no pisa uno existente", b =>
    {
        b.Si(b.S.CrearFicha() && !b.S.CrearFicha(), "creación"); string t = b.Ficha(); b.Si(t.Contains("Reservado para") && t.Contains("Si eres una IA") && t.Contains("hostname"), "sin guía");
        b.Base("a.txt", "v1"); b.Si(b.Ficha().Contains("Si eres una IA") && b.Ficha().Contains("| `PC1` |"), "guía perdida al sincronizar");
    }),
    ("Reserva: el otro equipo solo baja, y editar su copia.md no la quita", b =>
    {
        b.Base("a.txt", "v1"); b.Base("b.txt", "v1"); var dos = b.Otro("PC2"); dos.Aplicar(dos.Comparar());
        b.L("copia.md", b.Ficha().Replace("Reservado para: ninguno", "Reservado para: PC1")); b.L("b.txt", "v2"); b.Aplicar(b.Comparar());
        dos.L("a.txt", "de dos"); dos.L("nuevo.txt", "n"); dos.L("copia.md", dos.Ficha().Replace("prioridad: ninguno", "prioridad: PC2"));
        var c = dos.Comparar(); dos.Caso(c, "a.txt", Caso.NuevoAqui, Accion.NoTocar); dos.Caso(c, "nuevo.txt", Caso.SoloAqui, Accion.NoTocar); dos.Caso(c, "b.txt", Caso.NuevoRemoto, Accion.Bajar);
        dos.Aplicar(c); dos.EsL("b.txt", "v2"); b.EsR("a.txt", "v1"); b.NoR("nuevo.txt"); b.Si(dos.Ficha().Contains("Reservado para: PC1") && !dos.Ficha().Contains("prioridad: PC2"), "reserva perdida");
        c = dos.Comparar(); dos.Linea(c, "a.txt").Accion = Accion.Subir; dos.Lanza<ProyectoReservado>(() => dos.S.Aplicar(c)); b.EsR("a.txt", "v1");
        b.Si(dos.S.Aplicar(c, saltarReserva: true).Correcto, "no deja saltarla"); b.EsR("a.txt", "de dos");
        b.L("copia.md", b.Ficha().Replace("Reservado para: PC1", "Reservado para: ninguno")); b.Aplicar(b.Comparar()); dos.Caso(dos.Comparar(), "nuevo.txt", Caso.SoloAqui, Accion.Subir);
    }),
    ("Reserva: caduca a su hora, y una fecha ilegible la mantiene", b =>
    {
        void Con(string v) => b.R("copia.md", $"- Reservado para: {v}\n"); b.L("a.txt", "1");
        Con($"PC2 hasta {DateTime.Now.AddHours(1):yyyy-MM-dd HH:mm}"); b.Caso(b.Comparar(), "a.txt", Caso.SoloAqui, Accion.NoTocar);
        Con($"PC2 hasta {DateTime.Now.AddHours(-1):yyyy-MM-dd HH:mm}"); b.Caso(b.Comparar(), "a.txt", Caso.SoloAqui, Accion.Subir);
        Con("PC2 hasta mañana"); b.Caso(b.Comparar(), "a.txt", Caso.SoloAqui, Accion.NoTocar); Con("pc1"); b.Caso(b.Comparar(), "a.txt", Caso.SoloAqui, Accion.Subir);
    }),
    ("Reserva hecha entre comparar y copiar: obliga a repetir", b => { b.Base("a.txt", "v1"); b.L("a.txt", "v2"); var c = b.Comparar(); b.R("copia.md", b.Ficha().Replace("Reservado para: ninguno", "Reservado para: PC2")); b.Lanza<IOException>(() => b.S.Aplicar(c)); b.EsR("a.txt", "v1"); }),
    ("copia.md: tipo trabajo o personal", b =>
    {
        b.S.CrearFicha(); b.Base("a.txt", "v1"); var c = b.Comparar(); b.Si(c.Config.Tipo == null && c.Avisos.Count == 0, "inicio");
        b.L("copia.md", b.Ficha().Replace("Tipo: sin definir", "Tipo: Trabajo")); b.Aplicar(b.Comparar()); var dos = b.Otro("PC2"); b.Si(dos.Comparar().Config.Tipo == "trabajo", "no llega al otro equipo");
        b.L("copia.md", b.Ficha().Replace("Tipo: Trabajo", "Tipo: ocio")); c = b.Comparar(); b.Si(c.Config.Tipo == null && c.Avisos.Count == 1, "valor desconocido sin aviso");
    }),
    ("Comparar avisa de cada archivo y se puede parar", b =>
    {
        b.L("uno.txt", "1"); b.L("d/dos.txt", "2"); b.R("tres.txt", "3"); var m = new List<Mirada>(); var c = b.S.Comparar(default, x => { lock (m) m.Add(x); });
        b.Si(m.Last(x => x.Etapa == Etapa.Aqui).Cuenta == 2 && m.Last(x => x.Etapa == Etapa.Remoto).Cuenta == 1, "recuentos"); b.Si(m.Select(x => (int)x.Etapa).SequenceEqual(m.Select(x => (int)x.Etapa).Order()), "orden");
        b.Si(m.Where(x => x.Caso != null).Select(x => (x.Ruta, x.Caso!.Value)).SequenceEqual(c.Lineas.Select(x => (x.Ruta, x.Caso))), "casos");
        var cts = new CancellationTokenSource(); b.Lanza<OperationCanceledException>(() => b.S.Comparar(cts.Token, x => { if (x.Etapa == Etapa.Cruce) cts.Cancel(); }));
    }),
    ("Sentido: traer solo cambia este equipo y llevar solo el destino", b =>
    {
        foreach (var n in new[] { "igual", "aqui", "alli", "choque", "borradoalli" }) b.L(n + ".txt", "v1"); b.Aplicar(b.Comparar());
        void Cambiar(string v) { b.L("aqui.txt", "aqui" + v); b.R("alli.txt", "alli" + v); b.L("choque.txt", "mio" + v); b.R("choque.txt", "suyo" + v); }
        Cambiar("2"); b.L("soloaqui.txt", "x"); b.R("soloalli.txt", "y"); File.Delete(Path.Combine(b.Remoto, "borradoalli.txt"));
        var c = b.Comparar(); b.Si(Sincronizador.Cuantos(c, Sentido.Traer) == 3 && Sincronizador.Cuantos(c, Sentido.Llevar) == 3 && Sincronizador.Cuantos(c, Sentido.Sincronizar) == 5, "recuento");
        Sincronizador.Orientar(c, Sentido.Llevar); b.Si(!c.Lineas.Any(x => x.TocaLocal), "llevar toca aquí"); Sincronizador.Orientar(c, Sentido.Sincronizar); b.Caso(c, "choque.txt", Caso.Conflicto, Accion.ConservarAmbos);
        Sincronizador.Orientar(c, Sentido.Traer); b.Si(!c.Lineas.Any(x => x.TocaRemoto || x.EsBorrado), "traer toca el destino"); b.Aplicar(c);
        b.EsL("alli.txt", "alli2"); b.EsL("soloalli.txt", "y"); b.EsL("choque.txt", "suyo2"); b.Guardado(b.Datos, "choque.txt", "mio2"); b.EsR("aqui.txt", "v1"); b.EsL("aqui.txt", "aqui2"); b.NoR("soloaqui.txt"); b.EsL("borradoalli.txt", "v1");
        Cambiar("3"); c = b.Comparar(); Sincronizador.Orientar(c, Sentido.Llevar); b.Aplicar(c);
        b.EsR("aqui.txt", "aqui3"); b.EsR("soloaqui.txt", "x"); b.EsR("choque.txt", "mio3"); b.Guardado(b.Destino, "choque.txt", "suyo3"); b.EsL("alli.txt", "alli2"); b.NoR("borradoalli.txt");
    }),
    ("Sentido: el copia.md del destino manda, y se levanta sincronizando", b =>
    {
        b.S.CrearFicha(); b.Base("a.txt", "v1"); b.R("copia.md", b.Ficha().Replace("permitido: cualquiera", "permitido: solo traer")); b.L("a.txt", "v2");
        var c = b.Comparar(); b.Caso(c, "a.txt", Caso.NuevoAqui, Accion.NoTocar); b.Si(c.Impide(Sentido.Llevar) != null && c.Impide(Sentido.Traer) == null && c.FichaPendiente, "permisos"); b.Si(b.S.Recomendar(c).Confianza == "baja", "recomienda lo que no se puede"); b.Lanza<SentidoNoPermitido>(() => Sincronizador.Orientar(c, Sentido.Llevar));
        b.Linea(c, "a.txt").Accion = Accion.Subir; b.Lanza<SentidoNoPermitido>(() => b.S.Aplicar(c)); b.EsR("a.txt", "v1");
        b.Aplicar(b.Comparar()); b.Si(b.Ficha().Contains("permitido: solo traer"), "no baja la opción");
        b.L("copia.md", b.Ficha().Replace("permitido: solo traer", "permitido: solo llevar")); c = b.Comparar(); b.Si(c.Impide(Sentido.Llevar) != null && c.Impide(Sentido.Traer) != null, "se la salta desde aquí");
        b.Aplicar(c); b.R("b.txt", "n"); c = b.Comparar(); b.Caso(c, "a.txt", Caso.NuevoAqui, Accion.Subir); b.Caso(c, "b.txt", Caso.SoloRemoto, Accion.NoTocar); b.Si(!c.FichaPendiente, "pendiente"); b.Aplicar(c); b.EsR("a.txt", "v2");
    }),
    ("Segundo equipo: su copia.md recién creado toma la configuración del destino", b =>
    {
        b.S.CrearFicha(); b.L("copia.md", b.Ficha().Replace("Tipo: sin definir", "Tipo: trabajo")); b.L("a.txt", "v1"); b.Aplicar(b.Comparar());
        var dos = b.Otro("PC2"); dos.L("copia.md", b.Ficha().Replace("Tipo: trabajo", "Tipo: sin definir").Replace("- Sentido permitido: cualquiera" + Environment.NewLine, "").Replace("- Sentido permitido: cualquiera\n", ""));
        var c = dos.Comparar(); dos.Si(!c.ConfigEnConflicto && c.Config.Tipo == "trabajo", "conflicto falso"); dos.Aplicar(c); dos.EsL("a.txt", "v1"); dos.Si(dos.Ficha().Contains("Tipo: trabajo"), "no la toma");
    }),
    ("Carpeta base: se distingue si falta, y se crea con lo necesario", b =>
    {
        string nueva = Path.Combine(b.Destino, "uno", "dos"); IAlmacen Abrir(bool crear)
        {
            if (b.Srv != null) return new Sftp("x", "127.0.0.1", b.Srv.Puerto, ServidorSftp.Usuario, b.Srv.Clave, ServidorSftp.Ruta(nueva), b.Huella, crear);
            var x = new Carpeta(nueva, "x"); if (crear) x.Crear(); x.Comprobar(); return x;
        }
        b.Lanza<FaltaCarpeta>(() => Abrir(false)); b.Si(!Directory.Exists(nueva), "creada sin pedirlo");
        var a = Abrir(true); try
        {
            Sincronizador.PrepararDestino(a); string id = File.ReadAllText(Path.Combine(nueva, "_copia-inteligente", "id.txt")); File.WriteAllText(Path.Combine(nueva, "LEEME-IA.md"), "mío"); Sincronizador.PrepararDestino(a);
            b.Si(id == File.ReadAllText(Path.Combine(nueva, "_copia-inteligente", "id.txt")) && File.ReadAllText(Path.Combine(nueva, "LEEME-IA.md")) == "mío" && File.Exists(Path.Combine(nueva, "_versiones", "LEEME-IA.md")), "pisa o falta algo");
            b.L("a.txt", "v1"); var s = new Sincronizador("p", b.Local, a, b.Datos, Exclusiones.Iniciales, "PC1"); b.Si(s.Aplicar(s.Comparar()).Correcto && File.ReadAllText(Path.Combine(nueva, "p", "a.txt")) == "v1", "primera copia");
        }
        finally { (a as IDisposable)?.Dispose(); }
        string disco = Enumerable.Range('D', 23).Select(x => $@"{(char)x}:\").First(x => !Directory.Exists(x)); try { new Carpeta(disco + "x", "x").Crear(); throw new Exception("crea en un disco que no existe"); } catch (DestinoNoDisponible ex) when (ex is not FaltaCarpeta) { }
    }),
    ("Recomendación: entiende los formatos y no cambia acciones", b =>
    {
        b.Si(Recomendador.VersionDe("# Changelog\n\nFormato 1.1.0\n\n## [1.1.8] - 2026-12-31\n## [1.1.7]")?.ToString() == "1.1.8", "corchetes");
        b.Si(Recomendador.VersionDe("# CHANGELOG.md\n\n## 2026-12-24 — Relevo\n## 2026-12-24 — v0.8.0 · Teclado")?.ToString() == "0.8.0", "con fecha"); b.Si(Recomendador.VersionDe("# Historial\n\n## 2026-12-24") == null, "sin versión");
        b.Si(Recomendador.FechaDe("# Historial · 24 de diciembre de 2025") == new DateTime(2025, 12, 24), "fecha larga"); b.Si(Recomendador.FechaDe("> Actualizado: 2025-11-30 · 2999-01-01") == new DateTime(2025, 11, 30), "fecha futura"); b.Si(Recomendador.FechaDe("31 de febrero de 2025") == null, "fecha imposible");
        b.Si(Recomendador.Tareas("- [ ] a\n- [x] b\n  - [X] c") == (1, 2), "tareas");
        b.L("CHANGELOG.md", "## [1.0.0]"); b.Base("a.txt", "v1"); b.L("CHANGELOG.md", "## [1.0.1]"); b.R("CHANGELOG.md", "## [1.0.0] nota"); var c = b.Comparar(); var r = b.S.Recomendar(c);
        b.Si(r.Confianza == "media" && r.Indicios.Single(i => i.Que.StartsWith("Versión")).Lado == 1, $"{r.Texto} {r.Confianza}"); b.Caso(c, "CHANGELOG.md", Caso.Conflicto, Accion.ConservarAmbos);
        b.Si(Sincronizador.Historial(b.Local).Single()[1] == "PC1", "historial");
    }),
    ("copia.md ajeno: no se toca", b => { b.L("copia.md", "# Mis apuntes"); b.L("a.txt", "1"); var r = b.S.Aplicar(b.Comparar()); b.EsL("copia.md", "# Mis apuntes"); b.Si(r.Avisos.Count > 0, "sin aviso"); }),
    ("Nombres con tildes, espacios y rutas largas", b => { string largo = string.Join('/', Enumerable.Repeat("carpeta con eñe y tilde á", 12)) + "/año.txt"; b.L(largo, "ñ"); b.Aplicar(b.Comparar()); b.EsR(largo, "ñ"); b.TodoIgual(); }),
    ("Una ruta no puede salir de la carpeta", b => { foreach (var r in new[] { "../x", "a/../../x", "C:/x", "a//b", "nul./x" }) b.Lanza<IOException>(() => new Carpeta(b.Local, "x").Info(r)); b.Lanza<ArgumentException>(() => new Sincronizador("_versiones", b.Local, new Carpeta(b.Destino, "x"), b.Datos, Exclusiones.Iniciales)); }),
    ("Estado dañado: compara como la primera vez y avisa", b => { b.Base("a.txt", "v1"); b.L("a.txt", "v2"); foreach (var f in Directory.GetFiles(Path.Combine(b.Datos, "estado"))) File.WriteAllText(f, "{roto"); var c = b.Comparar(); b.Si(c.Avisos.Count > 0, "sin aviso"); b.Caso(c, "a.txt", Caso.Conflicto, Accion.ConservarAmbos); }),
    ("Corte a mitad: el proceso muere y al repetir se completa", b =>
    {
        var datos = new byte[3_000_000]; for (int i = 0; i < 60; i++) { Random.Shared.NextBytes(datos); File.WriteAllBytes(Path.Combine(b.Local, $"g{i:00}.bin"), datos); }
        var p = new ProcessStartInfo(Environment.ProcessPath!) { RedirectStandardOutput = true, UseShellExecute = false }; foreach (var a in new[] { "--victima", b.Local, b.Destino, b.Datos }) p.ArgumentList.Add(a);
        using var v = Process.Start(p)!; v.StandardOutput.ReadLine();
        for (int i = 0; i < 2000 && (!Directory.Exists(b.Remoto) || Directory.GetFiles(b.Remoto, "g*").Length < 10); i++) Thread.Sleep(2);
        v.Kill(); v.WaitForExit(); int hechos = Directory.GetFiles(b.Remoto, "g*").Length; b.Si(hechos is >= 10 and < 60, $"no se cortó a mitad ({hechos})");
        foreach (var f in Directory.GetFiles(b.Remoto, "g*")) b.Si(File.ReadAllBytes(f).AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(b.Local, Path.GetFileName(f)))), "archivo a medias");
        b.Aplicar(b.Comparar()); b.TodoIgual(); b.Si(Directory.GetFiles(b.Remoto, "g*").Length == 60, "incompleto"); b.Si(Directory.GetFiles(b.Destino, ".copia-tmp-*", SearchOption.AllDirectories).Length == 0, "restos");
    }),
    ("Avance: cada archivo empieza y termina una vez", b =>
    {
        for (int i = 0; i < 40; i++) b.L($"f{i}.txt", "x"); var visto = new Anotador(); b.S.Aplicar(b.Comparar(), avance: visto);
        b.Si(visto.Avisos.Count(a => a.Fase != Fase.Avanza) == 80 && visto.Avisos.Where(a => a.Fase == Fase.Avanza).Sum(a => a.Bytes) == 40 && visto.Avisos.Count(a => a.Fase == Fase.Termina) == 40 && visto.Avisos.Max(a => a.Hechos) == 40, $"avisos: {visto.Avisos.Count}");
    }),
    ("Opciones: cambia solo lo elegido y conserva lo escrito a mano y el historial", b =>
    {
        b.Base("a.txt", "v1"); string f = Path.Combine(b.Local, "copia.md");
        File.WriteAllText(f, b.Ficha().Replace("- Tipo: sin definir", "- **Tipo**: sin definir\r\n- Mi línea: se queda") + "\r\n## Apartado mío\r\n\r\ntexto mío\r\n");
        var antes = Sincronizador.LeerOpciones(b.Local)!; b.Si(antes.Notas.Contains("texto mío"), "notas: " + antes.Notas);
        var fin = new DateTime(2099, 5, 4, 21, 0, 0); var o = new Opciones("trabajo", "PC1", fin, Sentido.Llevar, true, ["PC2", "PC1"], ["datos/", "*.bak"]);
        b.S.GuardarOpciones(antes, o, antes.Notas + "\nnota nueva\n## con título\nmás"); var c = Sincronizador.LeerOpciones(b.Local)!; string t = b.Ficha();
        b.Si(c.Tipo == "trabajo" && c.Reserva == "PC1" && c.ReservaHasta == fin && !c.PermiteTraer && c.PermiteLlevar && c.GanaPrioridad && c.Equipos.SequenceEqual(["PC2", "PC1"]) && c.Excluir.SequenceEqual(["datos/", "*.bak"]) && c.Avisos.Count == 0, c.Texto);
        b.Si(t.Contains("Mi línea: se queda") && t.Split("texto mío").Length == 2 && t.Split("## Apartado mío").Length == 2 && t.Split("## Historial").Length == 2 && Sincronizador.Historial(b.Local).Count == 1 && t.Contains("## Qué no se copia") && c.Notas.Contains("## con título"), t);
        b.S.GuardarOpciones(c, c.Opciones, c.Notas); b.Si(b.Ficha() == t, "guardar sin cambios altera el archivo");
        b.Lanza<IOException>(() => b.S.GuardarOpciones(antes, o, "")); b.Si(b.Ficha() == t, "pisa un cambio ajeno");
        b.S.GuardarOpciones(c, c.Opciones with { Reserva = null, ReservaHasta = null, Sentido = Sentido.Sincronizar, GanaPrioridad = false, Equipos = [], Excluir = [], Tipo = null }, ""); c = Sincronizador.LeerOpciones(b.Local)!;
        b.Si(c.Notas == "" && c.Reserva == null && c.PermiteTraer && !c.GanaPrioridad && c.Excluir.Count == 0 && c.Avisos.Count == 0, b.Ficha());
        b.L("a.txt", "v2"); b.Aplicar(b.Comparar()); b.EsR("a.txt", "v2"); b.Si(Sincronizador.Historial(b.Local).Count == 2, "historial perdido");
    }),
    ("Opciones: llegan al destino al sincronizar; ajeno, sin marcas y sin copia.md", b =>
    {
        b.L("a.txt", "1"); var vacia = Sincronizador.LeerOpciones(b.Local)!; b.S.GuardarOpciones(vacia, vacia.Opciones with { Excluir = ["*.log"] }, "hola"); b.L("x.log", "no"); b.Aplicar(b.Comparar()); b.NoR("x.log");
        string r = File.ReadAllText(Path.Combine(b.Remoto, "copia.md")); b.Si(r.Contains("Excluir también: *.log") && r.Contains("hola"), r);
        var c = Sincronizador.LeerOpciones(b.Local)!; var plan = b.Comparar(); b.S.GuardarOpciones(c, c.Opciones with { Tipo = "personal" }, c.Notas); b.Lanza<IOException>(() => b.S.Aplicar(plan)); b.Si(Sincronizador.LeerOpciones(b.Local)!.Tipo == "personal", "se pierde lo guardado tras comparar");
        plan = b.Comparar(); b.Si(plan.FichaPendiente, "no queda pendiente"); b.Aplicar(plan); b.Si(File.ReadAllText(Path.Combine(b.Remoto, "copia.md")).Contains("- Tipo: personal"), "no llega al destino");
        b.L("copia.md", "# Mis apuntes"); b.Si(Sincronizador.LeerOpciones(b.Local) == null, "ajeno"); b.Lanza<IOException>(() => b.S.GuardarOpciones(c, c.Opciones, "")); b.EsL("copia.md", "# Mis apuntes");
        b.L("copia.md", "Tipo: trabajo\nalgo mío"); c = Sincronizador.LeerOpciones(b.Local)!; b.S.GuardarOpciones(c, c.Opciones with { Tipo = "personal" }, ""); b.Si(b.Ficha().Contains("algo mío") && Sincronizador.LeerOpciones(b.Local)!.Tipo == "personal", b.Ficha());
    }),
    ("Opciones cambiadas en los dos lados: se elige cuáles valen", b =>
    {
        foreach (bool aqui in new[] { true, false })
        {
            b.Base("a.txt", "v" + aqui); string l = Path.Combine(b.Local, "copia.md"), r = Path.Combine(b.Remoto, "copia.md"); string Linea(string f) => File.ReadAllText(f).Split('\n').Single(x => x.StartsWith("- Tipo:")).Trim();
            File.WriteAllText(l, File.ReadAllText(l).Replace(Linea(l), "- Tipo: trabajo " + aqui)); File.WriteAllText(r, File.ReadAllText(r).Replace(Linea(r), "- Tipo: personal"));
            b.Si(b.Comparar().ConfigEnConflicto, "no lo ve"); b.S.ResolverOpciones(aqui); var c = b.Comparar(); b.Si(!c.ConfigEnConflicto, "sigue"); b.S.Aplicar(c);
            b.Si(Linea(l) == Linea(r) && Linea(l) == (aqui ? "- Tipo: trabajo True" : "- Tipo: personal"), $"{aqui}: {Linea(l)} / {Linea(r)}"); b.Si(Sincronizador.Historial(b.Local).Count >= 2, "historial");
        }
    }),
    ("Cronología: une cada copia con lo que guardó, las restauraciones y lo que se cortó", b =>
    {
        b.Base("a.txt", "v1"); b.L("a.txt", "v2"); Thread.Sleep(1100); var c = b.Comparar(); Sincronizador.Orientar(c, Sentido.Llevar); b.Aplicar(c);
        var h = Cronologia.Unir(b.Local, b.S.VerVersiones()); b.Si(h.Count == 2 && h[0].Que == Hizo.Llevar && h[0].Versiones.Single().EnDestino && h[1].Sello == null && h[1].Versiones.Count == 0, string.Join(" / ", h));
        b.Si(b.S.Contenido(h[0].Versiones[0]).Single().Ruta == "a.txt", "contenido"); b.Si(b.S.VerVersiones(false).Count == 0, "lados");
        Thread.Sleep(1100); b.S.Restaurar(h[0].Versiones[0], b.S.VerContenido(h[0].Versiones[0])); h = Cronologia.Unir(b.Local, b.S.VerVersiones());
        b.Si(h.Count == 3 && h[0].Que == Hizo.Restaurar && h[0].Bajados == 1 && !h[0].Versiones.Single().EnDestino && h[0].Equipo == "PC1", string.Join(" / ", h));
        h = Cronologia.Unir(b.Local, b.S.VerVersiones(false)); b.Si(h[1].Sello != null && h[1].Versiones.Count == 0, "sin destino");
        Directory.CreateDirectory(Path.Combine(b.Datos, "_versiones", "p", "2026-01-02_030405_PC1_abcd", "archivos")); h = Cronologia.Unir(b.Local, b.S.VerVersiones()); b.Si(h.Count == 4 && h[^1].Que == Hizo.SinTerminar, "cortada");
    }),
    ("Hilos: uno y doce copian lo mismo", b =>
    {
        for (int i = 0; i < 30; i++) b.L($"d{i % 4}/f{i}.txt", "v" + i); b.S.Hilos = 1; b.Aplicar(b.Comparar()); b.TodoIgual(); for (int i = 0; i < 30; i++) b.L($"d{i % 4}/f{i}.txt", "w" + i); b.S.Hilos = 12; b.Aplicar(b.Comparar()); b.TodoIgual(); b.S.Hilos = 0; b.Si(b.S.Hilos == 1, "límite");
    }),
    ("SMB por \\\\localhost", b =>
    {
        string unc = @"\\localhost\" + b.Destino[0] + "$" + b.Destino[2..]; if (!Directory.Exists(unc)) throw new Omitida("no hay acceso a la carpeta compartida administrativa");
        var s = new Sincronizador("p", b.Local, new Carpeta(unc, "SMB"), b.Datos, Exclusiones.Iniciales, "PC1"); b.L("a.txt", "uno"); s.Aplicar(s.Comparar()); b.EsR("a.txt", "uno"); b.L("a.txt", "dos"); b.R("b.txt", "b"); s.Aplicar(s.Comparar()); b.EsR("a.txt", "dos"); b.EsL("b.txt", "b");
    }),
};

var soloSftp = new (string nombre, Action<Banco> hacer)[]
{
    ("Huella: ni desconocida ni cambiada; y contraseña errónea", b =>
    {
        var s = b.Srv!; Sftp Abrir(string clave, string? huella) => new("x", "127.0.0.1", s.Puerto, ServidorSftp.Usuario, clave, ServidorSftp.Ruta(b.Destino), huella);
        try { Abrir(s.Clave, null); throw new Exception("aceptó un servidor desconocido"); } catch (HuellaNoConfiada h) { b.Si(!h.Cambiada && h.Huella.StartsWith("SHA256:"), "huella"); }
        try { Abrir(s.Clave, "SHA256:otra"); throw new Exception("aceptó una huella cambiada"); } catch (HuellaNoConfiada h) { b.Si(h.Cambiada, "no marca el cambio"); }
        b.Lanza<AccesoDenegado>(() => Abrir("mala", b.Huella)); using (Abrir(s.Clave, b.Huella)) { }
        b.Lanza<DestinoNoDisponible>(() => new Sftp("x", "127.0.0.1", s.Puerto, ServidorSftp.Usuario, s.Clave, "/no/existe", b.Huella));
    }),
    ("Corte de red a mitad: para, no deja nada a medias y al reconectar sigue", b =>
    {
        var datos = new byte[400_000]; for (int i = 0; i < 80; i++) { Random.Shared.NextBytes(datos); File.WriteAllBytes(Path.Combine(b.Local, $"g{i:00}.bin"), datos); }
        using var propio = new ServidorSftp(); string? h = null; try { Abrir(null); } catch (HuellaNoConfiada x) { h = x.Huella; }
        Sftp Abrir(string? huella) => new("x", "127.0.0.1", propio.Puerto, ServidorSftp.Usuario, propio.Clave, ServidorSftp.Ruta(b.Destino), huella);
        Sincronizador S(IAlmacen a) => new("p", b.Local, a, b.Datos, Exclusiones.Iniciales, "PC1");
        using (var a = Abrir(h)) { var s = S(a); var c = s.Comparar(); b.Lanza<IOException>(() => s.Aplicar(c, avance: new AlLlegar(15, propio.Cortar))); }
        int hechos = Directory.GetFiles(b.Remoto, "g*").Length; b.Si(hechos is > 0 and < 80, $"no se cortó a mitad ({hechos})");
        foreach (var f in Directory.GetFiles(b.Remoto, "g*")) b.Si(File.ReadAllBytes(f).AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(b.Local, Path.GetFileName(f)))), "archivo a medias");
        using (var a = Abrir(h)) { var s = S(a); var r = s.Aplicar(s.Comparar()); b.Si(r.Correcto, string.Join(";", r.Errores)); b.Si(s.Comparar().Lineas.All(x => x.Caso == Caso.Igual), "no quedó igual"); }
        b.Si(Directory.GetFiles(b.Destino, ".copia-tmp-*", SearchOption.AllDirectories).Length == 0, "restos");
    }),
};
var salida = new ConcurrentBag<(string nombre, string estado)>();
var srv = ServidorSftp.Programa == null ? null : new ServidorSftp();
string? huellaSrv = null;
if (srv != null) try { new Sftp("x", "127.0.0.1", srv.Puerto, ServidorSftp.Usuario, srv.Clave, "/", null); } catch (HuellaNoConfiada h) { huellaSrv = h.Huella; }
else salida.Add(("Todas por SFTP", "OMITIDA: falta el sftp-server.exe de Git"));
string[] soloCarpeta = ["Actualizar:", "En bloque: qué", "Corte a mitad: el proceso", "SMB por", "Una ruta no puede"];
Func<int, bool> filtro = _ => true;
pruebas = [.. pruebas, .. PruebasNuevas.Todas];
var todas = pruebas.Select(p => ("Carpeta · " + p.nombre, p.hacer, false)).ToList();
if (args is ["--parte", var parte]) { var pp = parte.Split('/').Select(int.Parse).ToArray(); filtro = i => i % pp[1] == pp[0] - 1; }
if (srv != null) todas.AddRange(pruebas.Where(p => !soloCarpeta.Any(p.nombre.StartsWith)).Concat(soloSftp).Select(p => ("SFTP · " + p.nombre, p.hacer, true)));
todas = [.. todas.Where((_, i) => filtro(i))];
var t0 = Stopwatch.StartNew();
Parallel.ForEach(Partitioner.Create(Enumerable.Range(0, todas.Count).OrderByDescending(i => todas[i].Item3).ToList(), true), new ParallelOptions { MaxDegreeOfParallelism = 12 }, i =>
{
    var (nombre, hacer, porSftp) = todas[i];
    var tp = Stopwatch.StartNew();
    try { using var b = new Banco(Path.Combine(raiz, i.ToString()), "PC1", null, porSftp ? srv : null, huellaSrv); hacer(b); salida.Add((nombre, "bien")); if (tp.Elapsed.TotalSeconds > 6) Console.WriteLine($"lenta: {nombre} {tp.Elapsed.TotalSeconds:0.0} s"); }
    catch (Omitida o) { salida.Add((nombre, "OMITIDA: " + o.Message)); }
    catch (Exception ex) { salida.Add((nombre, "FALLO: " + ex.GetType().Name + " " + ex.Message + " " + ex.StackTrace?.Split('\n').FirstOrDefault(x => x.Contains("Program.cs"))?.Trim())); }
});
foreach (var (nombre, estado) in salida.Where(x => x.estado != "bien")) Console.WriteLine($"{nombre}\n    {estado}");
int fallos = salida.Count(x => x.estado.StartsWith("FALLO")), omitidas = salida.Count(x => x.estado.StartsWith("OMITIDA"));
Console.WriteLine($"RESULTADO: {salida.Count - fallos - omitidas} bien, {fallos} fallos, {omitidas} omitidas, en {t0.Elapsed.TotalSeconds:0.0} s");
srv?.Dispose();
try { Directory.Delete(raiz, true); } catch (IOException) { Thread.Sleep(1000); Directory.Delete(raiz, true); }
return fallos == 0 ? 0 : 1;

class Anotador : IProgress<Avance> { public ConcurrentBag<Avance> Avisos = []; public void Report(Avance a) => Avisos.Add(a); }
class AlLlegar(int n, Action hacer) : IProgress<Avance> { int hecho; public void Report(Avance a) { if (a.Hechos >= n && Interlocked.Exchange(ref hecho, 1) == 0) hacer(); } }
class Omitida(string m) : Exception(m);

class Banco : IDisposable
{
    static int reloj;
    public ServidorSftp? Srv; public string? Huella; readonly List<IDisposable> cerrar = [];
    public void Dispose() { foreach (var c in cerrar) c.Dispose(); }
    readonly string dir, pc;
    public string Local, Destino, Datos;
    public string Remoto => Path.Combine(Destino, "p");
    public Sincronizador S;
    public Banco(string dir, string pc, string? destino = null, ServidorSftp? srv = null, string? huella = null)
    {
        this.dir = dir; this.pc = pc; Srv = srv; Huella = huella;
        Local = Path.Combine(dir, pc, "local"); Datos = Path.Combine(dir, pc, "datos"); Destino = destino ?? Path.Combine(dir, "destino");
        Directory.CreateDirectory(Local); Directory.CreateDirectory(Destino);
        IAlmacen a = srv == null ? new Carpeta(Destino, "NAS") : new Sftp("NAS", "127.0.0.1", srv.Puerto, ServidorSftp.Usuario, srv.Clave, ServidorSftp.Ruta(Destino), huella);
        if (a is IDisposable d) cerrar.Add(d);
        S = new Sincronizador("p", Local, a, Datos, Exclusiones.Iniciales, pc);
    }
    public Banco Otro(string nombre) { var o = new Banco(dir, nombre, Destino, Srv, Huella); cerrar.Add(o); return o; }
    static void Poner(string raiz, string ruta, string texto) { string f = Path.Combine(raiz, ruta); Directory.CreateDirectory(Path.GetDirectoryName(f)!); File.WriteAllText(f, texto);
        // SFTP solo da segundos: cada escritura de las pruebas avanza el reloj, como en un uso normal.
        File.SetLastWriteTimeUtc(f, DateTime.UtcNow.AddSeconds(2 * Interlocked.Increment(ref reloj))); }
    public void L(string ruta, string texto) => Poner(Local, ruta, texto);
    public void R(string ruta, string texto) => Poner(Remoto, ruta, texto);
    public void Base(string ruta, string texto) { L(ruta, texto); Aplicar(Comparar()); EsR(ruta, texto); }
    public Comparacion Comparar() => S.Comparar();
    public void Aplicar(Comparacion c) { var r = S.Aplicar(c); Si(r.Correcto && r.Avisos.Count == 0, string.Join("; ", r.Errores.Concat(r.Avisos))); }
    public Linea Linea(Comparacion c, string ruta) => c.Lineas.Single(x => x.Ruta == ruta);
    public void Caso(Comparacion c, string ruta, Caso caso, Accion accion) { var x = Linea(c, ruta); Si(x.Caso == caso && x.Accion == accion, $"{ruta}: {x.Caso}/{x.Accion}, se esperaba {caso}/{accion}. {x.Nota}"); }
    public void TodoIgual() { var c = Comparar(); Si(c.Lineas.All(x => x.Caso == CopiaInteligente.Motor.Caso.Igual), "quedan diferencias: " + string.Join(", ", c.Lineas.Where(x => x.Caso != CopiaInteligente.Motor.Caso.Igual).Select(x => $"{x.Ruta} {x.Caso}"))); }
    public void EsL(string ruta, string texto) => Si(File.ReadAllText(Path.Combine(Local, ruta)) == texto, $"local {ruta}");
    public void EsR(string ruta, string texto) => Si(File.ReadAllText(Path.Combine(Remoto, ruta)) == texto, $"remoto {ruta}");
    public void NoR(string ruta) => Si(!File.Exists(Path.Combine(Remoto, ruta)), $"no debía estar en remoto: {ruta}");
    public string Ficha() => File.ReadAllText(Path.Combine(Local, "copia.md"));
    public void Guardado(string donde, string ruta, string texto) => Si(Directory.GetFiles(Path.Combine(donde, "_versiones"), Path.GetFileName(ruta), SearchOption.AllDirectories).Any(f => File.ReadAllText(f) == texto), $"versión de {ruta} no guardada");
    public void Si(bool ok, string mensaje) { if (!ok) throw new Exception(mensaje); }
    public void Lanza<T>(Action a) where T : Exception { try { a(); } catch (T) { return; } throw new Exception("debía lanzar " + typeof(T).Name); }
}

static class Rendimiento
{
    // Copia los mismos archivos con distintos hilos, dos veces y en orden contrario, para que la caché no favorezca a ninguno.
    public static void Hilos(string raiz, string via, int total, ServidorSftp? srv, string? huella)
    {
        int[] hilos = [1, 2, 4, 6, 8, 12]; var t = hilos.ToDictionary(h => h, _ => new List<double>()); int vuelta = 0;
        string origen = Path.Combine(raiz, "origen"); var azar = new Random(1);
        for (int i = 0; i < total; i++) { var d = new byte[i % 50 == 0 ? 3_000_000 : 1000 + azar.Next(30_000)]; azar.NextBytes(d); string f = Path.Combine(origen, $"m{i % 40:00}", $"a{i:0000}.bin"); Directory.CreateDirectory(Path.GetDirectoryName(f)!); File.WriteAllBytes(f, d); }
        foreach (int h in hilos.Concat(hilos.Reverse()).Prepend(6))   // la primera es de calentamiento
        {
            string destino = Path.Combine(raiz, "d" + vuelta); Directory.CreateDirectory(destino);
            IAlmacen a = via switch { "sftp" => new Sftp("x", "127.0.0.1", srv!.Puerto, ServidorSftp.Usuario, srv.Clave, ServidorSftp.Ruta(destino), huella), "smb" => new Carpeta(@"\\localhost\" + destino[0] + "$" + destino[2..], "smb"), _ => new Carpeta(destino, "local") };
            var s = new Sincronizador("p", origen, a, Path.Combine(raiz, "datos" + vuelta), Exclusiones.Iniciales) { Hilos = h };
            var c = s.Comparar(); var r = Stopwatch.StartNew(); var res = s.Aplicar(c); if (!res.Correcto) throw new Exception(string.Join("; ", res.Errores.Take(3)));
            if (vuelta++ > 0) t[h].Add(r.Elapsed.TotalSeconds); File.Delete(Path.Combine(origen, "copia.md")); (a as IDisposable)?.Dispose(); Directory.Delete(destino, true);
        }
        Console.WriteLine($"{via}, {total} archivos: " + string.Join(" · ", t.Select(x => $"{x.Key} hilos {string.Join("/", x.Value.Select(v => v.ToString("0.00")))} s")));
    }

    public static void Medir(string raiz, int total, ServidorSftp? srv = null, string? huella = null)
    {
        using var b = new Banco(raiz, "PC1", null, srv, huella);
        for (int i = 0; i < total; i++) b.L($"src/m{i % 200:000}/a{i:00000}.cs", new string((char)('a' + i % 26), 2000 + i % 3000));
        void Paso(string n, Action a) { var t = Stopwatch.StartNew(); a(); using var p = Process.GetCurrentProcess(); Console.WriteLine($"{n}: {t.Elapsed.TotalSeconds:0.00} s · RAM {p.WorkingSet64 / 1048576} MB"); }
        Comparacion c = null!;
        Paso($"primera comparación, {total:N0} archivos", () => c = b.Comparar());
        Paso("primera copia", () => b.Aplicar(c));
        Paso("comparar sin cambios", () => c = b.Comparar());
        b.Si(c.Lineas.All(x => x.Caso == Caso.Igual), "no quedó igual");
        for (int i = 0; i < 50; i++) b.L($"src/m{i:000}/a{i:00000}.cs", "cambio");
        Paso("comparar con 50 cambios", () => c = b.Comparar());
        Paso("copiar 50 cambios", () => b.Aplicar(c));
    }
}
