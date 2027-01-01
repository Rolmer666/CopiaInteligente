using System.Collections.Concurrent;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Renci.SshNet;
using Renci.SshNet.Common;

namespace CopiaInteligente.Motor;

// La huella del servidor no está confirmada o ha cambiado. Se lanza antes de enviar la contraseña.
public class HuellaNoConfiada(string huella, bool cambiada) : IOException(cambiada ? "La huella del servidor ha cambiado. Puede ser otro servidor: no se ha enviado la contraseña." : "Servidor nuevo: falta confirmar su huella.")
{
    public string Huella { get; } = huella;
    public bool Cambiada { get; } = cambiada;
}
public class AccesoDenegado() : IOException("El servidor no acepta el usuario o la contraseña.");

public sealed class Sftp : IAlmacen, IDisposable
{
    readonly SftpClient cliente;
    readonly string raiz;
    readonly ConcurrentDictionary<string, bool> creadas = new();
    public string Nombre { get; }

    public Sftp(string nombre, string servidor, int puerto, string usuario, string contrasena, string carpeta, string? huellaConocida, bool crear = false)
    {
        Nombre = nombre;
        var teclado = new KeyboardInteractiveAuthenticationMethod(usuario);
        teclado.AuthenticationPrompt += (_, e) => { foreach (var p in e.Prompts) p.Response = contrasena; };
        cliente = new SftpClient(new ConnectionInfo(servidor, puerto, usuario, new PasswordAuthenticationMethod(usuario, contrasena), teclado) { Timeout = TimeSpan.FromSeconds(12) })
        { KeepAliveInterval = TimeSpan.FromSeconds(20), OperationTimeout = TimeSpan.FromSeconds(60) };
        string? vista = null;
        cliente.HostKeyReceived += (_, e) => { vista = "SHA256:" + e.FingerPrintSHA256.TrimEnd('='); e.CanTrust = vista == huellaConocida; };
        try
        {
            cliente.Connect();
            raiz = (carpeta.StartsWith('/') ? carpeta : cliente.WorkingDirectory.TrimEnd('/') + "/" + carpeta).TrimEnd('/');
            if (crear) CrearBase();
            Comprobar();
        }
        catch (Exception ex)
        {
            cliente.Dispose();
            if (vista != null && vista != huellaConocida) throw new HuellaNoConfiada(vista, huellaConocida != null);
            throw ex switch
            {
                SshAuthenticationException => new AccesoDenegado(),
                SftpPathNotFoundException => new DestinoNoDisponible($"No se puede crear la carpeta en «{nombre}»: {ex.Message}"),
                SshException or SocketException or TimeoutException => new DestinoNoDisponible($"No se puede conectar con «{nombre}»: {ex.Message}"),
                _ => ex,
            };
        }
    }

    public void Dispose() => cliente.Dispose();

    // Las formas en que SSH.NET cuenta que ya no hay conexión.
    static bool Perdida(Exception ex) => ex is SshConnectionException or ObjectDisposedException or SocketException or SshOperationTimeoutException || (ex is InvalidOperationException && ex.Message.Contains("not open"));

    static T Hacer<T>(Func<T> f)
    {
        try { return f(); }
        catch (SftpPathNotFoundException) { throw; }
        catch (SftpPermissionDeniedException ex) { throw new UnauthorizedAccessException("Sin permiso en el servidor: " + ex.Message, ex); }
        catch (Exception ex) when (Perdida(ex)) { throw new DestinoNoDisponible("Se ha perdido la conexión con el servidor."); }
        catch (SshException ex) { throw new IOException("El servidor ha devuelto un error: " + ex.Message, ex); }
    }
    static void Hacer(Action f) => Hacer(() => { f(); return 0; });

    string Completa(string ruta)
    {
        if (ruta.Length == 0) return raiz.Length == 0 ? "/" : raiz;
        if (ruta.Split('/').Any(p => p is "" or "." or "..") || ruta.Contains('\0')) throw new IOException($"Ruta no válida: {ruta}");
        return raiz + "/" + ruta;
    }

    public void Comprobar()
    {
        if (!cliente.IsConnected) throw new DestinoNoDisponible($"Se ha perdido la conexión con «{Nombre}».");
        try { if (Hacer(() => cliente.Get(Completa(""))).IsDirectory) return; }
        catch (SftpPathNotFoundException) { throw new FaltaCarpeta($"No existe la carpeta {raiz} en el servidor."); }
        throw new DestinoNoDisponible($"{raiz} no es una carpeta en el servidor.");
    }

    void CrearBase()
    {
        for (int i = raiz.IndexOf('/', 1); ; i = raiz.IndexOf('/', i + 1))
        {
            string tramo = i < 0 ? raiz : raiz[..i];
            if (tramo.Length > 0 && !Hacer(() => cliente.Exists(tramo))) Hacer(() => cliente.CreateDirectory(tramo));
            if (i < 0) return;
        }
    }

    public Escaneo Listar(string carpeta, Exclusiones excluir, CancellationToken parar, Action<int, string>? visto = null)
    {
        Comprobar();
        creadas.Clear();   // otro equipo ha podido borrar carpetas desde la última vez
        var res = new Escaneo();
        var nivel = new List<string> { "" };
        for (bool primera = true; nivel.Count > 0; primera = false)
        {
            var siguiente = new ConcurrentBag<string>();
            // Varias carpetas a la vez: con una conexión lenta cada consulta espera ida y vuelta.
            try
            {
                Parallel.ForEach(nivel, new ParallelOptions { MaxDegreeOfParallelism = 8, CancellationToken = parar }, prefijo =>
                {
                    var hay = Hacer(() => cliente.ListDirectory(Completa((carpeta + "/" + prefijo).Trim('/'))).ToList());
                    lock (res)
                        foreach (var x in hay)
                        {
                            if (x.Name is "." or "..") continue;
                            string ruta = prefijo + x.Name;
                            if (x.IsDirectory ? excluir.Carpeta(x.Name) : excluir.Archivo(ruta, x.Name)) { if (ruta != Exclusiones.Ficha) res.Excluidos.Add(x.IsDirectory ? ruta + "/" : ruta); }
                            else if (x.IsDirectory) siguiente.Add(ruta + "/");
                            else if (!x.IsRegularFile) res.Avisos.Add($"Enlace o archivo especial no seguido: {ruta}");
                            else
                            {
                                var e = new Entrada(ruta, x.Length, x.LastWriteTimeUtc);
                                if (x.Name.StartsWith(Exclusiones.PrefijoTemporal)) res.Temporales.Add(e); else { res.Anadir(e); visto?.Invoke(res.Archivos.Count, ruta); }
                            }
                        }
                });
            }
            catch (AggregateException ex)
            {
                var uno = ex.Flatten().InnerExceptions[0];
                if (uno is SftpPathNotFoundException) { if (primera) return res; throw new IOException("Una carpeta ha desaparecido mientras se leía el destino. Vuelve a comparar."); }
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(uno);
            }
            nivel = [.. siguiente];
        }
        return res;
    }

    public Entrada? Info(string ruta)
    {
        try
        {
            var a = Hacer(() => cliente.GetAttributes(Completa(ruta)));
            return a.IsRegularFile ? new Entrada(ruta, a.Size, a.LastWriteTimeUtc) : null;
        }
        catch (SftpPathNotFoundException) { Comprobar(); return null; }
    }

    public Stream Leer(string ruta)
    {
        try { return new Lectura(Hacer(() => cliente.OpenRead(Completa(ruta)))); }
        catch (SftpPathNotFoundException) { throw new FileNotFoundException($"Ya no está en el servidor: {ruta}"); }
    }

    public string Escribir(string ruta, Stream origen, DateTime? fechaUtc, Action? antesDeSustituir, CancellationToken parar)
    {
        string final = Completa(ruta), carpeta = final[..final.LastIndexOf('/')], temporal = $"{carpeta}/{Exclusiones.PrefijoTemporal}{Guid.NewGuid():N}";
        CrearCarpeta(carpeta);
        try
        {
            using var con = new ConHuella(origen, parar);
            Hacer(() => cliente.UploadFile(con, temporal, false));
            // SSH ya protege los datos por el camino. Releerlos doblaría el tráfico: aquí basta el tamaño.
            if (Hacer(() => cliente.GetAttributes(temporal)).Size != con.Leido) throw new IOException($"El archivo no ha llegado completo: {ruta}");
            if (fechaUtc is { } f) Hacer(() => cliente.SetLastWriteTimeUtc(temporal, f));
            antesDeSustituir?.Invoke();
            Sustituir(temporal, final);
            return con.Huella();
        }
        catch (Exception ex)
        {
            if (cliente.IsConnected) try { cliente.DeleteFile(temporal); } catch (Exception e) when (e is SshException || Perdida(e)) { }
            if (ex is SftpPathNotFoundException) throw new IOException($"La carpeta de destino ha desaparecido: {ruta}", ex);
            throw;
        }
    }

    void Sustituir(string temporal, string final)
    {
        try { Hacer(() => cliente.RenameFile(temporal, final, true)); }
        catch (Exception ex) when (ex is NotSupportedException or IOException && ex is not DestinoNoDisponible)
        {
            // Servidor sin posix-rename: se aparta el actual, y si algo falla vuelve a su sitio.
            string apartado = temporal + "-viejo";
            bool habia = Hacer(() => cliente.Exists(final));
            if (habia) Hacer(() => cliente.RenameFile(final, apartado));
            try { Hacer(() => cliente.RenameFile(temporal, final)); }
            catch { if (habia) Hacer(() => cliente.RenameFile(apartado, final)); throw; }
            if (habia) Hacer(() => cliente.DeleteFile(apartado));
        }
    }

    void CrearCarpeta(string completa)
    {
        if (completa.Length <= raiz.Length || creadas.ContainsKey(completa)) return;
        if (!Hacer(() => cliente.Exists(completa)))
        {
            CrearCarpeta(completa[..completa.LastIndexOf('/')]);
            try { Hacer(() => cliente.CreateDirectory(completa)); }
            catch (IOException ex) when (ex is not DestinoNoDisponible) { if (!Hacer(() => cliente.Exists(completa))) throw; }   // la ha creado otro hilo
        }
        creadas[completa] = true;
    }

    public bool CrearNuevo(string ruta, string contenido)
    {
        string final = Completa(ruta);
        CrearCarpeta(final[..final.LastIndexOf('/')]);
        try
        {
            Hacer(() => { using var f = cliente.Open(final, FileMode.CreateNew, FileAccess.Write); f.Write(Encoding.UTF8.GetBytes(contenido)); });
            return true;
        }
        catch (IOException ex) when (ex is not DestinoNoDisponible && Hacer(() => cliente.Exists(final))) { return false; }
    }

    public void Borrar(string ruta) { try { Hacer(() => cliente.DeleteFile(Completa(ruta))); } catch (SftpPathNotFoundException) { } }

    public List<string> Subcarpetas(string ruta)
    {
        try { return Hacer(() => cliente.ListDirectory(Completa(ruta)).Where(x => x.IsDirectory && x.Name is not ("." or "..")).Select(x => x.Name).ToList()); }
        catch (SftpPathNotFoundException) { return []; }
    }

    public void BorrarCarpeta(string ruta)
    {
        if (ruta.Length == 0) throw new InvalidOperationException("No se borra la raíz.");
        void Vaciar(string c)
        {
            foreach (var x in cliente.ListDirectory(c).ToList())
            {
                if (x.Name is "." or "..") continue;
                if (x.IsDirectory) Vaciar(x.FullName); else cliente.DeleteFile(x.FullName);
            }
            cliente.DeleteDirectory(c);
        }
        Hacer(() => Vaciar(Completa(ruta)));
        creadas.Clear();
    }

    abstract class SoloLeer(Stream s) : Stream
    {
        protected readonly Stream S = s;
        public override int Read(byte[] b, int o, int n) => Read(b.AsSpan(o, n));
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long a, SeekOrigin b) => throw new NotSupportedException();
        public override void SetLength(long v) => throw new NotSupportedException();
        public override void Write(byte[] a, int b, int c) => throw new NotSupportedException();
    }

    class Lectura(Stream s) : SoloLeer(s)
    {
        public override int Read(Span<byte> b)
        {
            try { return S.Read(b); }
            catch (Exception ex) when (Perdida(ex)) { throw new DestinoNoDisponible("Se ha perdido la conexión con el servidor."); }
            catch (SshException ex) { throw new IOException("Error al leer del servidor: " + ex.Message, ex); }
        }
        protected override void Dispose(bool d) { if (d) try { S.Dispose(); } catch (Exception ex) when (ex is SshException || Perdida(ex)) { } base.Dispose(d); }
    }

    // No cierra el origen: es de quien llama.
    class ConHuella(Stream s, CancellationToken parar) : SoloLeer(s)
    {
        readonly IncrementalHash sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        public long Leido { get; private set; }
        public override int Read(Span<byte> b)
        {
            parar.ThrowIfCancellationRequested();
            int n = S.Read(b);
            sha.AppendData(b[..n]);
            Leido += n;
            return n;
        }
        public string Huella() => Convert.ToHexStringLower(sha.GetHashAndReset());
        protected override void Dispose(bool d) { if (d) sha.Dispose(); base.Dispose(d); }
    }
}
