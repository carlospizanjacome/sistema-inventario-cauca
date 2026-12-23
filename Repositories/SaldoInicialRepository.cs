using Almacen.DTOs;
using Almacen.Helpers;
using Almacen.Interfaces;
using Almacen.Services;
using Dapper;
using Npgsql;

namespace Almacen.Repositories;

public class SaldoInicialRepository : ISaldoInicialRepository
{
    private readonly string _cs;
    private readonly UsuarioSesionService _sesion;
    private readonly IEstadoRepository _estadoRepo;

    public SaldoInicialRepository(
        IConfiguration cfg,
        UsuarioSesionService sesion,
        IEstadoRepository estadoRepo)
    {
        _cs = cfg.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("Falta la cadena DefaultConnection.");
        _sesion = sesion;
        _estadoRepo = estadoRepo;
    }

    // ═══════════════════════════════════════════════════════════
    // LISTADO
    // ═══════════════════════════════════════════════════════════
    public async Task<ResultadoPaginado<ActaAperturaDTO>> ListarAsync(
        int pagina = 1, int tamano = 25, string? filtro = null)
    {
        if (pagina < 1) pagina = 1;
        if (tamano < 1) tamano = 25;
        if (tamano > 200) tamano = 200;

        string filtroDep = _sesion.VeTodasLasDependencias
            ? string.Empty
            : " AND a.dependencia_id = @DependenciaSesion";

        string where = $@"
            FROM actas_apertura a
            LEFT JOIN ubicaciones u   ON u.id = a.bodega_id
            LEFT JOIN dependencias d  ON d.id = a.dependencia_id
            LEFT JOIN funcionarios f  ON f.id = a.responsable_id
            WHERE 1 = 1{filtroDep}
              AND (CAST(@Filtro AS text) IS NULL
                   OR a.numero::text ILIKE @Filtro
                   OR COALESCE(u.nombre, '') ILIKE @Filtro
                   OR COALESCE(d.nombre, '') ILIKE @Filtro)";

        string sqlCount = "SELECT COUNT(*) " + where + ";";

        string sqlData = @"
            SELECT a.id                                AS Id,
                   a.numero                            AS Numero,
                   a.anio                              AS Anio,
                   a.fecha_corte::timestamp            AS FechaCorte,
                   a.bodega_id                         AS BodegaId,
                   u.nombre                            AS BodegaNombre,
                   a.dependencia_id                    AS DependenciaId,
                   d.nombre                            AS DependenciaNombre,
                   a.responsable_id                    AS ResponsableId,
                   f.nombre_completo                   AS ResponsableNombre,
                   a.observaciones                     AS Observaciones,
                   a.estado                            AS Estado,
                   a.anulada                           AS Anulada,
                   a.anulada_motivo                    AS AnuladaMotivo,
                   a.anulada_fecha                     AS AnuladaFecha,
                   a.anulada_por                       AS AnuladaPor,
                   a.institucion_id                    AS InstitucionId,
                   a.usuario_registra_id               AS UsuarioRegistraId,
                   a.created_at                        AS CreatedAt,
                   a.updated_at                        AS UpdatedAt,
                   COALESCE((
                       SELECT SUM(det.cantidad * det.costo_unitario)
                       FROM actas_apertura_detalle det
                       WHERE det.acta_id = a.id
                   ), 0)                               AS TotalValorListado
            " + where + @"
            ORDER BY a.anio DESC, a.numero DESC
            LIMIT @Tamano OFFSET @Offset;";

        var p = new DynamicParameters();
        p.Add("Filtro",
            string.IsNullOrWhiteSpace(filtro) ? null : $"%{filtro.Trim()}%",
            System.Data.DbType.String);
        p.Add("Tamano", tamano);
        p.Add("Offset", (pagina - 1) * tamano);

        if (!_sesion.VeTodasLasDependencias)
            p.Add("DependenciaSesion", _sesion.DependenciaId, System.Data.DbType.Int32);

        using var cn = new NpgsqlConnection(_cs);

        int total = await cn.ExecuteScalarAsync<int>(sqlCount, p);
        var items = (await cn.QueryAsync<ActaAperturaDTO>(sqlData, p)).ToList();

        if (items.Count > 0)
        {
            var ids = items.Select(x => x.Id).ToArray();

            const string sqlDet = @"
                SELECT det.id                                AS Id,
                       det.acta_id                           AS ActaId,
                       det.bien_id                           AS BienId,
                       COALESCE(det.codigo, b.codigo, '')    AS BienCodigo,
                       COALESCE(det.descripcion, b.nombre, '') AS BienNombre,
                       b.unidad_medida                       AS UnidadMedida,
                       COALESCE(NULLIF(det.tipo_bien, ''), b.tipo_bien, 'consumo') AS TipoBien,
                       det.cantidad                          AS Cantidad,
                       det.costo_unitario                    AS CostoUnitario,
                       det.placa                             AS Placa,
                       det.serie                             AS Serie,
                       det.modelo                            AS Modelo,
                       det.fecha_adquisicion::timestamp      AS FechaAdquisicion,
                       det.fecha_entrada::timestamp          AS FechaEntrada,
                       det.orden                             AS Orden
                FROM actas_apertura_detalle det
                JOIN bienes b ON b.id = det.bien_id
                WHERE det.acta_id = ANY(@Ids)
                ORDER BY det.acta_id, det.orden, det.id;";

            var detalles = (await cn.QueryAsync<ActaAperturaDetalleDTO>(sqlDet, new { Ids = ids })).ToList();
            var porActa = detalles.GroupBy(x => x.ActaId).ToDictionary(g => g.Key, g => g.ToList());

            foreach (var a in items)
                a.Lineas = porActa.TryGetValue(a.Id, out var l) ? l : new();
        }

        return new ResultadoPaginado<ActaAperturaDTO>
        {
            Items = items,
            TotalRegistros = total,
            PaginaActual = pagina,
            TamanoPagina = tamano
        };
    }

    // ═══════════════════════════════════════════════════════════
    // OBTENER POR ID
    // ═══════════════════════════════════════════════════════════
    public async Task<ActaAperturaDTO?> ObtenerPorIdAsync(int id)
    {
        const string sqlCab = @"
            SELECT a.id                                AS Id,
                   a.numero                            AS Numero,
                   a.anio                              AS Anio,
                   a.fecha_corte::timestamp            AS FechaCorte,
                   a.bodega_id                         AS BodegaId,
                   u.nombre                            AS BodegaNombre,
                   a.dependencia_id                    AS DependenciaId,
                   d.nombre                            AS DependenciaNombre,
                   a.responsable_id                    AS ResponsableId,
                   f.nombre_completo                   AS ResponsableNombre,
                   a.observaciones                     AS Observaciones,
                   a.estado                            AS Estado,
                   a.anulada                           AS Anulada,
                   a.anulada_motivo                    AS AnuladaMotivo,
                   a.anulada_fecha                     AS AnuladaFecha,
                   a.anulada_por                       AS AnuladaPor,
                   a.institucion_id                    AS InstitucionId,
                   a.usuario_registra_id               AS UsuarioRegistraId,
                   a.created_at                        AS CreatedAt,
                   a.updated_at                        AS UpdatedAt
            FROM actas_apertura a
            LEFT JOIN ubicaciones u   ON u.id = a.bodega_id
            LEFT JOIN dependencias d  ON d.id = a.dependencia_id
            LEFT JOIN funcionarios f  ON f.id = a.responsable_id
            WHERE a.id = @Id;";

        using var cn = new NpgsqlConnection(_cs);

        var acta = await cn.QueryFirstOrDefaultAsync<ActaAperturaDTO>(sqlCab, new { Id = id });
        if (acta is null) return null;

        const string sqlDet = @"
            SELECT det.id                                AS Id,
                   det.acta_id                           AS ActaId,
                   det.bien_id                           AS BienId,
                   COALESCE(det.codigo, b.codigo, '')    AS BienCodigo,
                   COALESCE(det.descripcion, b.nombre, '') AS BienNombre,
                   b.unidad_medida                       AS UnidadMedida,
                   COALESCE(NULLIF(det.tipo_bien, ''), b.tipo_bien, 'consumo') AS TipoBien,
                   det.cantidad                          AS Cantidad,
                   det.costo_unitario                    AS CostoUnitario,
                   det.placa                             AS Placa,
                   det.serie                             AS Serie,
                   det.modelo                            AS Modelo,
                   det.fecha_adquisicion::timestamp      AS FechaAdquisicion,
                   det.fecha_entrada::timestamp          AS FechaEntrada,
                   det.orden                             AS Orden
            FROM actas_apertura_detalle det
            JOIN bienes b ON b.id = det.bien_id
            WHERE det.acta_id = @Id
            ORDER BY det.orden, det.id;";

        acta.Lineas = (await cn.QueryAsync<ActaAperturaDetalleDTO>(sqlDet, new { Id = id })).ToList();
        return acta;
    }

    // ═══════════════════════════════════════════════════════════
    // CONSECUTIVO
    // ═══════════════════════════════════════════════════════════
    public async Task<int> ObtenerSiguienteNumeroAsync(int anio)
    {
        using var cn = new NpgsqlConnection(_cs);
        return await cn.ExecuteScalarAsync<int>(
            "SELECT COALESCE(MAX(numero), 0) + 1 FROM actas_apertura WHERE anio = @Anio;",
            new { Anio = anio });
    }

    // ═══════════════════════════════════════════════════════════
    // CREAR
    // ═══════════════════════════════════════════════════════════
    public async Task<int> CrearAsync(ActaAperturaDTO dto)
    {
        var codigos = await ObtenerCodigosEstadoAsync();

        using var cn = new NpgsqlConnection(_cs);
        await cn.OpenAsync();
        using var tx = await cn.BeginTransactionAsync();

        try
        {
            const string sqlCab = @"
                INSERT INTO actas_apertura
                    (numero, anio, fecha_corte, bodega_id, dependencia_id, responsable_id,
                     observaciones, estado, anulada, institucion_id, usuario_registra_id, created_at)
                VALUES
                    (@Numero, @Anio, @FechaCorte::date, @BodegaId, @DependenciaId, @ResponsableId,
                     @Observaciones, @Estado, FALSE, @InstitucionId, @UsuarioRegistraId, NOW())
                RETURNING id;";

            int id = await cn.ExecuteScalarAsync<int>(sqlCab, new
            {
                dto.Numero,
                dto.Anio,
                FechaCorte = dto.FechaCorte.Date,
                dto.BodegaId,
                dto.DependenciaId,
                dto.ResponsableId,
                dto.Observaciones,
                Estado = codigos.Inicial,
                InstitucionId = dto.InstitucionId ?? _sesion.InstitucionId,
                UsuarioRegistraId = _sesion.UsuarioActual?.Id
            }, tx);

            await InsertarDetalleAsync(cn, tx, id, dto.Lineas);

            await tx.CommitAsync();
            return id;
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    // ═══════════════════════════════════════════════════════════
    // ACTUALIZAR (solo en estado inicial)
    // ═══════════════════════════════════════════════════════════
    public async Task ActualizarAsync(ActaAperturaDTO dto)
    {
        var codigos = await ObtenerCodigosEstadoAsync();

        using var cn = new NpgsqlConnection(_cs);
        await cn.OpenAsync();
        using var tx = await cn.BeginTransactionAsync();

        try
        {
            string? estadoActual = await cn.ExecuteScalarAsync<string>(
                "SELECT estado FROM actas_apertura WHERE id = @Id FOR UPDATE;",
                new { dto.Id }, tx);

            if (estadoActual is null)
                throw new InvalidOperationException("No se encontró el acta.");

            if (!EsEstado(estadoActual, codigos.Inicial))
                throw new InvalidOperationException("Solo se puede modificar un acta en estado inicial.");

            const string sqlUpd = @"
                UPDATE actas_apertura
                   SET fecha_corte       = @FechaCorte::date,
                       bodega_id         = @BodegaId,
                       dependencia_id    = @DependenciaId,
                       responsable_id    = @ResponsableId,
                       observaciones     = @Observaciones,
                       updated_at        = NOW()
                 WHERE id = @Id;";

            await cn.ExecuteAsync(sqlUpd, new
            {
                dto.Id,
                FechaCorte = dto.FechaCorte.Date,
                dto.BodegaId,
                dto.DependenciaId,
                dto.ResponsableId,
                dto.Observaciones
            }, tx);

            await cn.ExecuteAsync(
                "DELETE FROM actas_apertura_detalle WHERE acta_id = @Id;",
                new { dto.Id }, tx);

            await InsertarDetalleAsync(cn, tx, dto.Id, dto.Lineas);

            await tx.CommitAsync();
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    private static async Task InsertarDetalleAsync(
        NpgsqlConnection cn, NpgsqlTransaction tx,
        int actaId, IEnumerable<ActaAperturaDetalleDTO> lineas)
    {
        var lista = lineas.ToList();
        if (lista.Count == 0) return;

        const string sql = @"
            INSERT INTO actas_apertura_detalle
                (acta_id, bien_id, codigo, descripcion, cantidad, costo_unitario,
                 tipo_bien, placa, serie, modelo, fecha_adquisicion, fecha_entrada, orden)
            SELECT @ActaId, x.bien_id, x.codigo, x.descripcion, x.cantidad, x.costo_unitario,
                   x.tipo_bien, x.placa, x.serie, x.modelo, x.fecha_adquisicion, x.fecha_entrada, x.orden
              FROM jsonb_to_recordset(CAST(@Json AS jsonb)) AS x(
                   bien_id int, codigo text, descripcion text, cantidad numeric,
                   costo_unitario numeric, tipo_bien text, placa text, serie text,
                   modelo text, fecha_adquisicion date, fecha_entrada date, orden int);";

        int orden = 0;
        var payload = lista.Select(ln => new
        {
            bien_id = ln.BienId,
            codigo = ln.BienCodigo,
            descripcion = ln.BienNombre,
            cantidad = ln.Cantidad,
            costo_unitario = ln.CostoUnitario,
            tipo_bien = string.IsNullOrWhiteSpace(ln.TipoBien) ? "consumo" : ln.TipoBien,
            placa = ln.Placa,
            serie = ln.Serie,
            modelo = ln.Modelo,
            fecha_adquisicion = ln.FechaAdquisicion?.ToString("yyyy-MM-dd"),
            fecha_entrada = ln.FechaEntrada?.ToString("yyyy-MM-dd"),
            orden = ln.Orden > 0 ? ln.Orden : ++orden
        }).ToList();

        await cn.ExecuteAsync(sql, new
        {
            ActaId = actaId,
            Json = System.Text.Json.JsonSerializer.Serialize(payload)
        }, tx);
    }

    // ═══════════════════════════════════════════════════════════
    // APROBAR
    // ═══════════════════════════════════════════════════════════
    public async Task AprobarAsync(int id)
    {
        var codigos = await ObtenerCodigosEstadoAsync();

        using var cn = new NpgsqlConnection(_cs);
        await cn.OpenAsync();
        using var tx = await cn.BeginTransactionAsync();

        try
        {
            const string sqlActa = @"
                SELECT id             AS Id,
                       numero         AS Numero,
                       anio           AS Anio,
                       fecha_corte::timestamp AS FechaCorte,
                       estado         AS Estado,
                       anulada        AS Anulada,
                       dependencia_id AS DependenciaId,
                       institucion_id AS InstitucionId
                FROM actas_apertura
                WHERE id = @Id
                FOR UPDATE;";

            var acta = await cn.QueryFirstOrDefaultAsync<ActaCabecera>(sqlActa, new { Id = id }, tx);

            if (acta is null)
                throw new InvalidOperationException("No se encontró el acta.");

            if (acta.Anulada)
                throw new InvalidOperationException("El acta está anulada.");

            if (!EsEstado(acta.Estado, codigos.Inicial))
                throw new InvalidOperationException("Solo se puede aprobar un acta en estado inicial.");

            const string sqlLineas = @"
                SELECT det.id                               AS Id,
                       det.bien_id                          AS BienId,
                       det.cantidad                         AS Cantidad,
                       det.costo_unitario                   AS CostoUnitario,
                       COALESCE(NULLIF(det.tipo_bien, ''), b.tipo_bien, 'consumo') AS TipoBien,
                       COALESCE(det.descripcion, b.nombre, '') AS Descripcion,
                       COALESCE(b.stock_actual, 0)          AS StockActual,
                       COALESCE(b.valor_stock, 0)           AS ValorStock,
                       COALESCE(b.cpp_actual, 0)            AS CppActual,
                       b.institucion_id                     AS InstitucionId,
                       b.dependencia_id                     AS DependenciaId,
                       COALESCE(b.tipo_bien, 'consumo')     AS BienTipo,
                       COALESCE(b.activo, FALSE)            AS Activo
                FROM actas_apertura_detalle det
                JOIN bienes b ON b.id = det.bien_id
                WHERE det.acta_id = @Id
                ORDER BY det.orden, det.id;";

            var lineas = (await cn.QueryAsync<LineaAprobar>(sqlLineas, new { Id = id }, tx)).ToList();

            if (lineas.Count == 0)
                throw new InvalidOperationException("El acta no tiene artículos.");

            var inactivo = lineas.FirstOrDefault(l => !l.Activo);
            if (inactivo is not null)
                throw new InvalidOperationException($"El artículo '{inactivo.Descripcion}' está inactivo.");

            short anio = (short)acta.FechaCorte.Year;
            string periodo = acta.FechaCorte.ToString("yyyyMM");
            string docRef = $"ACTA {acta.Numero}/{acta.Anio}";

            // ── Devolutivos: UN solo UPDATE para todos (agrupado por bien) ──
            await cn.ExecuteAsync(@"
                UPDATE bienes b
                   SET stock_actual = COALESCE(b.stock_actual, 0) + x.cantidad,
                       cantidad     = COALESCE(b.cantidad, 0) + x.cantidad,
                       valor_stock  = COALESCE(b.valor_stock, 0) + x.valor,
                       updated_at   = NOW()
                  FROM (
                      SELECT d.bien_id,
                             SUM(d.cantidad) AS cantidad,
                             SUM(ROUND(d.cantidad * d.costo_unitario, 2)) AS valor
                        FROM actas_apertura_detalle d
                       WHERE d.acta_id = @Id
                         AND LOWER(COALESCE(NULLIF(d.tipo_bien, ''), 'consumo')) = 'devolutivo'
                       GROUP BY d.bien_id
                  ) x
                 WHERE b.id = x.bien_id;", new { Id = id }, tx);

            // ── Consumo: igual que antes (kardex) ──
            foreach (var ln in lineas.Where(l => !string.Equals(l.BienTipo, "devolutivo", StringComparison.OrdinalIgnoreCase)))
            {
                int previos = await cn.ExecuteScalarAsync<int>(
                    "SELECT COUNT(*) FROM kardex WHERE bien_id = @BienId;",
                    new { ln.BienId }, tx);

                if (previos > 0)
                    throw new InvalidOperationException(
                        $"El artículo '{ln.Descripcion}' ya tiene movimientos en Kárdex; no se puede cargar saldo inicial.");

                int depFinal = acta.DependenciaId ?? ln.DependenciaId ?? (int?)_sesion.DependenciaId ?? 0;
                if (depFinal <= 0)
                    throw new InvalidOperationException($"No se pudo determinar la dependencia del artículo '{ln.Descripcion}'.");

                int instFinal = acta.InstitucionId ?? ln.InstitucionId ?? (int?)_sesion.InstitucionId ?? 0;
                if (instFinal <= 0)
                    throw new InvalidOperationException("No se pudo determinar la institución del acta.");

                decimal nuevoStock = ln.StockActual + ln.Cantidad;
                decimal valorMov = Math.Round(ln.Cantidad * ln.CostoUnitario, 2);
                decimal nuevoValor = Math.Round(ln.ValorStock + valorMov, 2);
                decimal cpp = nuevoStock > 0
                    ? Math.Round(nuevoValor / nuevoStock, 6)
                    : ln.CostoUnitario;

                await cn.ExecuteAsync(@"
                    INSERT INTO kardex
                        (bien_id, institucion_id, dependencia_id, tipo_movimiento,
                         fecha_movimiento, cantidad, costo_unitario, valor_movimiento,
                         saldo_cantidad, saldo_valor, cpp,
                         documento_referencia, documento_tipo, observaciones,
                         anio, consecutivo, periodo, usuario_registra_id, origen_tipo, origen_id)
                    VALUES
                        (@BienId, @InstitucionId, @DependenciaId, 'SALDO_INICIAL',
                         @FechaMovimiento, @Cantidad, @CostoUnitario, @ValorMovimiento,
                         @SaldoCantidad, @SaldoValor, @Cpp,
                         @DocumentoReferencia, 'ACTA', @Observaciones,
                         @Anio, fn_kardex_siguiente_consecutivo(@InstitucionId, @Anio),
                         @Periodo, @UsuarioId, 'ACTA', @OrigenId);",
                    new
                    {
                        ln.BienId,
                        InstitucionId = instFinal,
                        DependenciaId = depFinal,
                        FechaMovimiento = acta.FechaCorte.Date,
                        ln.Cantidad,
                        CostoUnitario = ln.CostoUnitario,
                        ValorMovimiento = valorMov,
                        SaldoCantidad = nuevoStock,
                        SaldoValor = nuevoValor,
                        Cpp = cpp,
                        DocumentoReferencia = docRef,
                        Observaciones = $"Saldo inicial acta N° {acta.Numero}/{acta.Anio}",
                        Anio = anio,
                        Periodo = periodo,
                        UsuarioId = _sesion.UsuarioActual?.Id,
                        OrigenId = acta.Id
                    }, tx);

                await cn.ExecuteAsync(@"
                    UPDATE bienes
                       SET stock_actual = @Stock,
                           valor_stock  = @Valor,
                           cpp_actual   = @Cpp,
                           updated_at   = NOW()
                     WHERE id = @BienId;",
                    new { Stock = nuevoStock, Valor = nuevoValor, Cpp = cpp, ln.BienId }, tx);
            }

            // Carga inicial: 1 fila de detalle = 1 placa (solo devolutivos).
            await cn.ExecuteAsync("SELECT fn_generar_placas_acta_apertura(@Id);", new { Id = id }, tx);

            // Valor y fecha de adquisición a nivel de bien (para el módulo de depreciación).
            await cn.ExecuteAsync(@"
                UPDATE bienes b
                   SET valor_adquisicion = x.valor_unitario,
                       fecha_adquisicion = x.fecha_min,
                       updated_at        = NOW()
                  FROM (
                      SELECT d.bien_id,
                             ROUND(AVG(d.costo_unitario), 2) AS valor_unitario,
                             MIN(d.fecha_adquisicion)         AS fecha_min
                        FROM actas_apertura_detalle d
                       WHERE d.acta_id = @Id
                         AND LOWER(COALESCE(NULLIF(d.tipo_bien, ''), 'consumo')) = 'devolutivo'
                       GROUP BY d.bien_id
                  ) x
                 WHERE b.id = x.bien_id;", new { Id = id }, tx);

            await cn.ExecuteAsync(@"
                UPDATE actas_apertura
                   SET estado = @Estado, updated_at = NOW()
                 WHERE id = @Id;",
                new { Estado = codigos.Aprobado, Id = id }, tx);

            await tx.CommitAsync();
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    // ═══════════════════════════════════════════════════════════
    // ANULAR
    // ═══════════════════════════════════════════════════════════
    public async Task AnularAsync(int id, string motivo)
    {
        var codigos = await ObtenerCodigosEstadoAsync();

        using var cn = new NpgsqlConnection(_cs);
        await cn.OpenAsync();
        using var tx = await cn.BeginTransactionAsync();

        try
        {
            const string sqlActa = @"
                SELECT id             AS Id,
                       numero         AS Numero,
                       anio           AS Anio,
                       fecha_corte::timestamp AS FechaCorte,
                       estado         AS Estado,
                       anulada        AS Anulada,
                       dependencia_id AS DependenciaId,
                       institucion_id AS InstitucionId
                FROM actas_apertura
                WHERE id = @Id
                FOR UPDATE;";

            var acta = await cn.QueryFirstOrDefaultAsync<ActaCabecera>(sqlActa, new { Id = id }, tx);

            if (acta is null)
                throw new InvalidOperationException("No se encontró el acta.");

            if (acta.Anulada)
                throw new InvalidOperationException("El acta ya está anulada.");

            bool estabaAprobada = EsEstado(acta.Estado, codigos.Aprobado);

            if (estabaAprobada)
            {
                const string sqlLineas = @"
                    SELECT det.id                               AS Id,
                           det.bien_id                          AS BienId,
                           det.cantidad                         AS Cantidad,
                           det.costo_unitario                   AS CostoUnitario,
                           COALESCE(NULLIF(det.tipo_bien, ''), b.tipo_bien, 'consumo') AS TipoBien,
                           COALESCE(det.descripcion, b.nombre, '') AS Descripcion,
                           COALESCE(b.stock_actual, 0)          AS StockActual,
                           COALESCE(b.valor_stock, 0)           AS ValorStock,
                           COALESCE(b.cpp_actual, 0)            AS CppActual,
                           b.institucion_id                     AS InstitucionId,
                           b.dependencia_id                     AS DependenciaId,
                           COALESCE(b.tipo_bien, 'consumo')     AS BienTipo,
                           COALESCE(b.activo, FALSE)            AS Activo
                    FROM actas_apertura_detalle det
                    JOIN bienes b ON b.id = det.bien_id
                    WHERE det.acta_id = @Id
                    ORDER BY det.orden, det.id;";

                var lineas = (await cn.QueryAsync<LineaAprobar>(sqlLineas, new { Id = id }, tx)).ToList();

                short anio = (short)acta.FechaCorte.Year;
                string periodo = acta.FechaCorte.ToString("yyyyMM");
                string docRef = $"ACTA {acta.Numero}/{acta.Anio}";

                foreach (var ln in lineas)
                {
                    bool esDevolutivo = string.Equals(ln.BienTipo, "devolutivo", StringComparison.OrdinalIgnoreCase);

                    if (esDevolutivo)
                    {
                        await cn.ExecuteAsync(@"
                            UPDATE bienes
                               SET stock_actual = GREATEST(0, COALESCE(stock_actual, 0) - @Cantidad),
                                   cantidad     = GREATEST(0, COALESCE(cantidad, 0) - @Cantidad),
                                   valor_stock  = GREATEST(0, COALESCE(valor_stock, 0) - @Valor),
                                   updated_at   = NOW()
                             WHERE id = @BienId;",
                            new
                            {
                                ln.Cantidad,
                                Valor = Math.Round(ln.Cantidad * ln.CostoUnitario, 2),
                                ln.BienId
                            }, tx);

                        continue;
                    }

                    int depFinal = acta.DependenciaId ?? ln.DependenciaId ?? (int?)_sesion.DependenciaId ?? 0;
                    int instFinal = acta.InstitucionId ?? ln.InstitucionId ?? (int?)_sesion.InstitucionId ?? 0;

                    decimal cpp = ln.CppActual > 0 ? ln.CppActual : ln.CostoUnitario;
                    decimal nuevoStock = Math.Max(0, ln.StockActual - ln.Cantidad);
                    decimal nuevoValor = Math.Round(nuevoStock * cpp, 2);
                    decimal valorMov = Math.Round(ln.Cantidad * cpp, 2);

                    await cn.ExecuteAsync(@"
                        INSERT INTO kardex
                            (bien_id, institucion_id, dependencia_id, tipo_movimiento,
                             fecha_movimiento, cantidad, costo_unitario, valor_movimiento,
                             saldo_cantidad, saldo_valor, cpp,
                             documento_referencia, documento_tipo, observaciones,
                             anio, consecutivo, periodo, usuario_registra_id, origen_tipo, origen_id)
                        VALUES
                            (@BienId, @InstitucionId, @DependenciaId, 'REVERSO',
                             @FechaMovimiento, @Cantidad, @CostoUnitario, @ValorMovimiento,
                             @SaldoCantidad, @SaldoValor, @Cpp,
                             @DocumentoReferencia, 'ACTA', @Observaciones,
                             @Anio, fn_kardex_siguiente_consecutivo(@InstitucionId, @Anio),
                             @Periodo, @UsuarioId, 'ACTA', @OrigenId);",
                        new
                        {
                            ln.BienId,
                            InstitucionId = instFinal,
                            DependenciaId = depFinal,
                            FechaMovimiento = DateTime.Now,
                            ln.Cantidad,
                            CostoUnitario = cpp,
                            ValorMovimiento = valorMov,
                            SaldoCantidad = nuevoStock,
                            SaldoValor = nuevoValor,
                            Cpp = cpp,
                            DocumentoReferencia = docRef,
                            Observaciones = ("Anulación acta: " + motivo).Trim(),
                            Anio = anio,
                            Periodo = periodo,
                            UsuarioId = _sesion.UsuarioActual?.Id,
                            OrigenId = acta.Id
                        }, tx);

                    await cn.ExecuteAsync(@"
                        UPDATE bienes
                           SET stock_actual = @Stock,
                               valor_stock  = @Valor,
                               updated_at   = NOW()
                         WHERE id = @BienId;",
                        new { Stock = nuevoStock, Valor = nuevoValor, ln.BienId }, tx);
                }

                // Carga inicial: las placas generadas por esta acta quedan anuladas.
                await cn.ExecuteAsync(@"
                    UPDATE public.placas p
                       SET estado = 'anulada'
                      FROM public.actas_apertura_detalle d
                     WHERE d.id = p.acta_detalle_id
                       AND d.acta_id = @Id
                       AND p.origen = 'saldo_inicial';", new { Id = id }, tx);
            }

            await cn.ExecuteAsync(@"
                UPDATE actas_apertura
                   SET estado          = @Estado,
                       anulada         = TRUE,
                       anulada_motivo  = @Motivo,
                       anulada_fecha   = NOW(),
                       anulada_por     = @UsuarioId,
                       updated_at      = NOW()
                 WHERE id = @Id;",
                new
                {
                    Estado = codigos.Anulado,
                    Motivo = motivo,
                    UsuarioId = _sesion.UsuarioActual?.Id,
                    Id = id
                }, tx);

            await tx.CommitAsync();
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    // ═══════════════════════════════════════════════════════════
    // BÚSQUEDAS
    // ═══════════════════════════════════════════════════════════
    public async Task<List<BienActaDTO>> BuscarBienesPorCodigosAsync(IEnumerable<string> codigos)
    {
        var arr = codigos
            .Where(c => !string.IsNullOrWhiteSpace(c))
            .Select(c => c.Trim())
            .Distinct()
            .ToArray();

        if (arr.Length == 0) return new List<BienActaDTO>();

        const string sql = @"
            SELECT b.id                        AS BienId,
                   b.codigo                    AS Codigo,
                   b.nombre                    AS Nombre,
                   b.unidad_medida             AS UnidadMedida,
                   COALESCE(b.tipo_bien, 'consumo') AS TipoBien,
                   b.stock_actual              AS StockActual,
                   b.cpp_actual                AS CostoPromedio
            FROM bienes b
            WHERE b.activo = TRUE
              AND TRIM(b.codigo) = ANY(@Codigos);";

        using var cn = new NpgsqlConnection(_cs);
        var r = await cn.QueryAsync<BienActaDTO>(sql, new { Codigos = arr });
        return r.ToList();
    }

    public async Task<HashSet<string>> BuscarPlacasExistentesAsync(IEnumerable<string> placas)
    {
        var arr = placas
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(p => p.Trim())
            .Distinct()
            .ToArray();

        if (arr.Length == 0) return new HashSet<string>();

        using var cn = new NpgsqlConnection(_cs);
        var r = await cn.QueryAsync<string>(
            "SELECT placa FROM public.placas WHERE placa = ANY(@Placas);",
            new { Placas = arr });

        return r.ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    public async Task<ResultadoPaginado<EntradaDetalleDTO>> BuscarArticulosAsync(
        string? filtro, string? tipo, int pagina = 1, int tamano = 15)
    {
        if (pagina < 1) pagina = 1;
        if (tamano < 1) tamano = 15;
        if (tamano > 200) tamano = 200;

        string where = @"
            FROM bienes b
            WHERE b.activo = TRUE
              AND (CAST(@Tipo AS text) IS NULL OR b.tipo_bien = @Tipo)
              AND (CAST(@Filtro AS text) IS NULL
                   OR b.codigo ILIKE @Filtro
                   OR b.nombre ILIKE @Filtro)";

        string sqlCount = "SELECT COUNT(*) " + where + ";";

        string sqlData = @"
            SELECT b.id                                  AS BienId,
                   b.codigo                              AS BienCodigo,
                   b.nombre                              AS BienNombre,
                   b.nombre                              AS Descripcion,
                   b.unidad_medida                       AS UnidadMedida,
                   0                                     AS CantidadSolicitada,
                   1                                     AS Cantidad,
                   COALESCE(NULLIF(b.cpp_actual, 0), b.valor_adquisicion, 0) AS ValorUnitario,
                   b.stock_actual                        AS StockActual,
                   COALESCE(b.tipo_bien, 'consumo')      AS TipoBien,
                   0                                     AS Orden
            " + where + @"
            ORDER BY b.nombre
            LIMIT @Tamano OFFSET @Offset;";

        var p = new DynamicParameters();
        p.Add("Filtro",
            string.IsNullOrWhiteSpace(filtro) ? null : $"%{filtro.Trim()}%",
            System.Data.DbType.String);
        p.Add("Tipo",
            string.IsNullOrWhiteSpace(tipo) ? null : tipo.Trim().ToLowerInvariant(),
            System.Data.DbType.String);
        p.Add("Tamano", tamano);
        p.Add("Offset", (pagina - 1) * tamano);

        using var cn = new NpgsqlConnection(_cs);

        int total = await cn.ExecuteScalarAsync<int>(sqlCount, p);
        var items = (await cn.QueryAsync<EntradaDetalleDTO>(sqlData, p)).ToList();

        return new ResultadoPaginado<EntradaDetalleDTO>
        {
            Items = items,
            TotalRegistros = total,
            PaginaActual = pagina,
            TamanoPagina = tamano
        };
    }

    public async Task<List<UbicacionDTO>> ListarBodegasAsync()
    {
        const string sql = @"
            SELECT id AS Id, nombre AS Nombre
            FROM ubicaciones
            WHERE activo = TRUE
              AND LOWER(tipo) = 'bodega'
            ORDER BY nombre;";

        using var cn = new NpgsqlConnection(_cs);
        var r = await cn.QueryAsync<UbicacionDTO>(sql);
        return r.ToList();
    }

    // ═══════════════════════════════════════════════════════════
    // HELPERS
    // ═══════════════════════════════════════════════════════════
    private async Task<(string Inicial, string Aprobado, string Anulado)> ObtenerCodigosEstadoAsync()
    {
        var estados = await _estadoRepo.ObtenerTodosAsync();

        string inicial = estados.FirstOrDefault(e => e.EsInicial)?.Codigo ?? "BORRADOR";

        string aprobado = estados
            .FirstOrDefault(e => string.Equals(e.ValorSolicitud, "aprobada", StringComparison.OrdinalIgnoreCase))?.Codigo
            ?? estados.FirstOrDefault(e => !e.EsInicial && !e.EsAnulacion)?.Codigo
            ?? "APROBADO";

        string anulado = estados.FirstOrDefault(e => e.EsAnulacion)?.Codigo ?? "ANULADO";

        return (inicial, aprobado, anulado);
    }

    private static bool EsEstado(string? estado, string codigo)
        => string.Equals(estado, codigo, StringComparison.OrdinalIgnoreCase);

    // Clases auxiliares de mapeo
    private sealed class ActaCabecera
    {
        public int Id { get; set; }
        public int Numero { get; set; }
        public int Anio { get; set; }
        public DateTime FechaCorte { get; set; }
        public string Estado { get; set; } = string.Empty;
        public bool Anulada { get; set; }
        public int? DependenciaId { get; set; }
        public int? InstitucionId { get; set; }
    }

    private sealed class LineaAprobar
    {
        public int Id { get; set; }
        public int BienId { get; set; }
        public decimal Cantidad { get; set; }
        public decimal CostoUnitario { get; set; }
        public string TipoBien { get; set; } = "consumo";
        public string Descripcion { get; set; } = string.Empty;
        public decimal StockActual { get; set; }
        public decimal ValorStock { get; set; }
        public decimal CppActual { get; set; }
        public int? InstitucionId { get; set; }
        public int? DependenciaId { get; set; }
        public string BienTipo { get; set; } = "consumo";
        public bool Activo { get; set; }
    }
}
