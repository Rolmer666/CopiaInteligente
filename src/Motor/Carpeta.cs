using System.Security.Cryptography;

namespace CopiaInteligente.Motor;

// Carpeta local o compartida SMB (\\servidor\recurso).
public class Carpeta : IAlmacen
{
    readonly string raiz;
    public string Nombre { get; }

    public Carpeta(string ruta, string nombre)
    {
        raiz = Path.TrimEndingDirectorySeparator(Path.GetFullPath(ruta));
        Nombre = nombre;
    }

    public void Comprobar()
    {
        if (Directory.Exists(raiz)) return;
        if (Directory.Exists(Path.GetPathRoot(raiz)) && !File.Exists(raiz)) throw new FaltaCarpeta($"No existe la carpeta {raiz}");
        throw new DestinoNoDisponible($"No se puede abrir «{Nombre}».");
    }

    // Crea la carpeta base. El disco o el recurso compartido tienen que existir ya.
    public void Crear()
    {
        try { Comprobar(); } catch (FaltaCarpeta) { Directory.CreateDirectory(raiz); }
    }

    // Una ruta que venga del otro lado no puede salir de la raíz ni cambiar de nombre al pasar por Windows.
    string Completa(string ruta)
    {
        if (ruta.Length == 0) return raiz;
        foreach (var parte in ruta.Split('/'))
            if (parte is "" or "." or ".." || parte.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || parte.EndsWith('.') || parte.EndsWith(' '))
                throw new IOException($"Nombre no válido en Windows: {ruta}");
        return raiz + Path.DirectorySeparatorChar + ruta.Replace('/', Path.DirectorySeparatorChar);
    }

    public Escaneo Listar(string carpeta, Exclusiones excluir, CancellationToken parar, Action<int, string>? visto = null)
    {
        Comprobar();
        var res = new Escaneo();
        var inicio = new DirectoryInfo(Completa(carpeta));
        if (!inicio.Exists) return res;
        var cola = new Stack<(DirectoryInfo dir, string prefijo)>();
        cola.Push((inicio, ""));
        while (cola.TryPop(out var actual))
        {
            parar.ThrowIfCancellationRequested();
            foreach (var x in actual.dir.EnumerateFileSystemInfos())
            {
                string ruta = actual.prefijo + x.Name;
                bool esCarpeta = x is DirectoryInfo;
                if (esCarpeta ? excluir.Carpeta(x.Name) : excluir.Archivo(ruta, x.Name))
                {
                    if (ruta != Exclusiones.Ficha) res.Excluidos.Add(esCarpeta ? ruta + "/" : ruta);
                }
                // LinkTarget y no el atributo ReparsePoint, que también tienen los archivos normales de OneDrive.
                else if ((x.Attributes & FileAttributes.ReparsePoint) != 0 && x.LinkTarget != null) res.Avisos.Add($"Enlace no seguido: {ruta}");
                else if (x is DirectoryInfo d) cola.Push((d, ruta + "/"));
                else if (x is FileInfo f)
                {
                    var e = new Entrada(ruta, f.Length, f.LastWriteTimeUtc);
                    if (x.Name.StartsWith(Exclusiones.PrefijoTemporal)) res.Temporales.Add(e); else { res.Anadir(e); visto?.Invoke(res.Archivos.Count, ruta); }
                }
            }
        }
        // Si la red cae a mitad, lo leído puede estar incompleto.
        Comprobar();
        return res;
    }

    public Entrada? Info(string ruta)
    {
        var f = new FileInfo(Completa(ruta));
        if (f.Exists) return new Entrada(ruta, f.Length, f.LastWriteTimeUtc);
        Comprobar();
        return null;
    }

    public Stream Leer(string ruta) => new FileStream(Completa(ruta), FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.SequentialScan);

    public string Escribir(string ruta, Stream origen, DateTime? fechaUtc, Action? antesDeSustituir, CancellationToken parar)
    {
        Comprobar();
        string final = Completa(ruta), carpeta = Path.GetDirectoryName(final)!;
        Directory.CreateDirectory(carpeta);
        string temporal = Path.Combine(carpeta, Exclusiones.PrefijoTemporal + Guid.NewGuid().ToString("N"));
        try
        {
            string huella;
            using (var destino = new FileStream(temporal, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1))
            {
                huella = Huellas.Copiar(origen, destino, parar);
                destino.Flush(true);
            }
            using (var leido = new FileStream(temporal, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.SequentialScan))
                if (Huellas.De(leido, parar) != huella) throw new IOException($"Lo escrito no coincide con el original: {ruta}");
            if (fechaUtc is { } fecha) File.SetLastWriteTimeUtc(temporal, fecha);
            antesDeSustituir?.Invoke();
            File.Move(temporal, final, true);
            return huella;
        }
        catch
        {
            try { File.Delete(temporal); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            throw;
        }
    }

    public bool CrearNuevo(string ruta, string contenido)
    {
        Comprobar();
        string final = Completa(ruta);
        Directory.CreateDirectory(Path.GetDirectoryName(final)!);
        try
        {
            using var f = new FileStream(final, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
            f.Write(System.Text.Encoding.UTF8.GetBytes(contenido));
            return true;
        }
        catch (IOException) when (File.Exists(final)) { return false; }
    }

    public void Borrar(string ruta) => File.Delete(Completa(ruta));
    public List<string> Subcarpetas(string ruta) => Directory.Exists(Completa(ruta)) ? [.. new DirectoryInfo(Completa(ruta)).EnumerateDirectories().Select(d => d.Name)] : [];

    public void BorrarCarpeta(string ruta)
    {
        if (ruta.Length == 0) throw new InvalidOperationException("No se borra la raíz.");
        Directory.Delete(Completa(ruta), true);
    }
}

public static class Huellas
{
    public static string De(Stream s, CancellationToken parar) => Copiar(s, Stream.Null, parar);

    public static string Copiar(Stream origen, Stream destino, CancellationToken parar)
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var bloque = System.Buffers.ArrayPool<byte>.Shared.Rent(128 * 1024);
        try
        {
            int n;
            while ((n = origen.Read(bloque)) > 0)
            {
                parar.ThrowIfCancellationRequested();
                sha.AppendData(bloque, 0, n);
                destino.Write(bloque, 0, n);
            }
            return Convert.ToHexStringLower(sha.GetHashAndReset());
        }
        finally { System.Buffers.ArrayPool<byte>.Shared.Return(bloque); }
    }
}

// Informa de lo leído cada 64 KB.
class Contador(Stream s, Action<long> avisar) : Stream
{
    long leido, avisado;
    public override int Read(byte[] b, int o, int n) => Read(b.AsSpan(o, n));
    public override int Read(Span<byte> b)
    {
        int n = s.Read(b);
        leido += n;
        if (n == 0 ? avisado != leido : leido - avisado >= 65_536) { avisado = leido; avisar(leido); }
        return n;
    }
    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => s.Length;
    public override long Position { get => leido; set => throw new NotSupportedException(); }
    public override void Flush() { }
    public override long Seek(long a, SeekOrigin b) => throw new NotSupportedException();
    public override void SetLength(long v) => throw new NotSupportedException();
    public override void Write(byte[] a, int b, int c) => throw new NotSupportedException();
}
