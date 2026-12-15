using Almacen.DTOs;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;

namespace Almacen.Services;

/// <summary>
/// F-GBS-BM-01 — Solicitud de pedido y salida de almacén.
/// Imprime únicamente las líneas con datos (sin filas de relleno).
/// </summary>
public class SolicitudPdfService : PdfEstandar
{
    public byte[] Generar(SolicitudDTO s)
    {
        var lineas = s.Lineas ?? new List<SolicitudDetalleDTO>();
        var total = lineas.Sum(l => l.Cantidad * l.ValorUnitario);
        var fecha = (s.FechaSolicitud ?? DateTime.Today).ToString("dd/MM/yyyy");

        return Construir(page =>
        {
            EncabezadoFormato(page, "Solicitud de pedido y salida de almacén");
            PieSistema(page, "Solicitudes");

            page.Content().PaddingTop(4).Column(col =>
            {
                col.Item().Table(t =>
                {
                    t.ColumnsDefinition(c =>
                    {
                        c.ConstantColumn(44);      // FECHA
                        c.RelativeColumn(2.0f);    // UNIDAD
                        c.RelativeColumn(1.7f);    // OFICINA
                        c.RelativeColumn(2.0f);    // NOMBRE
                        c.RelativeColumn(2.6f);    // DESCRIPCIÓN
                        c.ConstantColumn(40);      // CANT SOL
                        c.ConstantColumn(40);      // CANT ENT
                        c.ConstantColumn(50);      // CÓDIGO
                        c.ConstantColumn(48);      // VALOR UNIT
                        c.ConstantColumn(54);      // VALOR TOTAL
                    });

                    t.Header(h =>
                    {
                        void Cab(string texto)
                        {
                            h.Cell().Background("#EDEDED").Border(1).Padding(2).AlignCenter()
                                .Text(texto).FontSize(6).Bold();
                        }

                        Cab("FECHA");
                        Cab("UNIDAD ADMINISTRATIVA");
                        Cab("OFICINA O DEPENDENCIA");
                        Cab("NOMBRE DEL SOLICITANTE (PERSONAL DE PLANTA)");
                        Cab("DESCRIPCIÓN");
                        Cab("CANTIDAD SOLICITADA");
                        Cab("CANTIDAD ENTREGADA");
                        Cab("CODIGO INVENTARIO");
                        Cab("VALOR UNITARIO");
                        Cab("VALOR TOTAL");
                    });

                    void Cel(string texto, bool centro = false, bool derecha = false)
                    {
                        var cell = t.Cell().Border(1).Padding(2);
                        if (centro) cell = cell.AlignCenter();
                        else if (derecha) cell = cell.AlignRight();

                        cell.Text(texto ?? "").FontSize(6.5f);
                    }

                    // Solo las líneas reales: no se generan filas de relleno.
                    foreach (var l in lineas)
                    {
                        Cel(fecha, centro: true);
                        Cel(s.DependenciaNombre ?? "");
                        Cel(s.OficinaNombre ?? "");
                        Cel(s.FuncionarioNombre ?? "");
                        Cel(l.Descripcion ?? "");
                        Cel(l.Cantidad.ToString("0.####"), derecha: true);

                        // CANTIDAD ENTREGADA: solo se muestra si tiene dato
                        var entregada = l.CantidadEntregada ?? 0m;
                        Cel(entregada > 0 ? entregada.ToString("0.####") : "", derecha: true);

                        Cel(l.Codigo ?? "", centro: true);
                        Cel(l.ValorUnitario.ToString("N2"), derecha: true);
                        Cel((l.Cantidad * l.ValorUnitario).ToString("N0"), derecha: true);
                    }

                    // SUBTOTAL
                    for (int i = 0; i < 8; i++)
                        t.Cell().Border(1).Padding(2).Text("").FontSize(6.5f);

                    t.Cell().Border(1).Padding(2).AlignRight().Text("SUBTOTAL").FontSize(7).Bold();
                    t.Cell().Border(1).Padding(2).AlignRight().Text(total.ToString("N0")).FontSize(7).Bold();
                });

                // OBSERVACIONES
                col.Item().Table(t =>
                {
                    t.ColumnsDefinition(c =>
                    {
                        c.ConstantColumn(90);
                        c.RelativeColumn();
                    });

                    t.Cell().Border(1).Padding(3).Text("OBSERVACIONES:").FontSize(7).Bold();
                    t.Cell().Border(1).Padding(3).Text(s.Observaciones ?? "").FontSize(7);
                });

                // SOLICITUD N° / FECHA ENTREGA
                col.Item().Table(t =>
                {
                    t.ColumnsDefinition(c =>
                    {
                        c.ConstantColumn(80);
                        c.RelativeColumn(2.0f);
                        c.ConstantColumn(90);
                        c.ConstantColumn(100);
                    });

                    t.Cell().Border(1).Padding(3).Text("SOLICITUD N°").FontSize(7).Bold();
                    t.Cell().Border(1).Padding(3).Text(s.NumeroCompleto).FontSize(7);
                    t.Cell().Border(1).Padding(3).Text("FECHA ENTREGA").FontSize(7).Bold();
                    t.Cell().Border(1).Padding(3).Text("DD / MM / AAAA").FontSize(7);
                });

                // FIRMAS
                col.Item().PaddingTop(26).Row(r =>
                {
                    r.RelativeItem().PaddingRight(16).Column(c =>
                    {
                        LineaFirma(c, "FIRMA QUIEN RECIBE");
                        LineaFirma(c, "NOMBRE QUIEN RECIBE", s.FuncionarioNombre);
                        LineaFirma(c, "CARGO QUIEN RECIBE", s.Cargo);
                    });

                    r.RelativeItem().PaddingLeft(16).Column(c =>
                    {
                        LineaFirma(c, "FIRMA QUIEN ENTREGA");
                        LineaFirma(c, "NOMBRE QUIEN ENTREGA");
                        LineaFirma(c, "CARGO QUIEN ENTREGA");
                    });
                });

                col.Item().PaddingTop(26).AlignCenter()
                    .Text("VoBo COORDINADOR DE GESTIÓN DE BIENES Y SERVICIOS")
                    .Bold().FontSize(7);
            });
        });
    }
}
