using System.Globalization;
using System.Text;
using Almacen.DTOs;

namespace Almacen.Services;

/// <summary>Exporta el Kárdex a CSV (abre en Excel: separador ; y BOM UTF-8).</summary>
public class KardexExcelService
{
    private static readonly CultureInfo Cop = CultureInfo.GetCultureInfo("es-CO");

    public byte[] Generar(IReadOnlyList<KardexReporteDTO> bienes, DateTime desde, DateTime hasta)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"KÁRDEX DE BIENES DE CONSUMO;Período:;{desde:dd/MM/yyyy} al {hasta.AddDays(-1):dd/MM/yyyy}");
        sb.AppendLine();
        sb.AppendLine("BIEN;CÓDIGO;UNIDAD;FECHA;DOCUMENTO;DETALLE;" +
                      "ENTRADA CANT.;ENTRADA V.UNIT.;ENTRADA V.TOTAL;" +
                      "SALIDA CANT.;SALIDA V.UNIT.;SALIDA V.TOTAL;" +
                      "SALDO CANT.;SALDO V.UNIT.;SALDO V.TOTAL");

        foreach (var b in bienes)
        {
            sb.AppendLine(string.Join(';',
                Q(b.Nombre), Q(b.Codigo), Q(b.UnidadMedida), desde.ToString("dd/MM/yyyy"), "S/I", "Saldo inicial",
                "", "", "",
                "", "", "",
                b.SaldoInicialCantidad.ToString("N2", Cop),
                b.SaldoInicialCpp.ToString("N2", Cop),
                b.SaldoInicialValor.ToString("N2", Cop)));

            foreach (var l in b.Lineas)
            {
                sb.AppendLine(string.Join(';',
                    Q(b.Nombre), Q(b.Codigo), Q(b.UnidadMedida),
                    l.Fecha?.ToString("dd/MM/yyyy") ?? "", Q(l.Documento), Q(l.Detalle),
                    N(l.EntradaCantidad), N(l.EntradaValorUnitario), N(l.EntradaValorTotal),
                    N(l.SalidaCantidad), N(l.SalidaValorUnitario), N(l.SalidaValorTotal),
                    l.SaldoCantidad.ToString("N2", Cop),
                    l.SaldoCpp.ToString("N2", Cop),
                    l.SaldoValor.ToString("N2", Cop)));
            }

            sb.AppendLine(string.Join(';',
                Q(b.Nombre), Q(b.Codigo), Q(b.UnidadMedida), "", "", "TOTALES DEL PERÍODO",
                b.TotalEntradasCantidad.ToString("N2", Cop), "", b.TotalEntradasValor.ToString("N2", Cop),
                b.TotalSalidasCantidad.ToString("N2", Cop), "", b.TotalSalidasValor.ToString("N2", Cop),
                b.SaldoFinalCantidad.ToString("N2", Cop),
                b.SaldoFinalCpp.ToString("N2", Cop),
                b.SaldoFinalValor.ToString("N2", Cop)));
            sb.AppendLine();
        }

        return Encoding.UTF8.GetPreamble()
            .Concat(Encoding.UTF8.GetBytes(sb.ToString()))
            .ToArray();
    }

    private static string Q(string? s)
        => (s ?? "").Replace(";", ",").Replace("\r", " ").Replace("\n", " ");

    private static string N(decimal v)
        => v == 0 ? "" : v.ToString("N2", Cop);
}
