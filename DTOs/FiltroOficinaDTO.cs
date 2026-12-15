namespace Almacen.DTOs;

public sealed class FiltroOficinaDTO
{
    public string? Busqueda { get; set; }
    public int? DependenciaId { get; set; }
    public bool? Activo { get; set; }
    public int Pagina { get; set; } = 1;
    public int TamanoPagina { get; set; } = 10;
}
