namespace Almacen.DTOs;

public class DevolutivoPlacaDTO
{
    public string Placa { get; set; } = "";
    public string? Bien { get; set; }
    public string? Ubicacion { get; set; }
    public string? UltimoTipo { get; set; }
    public int Movimientos { get; set; }
    public int MovimientosAnio { get; set; }
    public DateTime UltimaFecha { get; set; }

    // Estado real de la placa (placas.estado):
    // en_bodega | devuelta | en_custodia | baja | subastada | anulada
    public string? Estado { get; set; }

    public bool EnBodega =>
        string.Equals(Estado, "en_bodega", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(Estado, "devuelta", StringComparison.OrdinalIgnoreCase);

    public bool EnCustodia =>
        string.Equals(Estado, "en_custodia", StringComparison.OrdinalIgnoreCase);
}
