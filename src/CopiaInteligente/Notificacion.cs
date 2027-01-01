using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;

namespace CopiaInteligente;

// Un aviso de Windows, con un icono junto al reloj mientras dura. Al pulsarlo se abre el programa.
static class Notificacion
{
    const int Mensaje = 0x8001, Pulsado = 0x405, Raton = 0x202;
    static readonly TimeSpan Dura = TimeSpan.FromMinutes(5);

    public static (string Titulo, string Texto) Texto(Ejecucion e)
    {
        string titulo = e.Ruta != null ? $"{e.Nombre}: revisa la copia" : e.Pegas.Count == 1 ? "1 proyecto necesita que lo revises" : $"{e.Pegas.Count} proyectos necesitan que los revises";
        string texto = e.Ruta != null ? e.Pegas[0].Motivo : string.Join("\n", e.Pegas.Take(3).Select(p => $"{p.Nombre}: {p.Motivo}")) + (e.Pegas.Count > 3 ? $"\n… y {e.Pegas.Count - 3} más" : "");
        return (Cortar(titulo, 63), Cortar(texto, 255));
    }
    static string Cortar(string t, int n) => t.Length <= n ? t : t[..(n - 1)] + "…";

    public static void Avisar(Ejecucion e)
    {
        var (titulo, texto) = Texto(e);
        var fin = new DispatcherFrame();
        bool abrir = false;
        using var v = new HwndSource(new HwndSourceParameters("Copia inteligente") { Width = 0, Height = 0, WindowStyle = 0 });
        v.AddHook((IntPtr h, int m, IntPtr w, IntPtr l, ref bool hecho) =>
        {
            if (m == Mensaje && ((int)l & 0xFFFF) is Pulsado or Raton) { abrir = hecho = true; fin.Continue = false; }
            return IntPtr.Zero;
        });
        ExtractIconEx(Environment.ProcessPath!, 0, out var grande, out var chico, 1);
        var d = new Datos { Tamano = Marshal.SizeOf<Datos>(), Ventana = v.Handle, Id = 1, Que = 1 | 2 | 4 | 0x10, Mensaje = Mensaje, Icono = chico, Pista = "Copia inteligente: hay algo que revisar", Titulo = titulo, Texto = texto, Estilo = 4 | 0x20, IconoAviso = grande };
        if (!Shell_NotifyIcon(0, ref d)) return;
        var reloj = new DispatcherTimer { Interval = Dura };
        reloj.Tick += (_, _) => fin.Continue = false;
        reloj.Start();
        Dispatcher.PushFrame(fin);
        Shell_NotifyIcon(2, ref d);
        if (abrir) Process.Start(new ProcessStartInfo(Environment.ProcessPath!, App.VerProgramadas) { UseShellExecute = true })?.Dispose();
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Datos
    {
        public int Tamano; public IntPtr Ventana; public int Id, Que, Mensaje; public IntPtr Icono;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Pista;
        public int Estado, Mascara;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Texto;
        public int Version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string Titulo;
        public int Estilo; public Guid Guid; public IntPtr IconoAviso;
    }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern bool Shell_NotifyIcon(int orden, ref Datos d);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int ExtractIconEx(string archivo, int cual, out IntPtr grande, out IntPtr chico, int n);
}
