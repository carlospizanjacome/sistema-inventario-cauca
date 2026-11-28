using System.ComponentModel.DataAnnotations;

namespace Almacen.DTOs;

/// <summary>Cabecera del documento de salida (tabla salidas).</summary>
public class SalidaDTO
{
    public int Id { get; set; }

    public int? NumeroSalida { get; set; }
    public DateTime Fecha { get; set; } = DateTime.Today;
    public string TipoSalida { get; set; } = "ENTREGA";   // ENTREGA | BAJA
    public string? NumeroSolicitud { get; set; }
    public string? CentroCostos { get; set; }

    public int DependenciaId { get; set; }
    public int? FuncionarioRecibeId { get; set; }
    public int? FuncionarioApruebaId { get; set; }

    public string Motivo { get; set; } = string.Empty;
    public string? Observaciones { get; set; }

    public decimal Total { get; set; }
    public string Estado { get; set; } = string.Empty;
    public int InstitucionId { get; set; }

    // ── Soft-delete ──
    public bool Anulada { get; set; }
    public int? AnuladaPor { get; set; }
    public DateTime? AnuladaFecha { get; set; }
    public string? AnuladaMotivo { get; set; }

    public DateTime CreatedAt { get; set; }

    // ── Navegación (solo lectura) ──
    public string? DependenciaNombre { get; set; }
    public string? FuncionarioRecibeNombre { get; set; }
    public string? FuncionarioRecibeCedula { get; set; }
    public string? FuncionarioApruebaNombre { get; set; }
    public int TotalLineas { get; set; }
    public decimal TotalUnidades { get; set; }

   


    // No es columna: viaja solo para marcar la solicitud como entregada.
    public int? SolicitudId { get; set; }

    public List<SalidaDetalleDTO> Lineas { get; set; } = new();

    public string NumeroCompleto =>
        NumeroSalida.HasValue ? $"{NumeroSalida.Value:D4}/{Fecha.Year}" : "—";
}
