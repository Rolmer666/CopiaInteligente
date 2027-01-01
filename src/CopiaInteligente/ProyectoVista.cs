using System.ComponentModel;
using System.Windows;

namespace CopiaInteligente;

public record Marca(string Texto, Tono Tono);
public record CajaNumero(int Numero, string Texto, Tono Tono, double Fuerza)
{
    public static CajaNumero De(int n, string texto, Tono tono) => new(n, texto, n == 0 ? Tono.Neutro : tono, n == 0 ? 0.45 : 1);
}
// Verde, el que se usa primero; ámbar, el de reserva.
public record DestinoFila(int Numero, string Texto, Tono Tono, bool Definido) { public static Tono De(int prioridad) => prioridad == 1 ? Tono.Verde : Tono.Ambar; }

// Un proyecto en la lista, con lo último que se sabe de él.
public class ProyectoVista(ProyectoCfg p, Resumen? r, bool libre) : INotifyPropertyChanged
{
    string titulo = "", marcha = "";
    double parte;
    bool abierto, reciente;
    DatosFicha? ficha;
    static Visibility Ver(bool si) => si ? Visibility.Visible : Visibility.Collapsed;
    static string N(int n, string uno, string varios) => n == 1 ? "1 " + uno : $"{n:N0} {varios}";

    public ProyectoCfg Cfg => p;
    public string Nombre => p.Nombre;
    public string Ruta => p.Ruta;
    public Resumen? Resumen { get => r; set { r = value; Avisar(); } }
    public bool Libre { get => libre; set { libre = value; Avisar(); } }
    public bool Abierto { get => abierto; set { abierto = value; Avisar(); } }
    public bool Reciente { get => reciente; set { reciente = value; Avisar(); } }
    public DatosFicha? Ficha { get => ficha; set { if (ficha == value) return; ficha = value; Avisar(); } }

    // ---------- Qué es ----------
    bool leida;
    // Falso hasta leer su copia.md: así una carpeta normal no aparece un instante como proyecto.
    public bool Leida { get => leida; set { if (leida == value) return; leida = value; Avisar(); } }
    public bool EsCarpeta => ficha?.Carpeta == true;
    public Visibility VerClase => leida ? Visibility.Visible : Visibility.Hidden;
    public string Clase => EsCarpeta ? "Carpeta normal" : "Proyecto";
    public string ClaseIcono => EsCarpeta ? "\uE8B7" : "\uE943";
    public Tono ClaseTono => TonoClase(EsCarpeta);
    public static Tono TonoClase(bool carpeta) => carpeta ? Tono.Morado : Tono.Azul;

    // ---------- Cómo está ----------
    public string Marcha => marcha;
    public string MarchaTitulo => titulo;
    public double Parte => parte;
    public Visibility VerParte => parte > 0 ? Visibility.Visible : Visibility.Hidden;
    public void Avanzar(string que, string texto, double cuanto) { (titulo, marcha, parte) = (que, texto, cuanto); Avisar(); }
    public bool EnMarcha => titulo.Length > 0;
    bool ConNumeros => r is { Situacion: Situacion.Conflictos or Situacion.Cambios } && r.Aqui + r.Destino + r.Conflictos > 0;
    public Visibility VerMarcha => Ver(EnMarcha);
    public Visibility VerNumeros => Ver(!EnMarcha && ConNumeros);
    public Visibility VerCaja => Ver(!EnMarcha && !ConNumeros);
    public List<CajaNumero> Numeros => [CajaNumero.De(r?.Aqui ?? 0, "por llevar →", Tono.Azul), CajaNumero.De(r?.Conflictos ?? 0, r?.Conflictos == 1 ? "conflicto" : "conflictos", Tono.Rojo), CajaNumero.De(r?.Destino ?? 0, "← por traer", Tono.Morado)];
    (string titulo, string texto, Tono tono) Caja => !p.Listo ? ("Falta el destino", "No se copia hasta que elijas uno", Tono.Ambar) : r == null ? ("Sin comparar", "Compara para saber si hay cambios", Tono.Neutro)
        : (r.Titulo, r.Situacion switch { Situacion.AlDia => "Los dos lados son iguales", Situacion.SinConexion => r.Motivo ?? "El destino no responde", _ => r.Texto }, TonoDe(r.Situacion));
    public string CajaTitulo => Caja.titulo;
    public string CajaTexto => Caja.texto;
    public Tono CajaTono => Caja.tono;
    public static Tono TonoDe(Situacion? s) => s switch { Situacion.Conflictos => Tono.Rojo, Situacion.Cambios => Tono.Azul, Situacion.SinConexion or Situacion.SinDestinos => Tono.Ambar, Situacion.AlDia => Tono.Verde, _ => Tono.Neutro };
    public string Texto => r?.Texto ?? "";
    public string Boton => !p.Listo ? "Destinos…" : r?.Situacion switch { Situacion.Conflictos or Situacion.Cambios => "Revisar", Situacion.SinConexion => "Reintentar", Situacion.AlDia => "Abrir", _ => "Comparar" };

    public List<Marca> Marcas
    {
        get
        {
            var l = new List<Marca>();
            if (ficha?.Tipo is { Length: > 0 } t) l.Add(new(char.ToUpper(t[0]) + t[1..], Tono.Neutro));
            if (ficha?.Reserva is { } q) l.Add(new(EsEste(q) ? "Reservado para este equipo" : "Reservado para " + q, EsEste(q) ? Tono.Verde : Tono.Ambar));
            if (ficha?.PorContenido == true) l.Add(new("Compara el contenido", Tono.Neutro));
            if (r?.Borrados > 0) l.Add(new(N(r.Borrados, "borrado por decidir", "borrados por decidir"), Tono.Ambar));
            if (r?.SinLeer > 0) l.Add(new(N(r.SinLeer, "archivo sin leer", "archivos sin leer"), Tono.Ambar));
            if (reciente) l.Add(new("Copiado ahora", Tono.Verde));
            return l;
        }
    }
    static bool EsEste(string equipo) => equipo.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase);

    // ---------- Última copia y destinos ----------
    public string Cuando => ficha?.Cuando is { } d ? DatosFicha.Dia(d) : p.Ultima.Length > 0 ? p.Ultima : "Ninguna";
    public string Que => ficha?.Que ?? "";
    public Visibility VerQue => Ver(Que.Length > 0);
    public List<DestinoFila> Destinos => [.. p.Destinos.Select((d, i) => new DestinoFila(i + 1, $"{d.Sigla} · {d.Texto}", DestinoFila.De(i + 1), d.Definido)).Where(x => x.Definido)];
    public List<DestinoFila> Primero => [.. Destinos.Take(1)];

    // ---------- Más ----------
    public string BotonMas => abierto ? "Menos ▴" : "Más ▾";
    public Visibility VerMas => Ver(abierto);
    public string Detalle
    {
        get
        {
            var l = new List<string>();
            if (r == null || r.Situacion == Situacion.SinConexion) l.Add("Sin comparar");
            else if (r.Situacion != Situacion.SinDestinos)
            {
                l.Add(N(r.Archivos, "archivo", "archivos"));
                l.Add(r.Bytes > 0 ? $"{TodosWindow.Mb(r.Bytes)} por copiar" : "Nada que copiar sin revisar");
                if (r.Borrados > 0) l.Add($"{N(r.Borrados, "borrado", "borrados")} sin propagar");
            }
            if (!EsCarpeta || ficha?.Reserva != null) l.Add(ficha?.Reserva == null ? "Sin reserva" : "Reservado para " + ficha.Reserva);
            if (ficha?.Sentido is Motor.Sentido.Traer) l.Add("Solo se trae");
            if (ficha?.Sentido is Motor.Sentido.Llevar) l.Add("Solo se lleva");
            return string.Join("\n", l);
        }
    }
    public string DetalleCopia => ficha?.Cuando == null ? Cuando : $"{Cuando} · {Que}\nDesde {(EsEste(ficha.Equipo) ? "este equipo" : ficha.Equipo)}\nLo sustituido se puede recuperar durante 7 días";

    void Avisar() => PropertyChanged?.Invoke(this, new(null));
    public event PropertyChangedEventHandler? PropertyChanged;
}
