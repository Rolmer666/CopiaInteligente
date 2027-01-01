using System.IO;
using CopiaInteligente.Motor;

namespace CopiaInteligente;

// Proyecto de prueba con archivos inventados, siempre en su propia carpeta.
public static class Demo
{
    public static readonly string Raiz = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CopiaInteligente-demo");
    static string Marca => Path.Combine(Raiz, "demo-copia-inteligente.txt");
    public static string Local => Path.Combine(Raiz, "este-equipo");
    public static string Datos => Path.Combine(Raiz, "datos");
    public static string Destino => Path.Combine(Raiz, "destino");

    static Sincronizador Crear(IAlmacen a, string equipo) => new("Demo", Local, a, Datos, Exclusiones.Iniciales, equipo);
    public static Sincronizador Abrir() => Crear(new Lento(new Carpeta(Destino, "Destino de prueba")), Environment.MachineName);

    public static void Preparar()
    {
        if (Directory.Exists(Raiz))
        {
            if (!File.Exists(Marca)) throw new IOException($"{Raiz} ya existe y no es de la demostración.");
            Directory.Delete(Raiz, true);
        }
        Directory.CreateDirectory(Local);
        Directory.CreateDirectory(Destino);
        File.WriteAllText(Marca, "Archivos inventados por Copia inteligente. Esta carpeta se puede borrar.");
        var azar = new Random(7);
        string[] ext = ["cs", "md", "json", "png", "css", "php", "sql", "js"];
        var rutas = Enumerable.Range(0, 260).Select(i => $"{(i % 5 == 0 ? "docs" : i % 3 == 0 ? "datos" : "src")}/grupo{i % 9}/archivo{i:000}.{ext[azar.Next(ext.Length)]}").ToArray();
        void Poner(string raiz, string ruta)
        {
            var b = new byte[azar.Next(4_000, 260_000)];
            azar.NextBytes(b);
            string f = Path.Combine(raiz, ruta);
            Directory.CreateDirectory(Path.GetDirectoryName(f)!);
            File.WriteAllBytes(f, b);
        }
        string rem = Path.Combine(Destino, "Demo");
        for (int i = 0; i < 220; i++) Poner(Local, rutas[i]);
        var s = Crear(new Carpeta(Destino, "Destino de prueba"), Environment.MachineName);
        s.CrearFicha();
        s.Aplicar(s.Comparar());
        for (int i = 0; i < 220; i++)
        {
            if (i % 11 is 1 or 4 or 7) Poner(Local, rutas[i]);
            else if (i % 11 is 2 or 8) Poner(rem, rutas[i]);
            else if (i % 31 == 0) { Poner(Local, rutas[i]); Poner(rem, rutas[i]); }
            else if (i % 73 == 3) File.Delete(Path.Combine(Local, rutas[i]));
        }
        for (int i = 220; i < 260; i++) Poner(i % 2 == 0 ? Local : rem, rutas[i]);
    }

    // Imita una conexión remota para que la copia se pueda ver. Solo lo usa la demostración.
    class Lento(IAlmacen a) : IAlmacen
    {
        public string Nombre => a.Nombre;
        public void Comprobar() => a.Comprobar();
        public Escaneo Listar(string c, Exclusiones e, CancellationToken p, Action<int, string>? visto = null) => a.Listar(c, e, p, (n, r) => { if (n % 10 == 0) Thread.Sleep(30); visto?.Invoke(n, r); });
        public Entrada? Info(string r) => a.Info(r);
        public Stream Leer(string r) => Frenar(r) ? new Freno(a.Leer(r)) : a.Leer(r);
        public string Escribir(string r, Stream o, DateTime? f, Action? antes, CancellationToken p) => a.Escribir(r, Frenar(r) ? new Freno(o) : o, f, antes, p);
        public bool CrearNuevo(string r, string c) => a.CrearNuevo(r, c);
        public void Borrar(string r) => a.Borrar(r);
        public List<string> Subcarpetas(string r) => a.Subcarpetas(r);
        public void BorrarCarpeta(string r) => a.BorrarCarpeta(r);
        static bool Frenar(string r) => r.StartsWith("Demo/") && !r.EndsWith(Exclusiones.Ficha);
    }

    class Freno(Stream s) : Stream
    {
        bool empezado;
        public override int Read(byte[] b, int o, int n) => Read(b.AsSpan(o, n));
        public override int Read(Span<byte> b)
        {
            if (!empezado) { empezado = true; Thread.Sleep(80); }
            int n = s.Read(b[..Math.Min(b.Length, 16_384)]);
            if (n > 0) Thread.Sleep(n / 700);   // cerca de 0,7 MB/s por archivo
            return n;
        }
        protected override void Dispose(bool d) { if (d) s.Dispose(); base.Dispose(d); }
        public override bool CanRead => true; public override bool CanSeek => false; public override bool CanWrite => false;
        public override long Length => s.Length; public override long Position { get => s.Position; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long a, SeekOrigin b) => throw new NotSupportedException();
        public override void SetLength(long v) => throw new NotSupportedException();
        public override void Write(byte[] a, int b, int c) => throw new NotSupportedException();
    }
}
