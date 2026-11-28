namespace Almacen.Interfaces
{
    public interface ITipoRepository
    {
        Task<IEnumerable<string>> ObtenerTiposDependenciaAsync();
        Task<IEnumerable<string>> ObtenerTiposUbicacionAsync();
    }
}