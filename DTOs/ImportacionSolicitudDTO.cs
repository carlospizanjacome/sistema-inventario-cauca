namespace Almacen.DTOs;

/// <summary>
/// Datos del encabezado de la solicitud que se copian a cada línea al importar.
/// Se toman del formulario (NO del Excel).
/// </summary>
public class DatosEncabezadoImportacion
{
    public DateTime FechaSolicitud { get; set; } = DateTime.Today;
    public string UnidadAdministrativa { get; set; } = "";
    public string Oficina { get; set; } = "";
    public string Solicitante { get; set; } = "";
}

public class ImportacionSolicitudDTO
{
    public string Archivo { get; set; } = "";

    // ── Encabezado (del formulario, no del Excel) ──
    public DateTime? FechaSolicitud { get; set; }
    public string? UnidadAdministrativa { get; set; }
    public string? Oficina { get; set; }
    public string? Solicitante { get; set; }

    // ── Compatibilidad con la pantalla anterior (ya no se resuelven por nombre) ──
    public DateTime? Fecha { get; set; }
    public string? DependenciaTexto { get; set; }
    public int? DependenciaId { get; set; }
    public string? OficinaTexto { get; set; }
    public int? OficinaId { get; set; }
    public string? FuncionarioTexto { get; set; }
    public string? FuncionarioCedula { get; set; }
    public string? Cargo { get; set; }
    public int? FuncionarioId { get; set; }

    public List<string> Errores { get; set; } = new();
    public List<string> Advertencias { get; set; } = new();
    public List<ImportacionSolicitudLineaDTO> Lineas { get; set; } = new();

    public int TotalValidas => Lineas.Count(l => l.EsValida);
    public decimal TotalUnidades => Lineas.Where(l => l.EsValida)
                                          .Sum(l => l.CantidadSolicitada);
    public decimal TotalValor => Lineas.Where(l => l.EsValida)
        .Sum(l => l.ValorTotal > 0
            ? l.ValorTotal
            : l.CantidadSolicitada * l.ValorUnitario);
}

public class ImportacionSolicitudLineaDTO
{
    public int Fila { get; set; }

    // ── Encabezado repetido por línea ──
    public DateTime? Fecha { get; set; }
    public string? UnidadAdministrativa { get; set; }
    public string? Oficina { get; set; }
    public string? Solicitante { get; set; }

    // ── Del Excel / del catálogo ──
    public string? Descripcion { get; set; }
    public decimal CantidadSolicitada { get; set; }
    public decimal CantidadEntregada { get; set; }
    public string? Codigo { get; set; }
    public decimal ValorUnitario { get; set; }
    public decimal ValorTotal { get; set; }

    public int BienId { get; set; }
    public string? UnidadMedida { get; set; }
    public string? TipoBien { get; set; }
    public bool EsValida { get; set; }
    public string? Error { get; set; }

    // ── Alias compatibles con código existente ──
    public decimal Cantidad => CantidadSolicitada;
    public string? Mensaje => Error;
}
