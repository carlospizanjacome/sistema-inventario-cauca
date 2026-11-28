using Almacen.DTOs;
using Almacen.Helpers;

namespace Almacen.Interfaces;

public interface IUbicacionRepository
{
    Task<IEnumerable<UbicacionDTO>> ObtenerTodasAsync();

    Task<ResultadoPaginado<UbicacionDTO>> ObtenerPaginadoAsync(
        int pagina = 1,
        int tamano = 25,
        string? filtroTexto = null,
        int? dependenciaId = null,
        string? tipo = null);

    // ✅ CAMBIADO: ObtenerPorDependenciaAsync (antes ObtenerPorSedeAsync)
    Task<IEnumerable<UbicacionDTO>> ObtenerPorDependenciaAsync(int dependenciaId);

    Task<UbicacionDTO?> ObtenerPorIdAsync(int id);
    Task<int> CrearAsync(UbicacionDTO dto);
    Task<bool> ActualizarAsync(UbicacionDTO dto);
    Task<bool> EliminarAsync(int id);
    Task<bool> TieneBienesAsync(int ubicacionId);
}