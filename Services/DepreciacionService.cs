using Almacen.DTOs;
using Almacen.Interfaces;

namespace Almacen.Services;

public class DepreciacionService
{
    private readonly IDepreciacionRepository _repo;

    public DepreciacionService(IDepreciacionRepository repo)
    {
        _repo = repo;
    }

    public async Task<ResultadoDepreciacionDTO> CalcularDepreciacionAsync()
    {
        var resultado = new ResultadoDepreciacionDTO
        {
            FechaEjecucion = DateTime.Now
        };

        try
        {
            // 1. Contamos cuántos bienes hay en total
            resultado.TotalBienes = await _repo.ContarBienesDepreciablesAsync();

            // 2. Ejecutamos el cálculo masivo directo en la base de datos (ULTRA RÁPIDO)
            var afectados = await _repo.EjecutarCalculoMasivoAsync();

            resultado.BienesCalculados = afectados;
            resultado.BienesOmitidos = resultado.TotalBienes - afectados;
        }
        catch (Exception ex)
        {
            resultado.Advertencias.Add($"Error al calcular depreciación masiva: {ex.Message}");
        }

        return resultado;
    }
}