namespace Almacen.DTOs;

public class ImportacionEntradaDTO
{
    public string Archivo { get; set; } = "";
    public int Paginas { get; set; }

    public string? Factura { get; set; }
    public DateTime? FechaFactura { get; set; }
    public string? ProveedorNit { get; set; }
    public string? ProveedorNombre { get; set; }

    public List<ImportacionEntradaLineaDTO> Lineas { get; set; } = new();
    public List<string> Advertencias { get; set; } = new();
    public List<string> Errores { get; set; } = new();

    public decimal? TotalPdf { get; set; }
    public decimal TotalCalculado { get; set; }
    public decimal TotalUnidades { get; set; }

    public int TotalValidas => Lineas.Count(l => l.BienId > 0 && l.Cantidad > 0);
    public bool HayPendientes => Lineas.Any(l => l.BienId <= 0);
    public bool Cuadra => TotalPdf is null || Math.Abs(TotalPdf.Value - TotalCalculado) <= 1m;
    public bool PuedeImportar => Lineas.Count > 0 && !HayPendientes && Cuadra;
}

public class ImportacionEntradaLineaDTO
{
    public int Fila { get; set; }
    public int Pagina { get; set; }

    /// <summary>Código tal como salió del PDF (puede venir truncado).</summary>
    public string? CodigoOriginal { get; set; }

    /// <summary>Solo dígitos, para buscar en bienes.</summary>
    public string? Codigo { get; set; }

    public string? Descripcion { get; set; }
    public string? UnidadMedida { get; set; }
    public string? TipoBien { get; set; }

    public decimal Cantidad { get; set; }
    public decimal ValorUnitario { get; set; }
    public decimal Iva { get; set; }
    public decimal ValorTotal { get; set; }

    public int? BienId { get; set; }
    public string? Error { get; set; }

    /// <summary>Sugerencias cuando el código no coincide exacto (p. ej. "156").</summary>
    public List<EntradaDetalleDTO> Candidatos { get; set; } = new();
}
