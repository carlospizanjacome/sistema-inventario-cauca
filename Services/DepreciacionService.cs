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

    /// <summary>
    /// Calcula la depreciación de toda la institución hasta el período indicado.
    /// Es idempotente: solo completa lo que falta y respeta períodos contabilizados/cerrados.
    /// </summary>
    public async Task<ResultadoDepreciacionDTO> CalcularDepreciacionAsync(int anio, int mes)
    {
        var resultado = new ResultadoDepreciacionDTO
        {
            Anio = anio,
            Mes = mes,
            FechaEjecucion = DateTime.Now
        };

        try
        {
            var r = await _repo.EjecutarCalculoPeriodoAsync(anio, mes);
            resultado.FilasInsertadas = r.FilasInsertadas;
            resultado.BienesEnPeriodo = r.BienesEnPeriodo;
            resultado.DepreciacionPeriodo = r.DepreciacionPeriodo;
        }
        catch (Exception ex)
        {
            resultado.Advertencias.Add($"Error al calcular la depreciación {mes:00}/{anio}: {ex.Message}");
        }

        return resultado;
    }
}