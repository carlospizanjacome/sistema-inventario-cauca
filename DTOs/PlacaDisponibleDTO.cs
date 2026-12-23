namespace Almacen.DTOs;

public class PlacaDisponibleDTO
{
    public int Id { get; set; }                    // placas.id
    public string Placa { get; set; } = "";
    public int BienId { get; set; }
    public string? BienCodigo { get; set; }
    public string? BienNombre { get; set; }
    public string? UnidadMedida { get; set; }
    public string? Serie { get; set; }
    public string? Marca { get; set; }
    public string? Modelo { get; set; }
    public string? EstadoFisico { get; set; }
    public decimal ValorAdquisicion { get; set; }
    public DateTime? FechaAdquisicion { get; set; }
    public int? BodegaId { get; set; }
    public string? BodegaNombre { get; set; }
    public int? DependenciaId { get; set; }
    public string? DependenciaNombre { get; set; }
    public string Estado { get; set; } = "";
}
