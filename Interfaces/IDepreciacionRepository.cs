using Almacen.DTOs;
using Almacen.Helpers;

namespace Almacen.Interfaces;

public interface IDepreciacionRepository
{
    // Nuevo método paginado (rápido)
    Task<ResultadoPaginado<BienDepreciacionDTO>> ObtenerResumenBienesPaginadoAsync(int pagina, int tamano, string? filtroTexto, string? filtroEstado);

    // Nuevo método masivo (1 segundo en lugar de 10)
    Task<int> EjecutarCalculoMasivoAsync();

    // Métodos del histórico
    Task<IEnumerable<DepreciacionDTO>> ObtenerHistoricoAsync(int bienId);
    Task<DepreciacionDTO?> ObtenerUltimoPeriodoAsync(int bienId);
    Task GuardarDepreciacionAsync(int bienId, IEnumerable<DepreciacionDTO> registros);
    Task ActualizarCamposBienAsync(int bienId, decimal depreciacionAcumulada, decimal valorNeto);
    Task<int> ContarBienesDepreciablesAsync();
}