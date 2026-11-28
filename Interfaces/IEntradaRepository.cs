using Almacen.DTOs;
using Almacen.Helpers;

namespace Almacen.Interfaces;

public interface IEntradaRepository
{
    Task<ResultadoPaginado<EntradaDTO>> ObtenerPaginadoAsync(
        int pagina = 1, int tamano = 25, string? filtroTexto = null);

    Task<ResultadoPaginado<EntradaDTO>> ObtenerPaginadoConFiltrosAsync(
        FiltroMovimientoDTO filtro, int pagina = 1, int tamano = 25);

    Task<EntradaDTO?> ObtenerPorIdAsync(int id);
    Task<int> CrearDocumentoAsync(EntradaDTO dto);
    Task<bool> ActualizarDocumentoAsync(EntradaDTO dto);
    Task AnularAsync(int id, string motivo);
    Task<int> ObtenerSiguienteNumeroAsync(int anio);

    Task<int> AgregarLineaAsync(int entradaId, EntradaDetalleDTO linea);
    Task EliminarLineaAsync(int detalleId, string motivo);

    // Bodegas = ubicaciones con tipo 'Bodega'
    Task<IEnumerable<UbicacionDTO>> ListarBodegasAsync();

    Task<ResultadoPaginado<EntradaDetalleDTO>> BuscarArticulosParaEntradaAsync(
    string? filtro, string? tipoBien, int pagina = 1, int tamano = 15);

}
