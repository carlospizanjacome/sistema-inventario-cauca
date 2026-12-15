namespace Almacen.DTOs;

public class DevolucionDetalleDTO
{
    public int Id { get; set; }
    public int DevolucionId { get; set; }
    public int SalidaDetalleId { get; set; }

    public int BienId { get; set; }
    public string? Placa { get; set; }
    public string? Elemento { get; set; }
    public string? Marca { get; set; }
    public string? Serie { get; set; }
    public string? Especificaciones { get; set; }

    public decimal Cantidad { get; set; }
    public decimal CantidadPendiente { get; set; }
    public decimal ValorUnitario { get; set; }
    public string? EstadoFisico { get; set; }

    public bool DevuelveABodega { get; set; } = false;
}
