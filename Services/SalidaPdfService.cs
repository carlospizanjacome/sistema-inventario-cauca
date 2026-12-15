using Dapper;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;

namespace Almacen.Services;

/// <summary>
/// F-GBS-BM-01 — Comprobante de salida.
/// Imprime SOLO las líneas reales (sin filas vacías).
/// </summary>
public class SalidaPdfService : PdfEstandar
{
    private readonly NpgsqlConnectionFactory _factory;

    public SalidaPdfService(NpgsqlConnectionFactory factory) => _factory = factory;

    public async Task<byte[]> GenerarAsync(int salidaId)
    {
        const string sqlCab = @"
            SELECT s.id                                         AS Id,
                   s.fecha::timestamp                           AS Fecha,
                   s.tipo_salida                                AS TipoSalida,
                   COALESCE(d.nombre, '')                       AS Unidad,
                   COALESCE(s.oficina, u.nombre, '')            AS Oficina,
                   COALESCE(s.solicitante, fs.nombre_completo, '') AS Solicitante,
                   COALESCE(s.numero_solicitud, '')             AS NumeroSolicitud,
                   COALESCE(s.observaciones, '')                AS Observaciones,
                   COALESCE(fr.nombre_completo, '')             AS RecibeNombre,
                   COALESCE(fr.cargo, '')                       AS RecibeCargo,
                   COALESCE(s.entrega_nombre, '')               AS EntregaNombre,
                   COALESCE(s.entrega_cargo, '')                AS EntregaCargo,
                   COALESCE(s.solicitud_id, 0)                  AS SolicitudId
            FROM salidas s
            LEFT JOIN dependencias d         ON d.id = s.dependencia_id
            LEFT JOIN ubicaciones u          ON u.id = s.oficina_id
            LEFT JOIN funcionarios fr        ON fr.id = s.funcionario_recibe_id
            LEFT JOIN solicitudes_bienes sb  ON sb.id = s.solicitud_id
            LEFT JOIN funcionarios fs        ON fs.id = sb.funcionario_id
            WHERE s.id = @Id;";

        using var cn = _factory.CrearConexion();

        var cab = await cn.QueryFirstOrDefaultAsync<Cab>(sqlCab, new { Id = salidaId })
                  ?? throw new InvalidOperationException("No se encontró la salida.");

        const string sqlLin = @"
            SELECT COALESCE(NULLIF(sd.codigo, ''), b.codigo, '')         AS Codigo,
                   COALESCE(sd.descripcion, b.nombre, '')                AS Descripcion,
                   COALESCE(NULLIF(sd.cantidad_solicitada, 0), x.cantidad, 0) AS CantidadSolicitada,
                   COALESCE(sd.cantidad, 0)                              AS Cantidad,
                   COALESCE(sd.valor_unitario, 0)                        AS ValorUnitario,
                   COALESCE(sd.valor_total, 0)                           AS ValorTotal
            FROM salidas_detalle sd
            LEFT JOIN bienes b ON b.id = sd.bien_id
            LEFT JOIN solicitudes_bienes_detalle x
                   ON x.solicitud_id = @SolId AND x.bien_id = sd.bien_id
            WHERE sd.salida_id = @Id
            ORDER BY sd.orden, sd.id;";

        var lineas = (await cn.QueryAsync<Lin>(sqlLin, new { Id = salidaId, SolId = cab.SolicitudId })).ToList();
        var total = lineas.Sum(l => l.ValorTotal);

        return Construir(page =>
        {
            EncabezadoFormato(page, "Solicitud de pedido y salida de almacén");
            PieSistema(page, $"Salidas · {cab.TipoSalida}");

            page.Content().PaddingTop(4).Column(col =>
            {
                col.Item().Table(t =>
                {
                    t.ColumnsDefinition(c =>
                    {
                        c.ConstantColumn(44);
                        c.RelativeColumn(2.0f);
                        c.RelativeColumn(1.7f);
                        c.RelativeColumn(2.0f);
                        c.RelativeColumn(2.6f);
                        c.ConstantColumn(40);
                        c.ConstantColumn(40);
                        c.ConstantColumn(50);
                        c.ConstantColumn(48);
                        c.ConstantColumn(54);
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

                    // Solo líneas reales: sin filas vacías
                    foreach (var l in lineas)
                    {
                        Cel(cab.Fecha.ToString("dd/MM/yyyy"), centro: true);
                        Cel(cab.Unidad);
                        Cel(cab.Oficina);
                        Cel(cab.Solicitante);
                        Cel(l.Descripcion);
                        Cel(l.CantidadSolicitada.ToString("0.####"), derecha: true);
                        Cel(l.Cantidad.ToString("0.####"), derecha: true);
                        Cel(l.Codigo, centro: true);
                        Cel(l.ValorUnitario.ToString("N2"), derecha: true);
                        Cel(l.ValorTotal.ToString("N0"), derecha: true);
                    }

                    for (int i = 0; i < 8; i++)
                        t.Cell().Border(1).Padding(2).Text("").FontSize(6.5f);

                    t.Cell().Border(1).Padding(2).AlignRight().Text("SUBTOTAL").FontSize(7).Bold();
                    t.Cell().Border(1).Padding(2).AlignRight().Text(total.ToString("N0")).FontSize(7).Bold();
                });

                col.Item().Table(t =>
                {
                    t.ColumnsDefinition(c => { c.ConstantColumn(90); c.RelativeColumn(); });
                    t.Cell().Border(1).Padding(3).Text("OBSERVACIONES:").FontSize(7).Bold();
                    t.Cell().Border(1).Padding(3).Text(cab.Observaciones).FontSize(7);
                });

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
                    t.Cell().Border(1).Padding(3).Text(cab.NumeroSolicitud).FontSize(7);
                    t.Cell().Border(1).Padding(3).Text("FECHA ENTREGA").FontSize(7).Bold();
                    t.Cell().Border(1).Padding(3).Text(cab.Fecha.ToString("dd/MM/yyyy")).FontSize(7);
                });

                col.Item().PaddingTop(26).Row(r =>
                {
                    r.RelativeItem().PaddingRight(16).Column(c =>
                    {
                        LineaFirma(c, "FIRMA QUIEN RECIBE");
                        LineaFirma(c, "NOMBRE QUIEN RECIBE", cab.RecibeNombre);
                        LineaFirma(c, "CARGO QUIEN RECIBE", cab.RecibeCargo);
                    });

                    r.RelativeItem().PaddingLeft(16).Column(c =>
                    {
                        LineaFirma(c, "FIRMA QUIEN ENTREGA");
                        LineaFirma(c, "NOMBRE QUIEN ENTREGA", cab.EntregaNombre);
                        LineaFirma(c, "CARGO QUIEN ENTREGA", cab.EntregaCargo);
                    });
                });

                col.Item().PaddingTop(26).AlignCenter()
                    .Text("VoBo COORDINADOR DE GESTIÓN DE BIENES Y SERVICIOS").Bold().FontSize(7);
            });
        });
    }

    private sealed class Cab
    {
        public int Id { get; set; }
        public DateTime Fecha { get; set; }
        public string TipoSalida { get; set; } = "";
        public string Unidad { get; set; } = "";
        public string Oficina { get; set; } = "";
        public string Solicitante { get; set; } = "";
        public string NumeroSolicitud { get; set; } = "";
        public string Observaciones { get; set; } = "";
        public string RecibeNombre { get; set; } = "";
        public string RecibeCargo { get; set; } = "";
        public string EntregaNombre { get; set; } = "";
        public string EntregaCargo { get; set; } = "";
        public int SolicitudId { get; set; }
    }

    private sealed class Lin
    {
        public string Codigo { get; set; } = "";
        public string Descripcion { get; set; } = "";
        public decimal CantidadSolicitada { get; set; }
        public decimal Cantidad { get; set; }
        public decimal ValorUnitario { get; set; }
        public decimal ValorTotal { get; set; }
    }
}
