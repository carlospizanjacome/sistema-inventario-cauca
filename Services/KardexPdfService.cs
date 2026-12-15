using System.Globalization;
using Almacen.DTOs;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;

namespace Almacen.Services;

/// <summary>Kárdex mensual consolidado — una sola tabla con todos los bienes.</summary>
public class KardexPdfService : PdfEstandar
{
    private static readonly CultureInfo Cop = CultureInfo.GetCultureInfo("es-CO");

    public byte[] Generar(IReadOnlyList<KardexReporteDTO> bienes, DateTime desde, DateTime hasta, string usuario)
    {
        var desdeTxt = desde.ToString("dd/MM/yyyy");
        var hastaTxt = hasta.AddDays(-1).ToString("dd/MM/yyyy");

        return Construir(page =>
        {
            EncabezadoFormato(page, "KÁRDEX DE BIENES DE CONSUMO");
            PieSistema(page, "Kárdex");

            page.Content().PaddingTop(4).Column(col =>
            {
                col.Item().Text($"Período: {desdeTxt} al {hastaTxt}").FontSize(7).Bold();
                col.Item().Text($"Generado por: {usuario}").FontSize(6.5f);

                if (bienes.Count == 0)
                {
                    col.Item().PaddingTop(6).Text("No hay movimientos en el período seleccionado.").FontSize(8);
                    return;
                }

                col.Item().PaddingTop(3).Table(t =>
                {
                    t.ColumnsDefinition(c =>
                    {
                        c.ConstantColumn(42);
                        c.RelativeColumn(1.5f);
                        c.ConstantColumn(48);
                        c.RelativeColumn(2.2f);
                        c.ConstantColumn(40);
                        c.ConstantColumn(26);
                        c.ConstantColumn(42);
                        c.ConstantColumn(46);
                        c.ConstantColumn(26);
                        c.ConstantColumn(42);
                        c.ConstantColumn(46);
                        c.ConstantColumn(26);
                        c.ConstantColumn(42);
                        c.ConstantColumn(46);
                    });

                    void Head(string s, uint span = 1)
                    {
                        if (span > 1)
                        {
                            t.Cell().ColumnSpan(span).Background("#EDEDED").Border(1).Padding(2)
                                .AlignCenter().Text(s).FontSize(5.6f).Bold();
                        }
                        else
                        {
                            t.Cell().Background("#EDEDED").Border(1).Padding(2)
                                .AlignCenter().Text(s).FontSize(5.6f).Bold();
                        }
                    }

                    void Cel(string s, bool der = false)
                    {
                        var cell = t.Cell().Border(1).Padding(2);
                        if (der) cell = cell.AlignRight();
                        cell.Text(s ?? "").FontSize(5.8f);
                    }

                    Head("", 5);
                    Head("ENTRADAS", 3);
                    Head("SALIDAS", 3);
                    Head("SALDO", 3);

                    Head("FECHA"); Head("DOCUMENTO"); Head("CÓDIGO"); Head("BIEN"); Head("TIPO");
                    Head("CANT."); Head("V. UNIT."); Head("V. TOTAL");
                    Head("CANT."); Head("V. UNIT."); Head("V. TOTAL");
                    Head("CANT."); Head("V. UNIT."); Head("V. TOTAL");

                    foreach (var b in bienes)
                    {
                        // Saldo inicial del bien
                        Cel(desdeTxt); Cel("S/I"); Cel(b.Codigo); Cel(b.Nombre); Cel("—");
                        Cel(""); Cel(""); Cel("");
                        Cel(""); Cel(""); Cel("");
                        Cel(b.SaldoInicialCantidad.ToString("N2", Cop), true);
                        Cel(b.SaldoInicialCpp.ToString("N2", Cop), true);
                        Cel(b.SaldoInicialValor.ToString("N2", Cop), true);

                        foreach (var l in b.Lineas)
                        {
                            Cel(l.Fecha?.ToString("dd/MM/yyyy") ?? "");
                            Cel(l.Documento);
                            Cel(b.Codigo);
                            Cel(b.Nombre);
                            Cel(l.Tipo);
                            Cel(l.EntradaCantidad == 0 ? "" : l.EntradaCantidad.ToString("N2", Cop), true);
                            Cel(l.EntradaValorUnitario == 0 ? "" : l.EntradaValorUnitario.ToString("N2", Cop), true);
                            Cel(l.EntradaValorTotal == 0 ? "" : l.EntradaValorTotal.ToString("N2", Cop), true);
                            Cel(l.SalidaCantidad == 0 ? "" : l.SalidaCantidad.ToString("N2", Cop), true);
                            Cel(l.SalidaValorUnitario == 0 ? "" : l.SalidaValorUnitario.ToString("N2", Cop), true);
                            Cel(l.SalidaValorTotal == 0 ? "" : l.SalidaValorTotal.ToString("N2", Cop), true);
                            Cel(l.SaldoCantidad.ToString("N2", Cop), true);
                            Cel(l.SaldoCpp.ToString("N2", Cop), true);
                            Cel(l.SaldoValor.ToString("N2", Cop), true);
                        }
                    }

                    var totEntCant = bienes.Sum(x => x.TotalEntradasCantidad);
                    var totEntVal = bienes.Sum(x => x.TotalEntradasValor);
                    var totSalCant = bienes.Sum(x => x.TotalSalidasCantidad);
                    var totSalVal = bienes.Sum(x => x.TotalSalidasValor);

                    t.Cell().ColumnSpan(5).Border(1).Padding(2).AlignRight()
                        .Text("TOTALES DEL PERÍODO").FontSize(6).Bold();
                    t.Cell().Border(1).Padding(2).AlignRight().Text(totEntCant.ToString("N2", Cop)).FontSize(6).Bold();
                    t.Cell().Border(1).Padding(2).Text("").FontSize(6);
                    t.Cell().Border(1).Padding(2).AlignRight().Text(totEntVal.ToString("N2", Cop)).FontSize(6).Bold();
                    t.Cell().Border(1).Padding(2).AlignRight().Text(totSalCant.ToString("N2", Cop)).FontSize(6).Bold();
                    t.Cell().Border(1).Padding(2).Text("").FontSize(6);
                    t.Cell().Border(1).Padding(2).AlignRight().Text(totSalVal.ToString("N2", Cop)).FontSize(6).Bold();
                    t.Cell().Border(1).Padding(2).Text("").FontSize(6);
                    t.Cell().Border(1).Padding(2).Text("").FontSize(6);
                    t.Cell().Border(1).Padding(2).Text("").FontSize(6);
                });

                col.Item().PaddingTop(24).Row(r =>
                {
                    r.RelativeItem().PaddingRight(16).Column(c => LineaFirma(c, "ALMACENISTA — nombre, cargo y firma"));
                    r.RelativeItem().PaddingLeft(16).Column(c => LineaFirma(c, "RESPONSABLE DE ALMACÉN E INVENTARIOS — nombre, cargo y firma"));
                });
            });
        });
    }
}
