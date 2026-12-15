// ═══════════════════════════════════════════════════════════════════════════
// DTOs/OficinaDTO.cs
// FiltroOficinaDTO y DependenciaComboDTO ya están en sus propios archivos
// ═══════════════════════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;

namespace Almacen.DTOs;

public sealed class OficinaDTO
{
    public int Id { get; set; }
    public int? DependenciaId { get; set; }
    public string DependenciaNombre { get; set; } = "";
    public string Nombre { get; set; } = "";
    public int? Capacidad { get; set; }
    public bool Activo { get; set; } = true;
    public DateTime? CreatedAt { get; set; }
}

public sealed class PaginadoOficinas
{
    public List<OficinaDTO> Items { get; set; } = new();
    public int TotalRegistros { get; set; }
    public int Pagina { get; set; }
    public int TamanoPagina { get; set; }
    public int TotalPaginas => TamanoPagina <= 0
        ? 1
        : (int)Math.Ceiling(TotalRegistros / (double)TamanoPagina);
}
