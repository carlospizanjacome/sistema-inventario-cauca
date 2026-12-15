namespace Almacen.DTOs;

public class FiltroBienDTO
{
    public string? Texto { get; set; }
    public int? CategoriaId { get; set; }
    public string? TipoBien { get; set; }
    public bool? Activo { get; set; }

    // ── Compatibilidad temporal (otros módulos los pasan; se ignoran) ──
    public int? DependenciaId { get; set; }
    public int? UbicacionId { get; set; }
    public int? FuncionarioId { get; set; }
    public string? EstadoFisico { get; set; }
    public DateTime? FechaDesde { get; set; }
    public DateTime? FechaHasta { get; set; }

    public bool HayFiltros =>
        !string.IsNullOrWhiteSpace(Texto) ||
        CategoriaId.HasValue ||
        !string.IsNullOrWhiteSpace(TipoBien) ||
        Activo.HasValue ||
        DependenciaId.HasValue ||
        UbicacionId.HasValue ||
        FuncionarioId.HasValue ||
        !string.IsNullOrWhiteSpace(EstadoFisico) ||
        FechaDesde.HasValue ||
        FechaHasta.HasValue;

    public int CantidadFiltros
    {
        get
        {
            var n = 0;
            if (!string.IsNullOrWhiteSpace(Texto)) n++;
            if (CategoriaId.HasValue) n++;
            if (!string.IsNullOrWhiteSpace(TipoBien)) n++;
            if (Activo.HasValue) n++;
            if (DependenciaId.HasValue) n++;
            if (UbicacionId.HasValue) n++;
            if (FuncionarioId.HasValue) n++;
            if (!string.IsNullOrWhiteSpace(EstadoFisico)) n++;
            if (FechaDesde.HasValue) n++;
            if (FechaHasta.HasValue) n++;
            return n;
        }
    }
}
