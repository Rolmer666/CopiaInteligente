using System.Windows;

namespace CopiaInteligente;

public partial class App : Application
{
    // Sin guiones: los argumentos que empiezan por «--» son autopruebas.
    public const string VerProgramadas = "copias-programadas";

    public App() => ThreadPool.SetMinThreads(32, 32);

    protected override void OnStartup(StartupEventArgs e)
    {
        // Lanzado por la versión anterior desde la carpeta de descarga: cambia los archivos y termina, sin ventana.
        if (e.Args.FirstOrDefault() == Instalador.Orden) { Instalador.Ejecutar(e.Args); Environment.Exit(0); }
        // Lanzado por el Programador de tareas: copia sin ventana y solo avisa si hay algo que revisar.
        if (e.Args.FirstOrDefault() == Programacion.Orden)
        {
            string? ruta = e.Args.ElementAtOrDefault(1);
            var r = Task.Run(() => Programacion.Ejecutar(ruta)).GetAwaiter().GetResult();
            if (r.Avisada) Notificacion.Avisar(r);
            Environment.Exit(r.Bien ? 0 : 2);
        }
        base.OnStartup(e);
    }
}
