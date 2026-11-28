using Almacen.DTOs;

namespace Almacen.Interfaces;

public interface IUnidadMedidaRepository
{
    Task<IEnumerable<UnidadMedidaDTO>> ObtenerTodasAsync();
}
