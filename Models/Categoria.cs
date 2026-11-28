namespace Almacen.Models
{
    public class Categoria
    {
        public int Id { get; set; }

        public string Nombre { get; set; } = string.Empty;

        public string? Descripcion { get; set; }

        public string? CodigoCgn { get; set; }

        /// <summary>Tipo derivado del CGN por la base de datos. Solo lectura.</summary>
        public string? TipoBien { get; set; }

        public bool Estado { get; set; }

        public DateTime FechaCreacion { get; set; }

        public int TotalBienes { get; set; }

        // ═══ Estructura SICOF (Grupo → Clase) ═══

        /// <summary>Código de grupo visible (ej. 20601).</summary>
        public string? CodigoGrupo { get; set; }

        public int? PadreId { get; set; }

        public string? PadreNombre { get; set; }

        // ═══ Calculados en memoria (no son columnas) ═══

        /// <summary>0 = raíz virtual de tipo, 1 = grupo, 2+ = subgrupo/clase.</summary>
        public int Nivel { get; set; }

        public List<Categoria> Hijas { get; set; } = new();
    }
}
