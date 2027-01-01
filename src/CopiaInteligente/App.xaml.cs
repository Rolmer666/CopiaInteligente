using System.Windows;

namespace CopiaInteligente;

public partial class App : Application
{
    public App() => ThreadPool.SetMinThreads(32, 32);

    protected override void OnStartup(StartupEventArgs e)
    {
        // Lanzado por la versión anterior desde la carpeta de descarga: cambia los archivos y termina, sin ventana.
        if (e.Args.FirstOrDefault() == Instalador.Orden) { Instalador.Ejecutar(e.Args); Environment.Exit(0); }
        base.OnStartup(e);
    }
}
