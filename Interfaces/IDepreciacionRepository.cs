using Almacen.DTOs;
using Almacen.Helpers;

namespace Almacen.Interfaces;

public interface IDepreciacionRepository
{
    // ── Listado ───────────────────────────────────────────────
    Task<ResultadoPaginado<BienDepreciacionDTO>> ObtenerResumenBienesPaginadoAsync(
        int pagina, int tamano, string? filtroTexto, string? filtroEstado);

    /// <summary>Totales (no solo de la página) sobre el mismo filtro del listado.</summary>
    Task<TotalesDepreciacionDTO> ObtenerTotalesAsync(string? filtroTexto, string? filtroEstado);

    /// <summary>Cuántos devolutivos NO entran al cálculo y por qué.</summary>
    Task<DiagnosticoDepreciacionDTO> ObtenerDiagnosticoAsync();

    // ── Cálculo por período (toda la institución) ─────────────
    /// <summary>
    /// Calcula la depreciación hasta el período indicado. Es idempotente: no modifica
    /// filas ya calculadas ni períodos CONTABILIZADOS/CERRADOS; solo completa lo que falta.
    /// </summary>
    Task<ResultadoCalculoPeriodoDTO> EjecutarCalculoPeriodoAsync(int anio, int mes);

    Task<IEnumerable<PeriodoDepreciacionDTO>> ObtenerPeriodosAsync();
    Task ContabilizarPeriodoAsync(int anio, int mes);
    Task CerrarPeriodoAsync(int anio, int mes);
    Task<IEnumerable<ComprobanteDepreciacionDTO>> ObtenerComprobanteAsync(int anio, int mes);

    // ── Histórico por bien ────────────────────────────────────
    Task<IEnumerable<DepreciacionDTO>> ObtenerHistoricoAsync(int bienId);
}