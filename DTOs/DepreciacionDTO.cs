namespace Almacen.DTOs;

public class DepreciacionDTO
{
    public int Id { get; set; }
    public int BienId { get; set; }
    public int PeriodoAnio { get; set; }
    public int PeriodoMes { get; set; }
    public decimal ValorInicial { get; set; }
    public decimal ValorResidual { get; set; }
    public decimal DepreciacionMes { get; set; }
    public decimal DepreciacionAcumulada { get; set; }
    public decimal ValorNeto { get; set; }

    // Navegación
    public string? BienCodigo { get; set; }
    public string? BienNombre { get; set; }
    public string? CategoriaNombre { get; set; }
    public string? VidaUtilDescripcion { get; set; }
    public int? VidaUtilMeses { get; set; }
    public DateTime? FechaAdquisicion { get; set; }
}

// DTO de resumen por bien (vista principal)
public class BienDepreciacionDTO
{
    public int BienId { get; set; }
    public string Codigo { get; set; } = string.Empty;
    public string Nombre { get; set; } = string.Empty;
    public string? CategoriaNombre { get; set; }
    public DateTime? FechaAdquisicion { get; set; }
    /// <summary>Puesta en servicio. Si es null, la depreciación inicia en la fecha de adquisición.</summary>
    public DateTime? FechaServicio { get; set; }
    public int? VidaUtilMeses { get; set; }
    public decimal ValorInicial { get; set; }
    public decimal ValorResidual { get; set; }
    public decimal DepreciacionMensual { get; set; }
    public decimal DepreciacionAcumulada { get; set; }
    public decimal ValorNeto { get; set; }
    public int MesesTranscurridos { get; set; }
    public decimal PorcentajeDepreciado { get; set; }
    public bool CompletamenteDepreciado { get; set; }
}

// ─────────────────────────────────────────────────────────────
// Períodos, totales, diagnóstico y comprobante
// ─────────────────────────────────────────────────────────────

/// <summary>Resultado de ejecutar el cálculo de un período.</summary>
public class ResultadoCalculoPeriodoDTO
{
    /// <summary>Filas nuevas insertadas en esta ejecución (0 si ya estaba calculado).</summary>
    public int FilasInsertadas { get; set; }
    public int BienesAfectados { get; set; }
    /// <summary>Bienes con depreciación registrada en el período consultado.</summary>
    public int BienesEnPeriodo { get; set; }
    /// <summary>Total de depreciación del período (suma de depreciacion_mes).</summary>
    public decimal DepreciacionPeriodo { get; set; }
}

public class PeriodoDepreciacionDTO
{
    public int Anio { get; set; }
    public int Mes { get; set; }
    /// <summary>CALCULADO, CONTABILIZADO o CERRADO.</summary>
    public string Estado { get; set; } = "CALCULADO";
    public int TotalBienes { get; set; }
    public decimal TotalDepreciacion { get; set; }
    public string? CalculadoPor { get; set; }
    public DateTime? CalculadoEn { get; set; }
    public string? ContabilizadoPor { get; set; }
    public DateTime? ContabilizadoEn { get; set; }
    public string? CerradoPor { get; set; }
    public DateTime? CerradoEn { get; set; }

    public bool EstaBloqueado => Estado is "CONTABILIZADO" or "CERRADO";
}

public class TotalesDepreciacionDTO
{
    public decimal ValorHistorico { get; set; }
    public decimal DepreciacionAcumulada { get; set; }
    public decimal ValorNeto { get; set; }
}

/// <summary>Conteos para detectar bienes que NO entran al cálculo y por qué.</summary>
public class DiagnosticoDepreciacionDTO
{
    public int TotalDevolutivos { get; set; }
    public int SinClasificar { get; set; }      // vida_util_id nulo
    public int ClaseNoDepreciable { get; set; } // terrenos, en curso, históricos, etc.
    public int SinVidaUtil { get; set; }        // clase depreciable pero vida útil = 0
    public int SinValor { get; set; }
    public int SinFecha { get; set; }
    public int ClaseNoImputable { get; set; }   // asignados a una fila de grupo/contracuenta/bodega

    /// <summary>
    /// Bienes DISTINTOS con algún dato incompleto que impide depreciarlos (calculado en SQL con OR,
    /// porque un mismo bien puede estar en varias categorías: sin valor y sin fecha a la vez).
    /// NO incluye ClaseNoDepreciable (terrenos, históricos, etc.): es una situación normal.
    /// </summary>
    public int TotalConProblemas { get; set; }
}

/// <summary>Línea del comprobante contable de depreciación de un período.</summary>
public class ComprobanteDepreciacionDTO
{
    public string? CuentaGasto { get; set; }     // Débito  (5.3.60.xx)
    public string? CuentaDepAcum { get; set; }   // Crédito (1.6.85.xx)
    public int? DependenciaId { get; set; }
    public int Bienes { get; set; }
    public decimal Valor { get; set; }
}

// DTO de resultado del cálculo (usado por DepreciacionService)
public class ResultadoDepreciacionDTO
{
    public int Anio { get; set; }
    public int Mes { get; set; }
    public int FilasInsertadas { get; set; }
    public int BienesEnPeriodo { get; set; }
    public decimal DepreciacionPeriodo { get; set; }
    public DateTime FechaEjecucion { get; set; }
    public List<string> Advertencias { get; set; } = new();
}