// ═══════════════════════════════════════════════════════════════════════════
// Interfaces/IOficinaRepository.cs
// ═══════════════════════════════════════════════════════════════════════════
using System.Collections.Generic;
using System.Threading.Tasks;
using Almacen.DTOs;

namespace Almacen.Interfaces;

public interface IOficinaRepository
{
    Task<PaginadoOficinas> ObtenerTodasAsync(FiltroOficinaDTO filtro);
    Task<List<OficinaDTO>> ObtenerPorDependenciaAsync(int dependenciaId);
    Task<OficinaDTO?> ObtenerPorIdAsync(int id);
    Task<List<DependenciaComboDTO>> ObtenerDependenciasAsync();
    Task<int> CrearAsync(OficinaDTO dto);
    Task<bool> ActualizarAsync(OficinaDTO dto);
    Task<bool> CambiarEstadoAsync(int id, bool activo);
    Task<bool> ExisteNombreAsync(int dependenciaId, string nombre, int? excluirId = null);
}
