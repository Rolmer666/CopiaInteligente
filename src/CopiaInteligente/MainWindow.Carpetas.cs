using System.IO;
using System.Windows;
using CopiaInteligente.Motor;

namespace CopiaInteligente;

public partial class MainWindow
{
    // Autoprueba con carpetas temporales: --carpetas <resultados>. Carpetas normales y comparar por contenido.
    async Task ProbarCarpetas(string salida)
    {
        var log = new List<string>();
        try
        {
            string docs = Path.Combine(salida, "docs"), destino = Path.Combine(salida, "destino"), fotos = Path.Combine(docs, "Fotos 2026"), tienda = Path.Combine(docs, "tienda"), casa = Path.Combine(docs, "Documentos de casa");
            void Pon(string donde, string ruta, string t = "uno") { string f = Path.Combine(donde, ruta); Directory.CreateDirectory(Path.GetDirectoryName(f)!); File.WriteAllText(f, t); }
            Pon(fotos, "verano/a.jpg"); Pon(tienda, "package.json", "{}"); Pon(tienda, "node_modules/x.js"); Pon(tienda, ".env"); Pon(casa, "claves.kdbx"); Pon(casa, "casa.docx"); Pon(casa, "bin/x.txt"); Directory.CreateDirectory(destino);
            async Task Ver(string nombre, string ruta, int cual, Action<ClaseWindow>? toca = null)
            {
                var v = new ClaseWindow(ruta, Alta.Mirar(ruta), cual, 3) { Owner = this };
                v.Show(); toca?.Invoke(v); await Task.Delay(200); Foto(Path.Combine(salida, nombre + ".png"), v.Cuerpo);
                log.Add($"{Path.GetFileName(ruta)}: carpeta={v.EsCarpeta} · excluir={string.Join(",", v.Excluir)}"); v.Close();
            }
            await Ver("1-clase-fotos", fotos, 1); await Ver("2-clase-tienda", tienda, 2); await Ver("3-clase-claves", casa, 3, v => v.SinClaves = true);
            await Ver("3b-tienda-como-carpeta", tienda, 2, v => v.EsCarpeta = true);
            var f = AnadirComo(fotos, true, [])!; var t = AnadirComo(tienda, false, [])!; var c = AnadirComo(casa, true, ["claves.kdbx"])!;
            log.Add($"repetida={AnadirComo(fotos, true, []) == null} · tienda sin copia.md={!File.Exists(Path.Combine(tienda, "copia.md"))}");
            foreach (var p in new[] { f, t, c }) { p.Destinos = [new() { Tipo = "carpeta", Carpeta = destino }, new()]; CrearFicha(p); }
            ajustes.Guardar(); Refrescar(); await Task.Delay(400); Foto(Path.Combine(salida, "4-lista.png"));
            log.Add($"filtros: {string.Join(", ", FiltrosProj.Items.Cast<FiltroProyecto>().Select(x => x.Texto))}"); soloCarpetas = true; PintarProyectos(); log.Add($"solo carpetas: {string.Join(", ", vistas.Select(v => $"{v.Nombre} {v.Clase}"))}"); await Task.Delay(150); Foto(Path.Combine(salida, "5-solo-carpetas.png")); soloCarpetas = null;
            log.Add($"abre: {await Abrir(c)} · {NombreActivo.Text}"); await Copiar(); string dc = Path.Combine(destino, c.Nombre);
            log.Add($"{TituloSync.Text} · casa={File.Exists(Path.Combine(dc, "casa.docx"))} bin={File.Exists(Path.Combine(dc, "bin", "x.txt"))} claves={File.Exists(Path.Combine(dc, "claves.kdbx"))}");
            // Un cambio que no cambia ni el tamaño ni la fecha.
            string d = Path.Combine(casa, "casa.docx"); var fecha = File.GetLastWriteTimeUtc(d); File.WriteAllText(d, "dos"); File.SetLastWriteTimeUtc(d, fecha);
            log.Add($"por fecha: {await Abrir(c)} · {Sincronizador.Cuantos(comparacion!, Sentido.Sincronizar)} que copiar"); await OtraVez(true); await Task.Delay(250); log.Add($"por contenido: {Sincronizador.Cuantos(comparacion!, Sentido.Sincronizar)} que copiar · {HoraDiff.Text} · botón={BotonContenido.IsVisible}"); Foto(Path.Combine(salida, "6-contenido.png"));
            await OtraVez(); log.Add($"al repetir sigue: {comparacion!.PorContenido}, {comparacion.Ocultos}"); await Copiar(); log.Add($"llega: {File.ReadAllText(Path.Combine(dc, "casa.docx"))}");
            // Opciones de una carpeta normal y cambio de clase.
            NavOpc.IsChecked = true; await Task.Delay(200); log.Add($"opciones: tipo={PanelTipo.IsVisible} reserva={PanelReserva.IsVisible} notas={PanelNotas.IsVisible} · {EstadoOpc.Text}"); ConfGana.IsChecked = true; CompContenido.IsChecked = true; await Task.Delay(200); Foto(Path.Combine(salida, "7-opciones-carpeta.png")); RolloOpc.ScrollToEnd(); await Task.Delay(150); Foto(Path.Combine(salida, "7b-opciones-abajo.png")); RolloOpc.ScrollToTop();
            GuardarOpciones(this, new()); log.Add($"guardado: {Sincronizador.LeerOpciones(casa)!.Texto.Replace("\n", " ")}");
            CambiarTema(this, new()); ClaseProyecto.IsChecked = true; await Task.Delay(300); log.Add($"a proyecto: {CajaClase.IsVisible} · tipo={PanelTipo.IsVisible}"); Foto(Path.Combine(salida, "8-a-proyecto-claro.png")); DescartarOpciones(this, new()); log.Add($"descartado: carpeta={ClaseCarpeta.IsChecked} · {EstadoOpc.Text}");
            NavProj.IsChecked = true; await Task.Delay(400); Foto(Path.Combine(salida, "9-lista-claro.png")); CambiarTema(this, new());
            await CompararVarios([.. ajustes.Proyectos], true); await Task.Delay(300); Foto(Path.Combine(salida, "10-comparados.png")); log.Add(EstadoProj.Text);
        }
        catch (Exception ex) { log.Add("FALLO " + ex); }
        File.WriteAllLines(Path.Combine(salida, "carpetas.txt"), log);
        Close();
    }
}
