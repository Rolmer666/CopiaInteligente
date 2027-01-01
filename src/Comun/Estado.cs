namespace CopiaInteligente;

// Cómo está un proyecto encontrado, en dos palabras. Solo con lo que ya se sabe: aquí no se conecta con nada.
public record Estado(int Orden, string Titulo, string Texto, string Color)
{
    public bool EnApp => Orden < 9;
    public static Estado De(ProyectoCfg? p, Resumen? r)
    {
        if (p == null) return new(9, "Sin añadir", "Todavía no se copia", "Neutro");
        if (!p.Listo) return new(4, "Falta el destino", "Añadido, pero no se copia", "Ambar");
        if (r?.Situacion == Situacion.Conflictos) return new(1, r.Titulo, r.Texto, "Rojo");
        if (r?.Situacion == Situacion.Cambios) return new(2, r.Titulo, r.Texto, "Azul");
        if (r?.Situacion == Situacion.SinConexion) return new(3, r.Titulo, r.Texto, "Ambar");
        if (r?.Situacion == Situacion.AlDia) return new(8, r.Titulo, "Los dos lados son iguales", "Verde");
        if (p.Ultima.Length == 0) return new(5, "Nunca copiado", "Tiene destino; falta la primera copia", "Ambar");
        int el = p.Ultima.IndexOf(" el ", StringComparison.Ordinal);
        string cuando = "Última copia:" + (el < 0 ? " " + p.Ultima : p.Ultima[el..]);
        return p.Ultima.StartsWith("Con problemas") ? new(6, "Copiado a medias", cuando, "Ambar") : new(7, "Copiado", cuando, "Azul");
    }
}
