namespace Almacen.DTOs;

public class SalidaDetalleDTO
{
    public int Id { get; set; }
    public int SalidaId { get; set; }

    public int BienId { get; set; }
    public string? BienCodigo { get; set; }
    public string? BienNombre { get; set; }
    public string? Descripcion { get; set; }
    public string? UnidadMedida { get; set; }
    public string? TipoBien { get; set; }

    public decimal CantidadSolicitada { get; set; }
    public decimal Cantidad { get; set; }
    public decimal ValorUnitario { get; set; }
    public decimal ValorTotal { get; set; }
    public int Orden { get; set; }

    public int? PlacaId { get; set; }
    public string? Placa { get; set; }
    public string? Serie { get; set; }
    public string? Marca { get; set; }
    public string? Especificaciones { get; set; }
    public string? EstadoFisico { get; set; }

    public bool Devuelto { get; set; }
    public int? DevolucionId { get; set; }
    public bool OrigenBodega { get; set; }

    public decimal? StockActual { get; set; }

    public bool EsDevolutivo => string.Equals(TipoBien, "devolutivo", StringComparison.OrdinalIgnoreCase);
}
