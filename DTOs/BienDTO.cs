using System.ComponentModel.DataAnnotations;

namespace Almacen.DTOs;

/// <summary>Formulario del ARTÍCULO (catálogo). Sin valor, stock, ubicación ni responsable.</summary>
public class BienDTO
{
    public int Id { get; set; }

    [StringLength(30)]
    public string Codigo { get; set; } = string.Empty;

    [Required(ErrorMessage = "El nombre es obligatorio")]
    [StringLength(150)]
    public string Nombre { get; set; } = string.Empty;

    public string? Descripcion { get; set; }

    [Required(ErrorMessage = "La categoría es obligatoria")]
    public int? CategoriaId { get; set; }

    [Required(ErrorMessage = "El tipo es obligatorio")]
    [StringLength(20)]
    public string TipoBien { get; set; } = "devolutivo";

    public bool Activo { get; set; } = true;

    public int? InstitucionId { get; set; }
    public int? VidaUtilId { get; set; }

    [StringLength(40)]
    public string? UnidadMedida { get; set; }

    [StringLength(60)]
    public string? CodigoBarras { get; set; }

    [StringLength(500)]
    public string? Observaciones { get; set; }

    // Solo lectura (navegación)
    public string? CategoriaNombre { get; set; }
}
