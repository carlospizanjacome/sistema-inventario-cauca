namespace Almacen.DTOs;

public class KardexReporteDTO
{
    public int BienId { get; set; }
    public string Codigo { get; set; } = "";
    public string Nombre { get; set; } = "";
    public string UnidadMedida { get; set; } = "";
    public string TipoBien { get; set; } = "";
    public string CentroCostos { get; set; } = "";

    public decimal SaldoInicialCantidad { get; set; }
    public decimal SaldoInicialValor { get; set; }
    public decimal SaldoInicialCpp { get; set; }

    public List<KardexReporteLineaDTO> Lineas { get; set; } = new();

    public decimal TotalEntradasCantidad => Lineas.Sum(x => x.EntradaCantidad);
    public decimal TotalEntradasValor => Lineas.Sum(x => x.EntradaValorTotal);
    public decimal TotalSalidasCantidad => Lineas.Sum(x => x.SalidaCantidad);
    public decimal TotalSalidasValor => Lineas.Sum(x => x.SalidaValorTotal);
    public decimal SaldoFinalCantidad => Lineas.Count > 0 ? Lineas[^1].SaldoCantidad : SaldoInicialCantidad;
    public decimal SaldoFinalValor => Lineas.Count > 0 ? Lineas[^1].SaldoValor : SaldoInicialValor;
    public decimal SaldoFinalCpp => Lineas.Count > 0 ? Lineas[^1].SaldoCpp : SaldoInicialCpp;
}

public class KardexReporteLineaDTO
{
    public DateTime? Fecha { get; set; }
    public string Documento { get; set; } = "";
    public string Tipo { get; set; } = "";
    public string Detalle { get; set; } = "";

    public decimal EntradaCantidad { get; set; }
    public decimal EntradaValorUnitario { get; set; }
    public decimal EntradaValorTotal { get; set; }

    public decimal SalidaCantidad { get; set; }
    public decimal SalidaValorUnitario { get; set; }
    public decimal SalidaValorTotal { get; set; }

    public decimal SaldoCantidad { get; set; }
    public decimal SaldoCpp { get; set; }
    public decimal SaldoValor { get; set; }
}
