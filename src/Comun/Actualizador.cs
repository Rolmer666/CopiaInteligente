using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CopiaInteligente;

// Una versión publicada más nueva que la de este equipo. Mejoras reúne las de todas las que faltan.
public record Nueva(Version Version, string Mejoras, Uri Zip, string Sha256, long Tamano);

// Busca, descarga y prepara versiones publicadas en GitHub. Las instala Instalador, desde otro proceso.
public static partial class Actualizador
{
    public const string Repositorio = "Rolmer666/CopiaInteligente";
    public static string Pagina => $"https://github.com/{Repositorio}/releases/latest";
    public static Version Actual { get; } = Corta(typeof(Actualizador).Assembly.GetName().Version!);
    static Version Corta(Version v) => new(v.Major, v.Minor, Math.Max(v.Build, 0));
    public static string Programa => Path.GetDirectoryName(Environment.ProcessPath)!;
    public static string Espera => Path.Combine(Ajustes.Carpeta, "actualizacion");

    static HttpClient Cliente()
    {
        var c = new HttpClient(new HttpClientHandler { DefaultProxyCredentials = CredentialCache.DefaultCredentials }) { Timeout = TimeSpan.FromMinutes(30) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("CopiaInteligente");
        c.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return c;
    }

    // Nulo si no hay nada más nuevo.
    public static async Task<Nueva?> Buscar(CancellationToken parar = default)
    {
        using var limite = CancellationTokenSource.CreateLinkedTokenSource(parar);
        limite.CancelAfter(TimeSpan.FromSeconds(20));
        try
        {
            using var c = Cliente();
            return Leer(await c.GetStringAsync($"https://api.github.com/repos/{Repositorio}/releases?per_page=30", limite.Token), Actual);
        }
        catch (OperationCanceledException) when (!parar.IsCancellationRequested) { throw new IOException("GitHub no responde."); }
        catch (HttpRequestException ex) { throw new IOException(ex.StatusCode == HttpStatusCode.Forbidden ? "GitHub no admite más consultas por ahora. Prueba dentro de una hora." : "No se ha podido consultar GitHub. Comprueba la conexión a internet.", ex); }
        catch (JsonException ex) { throw new IOException("GitHub ha respondido algo que no se entiende.", ex); }
    }

    // Solo valen las publicadas con su .zip y su SHA-256.
    public static Nueva? Leer(string json, Version actual)
    {
        using var d = JsonDocument.Parse(json);
        var todas = new List<(Version V, string Texto, Uri? Zip, string Sha, long Tamano)>();
        foreach (var r in d.RootElement.EnumerateArray())
        {
            if (r.GetProperty("draft").GetBoolean() || r.GetProperty("prerelease").GetBoolean()) continue;
            if (!Version.TryParse(r.GetProperty("tag_name").GetString()!.TrimStart('v'), out var v) || Corta(v) <= actual) continue;
            v = Corta(v);
            string texto = r.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "";
            Uri? zip = null; string sha = ""; long tamano = 0;
            foreach (var a in r.GetProperty("assets").EnumerateArray())
            {
                if (a.GetProperty("name").GetString() != $"CopiaInteligente-{v}.zip") continue;
                string huella = a.TryGetProperty("digest", out var g) ? g.GetString() ?? "" : "";
                var u = new Uri(a.GetProperty("browser_download_url").GetString()!);
                if (!Sha().IsMatch(huella) || u.Scheme != "https" || u.Host != "github.com") continue;
                (zip, sha, tamano) = (u, huella[7..], a.GetProperty("size").GetInt64());
            }
            todas.Add((v, texto.Replace("\r\n", "\n").Trim(), zip, sha, tamano));
        }
        todas = [.. todas.OrderByDescending(x => x.V)];
        int i = todas.FindIndex(x => x.Zip != null);
        if (i < 0) return null;
        var faltan = todas.Skip(i).ToList();
        string mejoras = faltan.Count == 1 ? Limpio(faltan[0].Texto) : string.Join("\n\n", faltan.Select(x => $"{x.V}\n{Limpio(x.Texto)}"));
        return new(todas[i].V, mejoras, todas[i].Zip!, todas[i].Sha, todas[i].Tamano);
    }
    [GeneratedRegex("^sha256:[0-9a-fA-F]{64}$")] private static partial Regex Sha();

    // Las mejoras están en Markdown y se enseñan como texto.
    static string Limpio(string t) => string.Join("\n", t.Split('\n').Select(l => l.StartsWith("- ") ? "• " + l[2..] : l)).Replace("**", "").Replace("`", "");

    // Antes de descargar 90 MB: el programa tiene que poder cambiar sus propios archivos.
    public static void Comprobar(string programa)
    {
        string p = Path.Combine(programa, ".prueba-" + Guid.NewGuid().ToString("N"));
        try { File.WriteAllText(p, ""); File.Delete(p); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { throw new IOException($"No se puede escribir en {programa}. Descarga la versión nueva de {Pagina}", ex); }
    }

    // Descarga el .zip, comprueba que es el publicado y deja los .exe preparados. Devuelve su carpeta.
    public static async Task<string> Preparar(Nueva n, Action<long>? avance = null, CancellationToken parar = default)
    {
        Comprobar(Programa);
        Directory.CreateDirectory(Espera);
        string zip = Path.Combine(Espera, $"{n.Version}.zip");
        try
        {
            if (!File.Exists(zip) || !await Coincide(zip, n.Sha256, parar))
            {
                using var c = Cliente();
                using var r = await c.GetAsync(n.Zip, HttpCompletionOption.ResponseHeadersRead, parar);
                r.EnsureSuccessStatusCode();
                await using var de = await r.Content.ReadAsStreamAsync(parar);
                await using var a = File.Create(zip);
                var b = new byte[1 << 17];
                long van = 0;
                for (int k; (k = await de.ReadAsync(b, parar)) > 0;)
                {
                    await a.WriteAsync(b.AsMemory(0, k), parar);
                    avance?.Invoke(van += k);
                    if (van > n.Tamano) break;
                }
            }
            if (!await Coincide(zip, n.Sha256, parar)) { File.Delete(zip); throw new IOException("La descarga no coincide con la publicada y se ha descartado. Vuelve a intentarlo."); }
            return await Task.Run(() => Extraer(zip, n), parar);
        }
        catch (HttpRequestException ex) { throw new IOException("Se ha cortado la descarga. No se ha cambiado nada.", ex); }
    }

    static async Task<bool> Coincide(string archivo, string sha, CancellationToken parar)
    {
        await using var f = File.OpenRead(archivo);
        return Convert.ToHexString(await SHA256.HashDataAsync(f, parar)).Equals(sha, StringComparison.OrdinalIgnoreCase);
    }

    public static string Extraer(string zip, Nueva n)
    {
        string carpeta = Path.Combine(Espera, n.Version.ToString());
        if (Directory.Exists(carpeta)) Directory.Delete(carpeta, true);
        Directory.CreateDirectory(carpeta);
        using (var z = ZipFile.OpenRead(zip))
            foreach (var nombre in Instalador.Archivos)
                (z.GetEntry("CopiaInteligente/" + nombre) ?? z.GetEntry("CopiaInteligente\\" + nombre) ?? throw new IOException($"A la versión publicada le falta {nombre}.")).ExtractToFile(Path.Combine(carpeta, nombre));
        foreach (var nombre in Instalador.Archivos)
            if (!Version.TryParse(FileVersionInfo.GetVersionInfo(Path.Combine(carpeta, nombre)).FileVersion, out var v) || Corta(v) != n.Version) throw new IOException($"{nombre} no es de la versión {n.Version}. No se ha cambiado nada.");
        File.WriteAllText(Path.Combine(Espera, Novedades), n.Version + "\n" + n.Mejoras);
        return carpeta;
    }
    const string Novedades = "novedades.txt";

    // Otra ventana o una copia desde la terminal impiden cambiar los archivos.
    public static bool OtrosAbiertos() => Instalador.EnUso(Programa, Environment.ProcessId);

    // Arranca el instalador: espera a que este programa se cierre y entonces cambia los archivos.
    public static void Instalar(string carpeta, bool abrir)
    {
        var i = new ProcessStartInfo(Path.Combine(carpeta, "CopiaInteligente.exe")) { UseShellExecute = false, WorkingDirectory = carpeta };
        foreach (var x in new[] { Instalador.Orden, Environment.ProcessId.ToString(), Programa, abrir ? "abrir" : "cerrar" }) i.ArgumentList.Add(x);
        Process.Start(i)!.Dispose();
    }

    // Al abrir: qué ha pasado con la última actualización. Limpia lo que dejó.
    public static (bool Bien, string Texto)? Resultado()
    {
        string nov = Path.Combine(Espera, Novedades), fallo = Path.Combine(Espera, Instalador.Fallo);
        (bool, string)? r = null;
        try
        {
            if (File.Exists(fallo)) { r = (false, File.ReadAllText(fallo)); File.Delete(fallo); }
            else if (File.Exists(nov))
            {
                string t = File.ReadAllText(nov);
                int fin = t.IndexOf('\n');
                // Otra versión: está descargada, pero todavía sin instalar.
                if (!Version.TryParse(t[..fin], out var v) || v != Actual) return null;
                r = (true, t[(fin + 1)..]);
                File.Delete(nov);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
        if (r != null) _ = Task.Run(Limpiar);
        return r;
    }

    // El instalador puede tardar un momento en cerrarse.
    static async Task Limpiar()
    {
        for (int i = 0; i < 20; i++)
        {
            await Task.Delay(1000);
            try
            {
                if (Directory.Exists(Espera)) Directory.Delete(Espera, true);
                foreach (var x in Instalador.Archivos) File.Delete(Path.Combine(Programa, x + Instalador.Anterior));
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }
}

// Cambia los .exe cuando ya no se usan. Corre desde la carpeta de la versión nueva, nunca desde la que se cambia.
public static class Instalador
{
    public const string Orden = "--instalar", Fallo = "fallo.txt", Anterior = ".anterior";
    public static readonly string[] Archivos = ["CopiaInteligente.exe", "copia.exe"];

    public static void Ejecutar(string[] args)
    {
        if (args.Length != 4 || !int.TryParse(args[1], out int pid)) return;
        string origen = Path.GetDirectoryName(Environment.ProcessPath)!, programa = args[2];
        string? mal = null;
        try
        {
            try { using var p = Process.GetProcessById(pid); p.WaitForExit(TimeSpan.FromMinutes(2)); } catch (ArgumentException) { }   // ya se había cerrado
            for (int i = 0; EnUso(programa, Environment.ProcessId); i++)
                if (i == 120) throw new IOException("El programa sigue abierto en otra ventana o en una terminal.");
                else Thread.Sleep(500);
            Cambiar(origen, programa);
        }
        catch (Exception ex) { mal = ex.Message; }   // pase lo que pase, se vuelve a abrir el programa
        if (mal != null) try { File.WriteAllText(Path.Combine(Path.GetDirectoryName(origen)!, Fallo), mal); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        if (args[3] == "abrir") Process.Start(new ProcessStartInfo(Path.Combine(programa, Archivos[0])) { UseShellExecute = false, WorkingDirectory = programa })?.Dispose();
    }

    public static bool EnUso(string programa, int salvo)
    {
        bool hay = false;
        foreach (var p in Archivos.SelectMany(x => Process.GetProcessesByName(Path.GetFileNameWithoutExtension(x))))
            using (p)
                try { hay |= p.Id != salvo && string.Equals(Path.GetDirectoryName(p.MainModule?.FileName), Path.TrimEndingDirectorySeparator(programa), StringComparison.OrdinalIgnoreCase); }
                catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { }   // de otro usuario, o ya cerrado
        return hay;
    }

    // O se cambian todos o no se cambia ninguno.
    public static void Cambiar(string origen, string programa)
    {
        var hechos = new List<string>();
        try
        {
            // Primero se copian al lado: lo que más tarda y puede fallar no toca nada.
            foreach (var x in Archivos) File.Copy(Path.Combine(origen, x), Path.Combine(programa, x + ".nueva"), true);
            foreach (var x in Archivos)
            {
                string a = Path.Combine(programa, x);
                if (File.Exists(a)) Insistir(() => File.Move(a, a + Anterior, true));
                hechos.Add(a);
                Insistir(() => File.Move(a + ".nueva", a));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            foreach (var a in hechos) if (File.Exists(a + Anterior)) Insistir(() => File.Move(a + Anterior, a, true));
            foreach (var x in Archivos) File.Delete(Path.Combine(programa, x + ".nueva"));
            throw;
        }
    }

    // El antivirus suele abrir un .exe recién copiado.
    static void Insistir(Action a)
    {
        for (int i = 0; ; i++)
            try { a(); return; }
            catch (Exception ex) when (i < 20 && ex is IOException or UnauthorizedAccessException) { Thread.Sleep(100); }
    }
}
