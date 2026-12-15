using Almacen.DTOs;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;

namespace Almacen.Services;

/// <summary>
/// CONTROL ENTRADA ALMACÉN — elementos ingresados al Almacén Municipal.
/// </summary>
public class EntradaPdfService : PdfEstandar
{
    public byte[] Generar(EntradaDTO e)
    {
        var lineas = e.Lineas ?? new List<EntradaDetalleDTO>();
        var totalUnidades = lineas.Sum(l => l.Cantidad);
        var totalBase = lineas.Sum(l => l.Cantidad * l.ValorUnitario);
        var totalValor = lineas.Sum(l => l.ValorTotal);

        var factura = string.IsNullOrWhiteSpace(e.Factura) ? "—" : e.Factura!;
        var fechaFac = (e.FechaExpedicion ?? e.Fecha)?.ToString("dd/MM/yyyy") ?? "";
        var fecha = e.Fecha?.ToString("dd/MM/yyyy") ?? "";
        var orden = string.IsNullOrWhiteSpace(e.OrdenCompra) ? "0" : e.OrdenCompra!;
        var nroEntrada = $"{e.Numero}/{e.Anio}";
        var nit = e.ProveedorNit ?? "";
        var nombreProv = e.ProveedorNombre ?? e.Proveedor ?? "";
        var nitNombre = string.IsNullOrWhiteSpace(nit)
            ? nombreProv
            : nit + "  -  " + nombreProv;

        return Construir(page =>
        {
            EncabezadoFormato(page, "Control Entrada Almacén");
            PieSistema(page, "Entradas");

            page.Content().PaddingTop(4).Column(col =>
            {
                // ── Cabecera de datos ──
                col.Item().Table(t =>
                {
                    t.ColumnsDefinition(c =>
                    {
                        c.RelativeColumn(2.2f);
                        c.ConstantColumn(70);
                        c.ConstantColumn(60);
                        c.ConstantColumn(62);
                        c.ConstantColumn(62);
                    });

                    void Cab(string s) => t.Cell().Border(1).Background("#EDEDED").Padding(2)
                        .AlignCenter().Text(s).FontSize(6).Bold();

                    void Val(string s)
                        => t.Cell().Border(1).Padding(2).AlignCenter().Text(s ?? "").FontSize(7);

                    Cab("FACTURA NRO.");
                    Cab("FECHA FAC.");
                    Cab("FECHA");
                    Cab("ORDEN COMPRA");
                    Cab("NRO ENTRADA");

                    Val(factura);
                    Val(fechaFac);
                    Val(fecha);
                    Val(orden);
                    Val(nroEntrada);
                });

                col.Item().Table(t =>
                {
                    t.ColumnsDefinition(c =>
                    {
                        c.ConstantColumn(68);
                        c.RelativeColumn();
                    });

                    t.Cell().Border(1).Background("#EDEDED").Padding(2)
                        .Text("NIT / NOMBRE").FontSize(6).Bold();
                    t.Cell().Border(1).Padding(2)
                        .Text(nitNombre).FontSize(7);
                });

                col.Item().PaddingVertical(4)
                    .Text("Fueron recibidos e ingresaron al ALMACÉN MUNICIPAL de la Alcaldía de Popayán, los elementos que se relacionan a continuación")
                    .FontSize(7);

                // ── Detalle ──
                col.Item().Table(t =>
                {
                    t.ColumnsDefinition(c =>
                    {
                        c.ConstantColumn(58);
                        c.RelativeColumn();
                        c.ConstantColumn(38);
                        c.ConstantColumn(64);
                        c.ConstantColumn(72);
                        c.ConstantColumn(34);
                        c.ConstantColumn(76);
                    });

                    void Cab(string s, bool der = false)
                    {
                        var cell = t.Cell().Border(1).Background("#EDEDED").Padding(2);
                        cell = der ? cell.AlignRight() : cell.AlignCenter();
                        cell.Text(s).FontSize(6).Bold();
                    }

                    Cab("CÓDIGO");
                    Cab("DESCRIPCIÓN");
                    Cab("CANT.");
                    Cab("VLR UNIT.", true);
                    Cab("V TOTAL", true);
                    Cab("IVA %");
                    Cab("V TOTAL + IVA", true);

                    foreach (var l in lineas)
                    {
                        var baseVal = l.Cantidad * l.ValorUnitario;

                        t.Cell().Border(1).Padding(2).Text(l.BienCodigo ?? "").FontSize(6.5f);
                        t.Cell().Border(1).Padding(2).Text(l.Descripcion ?? l.BienNombre ?? "").FontSize(6.5f);
                        t.Cell().Border(1).Padding(2).AlignRight().Text(l.Cantidad.ToString("0")).FontSize(6.5f);
                        t.Cell().Border(1).Padding(2).AlignRight().Text(l.ValorUnitario.ToString("N2")).FontSize(6.5f);
                        t.Cell().Border(1).Padding(2).AlignRight().Text(baseVal.ToString("N2")).FontSize(6.5f);
                        t.Cell().Border(1).Padding(2).AlignCenter().Text(l.Iva.ToString("0.##")).FontSize(6.5f);
                        t.Cell().Border(1).Padding(2).AlignRight().Text(l.ValorTotal.ToString("N2")).FontSize(6.5f);
                    }
                });

                // ── Totales ──
                col.Item().Table(t =>
                {
                    t.ColumnsDefinition(c =>
                    {
                        c.RelativeColumn();      // código + descripción
                        c.ConstantColumn(38);    // CANT
                        c.ConstantColumn(64);    // VLR UNIT (vacío)
                        c.ConstantColumn(72);    // V TOTAL
                        c.ConstantColumn(34);    // IVA % (vacío)
                        c.ConstantColumn(76);    // V TOTAL + IVA
                    });

                    t.Cell().Border(1).Padding(2).AlignRight().Text("TOTALES:").FontSize(7).Bold();
                    t.Cell().Border(1).Padding(2).AlignRight().Text(totalUnidades.ToString("N0")).FontSize(7).Bold();
                    t.Cell().Border(1).Padding(2).Text("").FontSize(7);
                    t.Cell().Border(1).Padding(2).AlignRight().Text(totalBase.ToString("N2")).FontSize(7).Bold();
                    t.Cell().Border(1).Padding(2).Text("").FontSize(7);
                    t.Cell().Border(1).Padding(2).AlignRight().Text(totalValor.ToString("N2")).FontSize(7).Bold();
                });


                // ── Observaciones ──
                col.Item().Table(t =>
                {
                    t.ColumnsDefinition(c =>
                    {
                        c.ConstantColumn(78);
                        c.RelativeColumn();
                    });

                    t.Cell().Border(1).Padding(3).Text("OBSERVACIONES:").FontSize(7).Bold();
                    t.Cell().Border(1).Padding(3).Text(e.Observaciones ?? "").FontSize(7);
                });

                // ── Firmas ──
                col.Item().PaddingTop(34).Row(r =>
                {
                    r.RelativeItem().PaddingRight(16).Column(c =>
                    {
                        LineaFirma(c, "FIRMA");
                        LineaFirma(c, "COORDINADOR RECURSOS FÍSICOS");
                    });

                    r.RelativeItem().PaddingLeft(16).Column(c =>
                    {
                        LineaFirma(c, "FIRMA");
                        LineaFirma(c, "RESPONSABLE ALMACÉN");
                    });
                });
            });
        });
    }
}
