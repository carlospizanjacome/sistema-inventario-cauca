using System.Collections.Generic;
using System.Threading.Tasks;
using Almacen.DTOs;
using Almacen.Helpers;

namespace Almacen.Interfaces;

public interface ISolicitudRepository
{
    Task<ResultadoPaginado<SolicitudDTO>> ObtenerPaginadoAsync(
        int pagina = 1, int tamano = 25, string? filtroTexto = null);

    Task<ResultadoPaginado<SolicitudDTO>> ObtenerPaginadoConFiltrosAsync(
        FiltroSolicitudDTO filtro, int pagina = 1, int tamano = 25);

    // ─── Aprobación ───
    Task<ResultadoPaginado<SolicitudDTO>> ObtenerPendientesAprobacionAsync(
        FiltroSolicitudDTO filtro, int pagina = 1, int tamano = 25);

    Task<bool> AprobarAsync(
        int solicitudId, IEnumerable<SolicitudDetalleDTO> lineas, string? observaciones);

    // ─── Documento ───
    Task<SolicitudDTO?> ObtenerPorIdAsync(int id);
    Task<int> ObtenerSiguienteNumeroAsync(int anio);

    Task<int> CrearDocumentoAsync(SolicitudDTO dto);
    Task<bool> ActualizarDocumentoAsync(SolicitudDTO dto);
    Task AnularAsync(int id, string motivo);

    // ─── Líneas ───
    Task<int> AgregarLineaAsync(int solicitudId, SolicitudDetalleDTO linea);
    Task ActualizarCantidadAsync(int detalleId, decimal cantidad);

    Task ActualizarCantidadEntregadaAsync(int detalleId, decimal cantidadEntregada);

    Task ActualizarValorUnitarioAsync(int detalleId, decimal valorUnitario);
    Task<bool> EliminarLineaAsync(int detalleId);

    Task<SolicitudDetalleDTO?> ObtenerBienPorCodigoAsync(string codigo);

    Task CambiarEstadoAsync(int id, string estado, int? usuarioId = null);


    // ─── Buscador del modal ───
    Task<ResultadoPaginado<SolicitudDetalleDTO>> BuscarArticulosParaSolicitudAsync(
        string? filtro, string? tipoBien, int pagina = 1, int tamano = 15);

}
