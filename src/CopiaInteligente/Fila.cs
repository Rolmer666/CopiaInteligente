using System.ComponentModel;
using System.Windows.Media;
using CopiaInteligente.Motor;

namespace CopiaInteligente;

// Relleno semitransparente (sirve en claro y oscuro) y marco del mismo color, más oscuro.
public record Tono(Brush Fondo, Brush Marco)
{
    static SolidColorBrush Pincel(byte a, byte r, byte g, byte b) { var p = new SolidColorBrush(Color.FromArgb(a, r, g, b)); p.Freeze(); return p; }
    static Tono De(byte a, byte r, byte g, byte b) => new(Pincel(a, r, g, b), Pincel(255, (byte)(r * 0.6), (byte)(g * 0.6), (byte)(b * 0.6)));
    public static readonly Tono Verde = De(52, 46, 158, 79), Azul = De(52, 40, 130, 230), Morado = De(52, 160, 85, 225),
        Rojo = De(52, 229, 72, 77), Ambar = De(52, 215, 140, 20), Neutro = De(24, 128, 128, 128);
}

// Las etiquetas de la búsqueda son comunes con la línea de comandos y solo traen el nombre del color.
public class TonoDeNombre(bool marco) : System.Windows.Data.IValueConverter
{
    public static readonly TonoDeNombre Fondo = new(false), Marco = new(true);
    public static Tono De(string? color) => color switch { "Verde" => Tono.Verde, "Azul" => Tono.Azul, "Morado" => Tono.Morado, "Rojo" => Tono.Rojo, "Ambar" => Tono.Ambar, _ => Tono.Neutro };
    public object Convert(object v, Type t, object p, System.Globalization.CultureInfo c)
    {
        var tono = De(v as string);
        return marco ? tono.Marco : tono.Fondo;
    }
    public object ConvertBack(object v, Type t, object p, System.Globalization.CultureInfo c) => throw new NotSupportedException();
}

public record Filtro(string Texto, Tono Tono, Func<Fila, bool> Pasa, bool Activo = false);

public class Fila : INotifyPropertyChanged
{
    static readonly string[] Opciones = ["Llevar  →", "←  Traer", "Conservar ambos", "No tocar"];

    public required string Archivo { get; init; }
    public required Caso Caso { get; init; }
    public string Aqui { get; init; } = "";
    public string Remoto { get; init; } = "";
    bool marcada;
    public bool Marcada { get => marcada; set { if (marcada == value) return; marcada = value; PropertyChanged?.Invoke(this, new(nameof(Marcada))); } }
    int accion;
    int? inicial;
    public bool Cambiada => inicial != null && inicial != accion;   // a mano
    Linea? linea;
    public int Accion { get => accion; set { if (linea != null) inicial ??= accion; accion = value; if (linea != null) linea.Accion = (Accion)value; PropertyChanged?.Invoke(this, new(nameof(Texto))); } }

    public Linea Linea => linea!;
    // Lo último que se eligió, para enseñarlo marcado: el lado y «el más reciente» pueden dar la misma acción.
    public Decision? Elegida { get; private set; }
    public void Decidir(Decision d, Accion a)
    {
        Accion = (int)a;
        (Elegida, linea!.AMano) = (d, true);
        if (Caso == Caso.Conflicto) linea.Nota = null;   // explicaba la propuesta
        Avisar();
    }
    public Action Recordar()
    {
        var (a, i, e, n, m) = (accion, inicial, Elegida, linea!.Nota, linea.AMano);
        return () => { Accion = a; (inicial, Elegida, linea.Nota, linea.AMano) = (i, e, n, m); Avisar(); };
    }
    void Avisar() { PropertyChanged?.Invoke(this, new(nameof(Texto))); PropertyChanged?.Invoke(this, new(nameof(Ayuda))); }

    public bool Editable => Caso is not (Caso.Igual or Caso.Ilegible);
    public string Ayuda => linea?.Nota ?? "Pulsa para cambiar la acción";
    static string Datos(Entrada e) => $"{e.FechaUtc.ToLocalTime():dd/MM HH:mm} · {(e.Tamano + 1023) / 1024:N0} KB";
    public static Fila De(Linea l) => new()
    {
        Archivo = l.Ruta.Replace('/', '\\'), Caso = l.Caso, accion = (int)l.Accion, linea = l,
        Aqui = l.Local != null ? Datos(l.Local) : l.Caso == Caso.BorradoAqui ? "Se borró en este equipo" : "No existe",
        Remoto = l.Remoto != null ? Datos(l.Remoto) : l.Caso == Caso.BorradoRemoto ? "Se borró en remoto" : "No existe",
    };
    public string Texto => Caso == Caso.Igual ? "Nada que hacer" : linea?.EsBorrado == true ? (accion == 0 ? "Borrar en remoto" : "Borrar aquí") : Caso == Caso.BorradoAqui && accion == 1 ? "←  Recuperar" : Caso == Caso.BorradoRemoto && accion == 0 ? "Recuperar  →" : Opciones[accion] + (linea?.Nota == null ? "" : " *");
    public string NombreAqui => Caso is Caso.SoloRemoto or Caso.BorradoAqui ? "—" : Archivo;
    public string NombreRemoto => Caso is Caso.SoloAqui or Caso.BorradoRemoto ? "—" : Archivo;
    public string Situacion => Caso switch
    {
        Caso.Igual => "=  Igual",
        Caso.NuevoAqui when linea?.Oculto == true => "Cambió aquí",
        Caso.NuevoRemoto when linea?.Oculto == true => "Cambió en remoto",
        Caso.NuevoAqui => "Más reciente aquí",
        Caso.NuevoRemoto => "Más reciente en remoto",
        Caso.Conflicto => "Cambiado en los dos",
        Caso.SoloAqui => "Solo en este equipo",
        Caso.SoloRemoto => "Solo en remoto",
        Caso.BorradoRemoto => "Borrado en remoto",
        Caso.Ilegible => "No se puede leer",
        _ => "Borrado aquí",
    };
    public Tono TonoAqui => Caso is Caso.NuevoRemoto or Caso.SoloRemoto or Caso.BorradoRemoto ? Tono.Neutro : TonoCentro;
    public Tono TonoRemoto => Caso is Caso.NuevoAqui or Caso.SoloAqui or Caso.BorradoAqui ? Tono.Neutro : TonoCentro;
    public Tono TonoCentro => Caso switch
    {
        Caso.Igual => Tono.Verde,
        Caso.NuevoAqui or Caso.SoloAqui => Tono.Azul,
        Caso.NuevoRemoto or Caso.SoloRemoto => Tono.Morado,
        Caso.Conflicto => Tono.Rojo,
        _ => Tono.Ambar,
    };
    public event PropertyChangedEventHandler? PropertyChanged;

    public static List<Fila> Ejemplos(int total)
    {
        Caso[] casos = [Caso.Igual, Caso.NuevoAqui, Caso.Igual, Caso.NuevoRemoto, Caso.Conflicto, Caso.Igual, Caso.SoloAqui, Caso.SoloRemoto, Caso.BorradoAqui, Caso.Igual];
        var filas = new List<Fila>(total);
        for (int i = 0; i < total; i++)
        {
            var c = casos[i % casos.Length];
            DateTime vieja = new DateTime(2026, 12, 30, i % 24, i % 60, 0).ToUniversalTime(), nueva = vieja.AddDays(1);
            string ruta = $"src/modulo{i % 200:000}/archivo{i:00000}.cs";
            Entrada? E(bool hay, bool cambio) => hay ? new(ruta, (i % 90 + 1) * 1024, cambio ? nueva : vieja) : null;
            var l = new Linea { Ruta = ruta, Caso = c, Local = E(c is not (Caso.SoloRemoto or Caso.BorradoAqui), c is Caso.NuevoAqui or Caso.Conflicto), Remoto = E(c != Caso.SoloAqui, c == Caso.NuevoRemoto) };
            l.Accion = c switch { Caso.NuevoAqui or Caso.SoloAqui => Motor.Accion.Subir, Caso.NuevoRemoto or Caso.SoloRemoto => Motor.Accion.Bajar, Caso.Conflicto => Motor.Accion.ConservarAmbos, _ => Motor.Accion.NoTocar };
            filas.Add(De(l));
        }
        return filas;
    }
}
