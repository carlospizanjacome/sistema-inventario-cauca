using Almacen.DTOs;

namespace Almacen.Interfaces;

public interface IEstructuraArticuloRepository
{
    Task<IEnumerable<EstructuraNodoDTO>> ObtenerCategoriasAsync();
    Task<IEnumerable<CatalogoCgnDTO>> ObtenerCatalogoAsync();
    Task<string> SiguienteCodigoGrupoAsync(string codigoCgn);
    Task<int> CrearAsync(EstructuraNodoDTO dto);
    Task<bool> ActualizarAsync(EstructuraNodoDTO dto);
    Task<bool> EliminarAsync(int id);
    Task<int> ContarBienesAsync(int id);
}
