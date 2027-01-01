using System.IO.Compression;
using System.Text.Json;
using CopiaInteligente;
using CopiaInteligente.Motor;

// Decidir en bloque y actualizarse (0.1.9).
static class PruebasNuevas
{
    public static readonly (string nombre, Action<Banco> hacer)[] Todas =
    [
        ("En bloque: propagar y recuperar, borrado en cualquiera de los lados", b =>
        {
            foreach (var f in new[] { "x/a1.txt", "x/r1.txt", "y/a2.txt", "y/r2.txt" }) b.L(f, "v1");
            b.Aplicar(b.Comparar());
            foreach (var f in new[] { "x/a1.txt", "y/a2.txt" }) File.Delete(Path.Combine(b.Local, f));
            foreach (var f in new[] { "x/r1.txt", "y/r2.txt" }) File.Delete(Path.Combine(b.Remoto, f));
            var c = b.Comparar();
            foreach (var x in c.Lineas) x.Accion = Decisiones.EnBloque(x, Decisiones.Dentro(x.Ruta, "x\\") ? Decision.Propagar : Decision.Recuperar, true, true)!.Value;
            b.Si(c.Lineas.Count(x => x.EsBorrado) == 2, "borra de más o de menos");
            b.Si(b.S.Aplicar(c, permitirBorrados: true).Borrados == 2, "no borró los dos");
            b.Si(!File.Exists(Path.Combine(b.Local, "x/r1.txt")), "sigue aquí"); b.NoR("x/a1.txt"); b.EsL("y/a2.txt", "v1"); b.EsR("y/r2.txt", "v1"); b.TodoIgual();
            b.Guardado(b.Destino, "a1.txt", "v1"); b.Guardado(b.Datos, "r1.txt", "v1");
        }),
        ("En bloque: lo borrado que cambió después no se borra, pero se puede recuperar", b =>
        {
            b.Base("a.txt", "v1"); File.Delete(Path.Combine(b.Local, "a.txt")); b.R("a.txt", "v2");
            var x = b.Linea(b.Comparar(), "a.txt");
            b.Si(Decisiones.EnBloque(x, Decision.Propagar, true, true) == null && Decisiones.AccionDe(x, Decision.Propagar) == Accion.Subir && Decisiones.EnBloque(x, Decision.Recuperar, true, true) == Accion.Bajar, "no protege");
        }),
        ("En bloque: el más reciente, por archivo, y lo que copia.md no permite", b =>
        {
            b.L("a.txt", "vieja"); b.R("a.txt", "nueva"); b.R("b.txt", "vieja"); b.L("b.txt", "nueva"); b.L("c.txt", "uno"); b.R("c.txt", "dos");
            File.SetLastWriteTimeUtc(Path.Combine(b.Local, "c.txt"), File.GetLastWriteTimeUtc(Path.Combine(b.Remoto, "c.txt")));
            var c = b.Comparar(); Accion? R(string f, bool traer = true, bool llevar = true) => Decisiones.EnBloque(b.Linea(c, f), Decision.Reciente, traer, llevar);
            b.Si(R("a.txt") == Accion.Bajar && R("b.txt") == Accion.Subir && R("c.txt") == null, "más reciente");
            b.Si(R("a.txt", traer: false) == null && R("b.txt", llevar: false) == null && Decisiones.EnBloque(b.Linea(c, "a.txt"), Decision.Ambos, true, false) == null, "se salta copia.md");
            b.Si(Decisiones.EnBloque(b.Linea(c, "a.txt"), Decision.Propagar, true, true) == null, "una decisión de otro grupo no vale");
        }),
        ("En bloque: qué entra en una carpeta", b =>
        {
            b.Si(Decisiones.Dentro("web/antiguo/a.txt", "Web\\antiguo\\") && Decisiones.Dentro("web/a.txt", "./web") && Decisiones.Dentro("a.txt", ".") && Decisiones.Dentro("web/a.txt", "web/a.txt"), "falta");
            b.Si(!Decisiones.Dentro("web/antiguos/a.txt", "web/antiguo") && !Decisiones.Dentro("otra/web/a.txt", "web"), "sobra");
        }),
        ("Actualizar: qué versión se ofrece y con qué mejoras", b =>
        {
            string sha = "sha256:" + new string('a', 64);
            object V(string v, string texto, string? digest, bool previa = false, string host = "github.com") => new { tag_name = "v" + v, draft = false, prerelease = previa, body = texto, assets = digest == "sin" ? [] : new[] { new { name = $"CopiaInteligente-{v}.zip", digest, size = 10, browser_download_url = $"https://{host}/x.zip" } } };
            Nueva? L(params object[] l) => Actualizador.Leer(JsonSerializer.Serialize(l), new(0, 1, 9));
            b.Si(L() == null && L(V("0.1.9", "", sha), V("0.1.8", "", sha)) == null, "ofrece una vieja");
            var n = L(V("0.1.10", "- **Diez**", sha), V("0.1.11", "- Once", sha), V("0.2.0", "previa", sha, true), V("0.1.9", "- Nueve", sha))!;
            b.Si(n.Version == new Version(0, 1, 11) && n.Mejoras == "0.1.11\n• Once\n\n0.1.10\n• Diez", "versión o mejoras: " + n.Mejoras);
            b.Si(L(V("0.1.10", "", null)) == null && L(V("0.1.10", "", "sha256:corto")) == null && L(V("0.1.10", "", "sin")) == null && L(V("0.1.10", "", sha, host: "otro.ejemplo")) == null, "acepta una sin comprobar");
        }),
        ("Actualizar: cambia los dos archivos o ninguno", b =>
        {
            string de = Path.Combine(b.Local, "nueva"), a = Path.Combine(b.Local, "prog"); Directory.CreateDirectory(de); Directory.CreateDirectory(a);
            string F(string d, string x) => Path.Combine(d, x); void Pon(string d, string t) { foreach (var x in Instalador.Archivos) File.WriteAllText(F(d, x), t); }
            bool Son(string t) => Instalador.Archivos.All(x => File.ReadAllText(F(a, x)) == t) && Directory.GetFiles(a, "*.nueva").Length == 0;
            Pon(de, "nueva"); Pon(a, "vieja"); Instalador.Cambiar(de, a); b.Si(Son("nueva") && File.ReadAllText(F(a, "copia.exe.anterior")) == "vieja", "no cambió");
            Pon(de, "otra"); using (new FileStream(F(a, "copia.exe"), FileMode.Open, FileAccess.Read, FileShare.Read)) b.Lanza<IOException>(() => Instalador.Cambiar(de, a)); b.Si(Son("nueva"), "se quedó a medias");
            File.Delete(F(de, "copia.exe")); b.Lanza<IOException>(() => Instalador.Cambiar(de, a)); b.Si(Son("nueva"), "falta uno y cambió el otro");
        }),
    ];
}
