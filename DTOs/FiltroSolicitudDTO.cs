namespace Almacen.DTOs;

/// <summary>
/// Filtros avanzados para búsqueda de solicitudes de bienes.
/// Todos los campos son opcionales (null = sin filtro).
/// </summary>
public class FiltroSolicitudDTO
{
    public string? Texto { get; set; }
    public string? Estado { get; set; }
    public int? DependenciaId { get; set; }
    public DateTime? FechaDesde { get; set; }
    public DateTime? FechaHasta { get; set; }

    public bool HayFiltros =>
        !string.IsNullOrWhiteSpace(Texto) ||
        !string.IsNullOrWhiteSpace(Estado) ||
        DependenciaId.HasValue ||
        FechaDesde.HasValue ||
        FechaHasta.HasValue;

    public int CantidadFiltros
    {
        get
        {
            var n = 0;
            if (!string.IsNullOrWhiteSpace(Texto)) n++;
            if (!string.IsNullOrWhiteSpace(Estado)) n++;
            if (DependenciaId.HasValue) n++;
            if (FechaDesde.HasValue) n++;
            if (FechaHasta.HasValue) n++;
            return n;
        }
    }
}
