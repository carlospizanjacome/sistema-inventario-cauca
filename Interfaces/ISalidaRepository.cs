using Almacen.DTOs;
using Almacen.Helpers;

namespace Almacen.Interfaces;

public interface ISalidaRepository
{
    Task<ResultadoPaginado<SalidaDTO>> ObtenerPaginadoAsync(
        int pagina = 1, int tamano = 25, string? filtroTexto = null);

    Task<ResultadoPaginado<SalidaDTO>> ObtenerPaginadoConFiltrosAsync(
        FiltroMovimientoDTO filtro, int pagina = 1, int tamano = 25);

    Task<SalidaDTO?> ObtenerPorIdAsync(int id);

    Task<int> ObtenerSiguienteNumeroAsync(int anio);

    /// <summary>Solicitudes aprobadas pendientes de entrega, paginadas y con búsqueda.</summary>
    Task<ResultadoPaginado<SolicitudPendienteEntregaDTO>> ObtenerSolicitudesAprobadasAsync(
        int pagina = 1, int tamano = 15, string? filtroTexto = null);

    /// <summary>Líneas aprobadas (cantidad_aprobada &gt; 0) de una solicitud.</summary>
    Task<List<SalidaDetalleDTO>> ObtenerLineasSolicitudAsync(int solicitudId);

    /// <summary>Crea cabecera + líneas y descuenta stock, todo en una transacción.</summary>
    Task<int> CrearEntregaAsync(SalidaDTO dto);

    /// <summary>Anula, devuelve el stock y regresa la solicitud a 'aprobada'.</summary>
    Task AnularAsync(int id, string motivo);

    Task<List<EstadoSalidaDTO>> ObtenerEstadosAsync();
}
