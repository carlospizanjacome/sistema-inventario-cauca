using Almacen.DTOs;
using Almacen.Helpers;

namespace Almacen.Interfaces;

public interface IDevolucionRepository
{
    Task<List<DevolucionDetalleDTO>> ObtenerPendientesAsync(int salidaId);
    Task<ResultadoPaginado<DevolucionDTO>> ObtenerPaginadoAsync(int pagina, int tamano, string? filtro);
    Task<DevolucionDTO?> ObtenerPorIdAsync(int id);
    Task<int> CrearAsync(DevolucionDTO dto);          // borrador, sin número
    Task ActualizarAsync(DevolucionDTO dto);          // solo borrador
    Task<int> AprobarAsync(int id);                   // consecutivo A23
    Task AnularAsync(int id, string motivo);
    Task<List<HojaRutaMovimientoDTO>> ObtenerHojaRutaAsync(string placa);
    Task<DevolucionDTO?> ObtenerPorSalidaAsync(int salidaId);

}
