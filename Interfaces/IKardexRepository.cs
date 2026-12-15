using Almacen.DTOs;
using Almacen.Helpers;

namespace Almacen.Interfaces;

public interface IKardexRepository
{
    // ── Bienes de consumo (catálogo) ──
    Task<IEnumerable<BienConsumoDTO>> ObtenerBienesConsumoAsync();
    Task<BienConsumoDTO?> ObtenerBienConsumoPorIdAsync(int id);
    Task<int> CrearBienConsumoAsync(BienConsumoDTO dto);
    Task<bool> ActualizarBienConsumoAsync(BienConsumoDTO dto);
    Task<bool> EliminarBienConsumoAsync(int id);
    Task<bool> ExisteCodigoConsumoAsync(string codigo, int? excluirId = null);

    Task<ResultadoPaginado<BienConsumoDTO>> ObtenerBienesConsumoPaginadoAsync(
        int pagina = 1,
        int tamano = 25,
        string? filtroTexto = null,
        int? categoriaId = null,
        bool? soloBajoStock = null);

    // ── Kardex ──
    Task<ResultadoPaginado<MovimientoConsumoDTO>> ObtenerMovimientosPaginadosAsync(
        int pagina = 1,
        int tamano = 25,
        string? filtroTexto = null,
        int? bienId = null,
        string? tipoMovimiento = null,
        DateTime? fechaDesde = null,
        DateTime? fechaHasta = null);

    Task<IEnumerable<MovimientoConsumoDTO>> ObtenerMovimientosAsync(int? bienId = null);
    Task<IEnumerable<MovimientoConsumoDTO>> ObtenerKardexAsync(int bienId);
    Task<int> RegistrarMovimientoAsync(MovimientoConsumoDTO dto);

    // ── Reporte mensual de Kárdex ──
    Task<List<KardexReporteDTO>> ObtenerReporteAsync(DateTime desde, DateTime hasta, int? bienId = null);

    // ── Alertas ──
    Task<IEnumerable<BienConsumoDTO>> ObtenerBajoStockMinimoAsync();

    Task<CompromisoDTO> VerificarCompromisoConsumoAsync(int bienId);
}
