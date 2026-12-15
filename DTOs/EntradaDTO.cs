using System.ComponentModel.DataAnnotations;

namespace Almacen.DTOs;

public class EntradaDTO
{
    public int Id { get; set; }

    // ── Documento ──
    public int? Numero { get; set; }
    public int Anio { get; set; } = DateTime.Today.Year;

    [Required(ErrorMessage = "El tipo de fuente es obligatorio")]
    [StringLength(30)]
    public string TipoFuente { get; set; } = "FSE";

    [StringLength(50)]
    public string? Factura { get; set; }

    [Required(ErrorMessage = "La fecha es obligatoria")]
    public DateTime? Fecha { get; set; } = DateTime.Today;

    public string? OrdenCompra { get; set; }

    public DateTime? FechaExpedicion { get; set; }
    public DateTime? FechaVencimiento { get; set; }

    [Range(0, double.MaxValue, ErrorMessage = "El valor de la factura no puede ser negativo")]
    public decimal ValorFactura { get; set; }

    // ── Proveedor: FK + snapshot en texto ──
    public int? ProveedorId { get; set; }

    [StringLength(200)]
    public string? Proveedor { get; set; }

    public string? ProveedorNit { get; set; }
    public string? ProveedorNombre { get; set; }

    // ── Centro de costos y bodega ──
    public int? DependenciaId { get; set; }
    public string? DependenciaNombre { get; set; }

    public int? BodegaId { get; set; }
    public string? BodegaNombre { get; set; }

    // ── Recibe ──
    public int? FuncionarioRecibeId { get; set; }

    [StringLength(200)]
    public string? Recibe { get; set; }

    public string? FuncionarioNombre { get; set; }

    public string? Observaciones { get; set; }

    public decimal ValorTotal { get; set; }

    // 'BORRADOR' | 'APROBADO' | 'ANULADA'
    public string Estado { get; set; } = "BORRADOR";

    public bool Anulada => string.Equals(Estado, "ANULADA", StringComparison.OrdinalIgnoreCase);
    public bool Aprobada => string.Equals(Estado, "APROBADA", StringComparison.OrdinalIgnoreCase);

    public bool EsBorrador => string.Equals(Estado, "BORRADOR", StringComparison.OrdinalIgnoreCase);

    // Compatibilidad con código existente (no se persiste)
    public int InstitucionId { get; set; }

    // ── Líneas ──
    public List<EntradaDetalleDTO> Lineas { get; set; } = new();

    public int TotalLineas { get; set; }

    public decimal SumaLineas => Math.Round(Lineas.Sum(l => l.ValorTotal), 2);
}
