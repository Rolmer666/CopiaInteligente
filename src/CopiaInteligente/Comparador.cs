using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using CopiaInteligente.Motor;

namespace CopiaInteligente;

// La comparación, según ocurre: primero cuenta los archivos de cada lado y después cruza las parejas en el centro.
// Si termina antes de poder verse, se alarga hasta 1,5 s como mucho.
public class Comparador : Lienzo
{
    class Pareja { public string Ruta = ""; public Caso Caso; public double Nace, Y; }
    static readonly double[] Minimo = [0.25, 0.25, 0.7];
    const double Reposo = 0.3, AltoFila = 38;
    static readonly (string Texto, Color Color)[] Grupos = [("Igual", Verde), ("Más reciente aquí", Azul), ("Más reciente en remoto", Morado), ("Conflicto", Rojo), ("Borrado", Ambar), ("No se puede leer", Gris)];

    readonly object llave = new();
    readonly List<(string Ruta, Caso Caso)> cruzados = [];
    readonly List<Pareja> parejas = [];
    readonly Stopwatch reloj = new();
    readonly int[] cuentas = new int[Grupos.Length];
    readonly double[] sube = new double[Grupos.Length];
    int aqui, remoto, total, etapaReal, etapa, vistos;
    string mirando = "";
    bool terminado, enganchado;
    double inicioEtapa, finVisto, ultimo, ultimaPareja;
    TaskCompletionSource? fin;

    public string NombreRemoto { get; set; } = "Destino";
    public string Espera { get; set; } = "";   // qué se hace antes de empezar a leer
    public string Estado { get; private set; } = "";
    public event Action? Cambio;

    public void Empezar()
    {
        lock (llave) { cruzados.Clear(); aqui = remoto = total = 0; etapaReal = -1; mirando = ""; terminado = false; }
        parejas.Clear();
        Array.Clear(cuentas);
        Array.Fill(sube, -9);
        (etapa, vistos, finVisto, ultimo, ultimaPareja) = (-1, 0, -1, 0, -9);
        fin = new();
        reloj.Restart();
        if (!enganchado) { enganchado = true; CompositionTarget.Rendering += Fotograma; }
        InvalidateVisual();
    }

    // Desde cualquier hilo.
    public void Avisar(Mirada m)
    {
        lock (llave)
        {
            etapaReal = (int)m.Etapa;
            mirando = m.Ruta;
            if (m.Etapa == Etapa.Aqui) aqui = m.Cuenta;
            else if (m.Etapa == Etapa.Remoto) remoto = m.Cuenta;
            else { total = m.Cuenta; if (m.Caso is { } c) cruzados.Add((m.Ruta, c)); }
        }
    }

    // Acaba cuando se ha visto todo.
    public Task Completar()
    {
        lock (llave) terminado = true;
        if (!SystemParameters.ClientAreaAnimation || !IsVisible) Parar();
        return fin?.Task ?? Task.CompletedTask;
    }

    public void Parar()
    {
        if (enganchado) { enganchado = false; CompositionTarget.Rendering -= Fotograma; }
        fin?.TrySetResult();
    }

    void Fotograma(object? s, EventArgs e)
    {
        double t = reloj.Elapsed.TotalSeconds;
        if (t - ultimo < 1 / 30.0) return;
        ultimo = t;
        lock (llave)
        {
            if (etapa < 0 && etapaReal >= 0) (etapa, inicioEtapa) = (0, t);
            if (etapa is 0 or 1 && (etapaReal > etapa || terminado) && t - inicioEtapa >= Minimo[etapa]) { etapa++; inicioEtapa = t; }
            if (etapa == 2)
            {
                int hasta = (int)(cruzados.Count * Math.Min(1, (t - inicioEtapa) / Minimo[2]));
                int elegida = -1;
                for (; vistos < hasta; vistos++)
                {
                    int g = Grupo(cruzados[vistos].Caso);
                    if (g >= 0) { cuentas[g]++; sube[g] = t; }
                    // No caben todas: se enseña una de cada tanda, mejor si es una diferencia.
                    if (elegida < 0 || cruzados[elegida].Caso == Caso.Igual) elegida = vistos;
                }
                if (elegida >= 0 && t - ultimaPareja > 0.08)
                {
                    parejas.Insert(0, new Pareja { Ruta = cruzados[elegida].Ruta, Caso = cruzados[elegida].Caso, Nace = t });
                    if (parejas.Count > 14) parejas.RemoveAt(14);
                    ultimaPareja = t;
                }
                if (terminado && vistos == cruzados.Count && t - inicioEtapa >= Minimo[2] && finVisto < 0) finVisto = t;
            }
            Estado = etapa switch
            {
                < 0 => Espera,
                0 => "Leyendo los archivos de este equipo…",
                1 => $"Leyendo los archivos de {NombreRemoto}…",
                _ when finVisto >= 0 => $"{total:N0} archivos comparados",
                _ => $"Comparando {vistos:N0} de {total:N0}  ·  {Corto(mirando, 70)}",
            };
        }
        Cambio?.Invoke();
        InvalidateVisual();
        if (finVisto >= 0 && t - finVisto > Reposo) Parar();
    }

    static int Grupo(Caso c) => c switch
    {
        Caso.Igual => 0,
        Caso.NuevoAqui or Caso.SoloAqui => 1,
        Caso.NuevoRemoto or Caso.SoloRemoto => 2,
        Caso.Conflicto => 3,
        Caso.BorradoAqui or Caso.BorradoRemoto => 4,
        _ => 5,
    };

    protected override void OnRender(DrawingContext d)
    {
        double w = ActualWidth, h = ActualHeight, t = reloj.Elapsed.TotalSeconds;
        if (w < 400 || h < 300) return;
        var tinta = Tinta;
        int nAqui, nRemoto, nTotal;
        lock (llave) (nAqui, nRemoto, nTotal) = (aqui, remoto, total);
        double avance = etapa is 0 or 1 ? Math.Min(1, (t - inicioEtapa) / Minimo[etapa]) : 1;
        if (etapa <= 0) nAqui = etapa < 0 ? 0 : (int)(nAqui * avance);
        if (etapa <= 1) nRemoto = etapa < 1 ? 0 : (int)(nRemoto * avance);

        // Los dos lados: late el que se está leyendo.
        const double lado = 150, altoLado = 120;
        double latido = t % 0.5;
        Lado(d, new Rect(0, 12, lado, altoLado), "Este equipo", "\uE7F8", Azul, etapa == 0 ? latido : 9, tinta);
        Lado(d, new Rect(w - lado, 12, lado, altoLado), Corto(NombreRemoto, 20), "\uE968", Morado, etapa is 1 or < 0 ? latido : 9, tinta);
        var a = T($"{nAqui:N0}", tinta, 34, true); var r = T($"{nRemoto:N0}", tinta, 34, true); var u = T("archivos", tinta, 12);
        d.DrawText(a, new Point(lado + 20, 40)); d.DrawText(u, new Point(lado + 21, 84));
        d.DrawText(r, new Point(w - lado - 20 - r.Width, 40)); d.DrawText(u, new Point(w - lado - 20 - u.Width, 84));

        // El centro
        double parte = nTotal == 0 ? (finVisto >= 0 ? 1 : 0) : (double)vistos / nTotal;
        var num = T(etapa < 2 ? "···" : $"{Math.Floor(parte * 100):0}%", tinta, 40, true);
        d.DrawText(num, new Point((w - num.Width) / 2, 36));
        double bx = w / 2 - 130;
        d.DrawRoundedRectangle(P(Gris, 0.3), null, new Rect(bx, 98, 260, 6), 3, 3);
        if (etapa < 2) d.DrawRoundedRectangle(P(etapa == 0 ? Azul : Morado), null, new Rect(bx + 100 * (1 + Math.Sin(t * 5)), 98, 60, 6), 3, 3);
        else if (parte > 0) d.DrawRoundedRectangle(P(Verde), null, new Rect(bx, 98, 260 * parte, 6), 3, 3);

        // Parejas: salen de cada lado, se juntan en el centro y toman el color de su situación.
        double arriba = 156, abajo = h - 96;
        d.PushClip(new RectangleGeometry(new Rect(0, arriba - 4, w, Math.Max(0, abajo - arriba))));
        const double centro = 48;
        double an = (w - centro - 16) / 2;
        for (int i = parejas.Count - 1; i >= 0; i--)
        {
            var p = parejas[i];
            p.Y += (i * AltoFila - p.Y) * 0.35;
            double y = arriba + p.Y;
            if (y > abajo) continue;
            double llega = SystemParameters.ClientAreaAnimation ? Math.Clamp((t - p.Nace) / 0.22, 0, 1) : 1, suave = 1 - Math.Pow(1 - llega, 3);
            double nitidez = suave * Math.Clamp((abajo - y) / 110, 0, 1);
            int g = Grupo(p.Caso);
            var color = g < 0 ? Ambar : Grupos[g].Color;
            bool hayAqui = p.Caso is not (Caso.SoloRemoto or Caso.BorradoAqui), hayRemoto = p.Caso is not (Caso.SoloAqui or Caso.BorradoRemoto);
            Ficha(d, new Rect(-90 * (1 - suave), y, an, AltoFila - 6), hayAqui ? p.Ruta : "—", p.Caso is Caso.NuevoRemoto or Caso.SoloRemoto or Caso.BorradoRemoto ? Gris : color, nitidez, tinta);
            Ficha(d, new Rect(w - an + 90 * (1 - suave), y, an, AltoFila - 6), hayRemoto ? p.Ruta : "—", p.Caso is Caso.NuevoAqui or Caso.SoloAqui or Caso.BorradoAqui ? Gris : color, nitidez, tinta);
            double brillo = Math.Clamp(1 - (t - p.Nace - 0.2) / 0.3, 0, 1);
            var caja = new Rect(an + 8, y, centro, AltoFila - 6);
            d.DrawRoundedRectangle(P(color, nitidez * (0.45 + 0.5 * brillo)), new Pen(P(Oscuro(color), nitidez), 1.5), caja, 6, 6);
            var signo = T(p.Caso switch { Caso.Igual => "=", Caso.NuevoAqui or Caso.SoloAqui => "→", Caso.NuevoRemoto or Caso.SoloRemoto => "←", Caso.Conflicto => "≠", _ => "?" }, tinta, 16, true);
            if (nitidez > 0.4) d.DrawText(signo, new Point(caja.X + (centro - signo.Width) / 2, y + (caja.Height - signo.Height) / 2));
        }
        d.Pop();

        // Reparto y recuento, con los colores de la pantalla de diferencias.
        double x = 0, suma = Math.Max(1, cuentas.Sum());
        d.DrawRoundedRectangle(P(Gris, 0.2), null, new Rect(0, h - 82, w, 10), 5, 5);
        d.PushClip(new RectangleGeometry(new Rect(0, h - 82, w, 10), 5, 5));
        for (int g = 0; g < Grupos.Length; g++) { double trozo = w * parte * cuentas[g] / suma; d.DrawRectangle(P(Grupos[g].Color, 0.8), null, new Rect(x, h - 82, trozo, 10)); x += trozo; }
        d.Pop();
        double cw = (w - 8 * (Grupos.Length - 1)) / Grupos.Length;
        for (int g = 0; g < Grupos.Length; g++)
        {
            double brillo = Math.Clamp(1 - (t - sube[g]) / 0.3, 0, 1);
            var caja = new Rect(g * (cw + 8), h - 60, cw, 58);
            d.DrawRoundedRectangle(P(Grupos[g].Color, 0.2 + 0.2 * brillo), new Pen(P(Oscuro(Grupos[g].Color)), 1.5), caja, 8, 8);
            d.DrawText(T($"{cuentas[g]:N0}", tinta, 20, true), new Point(caja.X + 12, caja.Y + 5));
            d.DrawText(T(Grupos[g].Texto, tinta, 12), new Point(caja.X + 12, caja.Y + 34));
        }
    }

    void Ficha(DrawingContext d, Rect r, string ruta, Color color, double nitidez, Color tinta)
    {
        d.DrawRoundedRectangle(P(color, nitidez * 0.2), new Pen(P(Oscuro(color), nitidez), 1.5), r, 6, 6);
        if (nitidez < 0.3) return;
        var texto = T(Corto(ruta, (int)(r.Width / 7.5)), tinta, 12);
        d.DrawText(texto, new Point(r.X + 12, r.Y + (r.Height - texto.Height) / 2));
    }
}
