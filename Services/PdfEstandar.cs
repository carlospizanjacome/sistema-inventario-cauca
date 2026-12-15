using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Almacen.Services;

/// <summary>
/// Estándar único para todos los PDF del sistema (QuestPDF).
/// Fuente Lato (incluida), A4, margen 1.2 cm, encabezado F-GBS-BM-01 y pie.
/// </summary>
public abstract class PdfEstandar
{
    protected const string Fuente = "Lato";
    protected const string ColorInstitucional = "#1B3A5C";
    protected const string ColorGris = "#6B7684";

    protected static byte[] Construir(Action<PageDescriptor> composicion)
    {
        return Document.Create(doc =>
        {
            doc.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(1.2f, Unit.Centimetre);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(x => x.FontSize(9).FontFamily(Fuente).FontColor(Colors.Black));

                composicion(page);
            });
        }).GeneratePdf();
    }

    /// <summary>
    /// Encabezado idéntico al formato F-GBS-BM-01:
    /// [recuadro escudo] ALCALDÍA DE POPAYÁN / título / caja F-GBS-BM-01 · VERSIÓN 05 · PÁGINA 1 DE 1
    /// Sin emojis: Lato no los soporta.
    /// </summary>
    protected static void EncabezadoFormato(PageDescriptor page, string titulo)
    {
        page.Header().Column(col =>
        {
            col.Item().Border(1).Row(r =>
            {
                // Recuadro para el escudo (se deja vacío para sellarlo o imprimirlo aparte)
                r.ConstantItem(42).BorderRight(1).Padding(2);

                r.RelativeItem().Column(c =>
                {
                    c.Item().Padding(3).AlignCenter()
                        .Text("ALCALDÍA DE POPAYÁN").FontSize(11).Bold();
                    c.Item().BorderTop(1).Padding(3).AlignCenter()
                        .Text(titulo.ToUpper()).FontSize(8.5f).Bold();
                });

                r.ConstantItem(96).Column(c =>
                {
                    c.Item().Padding(2).AlignCenter().Text("F-GBS-BM-01").FontSize(7).Bold();
                    c.Item().BorderTop(1).Padding(2).AlignCenter().Text("VERSIÓN 05").FontSize(7);
                    c.Item().BorderTop(1).Padding(2).AlignCenter().Text("PÁGINA 1 DE 1").FontSize(7);
                });
            });
        });
    }

    protected static void PieSistema(PageDescriptor page, string modulo)
    {
        page.Footer().AlignCenter().Text(t =>
        {
            t.Span($"Sistema de Inventario — Almacén Municipal · {modulo} · ")
                .FontSize(7).FontColor(ColorGris);
            t.Span(DateTime.Now.ToString("dd/MM/yyyy HH:mm"))
                .FontSize(7).FontColor(ColorGris);
        });
    }

    /// <summary>Línea de firma con etiqueta y valor opcional.</summary>
    protected static void LineaFirma(ColumnDescriptor col, string etiqueta, string? valor = null)
    {
        col.Item().PaddingTop(2).Row(r =>
        {
            r.ConstantItem(118).Text(etiqueta).FontSize(7).Bold();
            r.RelativeItem().BorderBottom(1).PaddingLeft(4)
                .Text(valor ?? "").FontSize(7);
        });
    }
}
