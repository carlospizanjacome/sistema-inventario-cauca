namespace Almacen.DTOs;

public class HojaRutaMovimientoDTO
{
    public int BienId { get; set; }
    public string? Placa { get; set; }
    public string? Serie { get; set; }

    public DateTime Fecha { get; set; }
    public string DocumentoTipo { get; set; } = "";
    public int? Numero { get; set; }
    public int? Anio { get; set; }

    public int? FuncionarioOrigenId { get; set; }
    public int? FuncionarioDestinoId { get; set; }
    public int? DependenciaId { get; set; }
    public int? OficinaId { get; set; }

    public string? EstadoFisico { get; set; }
    public string? Observaciones { get; set; }
    public int? SalidaId { get; set; }
    public int? DevolucionId { get; set; }
}
