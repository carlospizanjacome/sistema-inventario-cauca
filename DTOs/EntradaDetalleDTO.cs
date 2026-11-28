using System.ComponentModel.DataAnnotations;

namespace Almacen.DTOs;

public class EntradaDetalleDTO
{
    public int Id { get; set; }
    public int EntradaId { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Debe seleccionar un bien")]
    public int BienId { get; set; }

    [Required(ErrorMessage = "El tipo de bien es obligatorio")]
    public string TipoBien { get; set; } = "devolutivo";   // 'devolutivo' | 'consumo'

    [Required(ErrorMessage = "La descripción es obligatoria")]
    [StringLength(250)]
    public string Descripcion { get; set; } = string.Empty;

    [StringLength(60)]
    public string? Anexo { get; set; }

    [Range(0.01, double.MaxValue, ErrorMessage = "La cantidad debe ser mayor a cero")]
    public decimal Cantidad { get; set; } = 1;

    [Range(0, double.MaxValue, ErrorMessage = "El valor no puede ser negativo")]
    public decimal ValorUnitario { get; set; }

    [Range(0, 100, ErrorMessage = "El IVA debe estar entre 0 y 100")]
    public decimal Iva { get; set; }

    /// <summary>Calculado en memoria. En BD es columna GENERATED con IVA: no se inserta.</summary>
    public decimal ValorTotal => Math.Round(Cantidad * ValorUnitario * (1 + Iva / 100m), 2);

    // ── Navegación (solo lectura) ──
    public string? BienCodigo { get; set; }
    public string? BienNombre { get; set; }
    public string? UnidadMedida { get; set; }
    public decimal? StockActual { get; set; }
}
