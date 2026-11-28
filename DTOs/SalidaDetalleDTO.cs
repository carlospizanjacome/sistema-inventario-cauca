namespace Almacen.DTOs;

/// <summary>Línea del documento de salida (tabla salidas_detalle).</summary>
public class SalidaDetalleDTO
{
    public int Id { get; set; }
    public int SalidaId { get; set; }

    public int BienId { get; set; }
    public string? BienCodigo { get; set; }
    public string? BienNombre { get; set; }
    public string? Descripcion { get; set; }
    public string? UnidadMedida { get; set; }

    public decimal Cantidad { get; set; }
    public decimal ValorUnitario { get; set; }
    public decimal ValorTotal { get; set; }
    public int Orden { get; set; }

    // ── Apoyo para la pantalla ──
    public decimal CantidadSolicitada { get; set; }   // cantidad_aprobada
    public string? TipoBien { get; set; }
    public decimal? StockActual { get; set; }
    public bool Incluir { get; set; } = true;
}
