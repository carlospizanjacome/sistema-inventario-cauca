using Almacen.Helpers;
using Almacen.Models;

namespace Almacen.Interfaces
{
    public interface ICategoriaRepository
    {
        Task<IEnumerable<Categoria>> ObtenerTodosAsync();

        /// <summary>Devuelve el árbol completo con Nivel e Hijas calculados.</summary>
        Task<IEnumerable<Categoria>> ObtenerArbolAsync();

        Task<IEnumerable<Categoria>> ObtenerPorTipoBienAsync(string tipoBien);

        Task<ResultadoPaginado<Categoria>> ObtenerPaginadoAsync(
            int pagina = 1,
            int tamano = 25,
            string? filtroTexto = null,
            bool? estado = null,
            string? tipoBien = null);

        Task<Categoria?> ObtenerPorIdAsync(int id);

        Task<bool> ExisteCodigoGrupoAsync(string codigoGrupo, int? excluirId = null);

        Task<int> CrearAsync(Categoria categoria);

        Task<bool> ActualizarAsync(Categoria categoria);

        /// <summary>Borrado lógico. Devuelve false si tiene bienes o subcategorías activas.</summary>
        Task<bool> EliminarAsync(int id);

        /// <summary>Siguiente codigo_grupo que asignaria la BD a un hijo de este padre (vista previa, no reserva).</summary>
        Task<string?> SiguienteCodigoGrupoAsync(int padreId);

    }
}
