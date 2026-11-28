using Almacen.DTOs;

namespace Almacen.Interfaces;

public interface IEstadoRepository
{
    Task<List<EstadoDTO>> ObtenerTodosAsync();
}
