using Almacen.DTOs;

namespace Almacen.Interfaces;

public interface IReasignacionRepository
{
    Task<ReasignacionResultadoDTO> ReasignarAsync(
        int salidaId,
        int nuevoFuncionarioId,
        int nuevaDependenciaId,
        int nuevaOficinaId,
        DateTime fecha,
        string? observaciones = null);
}
