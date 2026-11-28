using Almacen.DTOs;
using Almacen.Helpers;

namespace Almacen.Interfaces;

public interface ITrasladoRepository
{
    Task<IEnumerable<TrasladoDTO>> ObtenerTodosAsync();
    Task<TrasladoDTO?> ObtenerPorIdAsync(int id);
    Task<int> CrearAsync(TrasladoDTO dto);
    Task AnularAsync(int id, string motivo);

    // ✅ CAMBIADO: AulaId -> UbicacionId
    Task<(int? UbicacionId, int? FuncionarioId)> ObtenerUbicacionActualAsync(int bienId);

    Task ActualizarUbicacionBienAsync(int bienId, int? ubicacionId, int? funcionarioId, int? dependenciaId);

    Task<ResultadoPaginado<TrasladoDTO>> ObtenerPaginadoAsync(
        int pagina = 1, int tamano = 25, string? filtroTexto = null);

    Task<ResultadoPaginado<TrasladoDTO>> ObtenerPaginadoConFiltrosAsync(
        FiltroMovimientoDTO filtro, int pagina = 1, int tamano = 25);
}