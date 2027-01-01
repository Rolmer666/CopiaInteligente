using System.Diagnostics;
using System.Text;
using System.Text.Json;
using CopiaInteligente;

// Copias programadas de verdad, con el Programador de tareas de Windows: --programadas <copia.exe>. Necesita CopiaInteligente.exe al lado.
// Las tareas son de la copia temporal del programa y se quitan al acabar.
static class PruebasProgramadas
{
    public static int Probar(string raiz, string exe)
    {
        int bien = 0, mal = 0;
        void Si(string que, bool ok, string ver = "") { if (ok) { bien++; return; } mal++; Console.WriteLine($"FALLO: {que}\n   {ver.Trim()}"); }
        string prog = Path.Combine(raiz, "prog"), datos = Path.Combine(prog, "datos"), cli = Path.Combine(prog, "copia.exe"), ventana = Path.Combine(prog, "CopiaInteligente.exe");
        string uno = Path.Combine(raiz, "docs", "Año nuevo"), dos = Path.Combine(raiz, "docs", "dos"), dest = Path.Combine(raiz, "destino"), r1 = Path.Combine(dest, "Año nuevo");
        foreach (var d in new[] { datos, uno, dos, dest }) Directory.CreateDirectory(d);
        (int cod, string sal) C(params string[] a)
        {
            var i = new ProcessStartInfo(cli) { WorkingDirectory = raiz, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 };
            foreach (var x in a) i.ArgumentList.Add(x);
            using var p = Process.Start(i)!;
            p.StandardInput.Close();
            var e = p.StandardError.ReadToEndAsync();
            string s = p.StandardOutput.ReadToEnd();
            if (!p.WaitForExit(60000)) { p.Kill(); throw new Exception("no acaba"); }
            return (p.ExitCode, s + e.Result);
        }
        void Sale(string que, int cod, string contiene, params string[] a) { var r = C(a); Si(que, r.cod == cod && r.sal.Contains(contiene), $"código {r.cod}: {r.sal}"); }
        int Cuantas() => File.Exists(Path.Combine(datos, Programacion.Registro)) ? JsonDocument.Parse(File.ReadAllText(Path.Combine(datos, Programacion.Registro))).RootElement.GetArrayLength() : 0;
        bool Espera(Func<bool> que, int s = 30) { var t = Stopwatch.StartNew(); while (t.Elapsed.TotalSeconds < s) { try { if (que()) return true; } catch (IOException) { } Thread.Sleep(150); } return false; }
        List<Process> Abiertos() => [.. Process.GetProcessesByName("CopiaInteligente").Where(p => { try { return p.MainModule?.FileName == ventana; } catch (Exception) { return false; } })];

        // Lo que se escribe en la tarea se vuelve a leer igual.
        var hoy = new DateTime(2027, 1, 1, 18, 10, 0);
        foreach (var ruta in new[] { null, @"C:\Mis cosas\Año & <1>", @"D:\" })
            foreach (var h in new Horario[] { new(Cada.Dia, new(7, 5)), new(Cada.Horas, Horas: 23), new(Cada.Sesion) })
                Si($"tarea {ruta} {h.Texto}", Programacion.Leer(Programacion.Xml(@"C:\p q\x.exe", ruta, h, true, "S-1-5-18", hoy)) is { } l && l == (@"C:\p q\x.exe", ruta, h));
        Si("una hora pasada empieza mañana", Programacion.Xml("x.exe", null, new(Cada.Dia, new(7, 5)), true, "S", hoy).Contains("2027-01-02T07:05:00"));
        Si("una hora por venir empieza hoy", Programacion.Xml("x.exe", null, new(Cada.Dia, new(20, 0)), true, "S", hoy).Contains("2027-01-01T20:00:00"));
        Si("horas mal escritas", Horario.LeerHora("25:00") == null && Horario.LeerHora("8") == null && Horario.LeerHora("8:30") == new TimeOnly(8, 30));

        File.Copy(exe, cli);
        File.WriteAllText(Path.Combine(uno, "a.txt"), "v1"); File.WriteAllText(Path.Combine(dos, "b.txt"), "v1");
        C("anadir", uno, "--clase", "carpeta", "--destino", dest); C("anadir", dos, "--clase", "carpeta");
        Sale("sin la ventana al lado", 5, "Falta CopiaInteligente.exe", "programar", "--cada", "sesion");
        string junto = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(exe))!, "CopiaInteligente.exe");
        File.Copy(junto, ventana);
        try
        {
            Sale("nada programado", 0, "No hay ninguna", "programar");
            Sale("falta la hora", 5, "Falta la hora", "programar", "--cada", "dia"); Sale("hora mala", 5, "es una hora", "programar", "--cada", "dia", "--a", "25:00"); Sale("horas malas", 5, "1h a 23h", "programar", "--cada", "24h");
            Sale("hora sin día", 5, "--a solo vale", "programar", "--cada", "2h", "--a", "20:00"); Sale("dos a la vez", 5, "no van juntas", "programar", "--pausar", "--quitar"); Sale("proyecto desconocido", 5, "No hay ningún proyecto", "programar", "nada", "--cada", "2h");
            Sale("quitar lo que no hay", 5, "No hay ninguna copia programada", "programar", "--quitar");
            Sale("todos, cada día; avisa de lo que falta", 0, "dos: falta elegir el destino", "programar", "--cada", "dia", "--a", "20:00"); Sale("uno, cada 2 horas", 0, "Cada 2 horas", "programar", "Año nuevo", "--cada", "2h");
            Sale("sustituye", 0, "Cada 3 horas", "programar", "Año nuevo", "--cada", "3h");
            var r = C("programar", "--json"); var j = JsonDocument.Parse(r.sal).RootElement; Si("JSON", j.GetArrayLength() == 2 && j[0].GetProperty("todos").GetBoolean() && j[1].GetProperty("proyecto").GetString() == "Año nuevo" && j[1].GetProperty("activa").GetBoolean(), r.sal);
            Sale("pausar", 0, "en pausa", "programar", "Año nuevo", "--pausar"); Sale("reanudar", 0, "próxima", "programar", "Año nuevo", "--reanudar"); Sale("al iniciar sesión", 0, "Al iniciar sesión", "programar", "Año nuevo", "--cada", "sesion");

            // La lanza Windows, no la prueba.
            string tarea = Programacion_Nombre("Año nuevo");
            string Programacion_Nombre(string empieza)
            {
                dynamic s = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service")!)!; s.Connect();
                foreach (dynamic t in s.GetFolder("\\Copia inteligente").GetTasks(1)) if (((string)t.Name).StartsWith(empieza) && ((string)t.Xml).Contains(prog)) return t.Path;
                return "";
            }
            void Windows() { using var p = Process.Start(new ProcessStartInfo("schtasks.exe") { ArgumentList = { "/run", "/tn", tarea }, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })!; p.WaitForExit(); }
            Windows(); Si("Windows la ejecuta y copia", Espera(() => Cuantas() == 1) && File.Exists(Path.Combine(r1, "a.txt")), tarea);
            Si("si va bien, no se queda abierta", Espera(() => Abiertos().Count == 0)); Sale("dice el resultado", 0, "1 archivo copiado", "programar");
            File.WriteAllText(Path.Combine(uno, "a.txt"), "de aquí"); File.WriteAllText(Path.Combine(r1, "a.txt"), "de allí!!");
            C("programar", "Año nuevo", "--ahora"); Si("--ahora, con un conflicto", Espera(() => Cuantas() == 2) && File.ReadAllText(Path.Combine(uno, "a.txt")) == "de aquí" && File.ReadAllText(Path.Combine(r1, "a.txt")) == "de allí!!");
            Thread.Sleep(1500); Si("avisa y espera a que se pulse", Abiertos().Count == 1); Sale("dice el conflicto", 0, "1 conflicto", "programar", "Año nuevo");
            foreach (var p in Abiertos()) { p.Kill(); p.WaitForExit(); }

            Sale("quitar una", 0, "ya no se copia sola", "programar", "--quitar"); Sale("quitar el proyecto", 0, "ya no está en la lista", "quitar", "Año nuevo"); Sale("quita también su tarea", 0, "No hay ninguna", "programar");
        }
        finally { foreach (var p in Abiertos()) { p.Kill(); p.WaitForExit(); } C("programar", "--quitar"); C("programar", "Año nuevo", "--quitar"); }

        // Sin pasar por Windows: destino apagado, contraseña sin guardar y dos a la vez.
        Ajustes.Carpeta = Path.Combine(raiz, "ajustes2");
        string x1 = Path.Combine(raiz, "x1"), x2 = Path.Combine(raiz, "x2"), dx = Path.Combine(raiz, "dx");
        foreach (var d in new[] { x1, x2, dx }) Directory.CreateDirectory(d);
        var a = new Ajustes();
        a.Anadir(x1)!.Destinos = [new() { Tipo = "carpeta", Carpeta = Path.Combine(raiz, "apagado") }, new()]; a.Anadir(x2)!.Destinos = [new() { Tipo = "sftp", Servidor = "127.0.0.1", Puerto = 1, Usuario = "u", Carpeta = "/" }, new()]; a.Guardar();
        foreach (var d in new[] { x1, x2 }) for (int i = 0; i < 40; i++) File.WriteAllText(Path.Combine(d, $"{i}.txt"), "x");
        Ejecucion Ya(string? ruta) => Programacion.Ejecutar(ruta, TimeSpan.Zero).GetAwaiter().GetResult();
        var e = Ya(null); Si("destino apagado y sin contraseña", !e.Bien && e.Avisada && e.Pegas.Count == 2 && !e.Pegas[0].Destinos && e.Pegas[1] is { Destinos: true, Motivo: Todos.FaltaClave }, string.Join(" | ", e.Pegas));
        Si("lo mismo no avisa dos veces", !Ya(null).Avisada); Si("proyecto que ya no está", Ya(Path.Combine(raiz, "no")) is { Bien: false, Avisada: true });
        a = Ajustes.Cargar(); foreach (var p in a.Proyectos) p.Destinos = [new() { Tipo = "carpeta", Carpeta = dx }, new()]; a.Guardar();
        var dosALaVez = Task.WhenAll(Programacion.Ejecutar(null, TimeSpan.Zero), Programacion.Ejecutar(x1, TimeSpan.Zero)).GetAwaiter().GetResult();
        Si("dos a la vez: una espera a la otra", dosALaVez.All(z => z.Bien) && Directory.GetFiles(Path.Combine(dx, "x1"), "*.txt").Length == 40 && Programacion.EnMarcha() == null, string.Join(" | ", dosALaVez.SelectMany(z => z.Pegas).Select(z => z.Motivo)));
        File.Delete(Path.Combine(x1, "0.txt")); e = Ya(x1); Si("un borrado no se propaga y avisa", !e.Bien && e.Avisada && File.Exists(Path.Combine(dx, "x1", "0.txt")), e.Texto);
        Console.WriteLine($"RESULTADO PROGRAMADAS: {bien} bien, {mal} fallos");
        return mal == 0 ? 0 : 1;
    }
}
