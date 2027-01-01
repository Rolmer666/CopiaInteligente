using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using CopiaInteligente.Motor;

namespace CopiaInteligente;

// Fichas que vuelan entre los dos lados y, debajo, un mosaico con todos los archivos del plan.
// Solo se redibuja mientras hay algo en movimiento, a 30 imágenes por segundo como mucho.
public class Escenario : Lienzo
{
    class Ficha { public int Celda; public bool Sube; public Color Color; public string Nombre = "", Carpeta = ""; public double Nace, Fin = -1, Desde, Pos; public int Carril; public bool Fallo; public long Tamano, Lleva; public double Parte => Tamano == 0 ? 0 : Math.Min(1, (double)Lleva / Tamano); }
    enum Paso : byte { Quieta, Pendiente, Volando, Hecha, Fallo }

    readonly ConcurrentQueue<Avance> cola = new();
    readonly Dictionary<Linea, int> indice = [];
    readonly Dictionary<Linea, Ficha> volando = [];
    readonly List<Ficha> fichas = [], ultimas = [];
    readonly Stopwatch reloj = new();
    Color[] colores = [];
    Paso[] pasos = [];
    double[] cuando = [];
    double ultimo, fin = -1, ola = -1, pulsoIzq = -9, pulsoDer = -9;
    long bytesHechos;
    bool enganchado;
    int ilegibles;
    // Lo último que ha pasado por cada carril: la lista no deja huecos ni salta al terminar un archivo.
    readonly Ficha?[] puestos = new Ficha?[Alturas.Length];

    public string NombreRemoto { get; set; } = "Destino";
    public int Hechos { get; private set; }
    public int Total { get; private set; }
    public int Fallos { get; private set; }
    public long BytesFallidos { get; private set; }
    public long BytesTotal { get; private set; }
    public long Bytes => bytesHechos + volando.Values.Sum(f => f.Lleva);
    public event Action? Cambio;


    public void Preparar(IReadOnlyList<Linea> lineas)
    {
        cola.Clear(); indice.Clear(); volando.Clear(); fichas.Clear(); ultimas.Clear();
        int n = lineas.Count;
        colores = new Color[n]; pasos = new Paso[n]; cuando = new double[n];
        for (int i = 0; i < n; i++)
        {
            var x = lineas[i];
            indice[x] = i;
            colores[i] = x.Caso == Caso.Igual ? Verde : x.Accion switch { Accion.Subir => Azul, Accion.Bajar => Morado, Accion.ConservarAmbos => Rojo, _ => x.Caso == Caso.Ilegible ? Ambar : Gris };
            pasos[i] = x.Caso is Caso.Igual or Caso.Ilegible || x.Accion == Accion.NoTocar ? Paso.Quieta : Paso.Pendiente;
            cuando[i] = -9;
        }
        Array.Clear(puestos); ilegibles = lineas.Count(x => x.Caso == Caso.Ilegible); Fallos = 0; BytesFallidos = 0;
        Hechos = 0; Total = pasos.Count(p => p == Paso.Pendiente); bytesHechos = 0; BytesTotal = lineas.Sum(x => x.Tamano); ola = -1; pulsoIzq = pulsoDer = -9;
        InvalidateVisual();
    }

    public void Avisar(Avance a) => cola.Enqueue(a);   // desde cualquier hilo
    public void Empezar() { fin = -1; reloj.Restart(); ultimo = 0; Enganchar(true); }
    public void Terminar(bool bien) { Vaciar(); fin = reloj.Elapsed.TotalSeconds; if (bien) ola = fin; Enganchar(true); }

    void Enganchar(bool si)
    {
        if (si == enganchado) return;
        enganchado = si;
        if (si) CompositionTarget.Rendering += Fotograma; else CompositionTarget.Rendering -= Fotograma;
    }

    void Fotograma(object? s, EventArgs e)
    {
        double t = reloj.Elapsed.TotalSeconds;
        if (t - ultimo < 1 / 30.0) return;
        ultimo = t;
        Vaciar();
        fichas.RemoveAll(f => f.Fin >= 0 && t - f.Fin > 0.35);
        if (fin >= 0 && t - fin > 2.2) { fichas.Clear(); Enganchar(false); }
        InvalidateVisual();
    }

    void Vaciar()
    {
        double t = reloj.Elapsed.TotalSeconds;
        bool cambio = false;
        while (cola.TryDequeue(out var a))
        {
            cambio = true;
            if (!indice.TryGetValue(a.Linea, out int i)) continue;
            bool sube = a.Linea.Sube;
            if (a.Fase == Fase.Avanza) { if (volando.TryGetValue(a.Linea, out var va)) va.Lleva = Math.Max(va.Lleva, a.Bytes); continue; }
            if (a.Fase == Fase.Empieza)
            {
                pasos[i] = Paso.Volando;
                int corte = a.Linea.Ruta.LastIndexOf('/');
                var f = new Ficha
                {
                    Celda = i, Sube = sube, Color = colores[i], Nace = t, Tamano = a.Linea.Tamano, Nombre = a.Linea.Ruta[(corte + 1)..], Carpeta = corte < 0 ? "" : a.Linea.Ruta[..corte],
                    // El carril más libre; a igualdad, arriba lo que sube y abajo lo que baja.
                    Carril = Enumerable.Range(0, Alturas.Length).OrderBy(c => fichas.Count(x => x.Carril == c && x.Fin < 0)).ThenBy(c => fichas.Count(x => x.Carril == c)).ThenBy(c => sube ? c : -c).First(),
                };
                puestos[f.Carril] = f;
                volando[a.Linea] = f;
                fichas.Add(f);
                continue;
            }
            pasos[i] = a.Fase == Fase.Termina ? Paso.Hecha : Paso.Fallo;
            cuando[i] = t;
            Hechos = Math.Max(Hechos, a.Hechos);
            if (a.Fase == Fase.Termina) bytesHechos += a.Linea.Tamano; else { Fallos++; BytesFallidos += a.Linea.Tamano; }
            if (volando.Remove(a.Linea, out var v)) { v.Desde = v.Pos; v.Fin = t; v.Fallo = a.Fase == Fase.Falla; ultimas.Insert(0, v); if (ultimas.Count > Alturas.Length) ultimas.RemoveAt(Alturas.Length); }
            if (sube) pulsoDer = t; else pulsoIzq = t;
        }
        if (cambio) Cambio?.Invoke();
    }

    // Seis carriles que dejan libre el centro para el porcentaje.
    static readonly double[] Alturas = [-104, -78, -52, 52, 78, 104];
    static string Tam(long b) => b >= 1 << 20 ? $"{b / 1048576.0:0.0} MB" : $"{(b + 1023) / 1024:N0} KB";
    public static string Tamano(long b) => Tam(b);

    protected override void OnRender(DrawingContext d)
    {
        double w = ActualWidth, h = ActualHeight, t = reloj.Elapsed.TotalSeconds;
        if (w < 200 || h < 200) return;
        var tinta = Tinta;
        double alto = Math.Min(250, h * 0.55), escala = alto / 250, lado = 150, cy = alto / 2;

        // Los dos lados, con un halo cada vez que llega un archivo.
        Lado(d, new Rect(0, cy - 60, lado, 120), "Este equipo", "\uE7F8", Azul, t - pulsoIzq, tinta);
        Lado(d, new Rect(w - lado, cy - 60, lado, 120), NombreRemoto, "\uE968", Morado, t - pulsoDer, tinta);

        // Carriles
        double x0 = lado + 66, x1 = w - lado - 66;
        Point En(int carr, double p) => new(x0 + (x1 - x0) * p, cy + Alturas[carr] * escala * (0.92 + 0.08 * Math.Sin(Math.PI * Math.Clamp(p, 0, 1))));
        for (int c = 0; c < Alturas.Length; c++)
            for (int k = 0; k <= 30; k++) d.DrawEllipse(P(Gris, 0.3), null, En(c, k / 30.0), 1.2, 1.2);

        // Porcentaje
        double parte = Total == 0 ? 0 : Hechos == Total ? 1 : BytesTotal == 0 ? (double)Hechos / Total : Math.Min(0.99, (double)(Bytes + BytesFallidos) / BytesTotal);
        var num = T($"{parte * 100:0}%", tinta, 44, true);
        var pie = T(Total == 0 ? "Nada que copiar" : $"{Tam(Bytes)} de {Tam(BytesTotal)}", tinta, 13);

        foreach (var f in fichas.OrderByDescending(f => f.Fin >= 0))   // las que llegan, por detrás
        {
            // La posición es lo copiado de verdad, suavizada entre fotogramas. Sin animaciones en Windows, no se mueve.
            if (f.Fin < 0) f.Pos += (0.04 + 0.86 * f.Parte - f.Pos) * 0.25;
            if (!SystemParameters.ClientAreaAnimation) continue;
            double p = f.Fin < 0 ? f.Pos : f.Fallo ? f.Desde : f.Desde + (1 - f.Desde) * Math.Min(1, (t - f.Fin) / 0.3), nitidez = f.Fin < 0 ? 1 : 1 - (t - f.Fin) / 0.3;
            var color = f.Fallo ? Rojo : f.Color;
            var o = En(f.Carril, f.Sube ? p : 1 - p);
            const double an = 126, al = 20;
            for (int k = 5; k >= 1; k--)
            {
                double q = o.X + (f.Sube ? -1 : 1) * (an / 2 + k * 9);
                if (f.Sube ? q > x0 - 50 : q < x1 + 50) d.DrawEllipse(P(color, nitidez * (0.55 - k * 0.09)), null, new Point(q, o.Y), 7 - k, 7 - k);
            }
            var caja = new Rect(o.X - an / 2, o.Y - al / 2, an, al);
            d.DrawRoundedRectangle(P(Oscuro(color), nitidez), new Pen(P(Oscuro(color), nitidez), 1.5), caja, 6, 6);
            d.PushClip(new RectangleGeometry(new Rect(caja.X, caja.Y, an * (f.Fin < 0 ? f.Parte : 1), al), 0, 0));
            d.DrawRoundedRectangle(P(color, nitidez), null, caja, 6, 6);
            d.Pop();
            var nom = T(Corto(f.Nombre, 18), Colors.White, 11, true);
            d.PushOpacity(Math.Clamp(nitidez, 0, 1));
            d.DrawText(nom, new Point(o.X - nom.Width / 2, o.Y - nom.Height / 2));
            d.Pop();
        }
        d.DrawText(num, new Point(w / 2 - num.Width / 2, cy - 42));
        d.DrawText(pie, new Point(w / 2 - pie.Width / 2, cy + 16));

        double panel = Math.Min(390, w * 0.42);
        Mosaico(d, new Rect(0, alto + 14, w - panel - 18, h - alto - 14 - 24), t);
        double lx = 0;
        foreach (var (que, color, hay) in new[] { ("Igual", Verde, colores.Contains(Verde) || ola >= 0), ("Llevar", Azul, colores.Contains(Azul)), ("Traer", Morado, colores.Contains(Morado)), ("Conflicto", Rojo, colores.Contains(Rojo)), ("No se toca", Gris, colores.Contains(Gris)), ("Sin poder leer", Ambar, ilegibles > 0), ($"Con error: {Fallos:N0}", Rojo, Fallos > 0) })
        {
            if (!hay) continue;
            var texto = T(que, tinta, 12);
            d.DrawRoundedRectangle(P(color, 0.75), new Pen(P(Oscuro(color)), 1), new Rect(lx, h - 15, 11, 11), 3, 3);
            if (que.StartsWith("Con error")) Aspa(d, new Rect(lx, h - 15, 11, 11));
            d.DrawText(texto, new Point(lx + 17, h - 18));
            lx += texto.Width + 34;
        }
        EnMovimiento(d, new Rect(w - panel, alto + 14, panel, h - alto - 14), tinta);
    }

    // Una fila fija por carril, para que los nombres no salten de sitio.
    void EnMovimiento(DrawingContext d, Rect r, Color tinta)
    {
        d.DrawRoundedRectangle(P(Gris, 0.13), new Pen(P(Gris, 0.4), 1), r, 8, 8);
        d.DrawText(T(volando.Count == 0 && ultimas.Count > 0 ? "Últimos archivos" : $"En movimiento · {volando.Count}", tinta, 13, true), new Point(r.X + 14, r.Y + 10));
        double fila = (r.Height - 42) / Alturas.Length;
        if (fila < 26) return;
        bool fin = volando.Count == 0;
        foreach (var (f, puesto) in fin ? ultimas.Select((f, i) => (f, i)) : puestos.Select((f, i) => (f: f!, i)).Where(x => x.f != null))
        {
            bool ya = !fin && f.Fin >= 0;
            d.PushOpacity(ya ? 0.45 : 1);
            double y = r.Y + 36 + puesto * fila, x = r.X + 14, ancho = r.Width - 28;
            d.DrawText(T(f.Fallo ? "✕" : f.Sube ? "→" : "←", f.Fallo ? Rojo : f.Color, 15, true), new Point(x, y));
            d.DrawText(T(Corto(f.Nombre, 34), tinta, 12, true), new Point(x + 22, y + 1));
            var tam = new FormattedText(f.Fallo ? "error" : f.Tamano == 0 ? "—" : fin || ya ? Tam(f.Tamano) : f.Lleva == 0 ? $"preparando {Tam(f.Tamano)}" : $"{Tam(f.Lleva)} de {Tam(f.Tamano)}", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 11, P(tinta, 0.75), VisualTreeHelper.GetDpi(this).PixelsPerDip);
            d.DrawText(tam, new Point(r.Right - 14 - tam.Width, y + 2));
            if (fila >= 38) d.DrawText(T(Corto(f.Carpeta, 48), Gris, 11), new Point(x + 22, y + 17));
            double by = y + (fila >= 38 ? 33 : 19);
            d.DrawRoundedRectangle(P(Gris, 0.3), null, new Rect(x + 22, by, ancho - 22, 3), 1.5, 1.5);
            if (f.Parte > 0) d.DrawRoundedRectangle(P(f.Fallo ? Rojo : f.Color), null, new Rect(x + 22, by, (ancho - 22) * (ya || fin ? 1 : f.Parte), 3), 1.5, 1.5);
            d.Pop();
        }
    }


    // Un fallo se distingue de un conflicto, que también es rojo.
    static void Aspa(DrawingContext d, Rect r)
    {
        r.Inflate(-r.Width * 0.27, -r.Height * 0.27);
        var trazo = new Pen(P(Colors.White), Math.Max(1.2, r.Width / 5)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        d.DrawLine(trazo, r.TopLeft, r.BottomRight);
        d.DrawLine(trazo, r.TopRight, r.BottomLeft);
    }

    // Con muchos archivos cada celda representa un grupo: nunca se dibujan más de unas 700.
    void Mosaico(DrawingContext d, Rect r, double t)
    {
        int n = pasos.Length;
        if (n == 0 || r.Height < 20) return;
        int grupo = Math.Max(1, (int)Math.Ceiling(n / 700.0)), celdas = (n + grupo - 1) / grupo;
        double lado = Math.Min(34, Math.Sqrt(r.Width * r.Height / celdas));
        int cols = Math.Max(1, (int)(r.Width / lado));
        while ((celdas + cols - 1) / cols * lado > r.Height) { lado -= 0.5; cols = Math.Max(1, (int)(r.Width / lado)); }
        double margenX = (r.Width - cols * lado) / 2;
        for (int c = 0; c < celdas; c++)
        {
            int ini = c * grupo, fin = Math.Min(n, ini + grupo), hechas = 0, activas = 0, fallos = 0, pend = 0;
            double reciente = -9;
            for (int i = ini; i < fin; i++)
            {
                if (pasos[i] == Paso.Hecha) hechas++; else if (pasos[i] == Paso.Volando) activas++; else if (pasos[i] == Paso.Fallo) fallos++; else if (pasos[i] == Paso.Pendiente) pend++;
                reciente = Math.Max(reciente, cuando[i]);
            }
            int jefe = ini;
            for (int i = ini; i < fin; i++) if (pasos[i] != Paso.Quieta) { jefe = i; break; }
            var color = fallos > 0 ? Rojo : colores[jefe];
            double a = pasos[jefe] == Paso.Quieta ? 0.3 : fallos > 0 ? 1 : activas > 0 ? 0.55 + 0.35 * Math.Sin(t * 9 + c) : 0.13 + 0.7 * hechas / (hechas + pend + 0.0001);
            int fila = c / cols, col = c % cols;
            double x = r.X + margenX + col * lado, y = r.Y + fila * lado, destello = Math.Max(0, 1 - (t - reciente) / 0.4), crece = destello * 2;
            if (ola >= 0 && fallos == 0 && color != Gris)
            {
                double frente = (t - ola) * 1.1 - (col + fila) / (double)(cols + celdas / cols + 1);
                if (frente > 0) { color = Verde; a = 0.75; destello = Math.Max(0, 1 - frente * 5); }
            }
            var caja = new Rect(x + 1.5 - crece, y + 1.5 - crece, Math.Max(2, lado - 3 + crece * 2), Math.Max(2, lado - 3 + crece * 2));
            double radio = Math.Min(4, lado / 5);
            d.DrawRoundedRectangle(P(color, a), new Pen(P(Oscuro(color), Math.Max(a, 0.5)), 1), caja, radio, radio);
            if (fallos > 0) Aspa(d, caja);
            if (destello > 0.05) d.DrawRoundedRectangle(P(Colors.White, destello * 0.6), null, caja, radio, radio);
        }
    }
}
