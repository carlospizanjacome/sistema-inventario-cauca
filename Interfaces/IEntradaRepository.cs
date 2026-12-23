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

    Task AprobarAsync(int id);

    Task<IEnumerable<ProveedorDTO>> BuscarProveedoresAsync(string? filtro, int limite = 20);

    Task<ResultadoPaginado<EntradaDetalleDTO>> BuscarArticulosParaEntradaAsync(
        string? filtro, string? tipoBien, int pagina = 1, int tamano = 15);

    // ── Importación de factura PDF ──
    Task<IReadOnlyList<EntradaDetalleDTO>> BuscarBienesPorCodigosAsync(IEnumerable<string> codigos);
    Task<IReadOnlyList<EntradaDetalleDTO>> BuscarBienesPorSufijoAsync(string sufijo, int limite = 10);
    Task<int> ImportarLineasAsync(int entradaId, IEnumerable<EntradaDetalleDTO> lineas);
    Task<List<PlacaEntradaDTO>> ObtenerPlacasDeEntradaAsync(int entradaId);

}
