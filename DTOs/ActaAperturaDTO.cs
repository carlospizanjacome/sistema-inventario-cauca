using System.Globalization;

namespace Almacen.DTOs;

public class ActaAperturaDTO
{
    public int Id { get; set; }
    public int Numero { get; set; }
    public int Anio { get; set; }
    public string NumeroCompleto => $"{Numero}/{Anio}";

    public DateTime FechaCorte { get; set; } = DateTime.Today;

    public int? BodegaId { get; set; }
    public string? BodegaNombre { get; set; }

    public int? DependenciaId { get; set; }
    public string? DependenciaNombre { get; set; }

    public int? ResponsableId { get; set; }
    public string? ResponsableNombre { get; set; }

    public string? Observaciones { get; set; }

    public string Estado { get; set; } = "BORRADOR";
    public bool Anulada { get; set; }
    public string? AnuladaMotivo { get; set; }
    public DateTime? AnuladaFecha { get; set; }
    public int? AnuladaPor { get; set; }

    public int? InstitucionId { get; set; }
    public int? UsuarioRegistraId { get; set; }

    public DateTime? CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }

    public List<ActaAperturaDetalleDTO> Lineas { get; set; } = new();

    public int TotalLineas => Lineas?.Count ?? 0;
    public decimal TotalUnidades => Lineas?.Sum(l => l.Cantidad) ?? 0m;

    public decimal TotalValorListado { get; set; }

    public decimal TotalValor
        => TotalValorListado > 0
            ? TotalValorListado
            : (Lineas?.Sum(l => l.ValorTotal) ?? 0m);
}

public class ActaAperturaDetalleDTO
{
    public int Id { get; set; }
    public int ActaId { get; set; }

    public int BienId { get; set; }
    public string? BienCodigo { get; set; }
    public string? BienNombre { get; set; }
    public string? UnidadMedida { get; set; }

    /// <summary>consumo | devolutivo</summary>
    public string TipoBien { get; set; } = "consumo";

    public decimal Cantidad { get; set; }
    public decimal CostoUnitario { get; set; }

    /// <summary>Solo devolutivos.</summary>
    public string? Placa { get; set; }

    /// <summary>Solo devolutivos.</summary>
    public string? Serie { get; set; }

    /// <summary>Solo devolutivos.</summary>
    public string? Modelo { get; set; }

    /// <summary>Solo devolutivos.</summary>
    public DateTime? FechaAdquisicion { get; set; }

    /// <summary>Solo devolutivos.</summary>
    public DateTime? FechaEntrada { get; set; }

    public int Orden { get; set; }

    public decimal ValorTotal => Math.Round(Cantidad * CostoUnitario, 2);
}

public class BienActaDTO
{
    public int BienId { get; set; }
    public string Codigo { get; set; } = string.Empty;
    public string Nombre { get; set; } = string.Empty;
    public string? UnidadMedida { get; set; }
    public string TipoBien { get; set; } = "consumo";
    public decimal? StockActual { get; set; }
    public decimal? CostoPromedio { get; set; }
}

public class ImportacionSaldoInicialDTO
{
    public List<SaldoInicialLineaImportadaDTO> Lineas { get; set; } = new();
    public List<string> Errores { get; set; } = new();
    public bool Ok => Errores.Count == 0 && Lineas.Count > 0;
}

public class SaldoInicialLineaImportadaDTO
{
    public string Codigo { get; set; } = string.Empty;
    public decimal Cantidad { get; set; }
    public decimal CostoUnitario { get; set; }

    /// <summary>Opcional; obligatorio para devolutivos.</summary>
    public string? Placa { get; set; }

    /// <summary>Opcional; obligatorio para devolutivos.</summary>
    public string? Serie { get; set; }

    public string? Modelo { get; set; }
    public DateTime? FechaAdquisicion { get; set; }
    public DateTime? FechaEntrada { get; set; }
    public string? Periodo { get; set; }
    public string? Estado { get; set; }

    public string? Descripcion { get; set; }
}
