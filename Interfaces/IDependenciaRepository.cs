using Almacen.DTOs;

namespace Almacen.Interfaces;

public interface IDependenciaRepository
{
    Task<IEnumerable<DependenciaDTO>> ObtenerTodasAsync();
    Task<DependenciaDTO?> ObtenerPorIdAsync(int id);
    Task<int> CrearAsync(DependenciaDTO dto);
    Task<bool> ActualizarAsync(DependenciaDTO dto);
    Task<bool> EliminarAsync(int id);
    Task<bool> TieneBloquesAsync(int DependenciaId);

   
}