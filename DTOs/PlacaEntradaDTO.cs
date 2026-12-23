namespace Almacen.DTOs;

public class PlacaEntradaDTO
{
    public int Id { get; set; }
    public string Placa { get; set; } = "";
    public int BienId { get; set; }
    public string? BienCodigo { get; set; }
    public string? BienNombre { get; set; }
    public decimal ValorAdquisicion { get; set; }
    public string? Serie { get; set; }
    public string Estado { get; set; } = "";
}
