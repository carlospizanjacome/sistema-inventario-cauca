using System.ComponentModel.DataAnnotations;

namespace Almacen.DTOs
{
    public class CategoriaDTO
    {
        public int Id { get; set; }

        [Required(ErrorMessage = "El nombre es obligatorio")]
        [StringLength(150, ErrorMessage = "Máximo 150 caracteres")]
        public string Nombre { get; set; } = string.Empty;

        [StringLength(500, ErrorMessage = "Máximo 500 caracteres")]
        public string? Descripcion { get; set; }

        // Ahora es obligatorio: la BD lo exige (NOT NULL) y de él se deriva el tipo
        [Required(ErrorMessage = "Debe seleccionar un Código CGN")]
        [StringLength(30, ErrorMessage = "El código CGN no puede tener más de 30 caracteres")]
        public string? CodigoCgn { get; set; }

        [StringLength(10, ErrorMessage = "Máximo 10 caracteres")]
        [RegularExpression(@"^[0-9]*$", ErrorMessage = "El código de grupo debe ser numérico")]
        public string? CodigoGrupo { get; set; }

        public int? PadreId { get; set; }

        public bool Estado { get; set; } = true;

        /// <summary>Derivado del CGN. No se envía a la base; es solo para mostrar.</summary>
        public string? TipoBien { get; set; }
    }
}
