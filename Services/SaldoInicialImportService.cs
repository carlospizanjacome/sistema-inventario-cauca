using System.Globalization;
using System.Text;
using Almacen.DTOs;
using ClosedXML.Excel;

namespace Almacen.Services;

public class SaldoInicialImportService
{
    public async Task<ImportacionSaldoInicialDTO> LeerAsync(Stream stream, string nombreArchivo)
    {
        var res = new ImportacionSaldoInicialDTO();
        var ext = Path.GetExtension(nombreArchivo ?? "").ToLowerInvariant();

        try
        {
            if (ext == ".csv") return await LeerCsvAsync(stream, res);
            if (ext == ".xlsx" || ext == ".xlsm") return LeerExcel(stream, res);

            res.Errores.Add("Formato no soportado. Use un archivo .xlsx o .csv.");
            return res;
        }
        catch (Exception ex)
        {
            res.Errores.Add("No se pudo leer el archivo: " + ex.Message);
            return res;
        }
    }

    // ═══════════════════════════════════════════════════════
    // CSV
    // ═══════════════════════════════════════════════════════
    private static async Task<ImportacionSaldoInicialDTO> LeerCsvAsync(
        Stream stream, ImportacionSaldoInicialDTO res)
    {
        using var reader = new StreamReader(stream, Encoding.UTF8, true, 1024, leaveOpen: true);
        var contenido = await reader.ReadToEndAsync();

        var filas = contenido
            .Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries)
            .ToList();

        if (filas.Count == 0)
        {
            res.Errores.Add("El archivo está vacío.");
            return res;
        }

        char sep = DetectarSeparador(filas[0]);

        int filaEncabezado = -1;
        string[]? encabezados = null;

        for (int i = 0; i < Math.Min(filas.Count, 10); i++)
        {
            var cols = SplitCsv(filas[i], sep);
            if (cols.Any(c => Normalizar(c).Contains("codigo")))
            {
                filaEncabezado = i;
                encabezados = cols;
                break;
            }
        }

        if (filaEncabezado < 0 || encabezados is null)
        {
            res.Errores.Add("No se encontró el encabezado. Se espera: CÓDIGO | CANTIDAD | COSTO_UNITARIO.");
            return res;
        }

        var norm = encabezados.Select(Normalizar).ToList();

        int colCodigo = BuscarColumna(norm, "codigo", "cod", "codigo inventario");
        int colCantidad = BuscarColumna(norm, "cantidad", "cant");
        int colCosto = BuscarColumna(norm, "costo unitario", "costo_unitario", "costo", "valor unitario", "valor_unitario", "valor articulo", "valor_articulo");
        int colPlaca = BuscarColumna(norm, "placa");
        int colSerie = BuscarColumna(norm, "serie", "serial");
        int colModelo = BuscarColumna(norm, "modelo");
        int colFechaAdq = BuscarColumna(norm, "fecha adquisicion", "fecha_adquisicion");
        int colFechaEnt = BuscarColumna(norm, "fecha entrada", "fecha_entrada");
        int colPeriodo = BuscarColumna(norm, "periodo");
        int colEstado = BuscarColumna(norm, "estado");

        if (colCodigo < 0 || colCantidad < 0 || colCosto < 0)
        {
            res.Errores.Add("Faltan columnas obligatorias: CÓDIGO, CANTIDAD y COSTO_UNITARIO.");
            return res;
        }

        for (int i = filaEncabezado + 1; i < filas.Count; i++)
        {
            var cols = SplitCsv(filas[i], sep);
            if (cols.All(string.IsNullOrWhiteSpace)) continue;

            var codigo = Obtener(cols, colCodigo);
            var cantidad = ParseDecimal(Obtener(cols, colCantidad));
            var costo = ParseDecimal(Obtener(cols, colCosto));
            var placa = colPlaca >= 0 ? Obtener(cols, colPlaca) : null;
            var serie = colSerie >= 0 ? Obtener(cols, colSerie) : null;
            var modelo = colModelo >= 0 ? Obtener(cols, colModelo) : null;
            var fechaAdq = colFechaAdq >= 0 ? Obtener(cols, colFechaAdq) : null;
            var fechaEnt = colFechaEnt >= 0 ? Obtener(cols, colFechaEnt) : null;
            var periodo = colPeriodo >= 0 ? Obtener(cols, colPeriodo) : null;
            var estado = colEstado >= 0 ? Obtener(cols, colEstado) : null;

            if (string.IsNullOrWhiteSpace(codigo))
            {
                res.Errores.Add($"Fila {i + 1}: código vacío.");
                continue;
            }

            if (cantidad <= 0)
            {
                res.Errores.Add($"Fila {i + 1} ({codigo}): cantidad inválida.");
                continue;
            }

            if (costo < 0)
            {
                res.Errores.Add($"Fila {i + 1} ({codigo}): costo inválido.");
                continue;
            }

            res.Lineas.Add(new SaldoInicialLineaImportadaDTO
            {
                Codigo = codigo,
                Cantidad = cantidad,
                CostoUnitario = costo,
                Placa = string.IsNullOrWhiteSpace(placa) ? null : placa,
                Serie = string.IsNullOrWhiteSpace(serie) ? null : serie,
                Modelo = string.IsNullOrWhiteSpace(modelo) ? null : modelo,
                FechaAdquisicion = ParseFecha(fechaAdq),
                FechaEntrada = ParseFecha(fechaEnt),
                Periodo = string.IsNullOrWhiteSpace(periodo) ? null : periodo,
                Estado = string.IsNullOrWhiteSpace(estado) ? null : estado
            });
        }

        if (res.Lineas.Count == 0 && res.Errores.Count == 0)
            res.Errores.Add("El archivo no contiene líneas válidas.");

        return res;
    }

    // ═══════════════════════════════════════════════════════
    // EXCEL
    // ═══════════════════════════════════════════════════════
    private static ImportacionSaldoInicialDTO LeerExcel(
        Stream stream, ImportacionSaldoInicialDTO res)
    {
        using var wb = new XLWorkbook(stream);
        var ws = wb.Worksheets.FirstOrDefault();

        if (ws is null)
        {
            res.Errores.Add("El libro no tiene hojas.");
            return res;
        }

        var usadas = ws.RowsUsed().ToList();
        if (usadas.Count == 0)
        {
            res.Errores.Add("La hoja está vacía.");
            return res;
        }

        int filaEncabezado = -1;

        for (int i = 0; i < Math.Min(usadas.Count, 10); i++)
        {
            var valores = usadas[i].Cells()
                .Select(c => Normalizar(c.GetFormattedString()))
                .ToList();

            if (valores.Any(v => v.Contains("codigo")))
            {
                filaEncabezado = i;
                break;
            }
        }

        if (filaEncabezado < 0)
        {
            res.Errores.Add("No se encontró el encabezado. Se espera: CÓDIGO | CANTIDAD | COSTO_UNITARIO.");
            return res;
        }

        var encabezados = usadas[filaEncabezado].Cells()
            .Select(c => Normalizar(c.GetFormattedString()))
            .ToList();

        int colCodigo = BuscarColumna(encabezados, "codigo", "cod", "codigo inventario");
        int colCantidad = BuscarColumna(encabezados, "cantidad", "cant");
        int colCosto = BuscarColumna(encabezados, "costo unitario", "costo_unitario", "costo", "valor unitario", "valor_unitario", "valor articulo", "valor_articulo");
        int colPlaca = BuscarColumna(encabezados, "placa");
        int colSerie = BuscarColumna(encabezados, "serie", "serial");
        int colModelo = BuscarColumna(encabezados, "modelo");
        int colFechaAdq = BuscarColumna(encabezados, "fecha adquisicion", "fecha_adquisicion");
        int colFechaEnt = BuscarColumna(encabezados, "fecha entrada", "fecha_entrada");
        int colPeriodo = BuscarColumna(encabezados, "periodo");
        int colEstado = BuscarColumna(encabezados, "estado");

        if (colCodigo < 0 || colCantidad < 0 || colCosto < 0)
        {
            res.Errores.Add("Faltan columnas obligatorias: CÓDIGO, CANTIDAD y COSTO_UNITARIO.");
            return res;
        }

        for (int i = filaEncabezado + 1; i < usadas.Count; i++)
        {
            var fila = usadas[i];

            var codigo = fila.Cell(colCodigo + 1).GetFormattedString().Trim();
            if (string.IsNullOrWhiteSpace(codigo)) continue;

            var cantidad = ParseDecimal(fila.Cell(colCantidad + 1).GetFormattedString());
            var costo = ParseDecimal(fila.Cell(colCosto + 1).GetFormattedString());
            var placa = colPlaca >= 0 ? fila.Cell(colPlaca + 1).GetFormattedString().Trim() : null;
            var serie = colSerie >= 0 ? fila.Cell(colSerie + 1).GetFormattedString().Trim() : null;
            var modelo = colModelo >= 0 ? fila.Cell(colModelo + 1).GetFormattedString().Trim() : null;
            var fechaAdq = colFechaAdq >= 0 ? fila.Cell(colFechaAdq + 1).GetFormattedString().Trim() : null;
            var fechaEnt = colFechaEnt >= 0 ? fila.Cell(colFechaEnt + 1).GetFormattedString().Trim() : null;
            var periodo = colPeriodo >= 0 ? fila.Cell(colPeriodo + 1).GetFormattedString().Trim() : null;
            var estado = colEstado >= 0 ? fila.Cell(colEstado + 1).GetFormattedString().Trim() : null;
            var nroFila = fila.RowNumber();

            if (cantidad <= 0)
            {
                res.Errores.Add($"Fila {nroFila} ({codigo}): cantidad inválida.");
                continue;
            }

            if (costo < 0)
            {
                res.Errores.Add($"Fila {nroFila} ({codigo}): costo inválido.");
                continue;
            }

            res.Lineas.Add(new SaldoInicialLineaImportadaDTO
            {
                Codigo = codigo,
                Cantidad = cantidad,
                CostoUnitario = costo,
                Placa = string.IsNullOrWhiteSpace(placa) ? null : placa,
                Serie = string.IsNullOrWhiteSpace(serie) ? null : serie,
                Modelo = string.IsNullOrWhiteSpace(modelo) ? null : modelo,
                FechaAdquisicion = ParseFecha(fechaAdq),
                FechaEntrada = ParseFecha(fechaEnt),
                Periodo = string.IsNullOrWhiteSpace(periodo) ? null : periodo,
                Estado = string.IsNullOrWhiteSpace(estado) ? null : estado
            });
        }

        if (res.Lineas.Count == 0 && res.Errores.Count == 0)
            res.Errores.Add("El archivo no contiene líneas válidas.");

        return res;
    }

    // ═══════════════════════════════════════════════════════
    // UTILIDADES
    // ═══════════════════════════════════════════════════════
    private static string Obtener(string[] cols, int idx)
        => idx >= 0 && idx < cols.Length ? cols[idx].Trim().Trim('"') : string.Empty;

    private static char DetectarSeparador(string linea)
    {
        int pyc = linea.Count(c => c == ';');
        int coma = linea.Count(c => c == ',');
        int tab = linea.Count(c => c == '\t');

        if (pyc >= coma && pyc >= tab) return ';';
        if (tab >= coma) return '\t';
        return ',';
    }

    private static string[] SplitCsv(string linea, char sep)
    {
        var salida = new List<string>();
        var sb = new StringBuilder();
        bool entreComillas = false;

        foreach (var ch in linea)
        {
            if (ch == '"')
            {
                entreComillas = !entreComillas;
                continue;
            }

            if (ch == sep && !entreComillas)
            {
                salida.Add(sb.ToString());
                sb.Clear();
            }
            else
            {
                sb.Append(ch);
            }
        }

        salida.Add(sb.ToString());
        return salida.ToArray();
    }

    private static string Normalizar(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return string.Empty;

        var plano = s.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder();

        foreach (var c in plano)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                sb.Append(c);
        }

        return sb.ToString().Replace("_", " ").Trim();
    }

    private static int BuscarColumna(List<string> encabezados, params string[] alias)
    {
        for (int i = 0; i < encabezados.Count; i++)
        {
            var h = encabezados[i];
            if (alias.Any(a => h == a || h.Contains(a)))
                return i;
        }
        return -1;
    }

    private static DateTime? ParseFecha(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;

        var t = s.Trim();
        string[] fmts = { "MM/dd/yyyy HH:mm:ss", "MM/dd/yyyy H:mm:ss", "M/d/yyyy H:mm:ss", "MM/dd/yyyy", "M/d/yyyy" };

        if (DateTime.TryParseExact(t, fmts, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
            return d;

        return DateTime.TryParse(t, CultureInfo.InvariantCulture, DateTimeStyles.None, out d) ? d : null;
    }

    private static decimal ParseDecimal(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return 0m;

        var t = s.Trim().Replace("$", "").Replace(" ", "");
        if (t.Length == 0) return 0m;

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
