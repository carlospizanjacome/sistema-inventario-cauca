using Almacen.DTOs;
using Almacen.Helpers;

namespace Almacen.Interfaces;

public interface ISalidaRepository
{
    // ═════════════════ LISTADOS ═════════════════
    Task<ResultadoPaginado<SalidaDTO>> ObtenerPaginadoAsync(
        int pagina = 1, int tamano = 25, string? filtroTexto = null);

    Task<ResultadoPaginado<SalidaDTO>> ObtenerPaginadoConFiltrosAsync(
        FiltroMovimientoDTO filtro, int pagina = 1, int tamano = 25);

    Task<SalidaDTO?> ObtenerPorIdAsync(int id);

    Task<int> ObtenerSiguienteNumeroAsync(int anio);

    Task<bool> EsDocumentoVigenteAsync(int salidaId);

    // ═════════════════ CATÁLOGOS ═════════════════
    Task<List<EstadoDTO>> ObtenerEstadosAsync();

    Task<ResultadoPaginado<SolicitudPendienteEntregaDTO>> ObtenerSolicitudesAprobadasAsync(
        int pagina = 1, int tamano = 10, string? filtro = null);

    Task<List<SalidaDetalleDTO>> ObtenerLineasSolicitudAsync(int solicitudId);

    Task<ResultadoPaginado<SalidaDetalleDTO>> BuscarArticulosDevolutivosAsync(
        string? filtro = null, int pagina = 1, int tamano = 15);

    Task<ResultadoPaginado<PlacaDisponibleDTO>> BuscarPlacasDisponiblesAsync(
        string? filtro = null, int pagina = 1, int tamano = 15);

    // ═════════════════ ESCRITURA ═════════════════
    Task<int> CrearEntregaAsync(SalidaDTO dto);
    Task ActualizarAsync(SalidaDTO dto);
    Task<int> AprobarConsumoAsync(int id);
    Task<int> AprobarDevolutivoAsync(int id);
    Task AnularAsync(int id, string motivo);
    Task EliminarBorradorAsync(int id);
    Task EliminarLineaAsync(int salidaId, int detalleId);

    // ═════════════════ CADENA A22 / A23 ═════════════════
    Task<ResultadoPaginado<DevolutivoDTO>> ObtenerCadenaPaginadoAsync(
        int pagina = 1, int tamano = 25, string? filtro = null);

    Task<ResultadoPaginado<DevolutivoDTO>> ObtenerDocumentosA22PaginadoAsync(
        int pagina = 1, int tamano = 15, string? filtro = null);

    // ═════════════════ DASHBOARD DEVOLUTIVOS ═════════════════
    Task<ResultadoPaginado<DevolutivoPlacaDTO>> ObtenerDevolutivosPorPlacaPaginadoAsync(
        int pagina = 1, int tamano = 50, string? filtro = null, int? salidaId = null);

    Task<DevolutivoResumenDTO> ObtenerResumenDevolutivosAsync();

    Task<List<DevolutivoMovimientoDTO>> ObtenerHojaRutaPlacaAsync(string placa);
}
