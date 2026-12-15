using System.Globalization;
using System.Text;
using Almacen.DTOs;
using Almacen.Interfaces;

namespace Almacen.Services;

/// <summary>
/// Importa facturas de entrada desde Excel (.xlsx) o CSV (.csv).
/// Detecta columnas por encabezado: CÓDIGO, DESCRIPCIÓN, CANTIDAD, VALOR UNITARIO, IVA (%).
/// El PDF ya no se soporta.
/// </summary>
public class EntradaImportExcelService
{
    private readonly IEntradaRepository _repo;

    public EntradaImportExcelService(IEntradaRepository repo) => _repo = repo;

    private sealed class FilaImportada
    {
        public int Pagina { get; set; }
        public string Codigo { get; set; } = "";
        public string Descripcion { get; set; } = "";
        public string Cantidad { get; set; } = "";
        public string ValorUnitario { get; set; } = "";
        public string ValorTotal { get; set; } = "";
        public string Iva { get; set; } = "";
        public string ValorTotalIva { get; set; } = "";
    }

    // ═══════════════════════════════════════════════════════
    // LECTURA PRINCIPAL
    // ═══════════════════════════════════════════════════════
    public async Task<ImportacionEntradaDTO> LeerAsync(Stream archivo, string nombreArchivo)
    {
        using var ms = new MemoryStream();
        await archivo.CopyToAsync(ms);
        var bytes = ms.ToArray();

        var ext = Path.GetExtension(nombreArchivo).ToLowerInvariant();

        var res = new ImportacionEntradaDTO
        {
            Archivo = nombreArchivo,
            Paginas = 1,
            TotalPdf = null
        };

        if (ext is not ".xlsx" and not ".csv")
        {
            res.Errores.Add("Formato no soportado. Use Excel (.xlsx) o CSV (.csv).");
            return res;
        }

        var filas = await Task.Run(() => LeerTabla(bytes, ext));

        if (filas.Count == 0)
        {
            res.Errores.Add("No se reconoció ninguna fila de artículos.");
            return res;
        }

        res.TotalPdf = Math.Round(filas.Sum(f =>
        {
            var porFila = Num(f.ValorTotalIva);
            if (porFila > 0) return porFila;

            return Math.Round(
                Num(f.Cantidad) * Num(f.ValorUnitario) * (1 + Num(f.Iva) / 100m), 2);
        }), 2);

        var codigos = filas
            .Select(f => SoloDigitos(f.Codigo))
            .Where(c => c.Length > 0)
            .Distinct()
            .ToList();

        var bienes = await _repo.BuscarBienesPorCodigosAsync(codigos);
        var porCodigo = bienes
            .Where(b => !string.IsNullOrWhiteSpace(b.BienCodigo))
            .GroupBy(b => b.BienCodigo!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int fila = 0;

        foreach (var f in filas)
        {
            fila++;
            var codigo = SoloDigitos(f.Codigo);

            var linea = new ImportacionEntradaLineaDTO
            {
                Fila = fila,
                Pagina = f.Pagina,
                CodigoOriginal = f.Codigo,
                Codigo = codigo,
                Descripcion = f.Descripcion,
                Cantidad = Num(f.Cantidad),
                ValorUnitario = Num(f.ValorUnitario),
                Iva = Num(f.Iva),
                ValorTotal = Num(f.ValorTotalIva)
            };

            if (linea.Cantidad <= 0 && linea.ValorUnitario > 0 && linea.ValorTotal > 0)
                linea.Cantidad = Math.Round(linea.ValorTotal / linea.ValorUnitario, 0);

            if (linea.ValorUnitario <= 0 && linea.ValorTotal > 0 && linea.Cantidad > 0)
                linea.ValorUnitario = Math.Round(
                    linea.ValorTotal / (linea.Cantidad * (1 + linea.Iva / 100m)), 2);

            if (linea.ValorTotal <= 0 && linea.ValorUnitario > 0 && linea.Cantidad > 0)
                linea.ValorTotal = Math.Round(
                    linea.Cantidad * linea.ValorUnitario * (1 + linea.Iva / 100m), 2);

            if (codigo.Length == 0)
            {
                linea.Error = "Sin código legible.";
                res.Lineas.Add(linea);
                continue;
            }

            if (linea.Cantidad <= 0)
            {
                linea.Error = "Cantidad inválida.";
                res.Lineas.Add(linea);
                continue;
            }

            if (!vistos.Add(codigo))
            {
                linea.Error = $"Código {codigo} duplicado en el documento.";
                res.Advertencias.Add($"Fila {fila}: código {codigo} repetido; se omite.");
                res.Lineas.Add(linea);
                continue;
            }

            if (!porCodigo.TryGetValue(codigo, out var bien))
            {
                linea.Error = $"El código {codigo} no existe en el catálogo.";
                linea.Candidatos = (await _repo.BuscarBienesPorSufijoAsync(codigo)).ToList();
                res.Lineas.Add(linea);
                continue;
            }

            AplicarCatalogo(linea, bien);
            res.Lineas.Add(linea);
        }

        res.TotalUnidades = res.Lineas.Sum(l => l.Cantidad);
        res.TotalCalculado = res.Lineas
            .Sum(l => Math.Round(l.Cantidad * l.ValorUnitario * (1 + l.Iva / 100m), 2));

        if (!res.Cuadra)
            res.Errores.Add(
                $"El total del documento ({res.TotalPdf:N2}) no cuadra con lo calculado ({res.TotalCalculado:N2}).");

        return res;
    }

    private static void AplicarCatalogo(ImportacionEntradaLineaDTO linea, EntradaDetalleDTO bien)
    {
        linea.BienId = bien.BienId;
        linea.TipoBien = bien.TipoBien;
        linea.UnidadMedida = bien.UnidadMedida;

        if (string.IsNullOrWhiteSpace(linea.Descripcion))
            linea.Descripcion = bien.BienNombre ?? bien.Descripcion;

        if (linea.ValorUnitario <= 0 && bien.ValorUnitario > 0)
            linea.ValorUnitario = bien.ValorUnitario;

        if (linea.ValorTotal <= 0)
            linea.ValorTotal = Math.Round(linea.Cantidad * linea.ValorUnitario * (1 + linea.Iva / 100m), 2);

        linea.Error = null;
    }

    // ═══════════════════════════════════════════════════════
    // LECTURA EXCEL (.xlsx) / CSV (.csv)
    // ═══════════════════════════════════════════════════════
    private static List<FilaImportada> LeerTabla(byte[] bytes, string ext)
    {
        var filas = new List<FilaImportada>();

        try
        {
            var registros = new List<string[]>();

            if (ext == ".csv")
            {
                var txt = Encoding.UTF8.GetString(bytes).Replace("\r", "");
                var sep = txt.Contains(';') ? ';' : ',';

                foreach (var linea in txt.Split('\n'))
                {
                    var t = linea.Trim();
                    if (t.Length == 0) continue;

                    var partes = t.Split(sep)
                                  .Select(p => p.Trim().Trim('"'))
                                  .ToArray();
                    if (partes.Length < 3) continue;

                    registros.Add(partes);
                }
            }
            else
            {
                using var wb = new ClosedXML.Excel.XLWorkbook(new MemoryStream(bytes));
                var ws = wb.Worksheets.First();

                foreach (var row in ws.RowsUsed())
                {
                    var ultima = row.LastCellUsed()?.Address.ColumnNumber ?? 0;
                    if (ultima < 3) continue;

                    var c = row.Cells(1, ultima)
                               .Select(x => x.GetString()?.Trim() ?? "")
                               .ToArray();

                    if (c.All(string.IsNullOrWhiteSpace)) continue;
                    registros.Add(c);
                }
            }

            if (registros.Count == 0) return filas;

            var (iCod, iDesc, iCant, iUnit, iIva, desde) = DetectarColumnasTabla(registros);

            int pagina = 1;

            for (int r = desde; r < registros.Count; r++)
            {
                var c = registros[r];

                string Celda(int i) => i >= 0 && i < c.Length ? c[i].Trim() : "";

                var codigo = Celda(iCod);
                if (codigo.Length == 0 || !codigo.Any(char.IsDigit)) continue;

                var f = new FilaImportada
                {
                    Pagina = pagina++,
                    Codigo = codigo,
                    Descripcion = Celda(iDesc),
                    Cantidad = Celda(iCant),
                    ValorUnitario = Celda(iUnit),
                    Iva = Celda(iIva).Replace("%", "").Trim(),
                    ValorTotal = "",
                    ValorTotalIva = ""
                };

                var cant = Num(f.Cantidad);
                var unit = Num(f.ValorUnitario);
                var iva = Num(f.Iva);

                // Si la columna "IVA" trae el subtotal/valor total (número > 100),
                // se toma como valor total y el IVA queda en 0.
                if (iva > 100m)
                {
                    f.ValorTotalIva = iva.ToString("F2", CultureInfo.InvariantCulture);
                    f.Iva = "0";
                }
                else if (cant > 0 && unit > 0)
                {
                    var total = Math.Round(cant * unit * (1 + iva / 100m), 2);
                    f.ValorTotalIva = total.ToString("F2", CultureInfo.InvariantCulture);
                }

                filas.Add(f);
            }
        }
        catch { /* archivo inválido → se reportará vacío */ }

        return filas;
    }

    private static (int Cod, int Desc, int Cant, int Unit, int Iva, int Desde)
        DetectarColumnasTabla(List<string[]> registros)
    {
        int limite = Math.Min(registros.Count, 25);

        for (int r = 0; r < limite; r++)
        {
            var fila = registros[r];
            int iCod = -1, iDesc = -1, iCant = -1, iUnit = -1, iIva = -1;

            for (int i = 0; i < fila.Length; i++)
            {
                var h = Normaliza(fila[i]);
                if (h.Length == 0) continue;

                if (iCod < 0 && (h.StartsWith("CODIGO") || h == "COD" || h.StartsWith("COD ")))
                    iCod = i;
                else if (iDesc < 0 && (h.StartsWith("DESCRIP") || h.StartsWith("DETALLE") || h.StartsWith("NOMBRE")))
                    iDesc = i;
                else if (iCant < 0 && (h.StartsWith("CANT") || h == "UND" || h == "UNIDADES"))
                    iCant = i;
                else if (iUnit < 0 && (h.StartsWith("VLR") || h.StartsWith("VALOR")) && h.Contains("UNIT"))
                    iUnit = i;
                else if (iUnit < 0 && (h.StartsWith("VR UNIT") || h == "VUNIT" || h == "V/UNIT"))
                    iUnit = i;
                else if (iIva < 0 && (h.StartsWith("IVA") || h.StartsWith("IMPUESTO")))
                    iIva = i;
            }

            if (iCod >= 0 && iCant >= 0)
            {
                if (iDesc < 0) iDesc = iCod + 1;
                if (iUnit < 0) iUnit = iCant + 1;
                if (iIva < 0) iIva = iUnit + 1;
                return (iCod, iDesc, iCant, iUnit, iIva, r + 1);
            }
        }

        var muestra = registros
            .Where(x => x.Any(v => !string.IsNullOrWhiteSpace(v)))
            .Take(30)
            .ToList();

        int maxCols = muestra.Count == 0 ? 0 : muestra.Max(x => x.Length);
        int mejor = 0, puntaje = -1;

        for (int i = 0; i < maxCols; i++)
        {
            int p = 0;
            foreach (var fila in muestra)
                if (i < fila.Length && SoloDigitos(fila[i]).Length >= 4) p++;

            if (p > puntaje) { puntaje = p; mejor = i; }
        }

        int cod = puntaje > 0 ? mejor : 0;
        return (cod, cod + 1, cod + 2, cod + 3, cod + 4, 0);
    }

    // ═══════════════════════════════════════════════════════
    // HELPERS
    // ═══════════════════════════════════════════════════════
    private static string Normaliza(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return "";
        var t = s.Trim().ToUpperInvariant().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder();
        foreach (var c in t)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                sb.Append(c);
        return sb.ToString();
    }

    private static string SoloDigitos(string? s)
        => new string((s ?? "").Where(char.IsDigit).ToArray());

    private static decimal Num(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return 0m;

        var t = s.Trim().Replace("$", "").Replace(" ", "");
        if (t is "" or "-") return 0m;

        if (t.Contains(','))
            t = t.Replace(".", "").Replace(',', '.');
        else if (t.Count(c => c == '.') > 1)
            t = t.Replace(".", "");

        return decimal.TryParse(t, NumberStyles.Any, CultureInfo.InvariantCulture, out var v) ? v : 0m;
    }
}
