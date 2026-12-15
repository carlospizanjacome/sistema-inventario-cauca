using System.Globalization;
using System.Text;
using Almacen.DTOs;
using Almacen.Interfaces;
using ClosedXML.Excel;

namespace Almacen.Services;

/// <summary>
/// Lee la plantilla F-GBS-BM-01 (Excel .xlsx o .csv) y devuelve las líneas de una
/// solicitud de CONSUMO.
/// Regla vigente: FECHA, UNIDAD ADMINISTRATIVA, OFICINA y NOMBRE DEL SOLICITANTE
/// se copian del ENCABEZADO de la solicitud (no del Excel).
/// Del Excel solo se leen las columnas F..K (descripción, cant. solicitada,
/// cant. entregada, código, valor unitario, valor total) desde la fila 6.
/// </summary>
public class SolicitudExcelService
{
    private readonly ISolicitudRepository _sol;
    private const int FilaInicioDatos = 6;

    public SolicitudExcelService(ISolicitudRepository sol)
    {
        _sol = sol;
    }

    public async Task<ImportacionSolicitudDTO> LeerAsync(
        Stream stream,
        string nombreArchivo,
        DatosEncabezadoImportacion encabezado)
    {
        var filas = LeerFilas(stream, nombreArchivo);

        var res = new ImportacionSolicitudDTO
        {
            Archivo = nombreArchivo,
            FechaSolicitud = encabezado.FechaSolicitud,
            UnidadAdministrativa = encabezado.UnidadAdministrativa,
            Oficina = encabezado.Oficina,
            Solicitante = encabezado.Solicitante,

            // compatibilidad
            Fecha = encabezado.FechaSolicitud,
            DependenciaTexto = encabezado.UnidadAdministrativa,
            OficinaTexto = encabezado.Oficina,
            FuncionarioTexto = encabezado.Solicitante
        };

        if (filas.Count == 0)
        {
            res.Errores.Add("El archivo no tiene filas de datos a partir de la fila 6.");
            return res;
        }

        var vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var f in filas)
        {
            if (!EsFilaConDatos(f)) continue;

            var linea = new ImportacionSolicitudLineaDTO
            {
                Fila = f.NumeroFila,
                Fecha = encabezado.FechaSolicitud,
                UnidadAdministrativa = encabezado.UnidadAdministrativa,
                Oficina = encabezado.Oficina,
                Solicitante = encabezado.Solicitante,

                Codigo = Limpio(f.Celdas[7]),
                Descripcion = Limpio(f.Celdas[4]),
                CantidadSolicitada = ParseNum(f.Celdas[5]),
                CantidadEntregada = ParseNum(f.Celdas[6]),
                ValorUnitario = ParseNum(f.Celdas[8]),
                ValorTotal = ParseNum(f.Celdas[9])
            };

            if (string.IsNullOrWhiteSpace(linea.Codigo) || linea.Codigo == "-")
            {
                linea.Error = "Sin código.";
                res.Lineas.Add(linea);
                continue;
            }

            if (linea.CantidadSolicitada <= 0)
            {
                linea.Error = "Cantidad solicitada inválida.";
                res.Lineas.Add(linea);
                continue;
            }

            if (!vistos.Add(linea.Codigo!))
            {
                linea.Error = $"Código {linea.Codigo} duplicado en la plantilla.";
                res.Advertencias.Add($"Fila {linea.Fila}: código {linea.Codigo} repetido; se descarta.");
                res.Lineas.Add(linea);
                continue;
            }

            var bien = await _sol.ObtenerBienPorCodigoAsync(linea.Codigo!);
            if (bien is null)
            {
                linea.Error = $"El código {linea.Codigo} no existe o está inactivo.";
                res.Lineas.Add(linea);
                continue;
            }

            if (!string.Equals(bien.TipoBien, "consumo", StringComparison.OrdinalIgnoreCase))
            {
                linea.Error = $"El código {linea.Codigo} es DEVOLUTIVO (solo se permite consumo).";
                res.Lineas.Add(linea);
                continue;
            }

            linea.BienId = bien.BienId;
            linea.TipoBien = bien.TipoBien;
            linea.UnidadMedida = bien.UnidadMedida;

            if (string.IsNullOrWhiteSpace(linea.Descripcion))
                linea.Descripcion = bien.Descripcion;

            if (linea.ValorUnitario <= 0 && bien.ValorUnitario > 0)
                linea.ValorUnitario = bien.ValorUnitario;

            if (linea.ValorTotal <= 0)
                linea.ValorTotal = linea.CantidadSolicitada * linea.ValorUnitario;

            linea.EsValida = true;
            res.Lineas.Add(linea);
        }

        if (res.Lineas.Count == 0)
            res.Errores.Add("No se encontró ninguna fila con código y cantidad.");

        if (res.Lineas.All(l => !l.EsValida))
            res.Errores.Add("Ninguna fila quedó válida para importar.");

        return res;
    }

    // ═══════════════════════════════════════════════════════
    // LECTURA DEL ARCHIVO
    // ═══════════════════════════════════════════════════════
    private sealed class FilaExcel
    {
        public int NumeroFila { get; set; }
        public string[] Celdas { get; set; } = new string[10];
    }

    private static List<FilaExcel> LeerFilas(Stream stream, string nombreArchivo)
    {
        var ext = Path.GetExtension(nombreArchivo).ToLowerInvariant();
        return ext == ".csv" ? LeerCsv(stream) : LeerXlsx(stream);
    }

    private static List<FilaExcel> LeerXlsx(Stream stream)
    {
        var lista = new List<FilaExcel>();
        using var wb = new XLWorkbook(stream);

        var ws = wb.Worksheets.FirstOrDefault(w => w.Name.Contains("F-GBS"))
                 ?? wb.Worksheets.First();

        var ultimaFila = ws.LastRowUsed()?.RowNumber() ?? 0;
        if (ultimaFila > 5000) ultimaFila = 5000;

        for (int r = FilaInicioDatos; r <= ultimaFila; r++)
        {
            var celdas = new string[10];
            // B=2 ... K=11  → 10 columnas
            for (int i = 0; i < 10; i++)
                celdas[i] = ws.Cell(r, i + 2).GetFormattedString()?.Trim() ?? "";

            lista.Add(new FilaExcel { NumeroFila = r, Celdas = celdas });
        }

        return lista;
    }

    private static List<FilaExcel> LeerCsv(Stream stream)
    {
        var lista = new List<FilaExcel>();
        using var reader = new StreamReader(stream, Encoding.UTF8, true);

        var lineas = new List<string>();
        string? ln;
        while ((ln = reader.ReadLine()) is not null) lineas.Add(ln);

        if (lineas.Count == 0) return lista;

        char sep = lineas[0].Count(c => c == ';') > lineas[0].Count(c => c == ',') ? ';' : ',';

        int fila = 1;
        foreach (var texto in lineas)
        {
            if (fila >= FilaInicioDatos)
            {
                var partes = texto.Split(sep);
                var celdas = new string[10];
                // CSV: col A=0 … K=10  → tomamos 1..10
                for (int i = 0; i < 10; i++)
                {
                    var idx = i + 1;
                    celdas[i] = idx < partes.Length
                        ? partes[idx].Trim().Trim('"')
                        : "";
                }
                lista.Add(new FilaExcel { NumeroFila = fila, Celdas = celdas });
            }
            fila++;
        }

        return lista;
    }

    // ═══════════════════════════════════════════════════════
    // HELPERS
    // ═══════════════════════════════════════════════════════
    private static bool EsFilaConDatos(FilaExcel f)
    {
        var codigo = Limpio(f.Celdas[7]);
        if (string.IsNullOrWhiteSpace(codigo) || codigo == "-") return false;

        var cant = ParseNum(f.Celdas[5]);
        return cant > 0;
    }

    private static string Limpio(string? s)
        => string.IsNullOrWhiteSpace(s) ? "" : s.Trim();

    private static decimal ParseNum(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return 0m;

        var t = s.Trim().Replace("$", "").Replace(" ", "");
        if (t == "-" || t == "") return 0m;

        bool coma = t.Contains(',');
        bool punto = t.Contains('.');

        if (coma && punto)
            t = t.Replace(".", "").Replace(',', '.');
        else if (punto && t.Count(c => c == '.') > 1)
            t = t.Replace(".", "");
        else if (punto && !coma && t.Length - t.LastIndexOf('.') - 1 == 3)
            t = t.Replace(".", "");
        else if (coma)
            t = t.Replace(',', '.');

        return decimal.TryParse(t, NumberStyles.Any, CultureInfo.InvariantCulture, out var v) ? v : 0m;
    }
}
