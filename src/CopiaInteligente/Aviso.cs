using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace CopiaInteligente;

// Lo que se pregunta o se cuenta. Sin «Cancelar» es solo informativo. Con Peligro, Intro no acepta.
public record Mensaje(string Titulo, string Texto, Tono Tono, string Icono, string Aceptar = "Entendido", string? Cancelar = null, string? Detalle = null, bool Peligro = false, string? Otra = null);
public enum Eleccion { Nada, Aceptar, Otra }

// Todos los textos juntos, para revisarlos de una vez (--dialogos).
public static class Mensajes
{
    const string Pregunta = "\uE9CE", Ojo = "\uE7BA", Info = "\uE946", Papelera = "\uE74D", Candado = "\uE72E", Carpeta = "\uE8F4", Reloj = "\uE81C", Nube = "\uE753", Escudo = "\uEA18", Bien = "\uE73E";
    static string N(int n, string uno, string varios) => n == 1 ? $"1 {uno}" : $"{n:N0} {varios}";
    public static string Archivos(int n) => N(n, "archivo", "archivos");

    public static Mensaje Nota(string titulo, string texto, string? detalle = null) => new(titulo, texto, Tono.Azul, Info, Detalle: detalle);
    public static Mensaje Problema(string titulo, string texto, string? detalle = null) => new(titulo, texto, Tono.Ambar, Ojo, Detalle: detalle);
    public static Mensaje Protege() => new("Qué protege siempre", "• Antes de sustituir se guarda la versión anterior, 7 días.\n• En un conflicto se conservan ambos, salvo que copia.md diga otra cosa.\n• Un borrado no se propaga si no lo pides.", Tono.Verde, Escudo);
    public static Mensaje Quitar(string nombre) => new($"¿Quitar «{nombre}» de la lista?", "No se borra ningún archivo, ni aquí ni en el destino. Puedes volver a añadirlo cuando quieras.", Tono.Azul, Pregunta, "Quitar", "Cancelar");
    public static Mensaje QuitarProg(string nombre, string cuando) => new("¿Quitar esta copia programada?", $"{nombre}: {cuando.ToLowerInvariant()}.\n\nNo se borra ningún archivo ni ninguna copia ya hecha.", Tono.Azul, Pregunta, "Quitar", "Cancelar");
    public static Mensaje SinGuardar(string aceptar) => new("Tienes opciones sin guardar", "Has cambiado las opciones y no las has guardado en copia.md.", Tono.Ambar, Ojo, aceptar, "Volver", Peligro: true);
    public static Mensaje Compartida(List<string> otros) => new("¿Cambiarla también en los demás?", $"Esta conexión también {(otros.Count == 1 ? "la usa otro proyecto" : $"la usan otros {otros.Count:N0} proyectos")}.", Tono.Azul, Pregunta, "Solo en este proyecto", "Cancelar", string.Join("\n", otros), Otra: "En todos");
    public static Mensaje OtraVez(int n) => new("¿Volver a comparar?", $"Has cambiado a mano la acción de {Archivos(n)}. Al comparar otra vez se pierde esa elección. No se copia nada.", Tono.Azul, Pregunta, "Volver a comparar", "Cancelar");
    public static Mensaje Borrar(List<string> alli, List<string> aqui) => new($"¿Borrar {Archivos(alli.Count + aqui.Count)}?", "Lo has elegido en la lista de diferencias. Antes de borrar se guarda una copia durante 7 días.", Tono.Rojo, Papelera, "Borrar y continuar", "Cancelar", Partes(("Se borran en el remoto", alli), ("Se borran en este equipo", aqui)), true);
    public static Mensaje Sustituir(List<string> alli, List<string> aqui) => new("¿Quedarse con una sola versión?", $"{(alli.Count + aqui.Count == 1 ? "Un archivo ha" : $"{alli.Count + aqui.Count:N0} archivos han")} cambiado en los dos lados y has elegido qué versión queda. La otra se guarda 7 días.", Tono.Ambar, Reloj, "Sustituir y continuar", "Cancelar", Partes(("Queda el de este equipo", alli), ("Queda el del remoto", aqui)), true);
    public static Mensaje HayNueva(Version actual, Version n, string mejoras, long bytes) => new($"Hay una versión nueva: {n}", $"Tienes la {actual}. Se descargan {bytes / 1048576.0:0} MB. Tus proyectos y ajustes no cambian.", Tono.Verde, Info, "Actualizar ahora", "Ahora no", mejoras.Length == 0 ? null : mejoras, Otra: "Al cerrar");
    public static Mensaje Actualizado(Version v, string mejoras) => new($"Actualizado a la {v}", "Esto es lo nuevo:", Tono.Verde, Bien, Detalle: mejoras.Length == 0 ? "Sin detalles." : mejoras);
    public static Mensaje Descargando() => new("Se está descargando la actualización", "Si cierras ahora no se instala. Te la volverá a ofrecer la próxima vez.", Tono.Ambar, Ojo, "Cerrar sin actualizar", "Esperar", Peligro: true);
    public static Mensaje Pisados(List<string> rutas, bool traer) => new(traer ? "¿Quedarse con lo del destino?" : "¿Quedarse con lo de este equipo?",
        $"{(rutas.Count == 1 ? "Un archivo ha" : $"{rutas.Count:N0} archivos han")} cambiado en los dos lados. Se quedará la versión {(traer ? "del destino" : "de este equipo")}; la otra se guarda 7 días.", traer ? Tono.Morado : Tono.Azul, Reloj, traer ? "Traer" : "Llevar", "Cancelar", Lista(rutas), true);
    public static Mensaje Reserva(string dueno) => new($"Reservado para {dueno}", "Ese equipo ha pedido en copia.md que nadie más cambie el destino. Si sigues, puedes pisar su trabajo.", Tono.Ambar, Candado, "Copiar de todos modos", "Cancelar", Peligro: true);
    public static Mensaje Bloqueo(string que) => new("El proyecto está bloqueado", que + "\n\nQuita el bloqueo solo si sabes que ese equipo no está copiando ahora.", Tono.Ambar, Candado, "Quitar el bloqueo y seguir", "Cancelar", Peligro: true);
    public static Mensaje Huella(string servidor, string huella) => new("Servidor nuevo", $"Es la primera vez que te conectas a {servidor}. Comprueba su huella con quien lo administra.", Tono.Azul, Escudo, "Confiar y conectar", "Cancelar", "Huella del servidor\n" + huella, true);
    public static Mensaje HuellaCambiada(string servidor, string? vieja, string nueva) => new("La huella del servidor ha cambiado", $"{servidor} no se identifica como antes. Puede que lo hayan reinstalado o que otro equipo se haga pasar por él. Acéptala solo si quien lo administra te la confirma.", Tono.Rojo, Escudo, "Aceptar la huella nueva", "Cancelar", $"Guardada\n{vieja}\n\nRecibida\n{nueva}", true);
    public static Mensaje CrearCarpeta(string ruta) => new("La carpeta no existe", "¿Crearla y prepararla para guardar tus proyectos? Comprueba antes que la ruta está bien escrita.", Tono.Azul, Carpeta, "Crear la carpeta", "Cancelar", ruta);
    public static Mensaje SinLeer(int n, bool nube) => new(nube ? "OneDrive no está en marcha" : "Hay archivos que no se pueden leer",
        nube ? $"{Archivos(n)} de este proyecto solo están en la nube y no se han podido comparar. Si copias ahora se quedarán sin copiar, y otros pueden fallar. Lo mejor es abrir OneDrive y volver a comparar."
            : $"{Archivos(n)} no se han podido comparar y se quedarán sin copiar.", Tono.Ambar, Nube, "Copiar el resto", "Volver", Peligro: true);
    public static Mensaje Restaurar(int n, int sustituye, DateTime cuando) => new($"¿Restaurar {Archivos(n)}?", $"Volverán a este equipo como estaban antes del {cuando:dd/MM/yyyy} a las {cuando:HH:mm}."
        + (sustituye > 0 ? $" {(sustituye == 1 ? "Uno sustituye" : $"{sustituye:N0} sustituyen")} a lo que hay ahora, que se guarda 7 días para poder deshacerlo." : "") + " El destino no cambia hasta que copies.", Tono.Verde, Reloj, "Restaurar", "Cancelar");
    public static Mensaje Restaurado(int n) => new($"{(n == 1 ? "1 archivo restaurado" : $"{n:N0} archivos restaurados")}", "Están en este equipo. Compara para llevarlos también al destino.", Tono.Verde, Bien, "Comparar ahora", "Más tarde");

    static string Partes(params (string Titulo, List<string> Rutas)[] l) => string.Join("\n\n", l.Where(x => x.Rutas.Count > 0).Select(x => $"{x.Titulo}: {x.Rutas.Count:N0}\n{Lista(x.Rutas)}"));
    static string Lista(List<string> l) => string.Join("\n", l.Take(200)) + (l.Count > 200 ? $"\n… y {l.Count - 200:N0} más" : "");
    // Junta los errores con el mismo motivo.
    public static string Errores(List<string> errores) => string.Join("\n\n", errores.Select(e => { int i = e.IndexOf(": ", StringComparison.Ordinal); return i < 0 ? (Ruta: "", Motivo: e) : (Ruta: e[..i], Motivo: e[(i + 2)..]); })
        .GroupBy(x => x.Motivo).Select(g => $"{char.ToUpper(g.Key[0])}{g.Key[1..]} ({g.Count():N0})\n" + string.Join("\n", g.Take(200).Select(x => "   " + x.Ruta))));
}

// Ventana de aviso con el mismo aspecto que el resto del programa.
public class Aviso : Window
{
    public FrameworkElement Cuerpo { get; }
    Eleccion Eleccion = Eleccion.Aceptar;

    public Aviso(Mensaje m)
    {
        Preparar(this, "Copia inteligente", 520);
        var todo = new StackPanel { Margin = new(22) };
        todo.Children.Add(Cabecera(m.Icono, m.Titulo, m.Texto, m.Tono));
        if (m.Detalle != null)
        {
            var texto = new TextBox { Text = m.Detalle, IsReadOnly = true, BorderThickness = new(0), Background = Brushes.Transparent, TextWrapping = TextWrapping.Wrap, FontSize = 12, MaxHeight = 190, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new(0) };
            AutomationProperties.SetName(texto, "Detalle");
            var caja = new Border { CornerRadius = new(6), BorderThickness = new(1.5), Padding = new(12, 8, 6, 8), Margin = new(0, 16, 0, 0), Background = Tono.Neutro.Fondo, BorderBrush = Tono.Neutro.Marco, Child = texto };
            todo.Children.Add(caja);
        }
        var si = Boton(m.Aceptar, m.Tono, true);
        si.IsDefault = !m.Peligro;
        si.Click += (_, _) => DialogResult = true;
        var no = m.Cancelar == null ? null : Boton(m.Cancelar, null, false);
        if (no != null) no.IsCancel = true; else si.IsCancel = true;
        var otra = m.Otra == null ? null : Boton(m.Otra, null, false);
        if (otra != null) otra.Click += (_, _) => { Eleccion = Eleccion.Otra; DialogResult = true; };
        todo.Children.Add(Botones(no, otra, si));
        Content = Cuerpo = Fondo(todo);
        Loaded += (_, _) => (m.Peligro && no != null ? no : si).Focus();
    }

    // Atenúa la ventana de detrás mientras se decide.
    public static bool Abrir(Window dueno, Mensaje m) => Elegir(dueno, m) != Eleccion.Nada;
    public static Eleccion Elegir(Window dueno, Mensaje m)
    {
        var fondo = dueno.Content as UIElement;
        if (fondo != null) fondo.Opacity = 0.45;
        try { var v = new Aviso(m) { Owner = dueno }; return v.ShowDialog() == true ? v.Eleccion : Eleccion.Nada; }
        finally { if (fondo != null) fondo.Opacity = 1; }
    }

    public static void Preparar(Window v, string titulo, double ancho)
    {
        (v.Title, v.Width, v.SizeToContent, v.ResizeMode, v.WindowStartupLocation, v.ShowInTaskbar) = (titulo, ancho, SizeToContent.Height, ResizeMode.NoResize, WindowStartupLocation.CenterOwner, false);
    }

    public static Border Fondo(UIElement dentro)
    {
        var b = new Border { Child = dentro };
        b.SetResourceReference(Border.BackgroundProperty, "SolidBackgroundFillColorBaseBrush");
        return b;
    }

    public static FrameworkElement Cabecera(string icono, string titulo, string texto, Tono tono)
    {
        var glifo = new TextBlock { Text = icono, FontFamily = new("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 22, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var caja = new Border { Width = 48, Height = 48, CornerRadius = new(8), BorderThickness = new(1.5), Background = tono.Fondo, BorderBrush = tono.Marco, Child = glifo, VerticalAlignment = VerticalAlignment.Top, Margin = new(0, 2, 16, 0) };
        var textos = new StackPanel();
        textos.Children.Add(new TextBlock { Text = titulo, FontSize = 18, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        textos.Children.Add(new TextBlock { Text = texto, TextWrapping = TextWrapping.Wrap, Margin = new(0, 6, 0, 0), LineHeight = 20 });
        var fila = new DockPanel();
        DockPanel.SetDock(caja, Dock.Left);
        fila.Children.Add(caja);
        fila.Children.Add(textos);
        return fila;
    }

    public static Button Boton(string texto, Tono? tono, bool principal)
    {
        var b = new Button { Content = texto, MinWidth = 96, Margin = new(8, 0, 0, 0) };
        // Lo que puede hacer daño no lleva el azul de «siguiente»: lleva el color del aviso.
        if (principal && tono != null && (tono == Tono.Rojo || tono == Tono.Ambar)) (b.Background, b.BorderBrush) = (tono.Fondo, tono.Marco);
        else if (principal) { b.SetResourceReference(BackgroundProperty, "AccentFillColorDefaultBrush"); b.SetResourceReference(ForegroundProperty, "TextOnAccentFillColorPrimaryBrush"); }
        return b;
    }

    public static StackPanel Botones(params Button?[] botones)
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new(0, 20, 0, 0) };
        foreach (var b in botones) if (b != null) p.Children.Add(b);
        return p;
    }
}

// Pide la contraseña de un servidor SFTP.
public class ClaveWindow : Window
{
    readonly PasswordBox caja = new() { Margin = new(64, 14, 0, 10) };
    readonly CheckBox recordar = new() { Content = "Guardarla cifrada para tu usuario de Windows", Margin = new(64, 0, 0, 0) };
    public FrameworkElement Cuerpo { get; }

    public ClaveWindow(DestinoCfg d, bool fallo)
    {
        Aviso.Preparar(this, "Copia inteligente", 520);
        var si = Aviso.Boton("Conectar", null, true);
        si.IsDefault = true;
        si.IsEnabled = false;
        caja.PasswordChanged += (_, _) => si.IsEnabled = caja.Password.Length > 0;
        si.Click += (_, _) => DialogResult = true;
        var no = Aviso.Boton("Cancelar", null, false);
        no.IsCancel = true;
        AutomationProperties.SetName(caja, "Contraseña");
        var todo = new StackPanel { Margin = new(22) };
        todo.Children.Add(Aviso.Cabecera("\uE8D7", fallo ? "La contraseña no vale" : "Contraseña de SFTP", (fallo ? "El servidor no la ha aceptado. Escríbela otra vez.\n" : "") + $"{d.Usuario} en {d.Servidor}:{d.Puerto}", fallo ? Tono.Ambar : Tono.Azul));
        todo.Children.Add(caja);
        todo.Children.Add(recordar);
        todo.Children.Add(Aviso.Botones(no, si));
        Content = Cuerpo = Aviso.Fondo(todo);
        Loaded += (_, _) => caja.Focus();
    }

    public static (string, bool)? Pedir(Window dueno, DestinoCfg d, bool fallo)
    {
        var v = new ClaveWindow(d, fallo) { Owner = dueno };
        return v.ShowDialog() == true ? (v.caja.Password, v.recordar.IsChecked == true) : null;
    }
}
