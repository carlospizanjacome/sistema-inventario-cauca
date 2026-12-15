namespace Almacen.DTOs;

public class SolicitudDetalleDTO
{
    public int Id { get; set; }
    public int SolicitudId { get; set; }

    public int BienId { get; set; }
    public string? Codigo { get; set; }
    public string? Descripcion { get; set; }
    public string? UnidadMedida { get; set; }

    public decimal Cantidad { get; set; }
    public decimal ValorUnitario { get; set; }
    public decimal ValorTotal { get; set; }

    public int Orden { get; set; }

    // Entrega (columna H del formato F-GBS-BM-01)
    public decimal? CantidadEntregada { get; set; }

    // Aprobación
    public bool Aprobada { get; set; }
    public decimal? CantidadAprobada { get; set; }

    // Solo para el modal / validación de stock
    public decimal? StockActual { get; set; }
    public string? TipoBien { get; set; }
}
