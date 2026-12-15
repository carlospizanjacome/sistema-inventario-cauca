using Almacen.DTOs;
using Almacen.Helpers;
using Almacen.Interfaces;
using Almacen.Services;
using Dapper;
using Npgsql;
using System.Data;

namespace Almacen.Repositories;

public class KardexRepository : IKardexRepository
{
    private readonly string _cs;
    private readonly UsuarioSesionService _sesion;

    private static readonly string[] TiposValidos =
    {
        "ENTRADA", "SALIDA", "AJUSTE_POS", "AJUSTE_NEG",
        "DEVOLUCION", "TRASLADO", "BAJA", "REVERSO"
    };

    public KardexRepository(IConfiguration cfg, UsuarioSesionService sesion)
    {
        _cs = cfg.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("Falta DefaultConnection.");
        _sesion = sesion;
    }

    private bool DebeFiltrarPorSede() => !_sesion.VeTodasLasDependencias;

    private (string Sql, DynamicParameters Parametros) ConstruirFiltros(string alias)
    {
        var condiciones = new List<string>();
        var parametros = new DynamicParameters();

        if (!_sesion.EsSuperAdmin && _sesion.InstitucionId > 0)
        {
            condiciones.Add($"{alias}.institucion_id = @InstitucionId");
            parametros.Add("InstitucionId", _sesion.InstitucionId);
        }

        if (DebeFiltrarPorSede())
        {
            condiciones.Add($"{alias}.dependencia_id = @DependenciaId");
            parametros.Add("DependenciaId", _sesion.DependenciaId!.Value);
        }

        var sql = condiciones.Count > 0 ? " AND " + string.Join(" AND ", condiciones) : string.Empty;
        return (sql, parametros);
    }

    // ═══════════════════════════════════════════════════════════
    // CATÁLOGO DE CONSUMO
    // ═══════════════════════════════════════════════════════════
    public async Task<IEnumerable<BienConsumoDTO>> ObtenerBienesConsumoAsync()
    {
        var (filtroSql, parametros) = ConstruirFiltros("b");
        var sql = $@"
            SELECT b.id AS Id, b.codigo AS Codigo, b.nombre AS Nombre, b.unidad_medida AS UnidadMedida,
                   b.stock_actual AS StockActual, b.stock_minimo AS StockMinimo, b.cpp_actual AS CppActual,
                   b.valor_stock AS ValorStock, (b.stock_actual <= b.stock_minimo) AS BajoStockMinimo
            FROM bienes b
            WHERE b.tipo_bien = 'consumo' AND b.activo = TRUE {filtroSql}
            ORDER BY b.nombre;";
        using var cn = new NpgsqlConnection(_cs);
        return await cn.QueryAsync<BienConsumoDTO>(sql, parametros);
    }

    public async Task<BienConsumoDTO?> ObtenerBienConsumoPorIdAsync(int id)
    {
        var (filtroSql, parametros) = ConstruirFiltros("b");
        parametros.Add("Id", id);
        var sql = $@"
            SELECT b.id AS Id, b.codigo AS Codigo, b.nombre AS Nombre, b.unidad_medida AS UnidadMedida,
                   b.stock_actual AS StockActual, b.stock_minimo AS StockMinimo, b.cpp_actual AS CppActual,
                   b.valor_stock AS ValorStock, (b.stock_actual <= b.stock_minimo) AS BajoStockMinimo,
                   b.institucion_id AS InstitucionId
            FROM bienes b
            WHERE b.id = @Id AND b.tipo_bien = 'consumo' {filtroSql};";
        using var cn = new NpgsqlConnection(_cs);
        return await cn.QueryFirstOrDefaultAsync<BienConsumoDTO>(sql, parametros);
    }

    public async Task<IEnumerable<BienConsumoDTO>> ObtenerBajoStockMinimoAsync()
    {
        var (filtroSql, parametros) = ConstruirFiltros("b");
        var sql = $@"
            SELECT b.id AS Id, b.codigo AS Codigo, b.nombre AS Nombre, b.unidad_medida AS UnidadMedida,
                   b.stock_actual AS StockActual, b.stock_minimo AS StockMinimo, b.cpp_actual AS CppActual,
                   b.valor_stock AS ValorStock, (b.stock_actual <= b.stock_minimo) AS BajoStockMinimo
            FROM bienes b
            WHERE b.tipo_bien = 'consumo' AND b.activo = TRUE
              AND b.stock_actual <= b.stock_minimo {filtroSql}
            ORDER BY b.stock_actual;";
        using var cn = new NpgsqlConnection(_cs);
        return await cn.QueryAsync<BienConsumoDTO>(sql, parametros);
    }

    public async Task<ResultadoPaginado<BienConsumoDTO>> ObtenerBienesConsumoPaginadoAsync(
        int pagina, int tamano, string? filtroTexto, int? categoriaId, bool? bajoStock)
    {
        if (pagina < 1) pagina = 1;
        if (tamano < 1) tamano = 25;

        var (filtroSql, parametros) = ConstruirFiltros("b");
        var condiciones = new List<string> { "b.tipo_bien = 'consumo'", "b.activo = TRUE" };

        if (!string.IsNullOrWhiteSpace(filtroTexto))
        {
            condiciones.Add("(b.codigo ILIKE @Buscar OR b.nombre ILIKE @Buscar)");
            parametros.Add("Buscar", $"%{filtroTexto}%");
        }
        if (categoriaId.HasValue && categoriaId > 0)
        {
            condiciones.Add("b.categoria_id = @CatId");
            parametros.Add("CatId", categoriaId.Value);
        }
        if (bajoStock == true) condiciones.Add("b.stock_actual <= b.stock_minimo");

        var whereExtra = " AND " + string.Join(" AND ", condiciones);
        parametros.Add("Tamano", tamano);
        parametros.Add("Offset", (pagina - 1) * tamano);

        var sqlCount = $"SELECT COUNT(*) FROM bienes b WHERE 1=1 {filtroSql} {whereExtra};";
        var sqlData = $@"
            SELECT b.id AS Id, b.codigo AS Codigo, b.nombre AS Nombre, b.categoria_id AS CategoriaId,
                   b.unidad_medida AS UnidadMedida, b.stock_actual AS StockActual, b.stock_minimo AS StockMinimo,
                   b.cpp_actual AS CppActual, b.valor_stock AS ValorStock,
                   (b.stock_actual <= b.stock_minimo) AS BajoStockMinimo
            FROM bienes b
            WHERE 1=1 {filtroSql} {whereExtra}
            ORDER BY b.nombre LIMIT @Tamano OFFSET @Offset;";

        using var cn = new NpgsqlConnection(_cs);
        var total = await cn.ExecuteScalarAsync<int>(sqlCount, parametros);
        var items = (await cn.QueryAsync<BienConsumoDTO>(sqlData, parametros)).ToList();

        return new ResultadoPaginado<BienConsumoDTO>
        {
            Items = items,
            TotalRegistros = total,
            PaginaActual = pagina,
            TamanoPagina = tamano
        };
    }

    public Task<int> CrearBienConsumoAsync(BienConsumoDTO dto)
        => throw new NotSupportedException("El catálogo se administra en Artículos.");

    public Task<bool> ActualizarBienConsumoAsync(BienConsumoDTO dto)
        => throw new NotSupportedException("El catálogo se administra en Artículos.");

    public Task<bool> EliminarBienConsumoAsync(int id)
        => throw new NotSupportedException("El catálogo se administra en Artículos.");

    public async Task<bool> ExisteCodigoConsumoAsync(string codigo, int? excluirId = null)
    {
        var (filtro, parametros) = ConstruirFiltros("b");
        parametros.Add("Codigo", codigo);
        parametros.Add("ExcluirId", excluirId, DbType.Int32);

        var sql = $@"
            SELECT COUNT(*) FROM bienes b
            WHERE b.codigo = @Codigo AND b.activo = TRUE
              {filtro}
              AND (@ExcluirId IS NULL OR b.id <> @ExcluirId);";

        using var cn = new NpgsqlConnection(_cs);
        return await cn.ExecuteScalarAsync<int>(sql, parametros) > 0;
    }

    // ═══════════════════════════════════════════════════════════
    // MOVIMIENTOS
    // ═══════════════════════════════════════════════════════════
    public async Task<ResultadoPaginado<MovimientoConsumoDTO>> ObtenerMovimientosPaginadosAsync(
        int pagina, int tamano, string? filtroTexto, int? bienId, string? tipoMovimiento = null,
        DateTime? fechaDesde = null, DateTime? fechaHasta = null)
    {
        if (pagina < 1) pagina = 1;
        if (tamano < 1) tamano = 25;

        var (filtroSql, parametros) = ConstruirFiltros("m");
        var condiciones = new List<string> { "COALESCE(m.anulada, false) = false" };

        if (bienId.HasValue && bienId.Value > 0)
        {
            condiciones.Add("m.bien_id = @BienId");
            parametros.Add("BienId", bienId.Value);
        }

        if (!string.IsNullOrWhiteSpace(tipoMovimiento))
        {
            condiciones.Add("m.tipo_movimiento = @TipoMovimiento");
            parametros.Add("TipoMovimiento", tipoMovimiento);
        }

        if (fechaDesde.HasValue)
        {
            condiciones.Add("m.fecha_movimiento >= @FechaDesde");
            parametros.Add("FechaDesde", fechaDesde.Value.Date);
        }

        if (fechaHasta.HasValue)
        {
            condiciones.Add("m.fecha_movimiento < @FechaHasta");
            parametros.Add("FechaHasta", fechaHasta.Value.Date);
        }

        if (!string.IsNullOrWhiteSpace(filtroTexto))
        {
            condiciones.Add("(b.codigo ILIKE @Buscar OR b.nombre ILIKE @Buscar OR m.documento_referencia ILIKE @Buscar)");
            parametros.Add("Buscar", $"%{filtroTexto}%");
        }

        var whereExtra = " AND " + string.Join(" AND ", condiciones);

        parametros.Add("Tamano", tamano);
        parametros.Add("Offset", (pagina - 1) * tamano);

        var sqlCount = $@"
            SELECT COUNT(*)
            FROM kardex m
            INNER JOIN bienes b ON b.id = m.bien_id
            WHERE 1=1 {filtroSql} {whereExtra};";

        var sqlData = $@"
            SELECT m.id AS Id, m.bien_id AS BienId, b.codigo AS BienCodigo, b.nombre AS BienNombre,
                   m.tipo_movimiento AS TipoMovimiento, m.fecha_movimiento::timestamp AS FechaMovimiento,
                   m.cantidad AS Cantidad, m.costo_unitario AS CostoUnitario, m.valor_movimiento AS ValorMovimiento,
                   m.saldo_cantidad AS SaldoCantidad, m.saldo_valor AS SaldoValor, m.cpp AS Cpp,
                   m.documento_referencia AS DocumentoReferencia, m.observaciones AS Observaciones,
                   m.funcionario_recibe_id AS FuncionarioRecibeId, f.nombre_completo AS FuncionarioRecibeNombre
            FROM kardex m
            INNER JOIN bienes b ON b.id = m.bien_id
            LEFT JOIN funcionarios f ON f.id = m.funcionario_recibe_id
            WHERE 1=1 {filtroSql} {whereExtra}
            ORDER BY m.fecha_movimiento DESC, m.id DESC
            LIMIT @Tamano OFFSET @Offset;";

        using var cn = new NpgsqlConnection(_cs);
        var total = await cn.ExecuteScalarAsync<int>(sqlCount, parametros);
        var items = (await cn.QueryAsync<MovimientoConsumoDTO>(sqlData, parametros)).ToList();

        return new ResultadoPaginado<MovimientoConsumoDTO>
        {
            Items = items,
            TotalRegistros = total,
            PaginaActual = pagina,
            TamanoPagina = tamano
        };
    }

    public async Task<IEnumerable<MovimientoConsumoDTO>> ObtenerMovimientosAsync(int? bienId = null)
    {
        var (filtroSql, parametros) = ConstruirFiltros("m");

        var condBien = bienId.HasValue ? " AND m.bien_id = @BienId" : "";
        if (bienId.HasValue) parametros.Add("BienId", bienId.Value);

        var sql = $@"
            SELECT m.id AS Id, m.bien_id AS BienId, m.tipo_movimiento AS TipoMovimiento,
                   m.fecha_movimiento::timestamp AS FechaMovimiento, m.cantidad AS Cantidad,
                   m.costo_unitario AS CostoUnitario, m.valor_movimiento AS ValorMovimiento,
                   m.saldo_cantidad AS SaldoCantidad, m.saldo_valor AS SaldoValor, m.cpp AS Cpp,
                   m.documento_referencia AS DocumentoReferencia, m.observaciones AS Observaciones,
                   m.funcionario_recibe_id AS FuncionarioRecibeId, f.nombre_completo AS FuncionarioRecibeNombre
            FROM kardex m
            LEFT JOIN funcionarios f ON f.id = m.funcionario_recibe_id
            WHERE COALESCE(m.anulada, false) = false {filtroSql} {condBien}
            ORDER BY m.fecha_movimiento ASC, m.id ASC;";

        using var cn = new NpgsqlConnection(_cs);
        return await cn.QueryAsync<MovimientoConsumoDTO>(sql, parametros);
    }

    public async Task<IEnumerable<MovimientoConsumoDTO>> ObtenerKardexAsync(int bienId)
    {
        return await ObtenerMovimientosAsync(bienId);
    }

    // ═══════════════════════════════════════════════════════════
    // REPORTE MENSUAL
    // ═══════════════════════════════════════════════════════════
    public async Task<List<KardexReporteDTO>> ObtenerReporteAsync(DateTime desde, DateTime hasta, int? bienId = null)
    {
        desde = desde.Date;
        hasta = hasta.Date;

        var resultado = new List<KardexReporteDTO>();
        using var cn = new NpgsqlConnection(_cs);

        // ── Encabezado: institución sobre bienes; dependencia sobre kardex ──
        var pB = new DynamicParameters();
        pB.Add("Desde", desde);
        pB.Add("Hasta", hasta);

        var condInstitucion = "";
        if (!_sesion.EsSuperAdmin && _sesion.InstitucionId > 0)
        {
            condInstitucion = " AND b.institucion_id = @InstitucionId";
            pB.Add("InstitucionId", _sesion.InstitucionId);
        }

        var condDependencia = "";
        if (DebeFiltrarPorSede())
        {
            condDependencia = " AND k.dependencia_id = @DependenciaId";
            pB.Add("DependenciaId", _sesion.DependenciaId!.Value);
        }

        var condBien = "";
        if (bienId.HasValue && bienId.Value > 0)
        {
            condBien = " AND b.id = @BienId";
            pB.Add("BienId", bienId.Value);
        }

        var sqlBienes = $@"
        SELECT b.id AS BienId, b.codigo AS Codigo, b.nombre AS Nombre,
               COALESCE(b.unidad_medida,'') AS UnidadMedida, b.tipo_bien AS TipoBien
        FROM bienes b
        WHERE b.tipo_bien = 'consumo' AND b.activo = TRUE {condInstitucion} {condBien}
          AND EXISTS (SELECT 1 FROM kardex k
                      WHERE k.bien_id = b.id AND COALESCE(k.anulada,false) = false
                        AND k.fecha_movimiento >= @Desde AND k.fecha_movimiento < @Hasta
                        {condDependencia})
        ORDER BY b.nombre;";

        var bienes = (await cn.QueryAsync<BienReporte>(sqlBienes, pB)).ToList();

        foreach (var bien in bienes)
        {
            // ── Saldo inicial: último movimiento antes del período ──
            var pIni = new DynamicParameters();
            pIni.Add("BienId", bien.BienId);
            pIni.Add("Desde", desde);

            var condDepIni = "";
            if (DebeFiltrarPorSede())
            {
                condDepIni = " AND dependencia_id = @DependenciaId";
                pIni.Add("DependenciaId", _sesion.DependenciaId!.Value);
            }

            var ini = await cn.QueryFirstOrDefaultAsync<SaldoKardex>($@"
            SELECT saldo_cantidad AS Cantidad, saldo_valor AS Valor, cpp AS Cpp
            FROM kardex
            WHERE bien_id = @BienId AND COALESCE(anulada,false) = false
              AND fecha_movimiento < @Desde {condDepIni}
            ORDER BY fecha_movimiento DESC, id DESC
            LIMIT 1;", pIni);

            var (filtroM, pM) = ConstruirFiltros("m");
            pM.Add("BienId", bien.BienId);
            pM.Add("Desde", desde);
            pM.Add("Hasta", hasta);

            var movs = (await cn.QueryAsync<MovReporte>($@"
            SELECT m.fecha_movimiento::timestamp AS Fecha,
                   COALESCE(NULLIF(m.documento_referencia,''),'—') AS Documento,
                   m.tipo_movimiento AS Tipo,
                   COALESCE(NULLIF(m.observaciones,''), m.documento_referencia, '—') AS Detalle,
                   m.cantidad AS Cantidad,
                   m.costo_unitario AS CostoUnitario,
                   m.valor_movimiento AS ValorMovimiento,
                   m.saldo_cantidad AS SaldoCantidad,
                   m.saldo_valor AS SaldoValor,
                   m.cpp AS Cpp
            FROM kardex m
            WHERE m.bien_id = @BienId AND COALESCE(m.anulada,false) = false
              AND m.fecha_movimiento >= @Desde AND m.fecha_movimiento < @Hasta {filtroM}
            ORDER BY m.fecha_movimiento ASC, m.id ASC;", pM)).ToList();

            var dto = new KardexReporteDTO
            {
                BienId = bien.BienId,
                Codigo = bien.Codigo,
                Nombre = bien.Nombre,
                UnidadMedida = bien.UnidadMedida,
                TipoBien = bien.TipoBien,
                SaldoInicialCantidad = ini?.Cantidad ?? 0,
                SaldoInicialValor = ini?.Valor ?? 0,
                SaldoInicialCpp = ini?.Cpp ?? 0
            };

            foreach (var m in movs)
            {
                var esEntrada = m.Tipo is "ENTRADA" or "AJUSTE_POS" or "DEVOLUCION";
                dto.Lineas.Add(new KardexReporteLineaDTO
                {
                    Fecha = m.Fecha,
                    Documento = m.Documento,
                    Tipo = m.Tipo,
                    Detalle = m.Detalle,
                    EntradaCantidad = esEntrada ? m.Cantidad : 0,
                    EntradaValorUnitario = esEntrada ? m.CostoUnitario : 0,
                    EntradaValorTotal = esEntrada ? m.ValorMovimiento : 0,
                    SalidaCantidad = esEntrada ? 0 : m.Cantidad,
                    SalidaValorUnitario = esEntrada ? 0 : m.CostoUnitario,
                    SalidaValorTotal = esEntrada ? 0 : m.ValorMovimiento,
                    SaldoCantidad = m.SaldoCantidad,
                    SaldoCpp = m.Cpp,
                    SaldoValor = m.SaldoValor
                });
            }

            resultado.Add(dto);
        }

        return resultado;
    }


    public async Task<CompromisoDTO> VerificarCompromisoConsumoAsync(int bienId)
    {
        return await Task.FromResult(new CompromisoDTO());
    }

    // ═══════════════════════════════════════════════════════════
    // REGISTRAR MOVIMIENTO
    // ═══════════════════════════════════════════════════════════
    public async Task<int> RegistrarMovimientoAsync(MovimientoConsumoDTO dto)
    {
        if (dto is null) throw new InvalidOperationException("Movimiento inválido.");
        if (dto.BienId <= 0) throw new InvalidOperationException("Debe seleccionar un bien.");
        if (dto.Cantidad <= 0) throw new InvalidOperationException("La cantidad debe ser mayor que cero.");

        var tipo = (dto.TipoMovimiento ?? string.Empty).ToUpperInvariant();
        if (!TiposValidos.Contains(tipo))
            throw new InvalidOperationException($"Tipo de movimiento no válido: {dto.TipoMovimiento}.");

        if (string.IsNullOrWhiteSpace(dto.DocumentoReferencia))
            throw new InvalidOperationException("El documento soporte es obligatorio (factura, acta o resolución).");

        var esEntrada = tipo is "ENTRADA" or "AJUSTE_POS" or "DEVOLUCION";

        if (esEntrada && tipo == "ENTRADA" && dto.CostoUnitario <= 0)
            throw new InvalidOperationException("El costo unitario de la entrada debe ser mayor que cero.");

        var fecha = (dto.FechaMovimiento ?? DateTime.Today).Date;
        var anio = (short)fecha.Year;
        var periodo = fecha.ToString("yyyyMM");
        var usuarioId = _sesion.UsuarioActual?.Id;

        using var cn = new NpgsqlConnection(_cs);
        await cn.OpenAsync();
        using var tx = await cn.BeginTransactionAsync();

        try
        {
            var bien = await cn.QueryFirstOrDefaultAsync<BienBloqueado>(@"
                SELECT id AS Id,
                       COALESCE(stock_actual, 0) AS StockActual,
                       COALESCE(cpp_actual, 0)   AS CppActual,
                       COALESCE(valor_stock, 0)  AS ValorStock,
                       institucion_id            AS InstitucionId,
                       dependencia_id            AS DependenciaId
                FROM bienes
                WHERE id = @BienId AND activo = TRUE
                FOR UPDATE;",
                new { dto.BienId }, tx);

            if (bien is null)
                throw new InvalidOperationException("El bien no existe o está inactivo.");

            var tipoBienKardex = await cn.ExecuteScalarAsync<string>(
                "SELECT tipo_bien FROM bienes WHERE id = @BienId;",
                new { dto.BienId }, tx);

            if (!string.Equals(tipoBienKardex, "consumo", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException(
                    "El Kárdex solo admite bienes de consumo. El bien seleccionado es de tipo " +
                    tipoBienKardex + ".");

            if (DebeFiltrarPorSede() && bien.DependenciaId != _sesion.DependenciaId)
                throw new InvalidOperationException("El bien no pertenece a su sede.");

            var ultimaFecha = await cn.ExecuteScalarAsync<DateTime?>(@"
                SELECT MAX(fecha_movimiento) FROM kardex WHERE bien_id = @BienId;",
                new { dto.BienId }, tx);

            if (ultimaFecha.HasValue && fecha < ultimaFecha.Value.Date)
                throw new InvalidOperationException(
                    $"No se puede registrar un movimiento con fecha {fecha:dd/MM/yyyy}: el último movimiento es del {ultimaFecha.Value:dd/MM/yyyy}.");

            decimal saldoCantAnterior = bien.StockActual;
            decimal saldoValAnterior = bien.ValorStock;
            decimal cppAnterior = bien.CppActual;

            decimal costoUnitario = esEntrada
                ? Math.Round(dto.CostoUnitario > 0 ? dto.CostoUnitario : cppAnterior, 6)
                : cppAnterior;

            decimal saldoCantNuevo;
            decimal saldoValNuevo;
            decimal cppNuevo;

            if (esEntrada)
            {
                saldoCantNuevo = saldoCantAnterior + dto.Cantidad;
                saldoValNuevo = Math.Round(saldoValAnterior + (dto.Cantidad * costoUnitario), 2);
                cppNuevo = saldoCantNuevo > 0
                    ? Math.Round(saldoValNuevo / saldoCantNuevo, 6)
                    : 0;
            }
            else
            {
                if (dto.Cantidad > saldoCantAnterior)
                    throw new InvalidOperationException(
                        $"Stock insuficiente: disponible {saldoCantAnterior:N2}, solicitado {dto.Cantidad:N2}.");

                saldoCantNuevo = saldoCantAnterior - dto.Cantidad;
                saldoValNuevo = Math.Round(saldoCantNuevo * cppAnterior, 2);
                cppNuevo = cppAnterior;
            }

            decimal valorMovimiento = Math.Round(dto.Cantidad * costoUnitario, 2);

            var dependenciaId = _sesion.VeTodasLasDependencias
                ? (dto.DependenciaId ?? bien.DependenciaId ?? 0)
                : (_sesion.DependenciaId ?? 0);

            if (dependenciaId <= 0)
                throw new InvalidOperationException("No se pudo determinar la dependencia del movimiento.");

            const string sqlInsert = @"
                INSERT INTO kardex
                    (bien_id, institucion_id, dependencia_id, tipo_movimiento,
                     fecha_movimiento, cantidad, costo_unitario, valor_movimiento,
                     saldo_cantidad, saldo_valor, cpp,
                     documento_referencia, documento_tipo, observaciones, funcionario_recibe_id,
                     anio, consecutivo, periodo, usuario_registra_id, origen_tipo)
                VALUES
                    (@BienId, @InstitucionId, @DependenciaId, @TipoMovimiento,
                     @FechaMovimiento, @Cantidad, @CostoUnitario, @ValorMovimiento,
                     @SaldoCantidad, @SaldoValor, @Cpp,
                     @DocumentoReferencia, @DocumentoTipo, @Observaciones, @FuncionarioRecibeId,
                     @Anio, fn_kardex_siguiente_consecutivo(@InstitucionId, @Anio),
                     @Periodo, @UsuarioId, @OrigenTipo)
                RETURNING id;";

            var idMov = await cn.ExecuteScalarAsync<int>(sqlInsert, new
            {
                dto.BienId,
                InstitucionId = bien.InstitucionId,
                DependenciaId = dependenciaId,
                TipoMovimiento = tipo,
                FechaMovimiento = fecha,
                dto.Cantidad,
                CostoUnitario = costoUnitario,
                ValorMovimiento = valorMovimiento,
                SaldoCantidad = saldoCantNuevo,
                SaldoValor = saldoValNuevo,
                Cpp = cppNuevo,
                dto.DocumentoReferencia,
                DocumentoTipo = string.IsNullOrWhiteSpace(dto.DocumentoTipo) ? "MANUAL" : dto.DocumentoTipo,
                dto.Observaciones,
                dto.FuncionarioRecibeId,
                Anio = anio,
                Periodo = periodo,
                UsuarioId = usuarioId,
                OrigenTipo = "MANUAL"
            }, tx);

            await cn.ExecuteAsync(@"
                UPDATE bienes
                   SET stock_actual = @SaldoCantidad,
                       cpp_actual   = @Cpp,
                       valor_stock  = @SaldoValor,
                       updated_at   = NOW()
                 WHERE id = @BienId;",
                new
                {
                    SaldoCantidad = saldoCantNuevo,
                    Cpp = cppNuevo,
                    SaldoValor = saldoValNuevo,
                    dto.BienId
                }, tx);

            await tx.CommitAsync();
            return idMov;
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    private sealed class BienBloqueado
    {
        public int Id { get; set; }
        public decimal StockActual { get; set; }
        public decimal CppActual { get; set; }
        public decimal ValorStock { get; set; }
        public int InstitucionId { get; set; }
        public int? DependenciaId { get; set; }
    }

    private sealed class BienReporte
    {
        public int BienId { get; set; }
        public string Codigo { get; set; } = "";
        public string Nombre { get; set; } = "";
        public string UnidadMedida { get; set; } = "";
        public string TipoBien { get; set; } = "";
    }

    private sealed class SaldoKardex
    {
        public decimal Cantidad { get; set; }
        public decimal Valor { get; set; }
        public decimal Cpp { get; set; }
    }

    private sealed class MovReporte
    {
        public DateTime? Fecha { get; set; }
        public string Documento { get; set; } = "";
        public string Tipo { get; set; } = "";
        public string Detalle { get; set; } = "";
        public decimal Cantidad { get; set; }
        public decimal CostoUnitario { get; set; }
        public decimal ValorMovimiento { get; set; }
        public decimal SaldoCantidad { get; set; }
        public decimal SaldoValor { get; set; }
        public decimal Cpp { get; set; }
    }
}
