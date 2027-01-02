using System.Diagnostics;
using System.Text;
using System.Text.Json;
using CopiaInteligente;
using CopiaInteligente.Motor;

// Prueba copia.exe de verdad, de extremo a extremo, con sus propios ajustes en una carpeta temporal.
static class PruebasCli
{
    public static int Probar(string raiz, string exe)
    {
        int bien = 0, mal = 0;
        string prog = Path.Combine(raiz, "prog"), datos = Path.Combine(prog, "datos"), dest = Path.Combine(raiz, "destino"), otro = Path.Combine(raiz, "otro"), uno = Path.Combine(raiz, "uno"), dos = Path.Combine(raiz, "dos"), ruta = Path.Combine(prog, "copia.exe");
        foreach (var d in new[] { datos, dest, otro, uno, dos }) Directory.CreateDirectory(d);
        File.Copy(exe, ruta);
        string r1 = Path.Combine(dest, "uno");

        (int cod, string sal, string err) Con(string donde, params string[] a)
        {
            var i = new ProcessStartInfo(ruta) { WorkingDirectory = donde, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 };
            foreach (var x in a) i.ArgumentList.Add(x);
            using var p = Process.Start(i)!;
            p.StandardInput.Close();
            var e = p.StandardError.ReadToEndAsync();
            string s = p.StandardOutput.ReadToEnd();
            if (!p.WaitForExit(60000)) { p.Kill(); throw new Exception("no acaba"); }
            return (p.ExitCode, s, e.Result);
        }
        (int cod, string sal, string err) C(params string[] a) => Con(uno, a);
        void Si(string que, bool ok, (int cod, string sal, string err) r) { if (ok) { bien++; return; } mal++; Console.WriteLine($"FALLO: {que}\n   código {r.cod}\n   {r.sal.Trim()}\n   {r.err.Trim()}"); }
        void Sale(string que, int cod, string contiene, params string[] a) { var r = C(a); Si(que, r.cod == cod && (r.sal + r.err).Contains(contiene), r); }
        JsonElement J((int cod, string sal, string err) r) => JsonDocument.Parse(r.sal).RootElement;
        void L(string f, string t) => File.WriteAllText(Path.Combine(uno, f), t);
        void R(string f, string t) => File.WriteAllText(Path.Combine(r1, f), t);
        bool EsL(string f, string t) => File.Exists(Path.Combine(uno, f)) && File.ReadAllText(Path.Combine(uno, f)) == t;
        bool EsR(string f, string t) => File.Exists(Path.Combine(r1, f)) && File.ReadAllText(Path.Combine(r1, f)) == t;

        // Manual y órdenes mal escritas.
        Sale("sin orden enseña la ayuda", 0, "Uso: copia"); Sale("ayuda de una orden", 0, "--conflictos", "ayuda", "traer"); Sale("--ayuda", 0, "--reservar", "opciones", "--ayuda");
        Sale("manual completo", 0, "Reglas para una IA", "ayuda", "todo"); Sale("orden desconocida", 5, "No existe la orden", "copiar"); Sale("opción desconocida", 5, "no vale para estado", "estado", "--fuerza");
        Sale("contraseña en el comando", 5, "no se escriben en los comandos", "estado", "--contrasena", "x"); Sale("falta el valor", 5, "Falta el valor", "traer", "--hilos");
        foreach (var o in Manual.Ordenes) Sale("ayuda de " + o.Nombre, 0, "copia " + o.Nombre, "ayuda", o.Nombre);

        // Proyectos y destinos.
        L("a.txt", "v1"); L("b.txt", "b1"); L("package.json", "{}"); Directory.CreateDirectory(Path.Combine(uno, "sub")); File.WriteAllText(Path.Combine(uno, "sub", "c.txt"), "c1"); File.WriteAllText(Path.Combine(uno, "CHANGELOG.md"), "## [1.0.0]\n"); File.WriteAllText(Path.Combine(dos, "CLAUDE.md"), "x");
        Sale("sin proyecto", 5, "no es de ningún proyecto", "estado"); Sale("buscar", 0, "Sin añadir", "buscar", raiz);
        Sale("añadir", 0, "Añadido", "anadir", ".", "--destino", dest); Sale("repetido", 5, "ya está en la lista", "anadir", "."); Sale("nombre malo", 5, "nombre", "anadir", dos, "--nombre", "a/b"); Sale("nombre usado", 5, "con ese nombre", "anadir", dos, "--nombre", "UNO".ToLowerInvariant()); Sale("conexión mala", 5, "No se entiende", "anadir", dos, "--destino", "nube");
        Sale("añadir otro", 0, "Falta el destino", "añadir", dos); Sale("sin destinos", 5, "no tiene destinos", "estado", "dos");
        Sale("destinos iguales", 5, "son el mismo", "destinos", "dos", "--destino", dest, "--segundo", dest + "\\"); Sale("destinos", 0, otro, "destinos", "dos", "--destino", dest, "--segundo", otro); Sale("quitar el segundo", 0, "2 · sin definir", "destinos", "dos", "--segundo", "ninguno");
        var bj = C("buscar", raiz, "--json"); Si("estado al buscar", bj.cod == 0 && J(bj).EnumerateArray().Any(y => y.GetProperty("estado").GetString() == "Nunca copiado"), bj);
        var x = C("conexiones", "--json"); Si("conexiones", x.cod == 0 && J(x).GetArrayLength() == 1 && J(x)[0].GetProperty("tipo").GetString() == "Local" && J(x)[0].GetProperty("proyectos").GetArrayLength() == 2, x); Sale("probar conexiones", 0, "Responde", "conexiones", "--probar");

        // Comparar y copiar.
        x = C("estado", "--json"); Si("estado", x.cod == 1 && J(x).GetProperty("masRecienteAqui").GetInt32() >= 4, x); Si("comparar no escribe", !Directory.Exists(r1), x);
        Sale("simular", 0, "Simulación", "llevar", "--simular"); Si("simular no escribe", !Directory.Exists(r1), x);
        Sale("sin confirmar no copia", 2, "falta la confirmación", "llevar"); Si("sin confirmar no escribe", !Directory.Exists(r1), x);
        Sale("llevar", 0, "Terminado", "llevar", "--si", "--hilos", "2"); Si("llegó", EsR("a.txt", "v1") && File.Exists(Path.Combine(r1, "sub", "c.txt")), x); Sale("al día", 0, "Al día", "estado"); Sale("buscar tras copiar", 0, "Última copia: el", "buscar", raiz); Sale("nada que copiar", 0, "No hay nada", "sincronizar", "--si");
        x = Con(Path.Combine(uno, "sub"), "estado"); Si("desde una subcarpeta", x.cod == 0, x);
        L("a.txt", "v2 aquí"); R("a.txt", "v2 allí!"); R("b.txt", "b2");
        Sale("diferencias", 1, "conflicto", "diferencias"); x = C("traer", "--si", "--json"); Si("traer salta conflictos", x.cod == 2 && EsL("a.txt", "v2 aquí") && EsL("b.txt", "b2") && EsR("a.txt", "v2 allí!") && J(x).GetProperty("conflictosSinTocar").GetInt32() == 1, x);
        Sale("ambos no vale al traer", 5, "solo vale al sincronizar", "traer", "--conflictos", "ambos"); Sale("gana el destino", 0, "Terminado", "traer", "--conflictos", "destino", "--si"); Si("ganó", EsL("a.txt", "v2 allí!"), x);
        L("a.txt", "v3 aquí"); R("a.txt", "v3 allí!"); Sale("guardar los dos: queda por unir", 2, "1 conflicto guardado", "sincronizar", "--conflictos", "ambos", "--si"); Si("están los dos", EsL("a.txt", "v3 aquí") && Directory.GetFiles(uno, "a.txt.conflicto-*").Any(f => File.ReadAllText(f) == "v3 allí!"), x);
        File.Delete(Path.Combine(uno, "b.txt")); x = C("llevar", "--si"); Si("no borra sin pedirlo", EsR("b.txt", "b2"), x); Sale("borra si se pide", 0, "1 borrados", "llevar", "--borrar", "--si"); Si("borrado", !File.Exists(Path.Combine(r1, "b.txt")), x);
        L("d.txt", "d1"); C("llevar", "--si"); File.Delete(Path.Combine(uno, "d.txt")); R("d.txt", "d2 nuevo"); x = C("sincronizar", "--borrar", "--si"); Si("borrado aquí y cambiado allí: no se pierde", EsR("d.txt", "d2 nuevo") || Directory.EnumerateFiles(dest, "d.txt", SearchOption.AllDirectories).Any(), x);

        // Decidir por carpetas, tema y actualización. Con sus propios archivos, y al final todo queda igual.
        foreach (var d in new[] { "va", "vuelve" }) { Directory.CreateDirectory(Path.Combine(uno, d)); L(d + "/1.txt", "1"); L(d + "/2.txt", "2"); }
        C("llevar", "--si"); foreach (var d in new[] { "va", "vuelve" }) foreach (var f in new[] { "1.txt", "2.txt" }) File.Delete(Path.Combine(uno, d, f));
        Sale("--en solo no basta", 5, "Falta alguna", "sincronizar", "--en", "va"); Sale("--en sin nada dentro", 5, "No hay nada en", "sincronizar", "--borrar", "--en", "no-existe"); Sale("borrar y recuperar", 5, "se contradicen", "sincronizar", "--borrar", "--recuperar");
        Sale("recuperar al llevar no vale de nada", 0, "borrados sin propagar", "llevar", "--recuperar", "--simular");
        Sale("borrar solo una carpeta", 0, "2 borrados", "sincronizar", "--borrar", "--en", "va", "--si"); Si("la otra sigue", EsR("vuelve/1.txt", "1") && EsR("vuelve/2.txt", "2") && !File.Exists(Path.Combine(r1, "va", "1.txt")), x);
        x = C("sincronizar", "--recuperar", "--en", "vuelve", "--si"); Si("recuperar", x.cod == 0 && EsL("vuelve/1.txt", "1") && EsL("vuelve/2.txt", "2"), x);
        L("vuelve/1.txt", "viejo"); R("vuelve/1.txt", "el nuevo"); L("vuelve/2.txt", "el nuevo"); R("vuelve/2.txt", "viejo"); DateTime hoy = DateTime.UtcNow;
        foreach (var (f, h) in new[] { (Path.Combine(uno, "vuelve/1.txt"), -5), (Path.Combine(r1, "vuelve/1.txt"), 5), (Path.Combine(uno, "vuelve/2.txt"), 5), (Path.Combine(r1, "vuelve/2.txt"), -5) }) File.SetLastWriteTimeUtc(f, hoy.AddMinutes(h));
        x = C("sincronizar", "--conflictos", "reciente", "--en", "vuelve", "--si"); Si("gana el más reciente de cada uno", x.cod == 0 && EsL("vuelve/1.txt", "el nuevo") && EsR("vuelve/2.txt", "el nuevo"), x);
        Sale("tema", 0, "Como Windows", "tema"); Sale("tema malo", 5, "windows, claro u oscuro", "tema", "azul"); Sale("cambiar el tema", 0, "oscuro", "tema", "oscuro"); Si("tema guardado", File.ReadAllText(Path.Combine(datos, "ajustes.json")).Contains("\"Tema\": \"oscuro\""), x);
        string aj = Path.Combine(datos, "ajustes.json"), previo = File.ReadAllText(aj); File.WriteAllText(aj, previo.Replace("\"Tema\": \"oscuro\"", "\"Claro\": true")); Sale("tema de la 0.1.8", 0, "claro", "tema"); File.WriteAllText(aj, previo);

        // Historial y restaurar.
        x = C("historial", "--json"); var copias = J(x).GetProperty("copias").EnumerateArray().ToList(); Si("historial", x.cod == 0 && copias.Count >= 4, x); Sale("historial en texto", 0, "se puede recuperar", "historial");
        string cual = ""; foreach (var c in copias.Where(c => c.GetProperty("copia").GetString() != null)) { var s = C("restaurar", c.GetProperty("copia").GetString()!, "a.txt", "--simular", "--lado", "equipo"); if (s.cod == 0 && s.sal.Contains("sustituye al actual")) { cual = c.GetProperty("copia").GetString()!; break; } }
        Si("hay una copia con a.txt", cual.Length > 0, x);
        if (cual.Length > 0) { string antes = File.ReadAllText(Path.Combine(uno, "a.txt")); Sale("restaurar sin confirmar", 2, "falta la confirmación", "restaurar", cual, "a.txt", "--lado", "equipo"); Sale("restaurar", 0, "Recuperados: 1", "restaurar", cual, "a.txt", "--lado", "equipo", "--si"); Si("recuperado", !EsL("a.txt", antes), x); }
        Sale("copia que no existe", 5, "No hay nada guardado", "restaurar", "1999"); C("sincronizar", "--si");

        // Opciones.
        Sale("opciones", 0, "Tipo", "opciones"); Sale("cambiar opciones", 0, "Guardado", "opciones", "--tipo", "trabajo", "--excluir", "datos/", "--excluir", "*.bak", "--nota", "hola", "--reservar", "2h", "--sentido", "llevar");
        x = C("opciones", "--json"); var oj = J(x); Si("quedan guardadas", oj.GetProperty("tipo").GetString() == "trabajo" && oj.GetProperty("excluirTambien").GetArrayLength() == 2 && oj.GetProperty("sentido").GetString() == "llevar" && oj.GetProperty("reservadoPara").GetString() == Environment.MachineName && oj.GetProperty("notas").GetString()!.Contains("hola"), x);
        Sale("patrón malo", 5, "no vale", "opciones", "--excluir", "src/x"); Sale("fecha mala", 5, "se escribe como", "opciones", "--reservar", "mañana"); Sale("prioridad sin equipos", 5, "faltan los equipos", "opciones", "--en-conflicto", "prioridad");
        Sale("llega al destino", 0, "", "llevar", "--si"); L("z.txt", "z"); R("z2.txt", "z"); Sale("sentido limitado", 4, "", "traer", "--si"); Si("no ha traído", !File.Exists(Path.Combine(uno, "z2.txt")), x);
        string ficha = Path.Combine(uno, "copia.md"); foreach (var f in new[] { ficha, Path.Combine(r1, "copia.md") }) File.WriteAllText(f, File.ReadAllText(f).Replace("Reservado para: " + Environment.MachineName, "Reservado para: PORTATIL"));
        Sale("reserva ajena: llevar", 4, "PORTATIL", "llevar", "--si"); Sale("reserva ajena: opciones", 4, "PORTATIL", "opciones", "--sentido", "cualquiera"); Si("no ha llevado", !File.Exists(Path.Combine(r1, "z.txt")), x);
        Si("el manual está en copia.md", File.ReadAllText(ficha).Contains("### Línea de comandos: copia.exe") && File.ReadAllText(ficha).Contains("hola"), x);

        // Hilos, todos, destino caído y quitar.
        Sale("hilos", 0, "elegido", "hilos", "smb", "3"); Sale("hilos malos", 5, "1 a 32", "hilos", "smb", "99"); x = C("hilos", "--json"); Si("hilos guardados", J(x)[1].GetProperty("hilos").GetInt32() == 3, x); Sale("recomendado", 0, "recomendado", "hilos", "smb", "recomendado");
        x = C("estado", "--todos", "--json"); Si("todos", x.cod == 1 && J(x).GetArrayLength() == 2, x); Sale("todos en texto", 1, "Con cambios", "estado", "--todos");
        Directory.Move(dest, dest + "-x"); Sale("destino caído", 3, "", "estado"); Sale("probar caída", 3, "", "conexiones", "--probar"); x = C("estado", "--json"); Si("error en JSON", x.cod == 3 && J(x).GetProperty("codigo").GetInt32() == 3, x); Si("no crea la carpeta sin preguntar", !Directory.Exists(dest), x); Directory.Move(dest + "-x", dest);
        Sale("quitar", 0, "No se ha borrado", "quitar", "dos"); Si("sigue en disco", Directory.Exists(dos), x); x = C("proyectos", "--json"); Si("queda uno", J(x).GetArrayLength() == 1, x);

        // Carpeta normal y comparar por contenido.
        {
            string fot = Path.Combine(raiz, "fotos"), rf = Path.Combine(dest, "fotos"); Directory.CreateDirectory(Path.Combine(fot, "bin")); foreach (var f in new[] { "a.jpg", ".env", "bin/x.dll", "no.tmp" }) File.WriteAllText(Path.Combine(fot, f), "z1");
            Sale("clase mala", 5, "proyecto o carpeta", "anadir", fot, "--clase", "otra"); x = C("anadir", fot, "--clase", "carpeta", "--destino", dest); Si("añadir carpeta normal", x.cod == 0 && x.sal.Contains("carpeta normal") && x.sal.Contains("archivos con claves: .env"), x);
            Sale("tipo no vale en una carpeta", 5, "solo para proyectos", "opciones", "fotos", "--tipo", "trabajo"); Sale("excluir en una carpeta", 0, "Guardado", "opciones", "fotos", "--excluir", "*.tmp", "--prioridad", Environment.MachineName, "--en-conflicto", "prioridad");
            Sale("llevar una carpeta", 0, "Terminado", "llevar", "fotos", "--si"); Si("viaja todo menos lo excluido", File.Exists(Path.Combine(rf, ".env")) && File.Exists(Path.Combine(rf, "bin", "x.dll")) && !File.Exists(Path.Combine(rf, "no.tmp")), x);
            string fj = Path.Combine(fot, "a.jpg"); var fecha = File.GetLastWriteTimeUtc(fj); File.WriteAllText(fj, "z2"); File.SetLastWriteTimeUtc(fj, fecha);
            Sale("por fecha no se ve", 0, "Al día", "estado", "fotos"); Sale("por contenido sí", 1, "sin cambiar de tamaño", "estado", "fotos", "--por-contenido"); Sale("siempre por contenido", 0, "Guardado", "opciones", "fotos", "--comparar", "contenido"); Sale("lo lleva", 0, "1 llevados", "llevar", "fotos", "--si");
            Sale("pasa a proyecto", 0, "Dejarán de copiarse", "opciones", "fotos", "--clase", "proyecto"); x = C("proyectos", "--json"); Si("la clase sale en la lista", J(x).EnumerateArray().Any(y => y.GetProperty("nombre").GetString() == "fotos" && y.GetProperty("clase").GetString() == "proyecto"), x); C("opciones", "fotos", "--clase", "carpeta");
            C("quitar", "fotos"); x = C("anadir", fot); Si("sin decirlo vale su copia.md", x.cod == 0 && x.sal.Contains("carpeta normal"), x); C("quitar", "fotos");
        }

        // SFTP con la contraseña guardada y sin ella.
        if (ServidorSftp.Programa == null) Console.WriteLine("OMITIDA: SFTP, falta el sftp-server.exe de Git");
        else
        {
            using var srv = new ServidorSftp(); string? huella = null;
            try { new Sftp("x", "127.0.0.1", srv.Puerto, ServidorSftp.Usuario, srv.Clave, "/", null); } catch (HuellaNoConfiada h) { huella = h.Huella; }
            string con = $"sftp://{ServidorSftp.Usuario}@127.0.0.1:{srv.Puerto}{ServidorSftp.Ruta(otro)}";
            Sale("añadir con SFTP", 0, "Añadido", "anadir", dos, "--destino", con); Sale("sin contraseña no se queda esperando", 3, "Falta la contraseña", "estado", "dos");
            Ajustes.Carpeta = datos; var a = Ajustes.Cargar(); var d = a.Proyectos.Single(p => p.Nombre == "dos").Destinos[0]; (d.Huella, d.Boveda) = (huella, Ajustes.Cifrar(srv.Clave)); a.Guardar();
            Sale("llevar por SFTP", 0, "Terminado", "llevar", "dos", "--si"); Si("llegó por SFTP", File.Exists(Path.Combine(otro, "dos", "CLAUDE.md")), x); Sale("al día por SFTP", 0, "Al día", "estado", "dos");
            Sale("otro proyecto hereda la contraseña", 0, "", "destinos", "uno", "--segundo", con); Si("heredada", Ajustes.Cargar().Proyectos.Single(p => p.Nombre == "uno").Destinos[1].Boveda.Length > 0, x);
            a = Ajustes.Cargar(); foreach (var y in a.Proyectos.SelectMany(p => p.Destinos).Where(y => y.Tipo == "sftp")) y.Huella = "SHA256:otra"; a.Guardar(); Sale("huella cambiada", 3, "huella", "estado", "dos");
            Si("la contraseña no está en claro", !File.ReadAllText(Path.Combine(datos, "ajustes.json")).Contains(srv.Clave), x);
            srv.Cortar();
        }
        // Sincronizar todos.
        {
            Ajustes.Carpeta = datos; foreach (var p in Ajustes.Cargar().Proyectos) C("quitar", p.Nombre);
            string base2 = Path.Combine(raiz, "todos"), dt = Path.Combine(raiz, "destino-todos"); Directory.CreateDirectory(dt);
            string A(string p, string f) => Path.Combine(base2, p, f); string D(string p, string f) => Path.Combine(dt, p, f); bool Hay(string f, string t) => File.Exists(f) && File.ReadAllText(f) == t;
            foreach (var p in new[] { "ta", "tb", "tc", "td", "te", "tf" }) { Directory.CreateDirectory(Path.Combine(base2, p)); File.WriteAllText(A(p, "igual.txt"), p); File.WriteAllText(A(p, "choca.txt"), "0"); File.WriteAllText(A(p, "va.txt"), "0"); File.WriteAllText(A(p, "package.json"), "{}"); if (p == "tc") C("anadir", Path.Combine(base2, p)); else C("anadir", Path.Combine(base2, p), "--destino", dt); }
            Sale("todos: simular la primera", 2, "Falta el destino", "sincronizar", "--todos", "--simular"); Si("simular no copia", !Directory.Exists(Path.Combine(dt, "ta")), x);
            Sale("todos: falta --si", 2, "--si", "sincronizar", "--todos"); Si("sin --si no copia", !Directory.Exists(Path.Combine(dt, "ta")), x);
            x = C("sincronizar", "--todos", "--si"); Si("todos: primera copia", x.cod == 2 && Hay(D("ta", "va.txt"), "0") && Hay(D("tf", "igual.txt"), "tf"), x);
            Sale("todos: fuera tc", 0, "", "quitar", "tc"); Sale("todos: al día", 0, "No hay nada que copiar", "sincronizar", "--todos", "--si");
            File.WriteAllText(A("ta", "va.txt"), "nuevo aquí"); File.WriteAllText(D("ta", "igual.txt"), "nuevo allí");
            File.WriteAllText(A("tb", "choca.txt"), "de aquí"); File.WriteAllText(D("tb", "choca.txt"), "de allí!"); File.WriteAllText(A("tb", "va.txt"), "nuevo");
            File.Delete(A("td", "va.txt")); File.WriteAllText(A("td", "igual.txt"), "cambia");
            foreach (var f in new[] { A("te", "copia.md"), D("te", "copia.md") }) File.WriteAllText(f, File.ReadAllText(f).Replace("Reservado para: ninguno", "Reservado para: PORTATIL")); File.WriteAllText(A("te", "va.txt"), "mío"); File.WriteAllText(D("te", "igual.txt"), "suyo");
            x = C("sincronizar", "--todos", "--simular", "--json"); Si("todos: plan en JSON", x.cod == 2 && J(x).GetProperty("proyectos").EnumerateArray().Count(y => y.GetProperty("seCopia").GetBoolean()) == 3, x);
            x = C("sincronizar", "--todos", "--si"); Si("todos: copia en los dos sentidos", x.cod == 2 && Hay(D("ta", "va.txt"), "nuevo aquí") && Hay(A("ta", "igual.txt"), "nuevo allí"), x);
            Si("todos: con conflictos no se toca nada", Hay(D("tb", "va.txt"), "0") && Hay(D("tb", "choca.txt"), "de allí!") && x.sal.Contains("1 conflicto"), x);
            Si("todos: no propaga borrados", Hay(D("td", "va.txt"), "0") && !File.Exists(A("td", "va.txt")) && Hay(D("td", "igual.txt"), "cambia"), x);
            Si("todos: respeta la reserva", Hay(D("te", "va.txt"), "0") && Hay(A("te", "igual.txt"), "suyo"), x);
            x = C("sincronizar", "--todos", "--conflictos", "saltar", "--si"); Si("todos: copia lo demás", x.cod == 2 && Hay(D("tb", "va.txt"), "nuevo") && Hay(D("tb", "choca.txt"), "de allí!") && Hay(A("tb", "choca.txt"), "de aquí"), x);
            foreach (var f in new[] { A("tb", "copia.md"), D("tb", "copia.md") }) File.WriteAllText(f, File.ReadAllText(f).Replace("Equipos por prioridad: ninguno", "Equipos por prioridad: " + Environment.MachineName + ", OTRO").Replace("En conflicto: conservar ambos", "En conflicto: gana la prioridad")); File.WriteAllText(A("tb", "va.txt"), "otra vez");
            x = C("sincronizar", "--todos", "--conflictos", "saltar", "--si"); Si("todos: la prioridad no decide conflictos", Hay(D("tb", "va.txt"), "otra vez") && Hay(D("tb", "choca.txt"), "de allí!"), x);
            Sale("todos: solo al sincronizar", 5, "solo vale con sincronizar", "llevar", "--todos", "--si"); Sale("todos: sin recuperar", 5, "no valen con --todos", "sincronizar", "--todos", "--recuperar"); Sale("todos: sin borrar", 5, "--borrar no vale", "sincronizar", "--todos", "--borrar"); Sale("todos: conflictos", 5, "solo puede ser saltar", "sincronizar", "--todos", "--conflictos", "destino"); Sale("todos: sin nombre", 5, "no se dice el proyecto", "sincronizar", "ta", "--todos");
            Sale("proyectos dice la reserva", 0, "reservado para PORTATIL", "proyectos"); x = C("buscar", base2); Si("buscar: los añadidos, primero", x.cod == 0 && x.sal.LastIndexOf("Copiado") < x.sal.IndexOf("Sin añadir"), x);
            Si("manual: automatizar", File.ReadAllText(A("ta", "copia.md")).Contains("#### Automatizar") && Manual.Texto.Contains("programar --cada dia"), x);
        }
        // Lo que hay en los destinos.
        {
            Ajustes.Carpeta = datos; foreach (var p in Ajustes.Cargar().Proyectos) C("quitar", p.Nombre);
            string nas = Path.Combine(raiz, "nas"), pc2 = Path.Combine(raiz, "pc2"), aqui = Path.Combine(raiz, "aqui"); void Pon(string f, string t) { Directory.CreateDirectory(Path.GetDirectoryName(f)!); File.WriteAllText(f, t); }
            Sale("destinos: sin conexiones", 5, "No hay ninguna conexión", "buscar", "--destinos");
            foreach (var n in new[] { "ra", "rb", "rc" }) Pon(Path.Combine(pc2, n, "sub", "a.txt"), n); Directory.CreateDirectory(nas); Pon(Path.Combine(nas, "suelta", ".env"), "z");
            foreach (var n in new[] { "ra", "rb", "rc" }) { C("anadir", Path.Combine(pc2, n), "--destino", nas); C("llevar", n, "--si"); if (n != "rc") C("quitar", n); }
            string fb = Path.Combine(nas, "rb", "copia.md"); File.WriteAllText(fb, File.ReadAllText(fb).Replace("permitido: cualquiera", "permitido: solo llevar"));
            x = C("buscar", "--destinos", "--json"); var lj = J(x).GetProperty("carpetas").EnumerateArray().ToList(); JsonElement De(string n) => lj.Single(y => y.GetProperty("nombre").GetString() == n);
            Si("destinos: lista", x.cod == 0 && lj.Count == 4 && De("ra").GetProperty("sePuedeTraer").GetBoolean() && !De("rb").GetProperty("sePuedeTraer").GetBoolean() && De("rc").GetProperty("enEsteEquipo").GetString() != null && De("suelta").GetProperty("clase").GetString() == "Sin identificar", x);
            Sale("destinos: en texto", 0, "--nombre \"ra\" --traer", "buscar", "--destinos", nas); Sale("destinos: no responde", 3, "No hay nada nuevo en los destinos que responden", "buscar", "--destinos", Path.Combine(raiz, "no-hay"));
            string ra = Path.Combine(aqui, "ra"); Sale("traer sin destino", 5, "de dónde", "anadir", ra, "--traer"); Sale("traer lo que no está", 5, "No hay ninguna carpeta", "anadir", Path.Combine(aqui, "zz"), "--destino", nas, "--traer"); Si("no deja carpetas vacías", !Directory.Exists(aqui), x);
            Sale("traer", 0, "Traído", "anadir", ra, "--destino", nas, "--traer"); Si("traído", Hay2(Path.Combine(ra, "sub", "a.txt"), "ra") && File.Exists(Path.Combine(ra, "copia.md")), x); Sale("traído: al día", 0, "Al día", "estado", "ra");
            Sale("traer otra vez", 5, "Ya hay otro proyecto con ese nombre", "anadir", Path.Combine(aqui, "otro"), "--nombre", "ra", "--destino", nas, "--traer"); Sale("traer lo que no se deja", 5, "solo permite llevar", "anadir", Path.Combine(aqui, "rb"), "--destino", nas, "--traer");
            C("quitar", "ra"); Directory.Delete(ra, true); Sale("traer tras borrar la carpeta", 0, "Traído", "anadir", ra, "--destino", nas, "--traer"); Si("no pasa por borrado", Hay2(Path.Combine(ra, "sub", "a.txt"), "ra"), x);
            C("quitar", "ra"); File.WriteAllText(Path.Combine(ra, "sub", "a.txt"), "mío"); Sale("traer con la carpeta ocupada", 2, "ya tenía archivos", "anadir", ra, "--destino", nas, "--traer"); Si("no la pisa", Hay2(Path.Combine(ra, "sub", "a.txt"), "mío") && Hay2(Path.Combine(nas, "ra", "sub", "a.txt"), "ra"), x);
            Sale("traer sin copia.md", 0, "Traído", "anadir", Path.Combine(aqui, "suelta"), "--destino", nas, "--traer"); Si("entera, como carpeta normal", Hay2(Path.Combine(aqui, "suelta", ".env"), "z") && File.ReadAllText(Path.Combine(nas, "suelta", "copia.md")).Contains("Clase: carpeta normal"), x);
            bool Hay2(string f, string t) => File.Exists(f) && File.ReadAllText(f) == t;
        }
        Console.WriteLine($"RESULTADO CLI: {bien} bien, {mal} fallos");
        return mal == 0 ? 0 : 1;
    }
}
