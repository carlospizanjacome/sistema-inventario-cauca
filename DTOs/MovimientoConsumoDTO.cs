using System.ComponentModel.DataAnnotations;

namespace Almacen.DTOs;

public class MovimientoConsumoDTO
{
    public int Id { get; set; }

    [Required(ErrorMessage = "El bien es obligatorio")]
    public int BienId { get; set; }

    public int InstitucionId { get; set; }

    public int? DependenciaId { get; set; }

    [Required(ErrorMessage = "El tipo de movimiento es obligatorio")]
    [StringLength(20, ErrorMessage = "El tipo no puede superar 20 caracteres")]
    public string TipoMovimiento { get; set; } = "ENTRADA";

    [Required(ErrorMessage = "La fecha es obligatoria")]
    public DateTime? FechaMovimiento { get; set; } = DateTime.Today;

    [Required(ErrorMessage = "La cantidad es obligatoria")]
    [Range(0.01, 999999999.99, ErrorMessage = "La cantidad debe ser mayor a 0")]
    public decimal Cantidad { get; set; }

    [Range(0, 999999999.99, ErrorMessage = "El costo no puede ser negativo")]
    public decimal CostoUnitario { get; set; }

    public decimal ValorMovimiento { get; set; }
    public decimal SaldoCantidad { get; set; }
    public decimal SaldoValor { get; set; }
    public decimal Cpp { get; set; }

    // ═══ Documento soporte ═══
    [StringLength(100, ErrorMessage = "El documento no puede superar 100 caracteres")]
    public string? DocumentoReferencia { get; set; }

    public string? DocumentoTipo { get; set; }   // 🆕 corrige CS1061
    public int? DocumentoId { get; set; }

    // ═══ Trazabilidad kárdex ═══
    public short? Anio { get; set; }
    public int? Consecutivo { get; set; }
    public string? Periodo { get; set; }
    public int? BodegaId { get; set; }
    public int? FuncionarioEntregaId { get; set; }
    public int? UsuarioRegistraId { get; set; }
    public string? OrigenTipo { get; set; }
    public int? OrigenId { get; set; }
    public bool Cerrado { get; set; }
    public bool Anulada { get; set; }
    public DateTime? AnuladaFecha { get; set; }
    public string? AnuladaMotivo { get; set; }
    public int? AnuladaPor { get; set; }

    public int? ProveedorId { get; set; }
    public int? FuncionarioRecibeId { get; set; }

    [StringLength(500, ErrorMessage = "Las observaciones no pueden superar 500 caracteres")]
    public string? Observaciones { get; set; }

    // ═══ Navegación (solo lectura) ═══
    public string? BienCodigo { get; set; }
    public string? BienNombre { get; set; }
    public string? UnidadMedida { get; set; }
    public string? ProveedorNombre { get; set; }
    public string? FuncionarioNombre { get; set; }
    public string? FuncionarioRecibeNombre { get; set; }
    public string? DependenciaNombre { get; set; }

    public class EntradaConBienDTO
    {
        public int BienId { get; set; }
        public string TipoFuente { get; set; } = "";
        public string? NumeroFactura { get; set; }
        public DateTime? FechaEntrada { get; set; }
        public decimal Valor { get; set; }
        public string? ProveedorNombre { get; set; }
        public string? ProveedorNit { get; set; }
        public string? Observaciones { get; set; }
        public string? FuncionarioRecibeNombre { get; set; }
    }
}
