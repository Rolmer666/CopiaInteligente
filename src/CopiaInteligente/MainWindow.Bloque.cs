using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using CopiaInteligente.Motor;

namespace CopiaInteligente;

// Revisar diferencias: filtrar, marcar líneas y decidir sobre muchas a la vez.
public partial class MainWindow
{
    List<Fila> filas = [], visibles = [];
    Filtro? filtro;
    Fila? ancla;
    readonly Stack<List<Action>> deshacer = [];
    bool PuedeTraer => comparacion?.PermiteTraer != false;
    bool PuedeLlevar => comparacion?.PermiteLlevar != false;

    void MostrarFilas(List<Fila> nuevas)
    {
        filas = nuevas;
        deshacer.Clear();
        AvisoBloque.Text = "";
        CajaBloque.IsEnabled = Herramientas.IsEnabled = true;
        Filtro F(string nombre, Tono color, Func<Fila, bool> pasa, bool activo = false) => new($"{nombre}  {filas.Count(pasa):N0}", color, pasa, activo);
        var l = new[]
        {
            F("Todo", Tono.Neutro, _ => true, true),
            F("Igual", Tono.Verde, f => f.Caso == Caso.Igual),
            F("Más reciente aquí", Tono.Azul, f => f.Caso is Caso.NuevoAqui or Caso.SoloAqui),
            F("Más reciente en remoto", Tono.Morado, f => f.Caso is Caso.NuevoRemoto or Caso.SoloRemoto),
            F("Conflicto", Tono.Rojo, f => f.Caso == Caso.Conflicto),
            F("Sin poder leer", Tono.Ambar, f => f.Caso == Caso.Ilegible),
            F("Borrado", Tono.Ambar, f => f.Caso is Caso.BorradoAqui or Caso.BorradoRemoto),
        }.Where(f => f.Texto.StartsWith("Sin poder") == false || nuevas.Any(f.Pasa)).ToArray();
        filtro = l[0];
        TextoFiltro.Text = "";
        Filtros.ItemsSource = l;
        Filtrar();
    }

    void Filtrar(object s, RoutedEventArgs e) => Aplicar((Filtro)((RadioButton)s).DataContext);
    void EscribirFiltro(object s, TextChangedEventArgs e) => Filtrar();
    void Aplicar(Filtro f) { filtro = f; Filtrar(); }

    // Cambiar lo que se ve quita las marcas: así nunca se decide sobre algo que no está a la vista.
    void Filtrar()
    {
        foreach (var f in filas) f.Marcada = false;
        ancla = null;
        string t = TextoFiltro.Text.Trim().Replace('/', '\\');
        visibles = filtro?.Activo != false && t.Length == 0 ? filas : [.. filas.Where(f => filtro?.Pasa(f) != false && (t.Length == 0 || f.Archivo.Contains(t, StringComparison.OrdinalIgnoreCase)))];
        Lista.ItemsSource = visibles;
        PintarBloque();
    }

    void PulsarMarca(object s, RoutedEventArgs e)
    {
        var caja = (CheckBox)s;
        var f = (Fila)caja.DataContext;
        // Con Mayús, todo lo que haya entre la última marca y esta.
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) && ancla != null) MarcarRango(ancla, f, caja.IsChecked == true);
        ancla = f;
        PintarBloque();
    }
    void MarcarRango(Fila de, Fila a, bool valor)
    {
        int i = visibles.IndexOf(de), j = visibles.IndexOf(a);
        if (i < 0 || j < 0) return;
        for (int k = Math.Min(i, j); k <= Math.Max(i, j); k++) if (visibles[k].Editable) visibles[k].Marcada = valor;
    }
    void MarcarTodas(object s, RoutedEventArgs e)
    {
        bool valor = visibles.Any(f => f.Editable && !f.Marcada);
        foreach (var f in visibles) if (f.Editable) f.Marcada = valor;
        PintarBloque();
    }

    // Con líneas marcadas se decide sobre ellas; si no, sobre todo lo que se ve.
    List<Fila> Alcance() => visibles.Any(f => f.Marcada) ? [.. visibles.Where(f => f.Marcada)] : [.. visibles.Where(f => f.Editable)];

    void PintarBloque()
    {
        var foco = (Keyboard.FocusedElement as FrameworkElement)?.Tag;
        int marcadas = visibles.Count(f => f.Marcada), posibles = visibles.Count(f => f.Editable);
        MarcaTodas.IsChecked = marcadas == 0 ? false : marcadas == posibles ? true : null;
        MarcaTodas.IsEnabled = posibles > 0;
        CuentaFilas.Text = (marcadas == 0 ? "" : $"{marcadas:N0} {(marcadas == 1 ? "marcada" : "marcadas")} de ") + (visibles.Count == 1 ? "1 línea" : $"{visibles.Count:N0} líneas");
        BotonDeshacer.IsEnabled = deshacer.Count > 0;
        TituloBloque.Text = marcadas == 0 ? "Decidir para todo lo que se ve en la lista" : marcadas == 1 ? "Decidir para la línea marcada" : $"Decidir para las {marcadas:N0} líneas marcadas";

        PanelBloque.Children.Clear();
        Button? enfocar = null;
        foreach (var g in Alcance().GroupBy(f => Decisiones.GrupoDe(f.Linea)!.Value).OrderBy(g => g.Key))
        {
            // Lo que se va a copiar sin más solo sale si se está mirando eso: lo normal es no tocarlo.
            if (g.Key == Grupo.Copiar && marcadas == 0 && filtro?.Activo != false && TextoFiltro.Text.Trim().Length == 0) continue;
            var l = g.ToList();
            string cuantos = g.Key switch
            {
                Grupo.Borrado => l.Count == 1 ? "1 borrado en un lado" : $"{l.Count:N0} borrados en un lado",
                Grupo.Conflicto => l.Count == 1 ? "1 conflicto" : $"{l.Count:N0} conflictos",
                _ => l.Count == 1 ? "1 archivo por copiar" : $"{l.Count:N0} archivos por copiar",
            };
            var fila = new DockPanel { Margin = new(0, 6, 0, 0) };
            var texto = new TextBlock { Text = cuantos, Width = 185, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(texto, Dock.Left);
            fila.Children.Add(texto);
            var botones = new WrapPanel();
            var elegida = Comun(l, g.Key);
            foreach (var d in Decisiones.De(g.Key))
            {
                var b = new Button { Content = (d == elegida ? "✓ " : "") + Decisiones.Texto(d), Tag = (g.Key, d), Padding = new(10, 4, 10, 5), Margin = new(0, 2, 6, 2), FontSize = 13 };
                if (d == elegida) (b.Background, b.BorderBrush) = (Tono.Azul.Fondo, Tono.Azul.Marco);
                AutomationProperties.SetName(b, $"{cuantos}: {Decisiones.Texto(d)}{(d == elegida ? ", elegido" : "")}");
                if (d is Decision.Propagar or Decision.Equipo or Decision.Destino or Decision.Reciente) b.ToolTip = "No se hace nada hasta que sincronices. Lo borrado o sustituido se guarda 7 días.";
                b.IsEnabled = l.Any(f => Decisiones.EnBloque(f.Linea, d, PuedeTraer, PuedeLlevar) != null);
                b.Click += (_, _) => Decidir(l, d);
                botones.Children.Add(b);
                if (Equals(foco, b.Tag)) enfocar = b;
            }
            fila.Children.Add(botones);
            PanelBloque.Children.Add(fila);
        }
        CajaBloque.Visibility = PanelBloque.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        enfocar?.Focus();

        int borran = filas.Count(f => f.Linea.EsBorrado), quietas = filas.Count(f => f.Editable && f.Accion == (int)Accion.NoTocar), copian = filas.Count(f => f.Editable) - borran - quietas;
        ResumenDiff.Text = string.Join(" · ", new[] { copian == 1 ? "1 se copia" : $"{copian:N0} se copian", borran == 0 ? "" : borran == 1 ? "1 se borra" : $"{borran:N0} se borran", quietas == 0 ? "" : $"{quietas:N0} sin tocar" }.Where(x => x.Length > 0));
    }

    // En una ventana baja, la lista va antes que el título y que enseñar todas las decisiones a la vez.
    void AjustarDiferencias(object s, SizeChangedEventArgs e)
    {
        bool baja = e.NewSize.Height < 640;
        CabeceraDiff.Visibility = baja ? Visibility.Collapsed : Visibility.Visible;
        DesplazaBloque.MaxHeight = baja ? 44 : 160;
        foreach (var t in new[] { TextoTraer, TextoAmbos, TextoLlevar }) t.Visibility = CabeceraDiff.Visibility;
    }

    // Lo que ya tienen todas; nulo si son distintas.
    static Decision? Comun(List<Fila> l, Grupo g)
    {
        if (l[0].Elegida is { } e && l.All(f => f.Elegida == e)) return e;
        return Decisiones.De(g).Where(d => d != Decision.Reciente).Select(d => (Decision?)d).FirstOrDefault(d => l.All(f => (int?)Decisiones.AccionDe(f.Linea, d!.Value) == f.Accion));
    }

    void Decidir(List<Fila> l, Decision d)
    {
        var antes = new List<Action>();
        int cambiados = 0, no = 0;
        foreach (var f in l)
        {
            if (Decisiones.EnBloque(f.Linea, d, PuedeTraer, PuedeLlevar) is not { } a) { if (d == Decision.Propagar && Decisiones.CambioDespues(f.Linea)) cambiados++; else no++; continue; }
            antes.Add(f.Recordar());
            f.Decidir(d, a);
        }
        if (antes.Count > 0) deshacer.Push(antes);
        string N(int n) => n == 1 ? "1 sigue como estaba" : $"{n:N0} siguen como estaban";
        AvisoBloque.Text = string.Join(" ", new[]
        {
            cambiados == 0 ? "" : $"{N(cambiados)}: se borraron en un lado, pero cambiaron después en el otro. Si quieres borrarlos, elígelo en su línea.",
            no == 0 ? "" : d == Decision.Reciente && PuedeTraer && PuedeLlevar ? $"{N(no)}: las dos versiones tienen la misma fecha." : $"{N(no)}: copia.md no permite cambiar ese lado.",
        }.Where(x => x.Length > 0));
        PintarBloque();
        PrepararSync();
    }

    void Deshacer(object s, RoutedEventArgs e)
    {
        if (deshacer.Count == 0) return;
        foreach (var x in deshacer.Pop()) x();
        AvisoBloque.Text = "";
        PintarBloque();
        PrepararSync();
    }

    // Un solo menú para todas las filas: un desplegable por fila gasta más memoria.
    ContextMenu? menu;
    void ElegirAccion(object s, RoutedEventArgs e)
    {
        var boton = (Button)s;
        var f = (Fila)boton.DataContext;
        menu ??= new ContextMenu();
        menu.Items.Clear();
        foreach (var d in Decisiones.De(Decisiones.GrupoDe(f.Linea)!.Value))
        {
            var a = Decisiones.AccionDe(f.Linea, d);
            // Lo que copia.md no permite tampoco se puede elegir línea a línea.
            var m = new MenuItem { Header = Decisiones.Texto(d), IsEnabled = a switch { null => false, Accion.Subir => PuedeLlevar, Accion.Bajar => PuedeTraer, Accion.ConservarAmbos => PuedeLlevar && PuedeTraer, _ => true } };
            m.Click += (_, _) => { deshacer.Push([f.Recordar()]); f.Decidir(d, a!.Value); AvisoBloque.Text = ""; PintarBloque(); PrepararSync(); };
            menu.Items.Add(m);
        }
        menu.PlacementTarget = boton;
        menu.IsOpen = true;
    }

    // Autoprueba: --bloque <carpeta de resultados>
    async Task ProbarBloque(string salida)
    {
        Directory.CreateDirectory(salida);
        var log = new List<string>();
        try
        {
            MostrarFilas(Fila.Ejemplos(200));
            CajaRec.Visibility = Visibility.Visible;
            TextoRec.Text = "Hay 20 archivos cambiados en los dos lados: revísalos antes de copiar.";
            NavDiff.IsEnabled = true; NavDiff.IsChecked = true;
            int Con(Accion a, params Caso[] c) => filas.Count(f => c.Contains(f.Caso) && f.Accion == (int)a);
            void Pulsa(Decision d) => PanelBloque.Children.OfType<DockPanel>().SelectMany(x => x.Children.OfType<WrapPanel>()).SelectMany(x => x.Children.OfType<Button>()).First(b => (((Grupo, Decision))b.Tag).Item2 == d).RaiseEvent(new(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            void Si(string n, bool v) => log.Add((v ? "BIEN " : "FALLO ") + n);
            await Task.Delay(300); Foto(Path.Combine(salida, "1-todo.png"));
            Pulsa(Decision.Propagar); Si("todos los borrados se propagan", Con(Accion.Subir, Caso.BorradoAqui) == 20 && filas.Count(f => f.Linea.EsBorrado) == 20);
            Si("los conflictos no cambian", Con(Accion.ConservarAmbos, Caso.Conflicto) == 20);
            Deshacer(this, new()); Si("deshacer", Con(Accion.NoTocar, Caso.BorradoAqui) == 20 && filas.All(f => !f.Cambiada) && !BotonDeshacer.IsEnabled);
            TextoFiltro.Text = "src/modulo00"; Si("filtro por carpeta", visibles.Count == 10);
            Pulsa(Decision.Recuperar); Si("solo lo que se ve", Con(Accion.Bajar, Caso.BorradoAqui) == 1 && filas.First(f => f.Caso == Caso.BorradoAqui).Texto == "←  Recuperar");
            await Task.Delay(200); Foto(Path.Combine(salida, "2-carpeta.png"));
            TextoFiltro.Text = ""; var con = ((Filtro[])Filtros.ItemsSource).First(f => f.Texto.StartsWith("Conflicto")); Aplicar(con);
            visibles[0].Marcada = true; MarcarRango(visibles[0], visibles[4], true); PintarBloque(); Si("rango marcado", CuentaFilas.Text == "5 marcadas de 20 líneas" && MarcaTodas.IsChecked == null);
            Pulsa(Decision.Reciente); Si("el más reciente, solo en las marcadas", Con(Accion.Subir, Caso.Conflicto) == 5 && Con(Accion.ConservarAmbos, Caso.Conflicto) == 15 && visibles.Count(f => f.Linea.AMano) == 5);
            await Task.Delay(200); Foto(Path.Combine(salida, "3-marcadas.png"));
            MarcarTodas(this, new()); Si("marcar todas", visibles.All(f => f.Marcada)); MarcarTodas(this, new()); Si("quitar todas", visibles.All(f => !f.Marcada));
            Aplicar(((Filtro[])Filtros.ItemsSource)[0]); CambiarTema(this, new()); await Task.Delay(300); Foto(Path.Combine(salida, "4-claro.png"));
            (Width, Height) = (MinWidth, MinHeight); await Task.Delay(300); Foto(Path.Combine(salida, "5-minima.png"));
            Si($"caben líneas en la ventana mínima ({Lista.ActualHeight:0})", Lista.ActualHeight >= 92);
            foreach (var t in Ajustes.Temas) { PonerTema(t); await Task.Delay(200); Si("tema " + t, ajustes.Tema == t && Application.Current.ThemeMode == (t == "claro" ? ThemeMode.Light : t == "oscuro" ? ThemeMode.Dark : ThemeMode.System)); }
        }
        catch (Exception ex) { log.Add("FALLO " + ex); }
        File.WriteAllLines(Path.Combine(salida, "resultado.txt"), log);
        Close();
    }
}
