using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace CopiaInteligente;

// Versiones nuevas publicadas en GitHub, y el tema.
public partial class MainWindow
{
    Nueva? nueva;
    string? preparada;                 // descargada y comprobada: se instala al cerrar
    bool abrirDespues, mirando;
    CancellationTokenSource? descarga;

    bool EnMarcha => copia != null || comparando != null || todos != null;

    async Task AlEmpezar()
    {
        if (Actualizador.Resultado() is { } r) Decir(r.Bien ? Mensajes.Actualizado(Actualizador.Actual, r.Texto) : Mensajes.Problema("No se ha podido actualizar", "Sigues con la versión de antes, que funciona igual.", r.Texto));
        await BuscarNueva(false);
    }

    async void PulsarVersion(object s, RoutedEventArgs e)
    {
        if (preparada != null) { if (!EnMarcha) OfrecerNueva(); return; }
        if (descarga != null) return;
        if (nueva != null) OfrecerNueva(); else await BuscarNueva(true);
    }

    // Al empezar no molesta si no hay conexión; con el botón, lo dice.
    async Task BuscarNueva(bool pedida)
    {
        if (mirando) return;
        mirando = true;
        BotonVersion.IsEnabled = false;
        BotonVersion.Content = "Buscando…";
        string? mal = null;
        try { nueva = await Actualizador.Buscar(); } catch (IOException ex) { mal = ex.Message; }
        mirando = false;
        BotonVersion.IsEnabled = true;
        PintarVersion();
        if (nueva != null) { if (!EnMarcha) OfrecerNueva(); }   // si está copiando, queda el botón
        else if (pedida) Decir(mal != null ? Mensajes.Problema("No se ha podido buscar", mal) : Mensajes.Nota("Tienes la última versión", $"La {Actualizador.Actual} es la más reciente."));
    }

    void PintarVersion()
    {
        BotonVersion.Content = preparada != null ? $"La {nueva!.Version} se instala al cerrar" : nueva != null ? $"Actualizar a la {nueva.Version}" : "Buscar actualizaciones";
        if (nueva != null) (BotonVersion.Background, BotonVersion.BorderBrush) = (Tono.Verde.Fondo, Tono.Verde.Marco);
    }

    async void OfrecerNueva()
    {
        if (nueva is not { } n || prueba) return;
        var que = Aviso.Elegir(this, Mensajes.HayNueva(Actualizador.Actual, n.Version, n.Mejoras, n.Tamano));
        if (que == Eleccion.Nada) return;
        abrirDespues = que == Eleccion.Aceptar;
        if (preparada == null && !await Descargar(n)) return;
        if (!abrirDespues) return;
        if (EnMarcha) { abrirDespues = false; Decir(Mensajes.Nota("Se instalará al cerrar", "Ahora hay trabajo en marcha y no se interrumpe.")); return; }
        Close();
        abrirDespues = false;   // si no se ha llegado a cerrar, más tarde se cierra sin volver a abrir
    }

    async Task<bool> Descargar(Nueva n)
    {
        descarga = new();
        try
        {
            BotonVersion.Content = "Descargando…";
            int antes = -1;
            preparada = await Actualizador.Preparar(n, b =>
            {
                int p = (int)(b * 100 / Math.Max(n.Tamano, 1));
                if (Interlocked.Exchange(ref antes, p) != p) Dispatcher.InvokeAsync(() => { if (descarga != null) BotonVersion.Content = $"Descargando… {p} %"; });
            }, descarga.Token);
            return true;
        }
        catch (OperationCanceledException) { return false; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException) { Decir(Mensajes.Problema("No se ha podido actualizar", "Sigues con la versión de antes, que funciona igual.", ex.Message)); return false; }
        finally { descarga.Dispose(); descarga = null; PintarVersion(); }
    }

    void AlCerrar(object? s, CancelEventArgs e)
    {
        if (e.Cancel || descarga == null) return;
        if (Preguntar(Mensajes.Descargando())) descarga?.Cancel(); else e.Cancel = true;
    }

    void InstalarAlSalir()
    {
        if (preparada == null || prueba) return;
        try { Actualizador.Instalar(preparada, abrirDespues); }
        catch (Exception ex) when (ex is Win32Exception or IOException) { MessageBox.Show("No se ha podido actualizar: " + ex.Message, "Copia inteligente"); }
    }

    // ---------- Tema ----------

    void PonerTema(string t, bool guardar = true)
    {
        ajustes.Tema = t;
        Application.Current.ThemeMode = t switch { "claro" => ThemeMode.Light, "oscuro" => ThemeMode.Dark, _ => ThemeMode.System };
        if (guardar) ajustes.Guardar();
    }

    void ElegirTema(object s, RoutedEventArgs e)
    {
        var m = new ContextMenu { PlacementTarget = (Button)s, Placement = System.Windows.Controls.Primitives.PlacementMode.Top };
        foreach (var (t, texto) in new[] { ("windows", "Como Windows"), ("claro", "Claro"), ("oscuro", "Oscuro") })
        {
            var x = new MenuItem { Header = texto, IsCheckable = true, IsChecked = ajustes.Tema == t };
            x.Click += (_, _) => PonerTema(t);
            m.Items.Add(x);
        }
        m.IsOpen = true;
    }

    // Para las autopruebas: fotografían los dos.
    void CambiarTema(object s, RoutedEventArgs e) => PonerTema(ajustes.Tema == "claro" ? "oscuro" : "claro");
}
