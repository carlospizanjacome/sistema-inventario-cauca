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

    public bool EnBodega => string.Equals(UltimoTipo, "A23", StringComparison.OrdinalIgnoreCase);
}

public class DevolutivoMovimientoDTO
{
    public string Tipo { get; set; } = "A22";
    public int Numero { get; set; }
    public int Anio { get; set; }
    public DateTime Fecha { get; set; }
    public string? Funcionario { get; set; }
    public string? Ubicacion { get; set; }
    public string? Bien { get; set; }

    public int DocId { get; set; }
    public int SalidaId { get; set; }
    public int? DevolucionId { get; set; }
    public string? Estado { get; set; }
    public bool Anulada { get; set; }
}

public class DevolutivoResumenDTO
{
    public int TotalPlacas { get; set; }
    public int EnCustodia { get; set; }
    public int EnBodega { get; set; }
    public int MovimientosAnio { get; set; }
}
