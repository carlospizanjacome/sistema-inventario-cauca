using System.Globalization;
using Almacen.DTOs;
using Almacen.Interfaces;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Almacen.Services;

public class DevolucionA23PdfService
{
    private readonly IDevolucionRepository _repo;
    private static readonly CultureInfo Co = new("es-CO");
    private const float B = 0.7f;

    public DevolucionA23PdfService(IDevolucionRepository repo) => _repo = repo;

    public async Task<byte[]> GenerarAsync(int devolucionId)
    {
        var d = await _repo.ObtenerPorIdAsync(devolucionId)
                ?? throw new InvalidOperationException("No se encontró la devolución A23.");

        if (!string.Equals(d.Estado, "APROBADO", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Solo se imprime una devolución aprobada.");

        if (d.Numero is null)
            throw new InvalidOperationException("El A23 no tiene número oficial asignado.");

        var numero = $"A-23 N° {d.Numero.Value:0000}/{d.Anio ?? d.Fecha.Year}";
        var total = d.Lineas.Sum(l => l.Cantidad * l.ValorUnitario);
        var mes = d.Fecha.ToString("MMMM", Co).ToUpper(Co);

        return Document.Create(c =>
        {
            c.Page(page =>
            {
                page.Size(PageSizes.Letter);
                page.Margin(40);
                page.DefaultTextStyle(x => x.FontSize(10).FontFamily(Fonts.Lato));

                // Column externa: el recuadro mide solo lo que ocupa el contenido (no toda la hoja)
                page.Content().Column(outer =>
                {
                    outer.Item().Border(B).Column(col =>
                    {
                        col.Spacing(0);

                        // ══════ ENCABEZADO ══════
                        col.Item().Table(t =>
                        {
                            t.ColumnsDefinition(x =>
                            {
                                x.ConstantColumn(70);    // escudo
                                x.RelativeColumn();      // título
                                x.ConstantColumn(95);    // código / versión / página
                                x.ConstantColumn(55);    // casilla
                            });

                            t.Cell().Row(1).Column(1).RowSpan(3).Border(B)
                                .AlignCenter().AlignMiddle().Padding(2)
                                .Text("ESCUDO\nMUNICIPAL").FontSize(6).AlignCenter();

                            t.Cell().Row(1).Column(2).RowSpan(2).Border(B)
                                .AlignCenter().AlignMiddle().Padding(4)
                                .Text("ALCALDÍA DE POPAYÁN").Bold().FontSize(13);

                            t.Cell().Row(3).Column(2).Border(B)
                                .AlignCenter().AlignMiddle().Padding(3)
                                .Text("A-23").Bold().FontSize(10);

                            t.Cell().Row(1).Column(3).Border(B).Padding(3).Text("F-GBS-BM-05").Bold().FontSize(8);
                            t.Cell().Row(1).Column(4).Border(B).Padding(3).Text("");
                            t.Cell().Row(2).Column(3).Border(B).Padding(3).Text("Versión 02").Bold().FontSize(8);
                            t.Cell().Row(2).Column(4).Border(B).Padding(3).Text("");
                            t.Cell().Row(3).Column(3).Border(B).Padding(3).Text("Página 1 de 1").Bold().FontSize(8);
                            t.Cell().Row(3).Column(4).Border(B).Padding(3).Text("");
                        });

                        col.Item().BorderBottom(B).BorderLeft(B).BorderRight(B).Padding(3).AlignCenter()
                            .Text("ELEMENTO DE CONTROL ADMINISTRATIVO").FontSize(10);

                        // ══════ FECHA Y NÚMERO (misma línea, como en el formato) ══════
                        col.Item().Padding(4).Row(r =>
                        {
                            r.RelativeItem().Text($"Popayán,   {mes}  {d.Fecha.Day:00}  DE  {d.Fecha.Year}").FontSize(10);
                            r.ConstantItem(170).AlignRight().Text(numero).FontSize(10);
                        });

                        // ══════ TEXTO ══════
                        col.Item().PaddingHorizontal(4).PaddingTop(10).PaddingBottom(8).Text(text =>
                        {
                            text.Justify();
                            text.Span("La(el) Profesional Universitario(a) del Grupo de Recursos Físicos de la Alcaldía de Popayán. Doctor(a) ");
                            text.Span((d.RecibidoPor ?? "").ToUpper(Co)).Bold();
                            text.Span($" recibió el día {d.Fecha.Day} del mes {mes} del año {d.Fecha.Year} los elementos devolutivos relacionados a continuación:");
                        });

                        // ══════ TABLA ══════
                        col.Item().Table(t =>
                        {
                            t.ColumnsDefinition(x =>
                            {
                                x.ConstantColumn(50);   // placa
                                x.RelativeColumn(3);    // elemento
                                x.ConstantColumn(50);   // marca
                                x.ConstantColumn(55);   // serie
                                x.RelativeColumn(2);    // especificación
                                x.ConstantColumn(45);   // cantidad
                                x.ConstantColumn(70);   // vr unit
                                x.ConstantColumn(80);   // vr total (ancho suficiente para 1.456.768,00)
                            });

                            t.Header(h =>
                            {
                                foreach (var titulo in new[]
                                {
                                    "PLACA", "ELEMENTO", "MARCA", "SERIE",
                                    "ESPECIFICACIÓN", "CANTIDAD", "VR. UNIT", "VR. TOTAL"
                                })
                                {
                                    h.Cell().Border(B).Padding(3).AlignCenter().AlignMiddle()
                                        .Text(titulo).FontSize(7.5f);
                                }
                            });

                            foreach (var l in d.Lineas)
                            {
                                Body(t, l.Placa ?? "");
                                Body(t, l.Elemento ?? "");
                                Body(t, l.Marca ?? "");
                                Body(t, l.Serie ?? "");
                                Body(t, l.Especificaciones ?? "");
                                Body(t, l.Cantidad.ToString("N0", Co), true);
                                Body(t, l.ValorUnitario.ToString("N2", Co), true);
                                Body(t, (l.Cantidad * l.ValorUnitario).ToString("N2", Co), true);
                            }

                            t.Cell().ColumnSpan(5).Border(B).Text("");
                            t.Cell().ColumnSpan(2).Border(B).Padding(3).AlignCenter().Text("TOTAL").FontSize(9);
                            t.Cell().Border(B).Padding(3).Row(r =>
                            {
                                r.ConstantItem(10).Text("$").FontSize(9);
                                r.RelativeItem().AlignRight().Text(total.ToString("N2", Co)).FontSize(9);
                            });
                        });

                        // ══════ REFERENCIA AL A22 ══════
                        col.Item().PaddingTop(14).PaddingHorizontal(4).Text(text =>
                        {
                            text.Span("Los elementos relacionados a continuación se descargan del A 22 DE ");
                            text.Span((d.FuncionarioNombre ?? "").ToUpper(Co)).Bold();
                        });

                        col.Item().PaddingTop(2).PaddingBottom(10).PaddingHorizontal(4).Text(text =>
                        {
                            text.Span("Funcionario ");
                            text.Span((d.FuncionarioNombre ?? "").ToUpper(Co));
                        });

                        // ══════ FIRMAS ══════
                        col.Item().BorderTop(B).PaddingHorizontal(8).PaddingTop(12).PaddingBottom(6).Table(t =>
                        {
                            t.ColumnsDefinition(x =>
                            {
                                x.RelativeColumn(2);    // RECIBE
                                x.RelativeColumn(2);    // Oficina de Bienes y Servicios
                                x.ConstantColumn(160);  // Elaboro / Cargo / Copia
                            });

                            // Títulos
                            t.Cell().Text("RECIBE :").Bold().FontSize(10);
                            t.Cell().Text("").FontSize(1);
                            t.Cell().Text("").FontSize(1);

                            // Líneas de firma (la línea queda pegada al texto, no al fondo de la fila)
                            t.Cell().PaddingTop(22).PaddingRight(10).Column(cc =>
                                cc.Item().BorderBottom(B).PaddingBottom(2)
                                    .Text((d.FuncionarioNombre ?? "").ToUpper(Co)).FontSize(10));

                            t.Cell().PaddingTop(22).PaddingHorizontal(6).Column(cc =>
                                cc.Item().BorderBottom(B).PaddingBottom(2).AlignCenter()
                                    .Text(d.OficinaRecibe ?? "Oficina de Bienes y Servicios").FontSize(9));

                            t.Cell().PaddingTop(22).PaddingLeft(6).Column(cc =>
                            {
                                Campo(cc, "Elaboro:", d.Elaboro);
                                Campo(cc, "Cargo:", d.CargoElaboro);
                                Campo(cc, "Copia:", "A-23");
                            });

                            // FIRMA / C.C.
                            t.Cell().PaddingLeft(30).PaddingTop(2).Text("FIRMA").Bold().FontSize(9);
                            t.Cell().Text("").FontSize(1);
                            t.Cell().Text("").FontSize(1);

                            t.Cell().PaddingLeft(30).Text($"C.C. No. {d.FuncionarioCedula ?? ""}").FontSize(9);
                            t.Cell().Text("").FontSize(1);
                            t.Cell().Text("").FontSize(1);
                        });

                        col.Item().BorderTop(B).Padding(4).Text("NOTA:").FontSize(10);
                    });
                });
            });
        }).GeneratePdf();
    }

    private static void Campo(ColumnDescriptor c, string etiqueta, string? valor)
    {
        c.Item().PaddingBottom(2).Row(x =>
        {
            x.ConstantItem(55).Text(etiqueta).FontSize(9);
            x.RelativeItem().BorderBottom(B).Text(valor ?? "").FontSize(8);
        });
    }

    private static void Body(TableDescriptor t, string texto, bool derecha = false)
    {
        var cell = t.Cell().Border(B).Padding(3);
        (derecha ? cell.AlignRight() : cell).Text(texto).FontSize(9);
    }
}