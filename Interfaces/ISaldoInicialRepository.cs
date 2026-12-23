using Almacen.DTOs;
using Almacen.Helpers;

namespace Almacen.Interfaces;

public interface ISaldoInicialRepository
{
    Task<ResultadoPaginado<ActaAperturaDTO>> ListarAsync(int pagina = 1, int tamano = 25, string? filtro = null);
    Task<ActaAperturaDTO?> ObtenerPorIdAsync(int id);
    Task<int> ObtenerSiguienteNumeroAsync(int anio);
    Task<int> CrearAsync(ActaAperturaDTO dto);
    Task ActualizarAsync(ActaAperturaDTO dto);
    Task AprobarAsync(int id);
    Task AnularAsync(int id, string motivo);
    Task<List<BienActaDTO>> BuscarBienesPorCodigosAsync(IEnumerable<string> codigos);
    Task<HashSet<string>> BuscarPlacasExistentesAsync(IEnumerable<string> placas);


    // ← ahora recibe el tipo: null = todos, "consumo" o "devolutivo"
    Task<ResultadoPaginado<EntradaDetalleDTO>> BuscarArticulosAsync(
        string? filtro, string? tipo, int pagina = 1, int tamano = 15);

    Task<List<UbicacionDTO>> ListarBodegasAsync();
}
