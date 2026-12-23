namespace Almacen.DTOs;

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
