using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using FxSsh;
using FxSsh.Services;

// Servidor SFTP real solo en localhost: FxSsh pone el SSH y el sftp-server.exe de Git, los archivos.
sealed class ServidorSftp : IDisposable
{
    public static readonly string? Programa = new[] { Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs") }
        .Select(p => Path.Combine(p, "Git", "usr", "lib", "ssh", "sftp-server.exe")).FirstOrDefault(File.Exists);

    readonly SshServer servidor;
    readonly ConcurrentBag<(Process p, Session s)> abiertos = [];
    public int Puerto { get; }
    public string Clave { get; } = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
    public const string Usuario = "prueba";

    public ServidorSftp()
    {
        using (var l = new TcpListener(IPAddress.Loopback, 0)) { l.Start(); Puerto = ((IPEndPoint)l.LocalEndpoint).Port; }
        servidor = new SshServer(new StartingInfo(IPAddress.Loopback, Puerto, "SSH-2.0-Pruebas"));
        servidor.AddHostKey("rsa-sha2-256", KeyGenerator.GenerateRsaKeyPem(2048));
        servidor.ConnectionAccepted += (_, s) => s.ServiceRegistered += (_, servicio) =>
        {
            if (servicio is UserAuthService u) u.UserAuth += (_, e) => e.Result = e.AuthMethod == "password" && e.Username == Usuario && e.Password == Clave;
            if (servicio is ConnectionService c) c.CommandOpened += (_, e) => { if (e.ShellType == "subsystem" && e.CommandText == "sftp") { e.Agreed = true; Conectar(e.Channel, s); } };
        };
        servidor.Start();
    }

    void Conectar(SessionChannel canal, Session sesion)
    {
        var i = new ProcessStartInfo(Programa!) { RedirectStandardInput = true, RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetTempPath() };
        i.Environment["PATH"] = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Programa!)!, "..", "..", "bin")) + ";" + i.Environment["PATH"];
        var p = Process.Start(i)!;
        abiertos.Add((p, sesion));
        var entrada = p.StandardInput.BaseStream;
        canal.DataReceived += (_, d) => { try { entrada.Write(d.Span); entrada.Flush(); } catch (Exception ex) when (ex is IOException or ObjectDisposedException) { } };
        canal.CloseReceived += (_, _) => { try { entrada.Close(); } catch (IOException) { } };
        new Thread(() =>
        {
            var b = new byte[32_000];
            try { int n; while ((n = p.StandardOutput.BaseStream.Read(b)) > 0) canal.SendData(b.AsMemory(0, n).ToArray()); canal.SendEof(); canal.SendClose(0); }
            catch (Exception) { }   // la conexión ya se ha cerrado
        }) { IsBackground = true }.Start();
    }

    // Corta todas las conexiones, como una caída de red.
    public void Cortar()
    {
        foreach (var (p, s) in abiertos) { try { p.Kill(); } catch (Exception) { } try { s.Disconnect(DisconnectReason.ByApplication, "corte"); } catch (Exception) { } }
    }

    public static string Ruta(string windows) => "/" + char.ToLowerInvariant(windows[0]) + windows[2..].Replace('\\', '/');
    public void Dispose() { Cortar(); servidor.Stop(); servidor.Dispose(); }
}
