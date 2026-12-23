using Almacen.DTOs;
using Almacen.Helpers;
using Almacen.Interfaces;
using Almacen.Services;
using Dapper;
using Npgsql;

namespace Almacen.Repositories;

public class SalidaRepository : ISalidaRepository
{
    private readonly string _cs;
    private readonly UsuarioSesionService _sesion;
    private readonly ConsecutivoRepository _consecutivos;

    public SalidaRepository(IConfiguration cfg, UsuarioSesionService sesion, ConsecutivoRepository consecutivos)
    {
        _cs = cfg.GetConnectionString("DefaultConnection")
              ?? throw new InvalidOperationException("Falta DefaultConnection.");
        _sesion = sesion;
        _consecutivos = consecutivos;
    }

    private const string BaseSelect = @"
        SELECT s.id,
               s.numero_salida        AS NumeroSalida,
               s.anio                 AS Anio,
               s.fecha::timestamp     AS Fecha,
               s.tipo_salida          AS TipoSalida,
               s.numero_solicitud     AS NumeroSolicitud,
               s.solicitud_id         AS SolicitudId,
               s.centro_costos        AS CentroCostos,
               s.dependencia_id       AS DependenciaId,
               d.nombre               AS DependenciaNombre,
               s.oficina_id           AS OficinaId,
               COALESCE(NULLIF(s.oficina,''), u.nombre) AS Oficina,
               s.solicitante          AS Solicitante,
               s.funcionario_recibe_id AS FuncionarioRecibeId,
               f.nombre_completo      AS FuncionarioRecibeNombre,
               f.cedula               AS FuncionarioRecibeCedula,
               s.funcionario_aprueba_id AS FuncionarioApruebaId,
               s.entrega_nombre       AS EntregaNombre,
               s.entrega_cargo        AS EntregaCargo,
               s.ciudad               AS Ciudad,
               s.funcionario_codigo   AS FuncionarioCodigo,
               s.funcionario_grado    AS FuncionarioGrado,
               s.elaboro              AS Elaboro,
               s.cargo_elaboro        AS CargoElaboro,
               s.copia                AS Copia,
               s.motivo               AS Motivo,
               s.observaciones        AS Observaciones,
               s.total                AS Total,
               s.estado               AS Estado,
               s.institucion_id       AS InstitucionId,
               s.fecha_aprobacion     AS FechaAprobacion,
               COALESCE(s.anulada, false) AS Anulada,
               s.anulada_por          AS AnuladaPor,
               s.anulada_fecha::timestamp AS AnuladaFecha,
               s.anulada_motivo       AS AnuladaMotivo,
               s.created_at           AS CreatedAt,
               CASE WHEN UPPER(COALESCE(s.tipo_salida,'')) = 'DEVOLUTIVO'
                     AND EXISTS (
                         SELECT 1
                         FROM salidas_detalle x
                         WHERE x.salida_id = s.id
                           AND COALESCE(x.cantidad,0) > COALESCE((
                                SELECT SUM(dd.cantidad)
                                FROM devoluciones_detalle dd
                                JOIN devoluciones dv ON dv.id = dd.devolucion_id
                                WHERE dd.salida_detalle_id = x.id
                                  AND UPPER(dv.estado) IN ('APROBADO','APROBADA')
                                  AND NOT COALESCE(dv.anulada,false)), 0))
                    THEN TRUE ELSE FALSE END AS TienePendientes,
               NOT EXISTS (
                   SELECT 1
                   FROM salidas s2
                   JOIN salidas_detalle x2 ON x2.salida_id = s2.id
                   WHERE s2.id > s.id
                     AND NOT COALESCE(s2.anulada, false)
                     AND COALESCE(x2.placa_id::text,
                                  NULLIF(TRIM(x2.placa), ''),
                                  'BIEN-' || x2.bien_id)
                         IN (
                             SELECT COALESCE(y.placa_id::text,
                                             NULLIF(TRIM(y.placa), ''),
                                             'BIEN-' || y.bien_id)
                             FROM salidas_detalle y
                             WHERE y.salida_id = s.id
                               AND (y.placa_id IS NOT NULL
                                    OR y.bien_id IS NOT NULL
                                    OR NULLIF(TRIM(y.placa), '') IS NOT NULL))
               ) AS EsUltimo,
               COALESCE(t.lineas, 0)   AS TotalLineas,
               COALESCE(t.unidades, 0) AS TotalUnidades
        FROM salidas s
        LEFT JOIN dependencias d ON d.id = s.dependencia_id
        LEFT JOIN ubicaciones  u ON u.id = s.oficina_id
        LEFT JOIN funcionarios f ON f.id = s.funcionario_recibe_id
        LEFT JOIN LATERAL (
            SELECT COUNT(*)::int AS lineas,
                   COALESCE(SUM(x.cantidad), 0) AS unidades
            FROM salidas_detalle x
            WHERE x.salida_id = s.id
        ) t ON TRUE
        WHERE 1 = 1";

    private const string SqlLineas = @"
        SELECT sd.id                                  AS Id,
               sd.salida_id                           AS SalidaId,
               sd.bien_id                             AS BienId,
               COALESCE(NULLIF(sd.codigo, ''), b.codigo, '')      AS BienCodigo,
               COALESCE(sd.descripcion, b.nombre, '')             AS BienNombre,
               COALESCE(sd.descripcion, b.nombre, '')             AS Descripcion,
               sd.unidad_medida                       AS UnidadMedida,
               COALESCE(sd.cantidad_solicitada, 0)    AS CantidadSolicitada,
               COALESCE(sd.cantidad, 0)               AS Cantidad,
               COALESCE(sd.valor_unitario, 0)         AS ValorUnitario,
               COALESCE(sd.valor_total, 0)            AS ValorTotal,
               COALESCE(sd.orden, 0)                  AS Orden,
               b.stock_actual                         AS StockActual,
               b.tipo_bien                            AS TipoBien,
               sd.placa_id                            AS PlacaId,
               sd.placa                               AS Placa,
               sd.serie                               AS Serie,
               sd.marca                               AS Marca,
               sd.especificaciones                    AS Especificaciones,
               sd.estado_fisico                       AS EstadoFisico,
               COALESCE(sd.devuelto, false)           AS Devuelto,
               sd.devolucion_id                       AS DevolucionId,
               COALESCE(sd.origen_bodega, false)      AS OrigenBodega
        FROM salidas_detalle sd
        LEFT JOIN bienes b ON b.id = sd.bien_id
        WHERE sd.salida_id = @Id
        ORDER BY sd.orden, sd.id";

    public async Task<ResultadoPaginado<SalidaDTO>> ObtenerPaginadoAsync(
        int pagina = 1, int tamano = 25, string? filtroTexto = null)
    {
        if (pagina < 1) pagina = 1;
        if (tamano < 1) tamano = 25;
        if (tamano > 200) tamano = 200;

        var p = new DynamicParameters();
        var where = "";

        if (!string.IsNullOrWhiteSpace(filtroTexto))
        {
            where = @" AND (
                        CAST(s.numero_salida AS TEXT) = @Exacto
                        OR s.numero_solicitud ILIKE @Buscar
                        OR s.centro_costos ILIKE @Buscar
                        OR f.nombre_completo ILIKE @Buscar
                        OR f.cedula ILIKE @Buscar)";
            p.Add("Buscar", "%" + filtroTexto.Trim() + "%");
            p.Add("Exacto", filtroTexto.Trim());
        }

        p.Add("Tamano", tamano);
        p.Add("Offset", (pagina - 1) * tamano);

        var sqlCount =
            "SELECT COUNT(*) FROM salidas s " +
            "LEFT JOIN dependencias d ON d.id = s.dependencia_id " +
            "LEFT JOIN funcionarios f ON f.id = s.funcionario_recibe_id " +
            "WHERE 1 = 1 " + where + ";";

        var sqlData = BaseSelect + where +
                      " ORDER BY s.fecha DESC, s.numero_salida DESC NULLS LAST LIMIT @Tamano OFFSET @Offset;";

        using var cn = new NpgsqlConnection(_cs);
        var total = await cn.ExecuteScalarAsync<int>(sqlCount, p);
        var items = (await cn.QueryAsync<SalidaDTO>(sqlData, p)).ToList();

        return new ResultadoPaginado<SalidaDTO>
        {
            Items = items,
            TotalRegistros = total,
            PaginaActual = pagina,
            TamanoPagina = tamano
        };
    }

    public async Task<ResultadoPaginado<SalidaDTO>> ObtenerPaginadoConFiltrosAsync(
        FiltroMovimientoDTO filtro, int pagina = 1, int tamano = 25)
    {
        if (pagina < 1) pagina = 1;
        if (tamano < 1) tamano = 25;
        if (tamano > 200) tamano = 200;

        var p = new DynamicParameters();
        var condiciones = new List<string>();

        if (!string.IsNullOrWhiteSpace(filtro.Texto))
        {
            condiciones.Add(@"(CAST(s.numero_salida AS TEXT) = @Exacto
                             OR s.numero_solicitud ILIKE @Buscar
                             OR s.centro_costos ILIKE @Buscar
                             OR f.nombre_completo ILIKE @Buscar
                             OR f.cedula ILIKE @Buscar)");
            p.Add("Buscar", "%" + filtro.Texto.Trim() + "%");
            p.Add("Exacto", filtro.Texto.Trim());
        }

        if (!string.IsNullOrWhiteSpace(filtro.Tipo))
        {
            condiciones.Add("s.tipo_salida = @Tipo");
            p.Add("Tipo", filtro.Tipo);
        }

        if (filtro.FechaDesde.HasValue)
        {
            condiciones.Add("s.fecha >= @FechaDesde");
            p.Add("FechaDesde", filtro.FechaDesde.Value.Date);
        }

        if (filtro.FechaHasta.HasValue)
        {
            condiciones.Add("s.fecha <= @FechaHasta");
            p.Add("FechaHasta", filtro.FechaHasta.Value.Date);
        }

        var where = condiciones.Count > 0 ? " AND " + string.Join(" AND ", condiciones) : "";

        p.Add("Tamano", tamano);
        p.Add("Offset", (pagina - 1) * tamano);

        var sqlCount =
            "SELECT COUNT(*) FROM salidas s " +
            "LEFT JOIN dependencias d ON d.id = s.dependencia_id " +
            "LEFT JOIN funcionarios f ON f.id = s.funcionario_recibe_id " +
            "WHERE 1 = 1 " + where + ";";

        var sqlData = BaseSelect + where +
                      " ORDER BY s.fecha DESC, s.numero_salida DESC NULLS LAST LIMIT @Tamano OFFSET @Offset;";

        using var cn = new NpgsqlConnection(_cs);
        var total = await cn.ExecuteScalarAsync<int>(sqlCount, p);
        var items = (await cn.QueryAsync<SalidaDTO>(sqlData, p)).ToList();

        return new ResultadoPaginado<SalidaDTO>
        {
            Items = items,
            TotalRegistros = total,
            PaginaActual = pagina,
            TamanoPagina = tamano
        };
    }

    public async Task<SalidaDTO?> ObtenerPorIdAsync(int id)
    {
        var sql = BaseSelect + " AND s.id = @Id;";

        using var cn = new NpgsqlConnection(_cs);
        var cab = await cn.QueryFirstOrDefaultAsync<SalidaDTO>(sql, new { Id = id });
        if (cab is null) return null;

        cab.Lineas = (await cn.QueryAsync<SalidaDetalleDTO>(SqlLineas, new { Id = id })).ToList();
        return cab;
    }

    public async Task<int> ObtenerSiguienteNumeroAsync(int anio)
    {
        const string sql = @"
            SELECT COALESCE(MAX(numero_salida), 0) + 1
            FROM salidas
            WHERE anio = @Anio;";

        using var cn = new NpgsqlConnection(_cs);
        return await cn.ExecuteScalarAsync<int>(sql, new { Anio = anio });
    }

    public async Task<bool> EsDocumentoVigenteAsync(int salidaId)
    {
        const string sql = @"
            SELECT NOT EXISTS (
                SELECT 1
                FROM salidas s2
                JOIN salidas_detalle x2 ON x2.salida_id = s2.id
                WHERE s2.id > @Id
                  AND NOT COALESCE(s2.anulada, false)
                  AND COALESCE(x2.placa_id::text,
                               NULLIF(TRIM(x2.placa), ''),
                               'BIEN-' || x2.bien_id)
                      IN (
                          SELECT COALESCE(y.placa_id::text,
                                          NULLIF(TRIM(y.placa), ''),
                                          'BIEN-' || y.bien_id)
                          FROM salidas_detalle y
                          WHERE y.salida_id = @Id
                            AND (y.placa_id IS NOT NULL
                                 OR y.bien_id IS NOT NULL
                                 OR NULLIF(TRIM(y.placa), '') IS NOT NULL))
            );";

        using var cn = new NpgsqlConnection(_cs);
        return await cn.ExecuteScalarAsync<bool>(sql, new { Id = salidaId });
    }

    public async Task<List<EstadoDTO>> ObtenerEstadosAsync()
    {
        const string sql = @"
            SELECT codigo AS Codigo,
                   nombre AS Nombre,
                   clase  AS Clase
            FROM estados
            WHERE COALESCE(activo, true) = true
            ORDER BY orden;";

        using var cn = new NpgsqlConnection(_cs);
        var r = await cn.QueryAsync<EstadoDTO>(sql);
        return r.ToList();
    }

    public async Task<ResultadoPaginado<SolicitudPendienteEntregaDTO>> ObtenerSolicitudesAprobadasAsync(
        int pagina = 1, int tamano = 10, string? filtro = null)
    {
        if (pagina < 1) pagina = 1;
        if (tamano < 1) tamano = 10;
        if (tamano > 100) tamano = 100;

        var p = new DynamicParameters();

        var where = @"
            AND NOT EXISTS (
                SELECT 1
                FROM salidas sl
                WHERE sl.solicitud_id = sb.id
                  AND COALESCE(sl.anulada, false) = false)";

        if (!string.IsNullOrWhiteSpace(filtro))
        {
            where += @" AND (CAST(sb.numero AS TEXT) = @Exacto
                            OR f.cedula ILIKE @Buscar
                            OR f.nombre_completo ILIKE @Buscar
                            OR d.nombre ILIKE @Buscar)";
            p.Add("Buscar", "%" + filtro.Trim() + "%");
            p.Add("Exacto", filtro.Trim());
        }

        p.Add("Tamano", tamano);
        p.Add("Offset", (pagina - 1) * tamano);

        var sqlCount = @"
            SELECT COUNT(*)
            FROM solicitudes_bienes sb
            LEFT JOIN dependencias d ON d.id = sb.dependencia_id
            LEFT JOIN funcionarios f ON f.id = sb.funcionario_id
            WHERE sb.estado = 'aprobada' " + where + ";";

        var sqlData = @"
            SELECT sb.id                    AS Id,
                   sb.numero                AS Numero,
                   sb.anio                  AS Anio,
                   sb.fecha_solicitud::timestamp AS FechaSolicitud,
                   sb.dependencia_id        AS DependenciaId,
                   COALESCE(d.nombre, '')   AS DependenciaNombre,
                   sb.oficina_id            AS OficinaId,
                   COALESCE(u.nombre, '')   AS OficinaNombre,
                   sb.funcionario_id        AS FuncionarioId,
                   f.cedula                 AS FuncionarioCedula,
                   f.nombre_completo        AS FuncionarioNombre,
                   sb.cargo                 AS Cargo,
                   COALESCE(t.lineas, 0)    AS TotalLineas
            FROM solicitudes_bienes sb
            LEFT JOIN dependencias d ON d.id = sb.dependencia_id
            LEFT JOIN ubicaciones  u ON u.id = sb.oficina_id
            LEFT JOIN funcionarios f ON f.id = sb.funcionario_id
            LEFT JOIN LATERAL (
                SELECT COUNT(*)::int AS lineas
                FROM solicitudes_bienes_detalle x
                WHERE x.solicitud_id = sb.id
                  AND COALESCE(x.cantidad_aprobada, x.cantidad) > 0
            ) t ON TRUE
            WHERE sb.estado = 'aprobada' " + where + @"
            ORDER BY sb.fecha_solicitud DESC, sb.numero DESC
            LIMIT @Tamano OFFSET @Offset;";

        using var cn = new NpgsqlConnection(_cs);
        var total = await cn.ExecuteScalarAsync<int>(sqlCount, p);
        var items = (await cn.QueryAsync<SolicitudPendienteEntregaDTO>(sqlData, p)).ToList();

        return new ResultadoPaginado<SolicitudPendienteEntregaDTO>
        {
            Items = items,
            TotalRegistros = total,
            PaginaActual = pagina,
            TamanoPagina = tamano
        };
    }

    public async Task<List<SalidaDetalleDTO>> ObtenerLineasSolicitudAsync(int solicitudId)
    {
        const string sql = @"
            SELECT x.bien_id                              AS BienId,
                   b.codigo                               AS BienCodigo,
                   b.nombre                               AS BienNombre,
                   b.nombre                               AS Descripcion,
                   x.unidad_medida                        AS UnidadMedida,
                   x.cantidad                             AS CantidadSolicitada,
                   COALESCE(x.cantidad_aprobada, x.cantidad) AS Cantidad,
                   COALESCE(NULLIF(x.valor_unitario, 0), NULLIF(b.cpp_actual, 0), b.valor_adquisicion, 0) AS ValorUnitario,
                   b.stock_actual                         AS StockActual,
                   b.tipo_bien                            AS TipoBien,
                   COALESCE(x.orden, 0)                   AS Orden
            FROM solicitudes_bienes_detalle x
            JOIN bienes b ON b.id = x.bien_id
            WHERE x.solicitud_id = @Id
              AND COALESCE(x.cantidad_aprobada, x.cantidad) > 0
              AND x.cantidad > 0
            ORDER BY x.orden, x.id;";

        using var cn = new NpgsqlConnection(_cs);
        var r = await cn.QueryAsync<SalidaDetalleDTO>(sql, new { Id = solicitudId });
        return r.ToList();
    }

    public async Task<ResultadoPaginado<SalidaDetalleDTO>> BuscarArticulosDevolutivosAsync(
        string? filtro = null, int pagina = 1, int tamano = 15)
    {
        if (pagina < 1) pagina = 1;
        if (tamano < 1) tamano = 15;
        if (tamano > 200) tamano = 200;

        // Existencia real del devolutivo (solo devolutivos, nunca consumo):
        //   + entradas DEVOLUTIVO aprobadas
        //   - A22 aprobados no anulados
        //   + A23 aprobados no anulados
        const string existenciaSql = @"(
            COALESCE((SELECT SUM(ed.cantidad)
                      FROM entradas_detalle ed
                      INNER JOIN entradas e ON e.id = ed.entrada_id
                      WHERE ed.bien_id = b.id
                        AND UPPER(COALESCE(e.estado,'')) IN ('APROBADA','APROBADO')
                        AND UPPER(COALESCE(ed.tipo_bien,'')) = 'DEVOLUTIVO'), 0)
          - COALESCE((SELECT SUM(sd.cantidad)
                      FROM salidas_detalle sd
                      INNER JOIN salidas s ON s.id = sd.salida_id
                      WHERE (sd.bien_id = b.id
                             OR (sd.bien_id IS NULL AND TRIM(COALESCE(sd.codigo,'')) = TRIM(b.codigo)))
                        AND UPPER(COALESCE(s.tipo_salida,'')) = 'DEVOLUTIVO'
                        AND UPPER(COALESCE(s.estado,'')) IN ('APROBADO','APROBADA')
                        AND COALESCE(s.anulada,false) = false), 0)
          + COALESCE((SELECT SUM(dd.cantidad)
                      FROM devoluciones_detalle dd
                      INNER JOIN devoluciones d ON d.id = dd.devolucion_id
                      INNER JOIN salidas a22 ON a22.id = d.salida_id
                      INNER JOIN salidas_detalle sd2 ON sd2.id = dd.salida_detalle_id
                      WHERE (sd2.bien_id = b.id
                             OR (sd2.bien_id IS NULL AND TRIM(COALESCE(sd2.codigo,'')) = TRIM(b.codigo)))
                        AND UPPER(COALESCE(a22.tipo_salida,'')) = 'DEVOLUTIVO'
                        AND UPPER(COALESCE(d.estado,'')) IN ('APROBADO','APROBADA')
                        AND COALESCE(d.anulada,false) = false), 0)
        )";

        string where = $@"
            FROM bienes b
            WHERE b.activo = TRUE
              AND LOWER(COALESCE(b.tipo_bien,'consumo')) = 'devolutivo'
              AND EXISTS (
                    SELECT 1
                    FROM entradas_detalle ed
                    INNER JOIN entradas e ON e.id = ed.entrada_id
                    WHERE ed.bien_id = b.id
                      AND UPPER(COALESCE(e.estado,'')) IN ('APROBADA','APROBADO')
                      AND UPPER(COALESCE(ed.tipo_bien,'')) = 'DEVOLUTIVO'
                      AND COALESCE(ed.cantidad,0) > 0)
              AND {existenciaSql} > 0
              AND NOT EXISTS (
                    SELECT 1
                    FROM salidas_detalle sd
                    INNER JOIN salidas s ON s.id = sd.salida_id
                    WHERE UPPER(COALESCE(s.tipo_salida,'')) = 'DEVOLUTIVO'
                      AND (sd.bien_id = b.id
                           OR (sd.bien_id IS NULL AND TRIM(COALESCE(sd.codigo,'')) = TRIM(b.codigo))
                           OR (sd.bien_id IS NULL AND TRIM(COALESCE(sd.descripcion,'')) = TRIM(b.nombre)))
              )
              AND (CAST(@Filtro AS text) IS NULL
                   OR b.codigo ILIKE @Filtro
                   OR b.nombre ILIKE @Filtro)";

        string sqlCount = "SELECT COUNT(*) " + where + ";";

        string sqlData = $@"
            SELECT b.id                                 AS BienId,
                   b.codigo                             AS BienCodigo,
                   b.nombre                             AS BienNombre,
                   b.nombre                             AS Descripcion,
                   b.unidad_medida                      AS UnidadMedida,
                   1                                    AS CantidadSolicitada,
                   1                                    AS Cantidad,
                   COALESCE(
                       NULLIF(b.cpp_actual, 0),
                       NULLIF(b.valor_adquisicion, 0),
                       (SELECT ed.valor_unitario
                        FROM entradas_detalle ed
                        INNER JOIN entradas e ON e.id = ed.entrada_id
                        WHERE ed.bien_id = b.id
                          AND UPPER(COALESCE(e.estado,'')) IN ('APROBADA','APROBADO')
                        ORDER BY e.fecha DESC, ed.id DESC
                        LIMIT 1),
                       0)                               AS ValorUnitario,
                   {existenciaSql}                      AS StockActual,
                   TRUE                                 AS OrigenBodega,
                   COALESCE(b.tipo_bien,'devolutivo')   AS TipoBien,
                   0                                    AS Orden
            " + where + @"
            ORDER BY b.nombre
            LIMIT @Tamano OFFSET @Offset;";

        var p = new DynamicParameters();
        p.Add("Filtro", string.IsNullOrWhiteSpace(filtro) ? null : $"%{filtro.Trim()}%", System.Data.DbType.String);
        p.Add("Tamano", tamano);
        p.Add("Offset", (pagina - 1) * tamano);

        using var cn = new NpgsqlConnection(_cs);

        int total = await cn.ExecuteScalarAsync<int>(sqlCount, p);
        var items = (await cn.QueryAsync<SalidaDetalleDTO>(sqlData, p)).ToList();

        return new ResultadoPaginado<SalidaDetalleDTO>
        {
            Items = items,
            TotalRegistros = total,
            PaginaActual = pagina,
            TamanoPagina = tamano
        };
    }

    // ═════════════════ PLACAS DISPONIBLES PARA A22 (por placa_id) ═════════════════
    public async Task<ResultadoPaginado<PlacaDisponibleDTO>> BuscarPlacasDisponiblesAsync(
        string? filtro = null, int pagina = 1, int tamano = 15)
    {
        if (pagina < 1) pagina = 1;
        if (tamano < 1) tamano = 15;
        if (tamano > 200) tamano = 200;

        const string whereSql = @"
            FROM placas p
            JOIN bienes b ON b.id = p.bien_id
            LEFT JOIN ubicaciones u ON u.id = p.bodega_id
            LEFT JOIN dependencias d ON d.id = p.dependencia_id
            WHERE p.estado IN ('en_bodega','devuelta')
              AND b.activo = TRUE
              AND LOWER(COALESCE(b.tipo_bien,'')) = 'devolutivo'
              AND (CAST(@Filtro AS text) IS NULL
                   OR p.placa ILIKE @Filtro
                   OR b.codigo ILIKE @Filtro
                   OR b.nombre ILIKE @Filtro
                   OR COALESCE(p.serie,'') ILIKE @Filtro)";

        var sqlCount = "SELECT COUNT(*) " + whereSql + ";";

        var sqlData = @"
            SELECT p.id                AS Id,
                   p.placa             AS Placa,
                   p.bien_id           AS BienId,
                   b.codigo            AS BienCodigo,
                   b.nombre            AS BienNombre,
                   b.unidad_medida     AS UnidadMedida,
                   p.serie             AS Serie,
                   p.marca             AS Marca,
                   p.modelo            AS Modelo,
                   p.estado_fisico     AS EstadoFisico,
                   COALESCE(p.valor_adquisicion, 0) AS ValorAdquisicion,
                   p.fecha_adquisicion::timestamp AS FechaAdquisicion,
                   p.bodega_id         AS BodegaId,
                   u.nombre            AS BodegaNombre,
                   p.dependencia_id    AS DependenciaId,
                   d.nombre            AS DependenciaNombre,
                   p.estado            AS Estado
            " + whereSql + @"
            ORDER BY b.nombre, p.placa
            LIMIT @Tamano OFFSET @Offset;";

        var dp = new DynamicParameters();
        dp.Add("Filtro", string.IsNullOrWhiteSpace(filtro) ? null : $"%{filtro.Trim()}%", System.Data.DbType.String);
        dp.Add("Tamano", tamano);
        dp.Add("Offset", (pagina - 1) * tamano);

        using var cn = new NpgsqlConnection(_cs);
        var total = await cn.ExecuteScalarAsync<int>(sqlCount, dp);
        var items = (await cn.QueryAsync<PlacaDisponibleDTO>(sqlData, dp)).ToList();

        return new ResultadoPaginado<PlacaDisponibleDTO>
        {
            Items = items,
            TotalRegistros = total,
            PaginaActual = pagina,
            TamanoPagina = tamano
        };
    }

    public async Task<int> CrearEntregaAsync(SalidaDTO dto)
    {
        if (dto is null) throw new ArgumentNullException(nameof(dto));
        if (dto.Lineas is null || dto.Lineas.Count == 0)
            throw new InvalidOperationException("La salida no tiene artículos.");

        bool esDevolutivo = string.Equals(dto.TipoSalida, "DEVOLUTIVO", StringComparison.OrdinalIgnoreCase);
        Validar(dto, esDevolutivo);

        using var cn = new NpgsqlConnection(_cs);
        await cn.OpenAsync();
        using var tx = await cn.BeginTransactionAsync();

        try
        {
            if (dto.SolicitudId is int solId && solId > 0)
            {
                var yaExiste = await cn.ExecuteScalarAsync<int>(@"
                    SELECT COUNT(*) FROM salidas
                    WHERE solicitud_id = @SolicitudId
                      AND tipo_salida = @Tipo
                      AND COALESCE(anulada, false) = false;",
                    new { SolicitudId = solId, Tipo = dto.TipoSalida }, tx);

                if (yaExiste > 0)
                    throw new InvalidOperationException(
                        $"Ya existe una salida de {dto.TipoSalida} para esta solicitud.");
            }

            var salidaId = await InsertarCabeceraAsync(cn, tx, dto, "BORRADOR", null);
            await InsertarLineasAsync(cn, tx, salidaId, dto.Lineas, esDevolutivo);

            await tx.CommitAsync();
            return salidaId;
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    public async Task ActualizarAsync(SalidaDTO dto)
    {
        if (dto is null || dto.Id <= 0)
            throw new InvalidOperationException("Salida inválida.");
        if (dto.Lineas is null || dto.Lineas.Count == 0)
            throw new InvalidOperationException("La salida no tiene artículos.");

        bool esDevolutivo = string.Equals(dto.TipoSalida, "DEVOLUTIVO", StringComparison.OrdinalIgnoreCase);
        Validar(dto, esDevolutivo);

        using var cn = new NpgsqlConnection(_cs);
        await cn.OpenAsync();
        using var tx = await cn.BeginTransactionAsync();

        try
        {
            var estadoActual = await cn.QueryFirstOrDefaultAsync<string>(
                "SELECT estado FROM salidas WHERE id = @Id FOR UPDATE;",
                new { dto.Id }, tx);

            if (estadoActual is null)
                throw new InvalidOperationException("La salida no existe.");

            if (!string.Equals(estadoActual, "BORRADOR", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Solo se puede editar una salida en BORRADOR.");

            await ActualizarCabeceraAsync(cn, tx, dto);

            await cn.ExecuteAsync(
                "DELETE FROM salidas_detalle WHERE salida_id = @Id;",
                new { dto.Id }, tx);

            await InsertarLineasAsync(cn, tx, dto.Id, dto.Lineas, esDevolutivo);

            if (string.Equals(dto.Estado, "APROBADO", StringComparison.OrdinalIgnoreCase))
                await AprobarInternoAsync(cn, tx, dto.Id);

            await tx.CommitAsync();
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    public async Task<int> AprobarConsumoAsync(int id)
    {
        using var cn = new NpgsqlConnection(_cs);
        await cn.OpenAsync();
        using var tx = await cn.BeginTransactionAsync();
        try
        {
            var n = await AprobarInternoAsync(cn, tx, id);
            await tx.CommitAsync();
            return n;
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    public async Task<int> AprobarDevolutivoAsync(int id)
    {
        using var cn = new NpgsqlConnection(_cs);
        await cn.OpenAsync();
        using var tx = await cn.BeginTransactionAsync();
        try
        {
            var n = await AprobarInternoAsync(cn, tx, id);
            await tx.CommitAsync();
            return n;
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    private async Task<int> AprobarInternoAsync(NpgsqlConnection cn, NpgsqlTransaction tx, int salidaId)
    {
        var cab = await cn.QueryFirstOrDefaultAsync<CabAprobar>(@"
            SELECT id, estado, tipo_salida AS TipoSalida, fecha::timestamp AS Fecha, anio,
                   dependencia_id AS DependenciaId, numero_salida AS NumeroSalida
            FROM salidas
            WHERE id = @Id
            FOR UPDATE;", new { Id = salidaId }, tx)
            ?? throw new InvalidOperationException("La salida no existe.");

        if (!string.Equals(cab.Estado, "BORRADOR", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Solo se puede aprobar una salida en BORRADOR.");

        if (cab.DependenciaId is null || cab.DependenciaId.Value <= 0)
            throw new InvalidOperationException("La salida no tiene dependencia asignada; no se puede aprobar.");

        // ── NUEVO: la dependencia debe existir, estar activa y tener nombre ──
        var dependenciaValida = await cn.ExecuteScalarAsync<bool>(@"
            SELECT EXISTS(
                SELECT 1 FROM dependencias
                WHERE id = @Id
                  AND COALESCE(activo, TRUE) = TRUE
                  AND NULLIF(TRIM(nombre), '') IS NOT NULL);",
            new { Id = cab.DependenciaId.Value }, tx);

        if (!dependenciaValida)
            throw new InvalidOperationException(
                "La dependencia seleccionada no existe o no tiene nombre. Corríjala en Maestros → Dependencias.");

        bool esDevolutivo = string.Equals(cab.TipoSalida, "DEVOLUTIVO", StringComparison.OrdinalIgnoreCase);
        string tipoConsecutivo = esDevolutivo ? "A22" : "SALIDA_CONSUMO";

        if (esDevolutivo)
            await ValidarPlacasDeSalidaAsync(cn, tx, salidaId);

        int anio = cab.Anio ?? cab.Fecha.Year;
        int n = await _consecutivos.ObtenerSiguienteAsync(cn, tx, tipoConsecutivo, anio);

        await cn.ExecuteAsync(@"
            UPDATE salidas
               SET estado = 'APROBADO',
                   numero_salida = @N,
                   anio = @Anio,
                   fecha_aprobacion = now(),
                   funcionario_aprueba_id = COALESCE(@UsuarioId, funcionario_aprueba_id)
             WHERE id = @Id;",
            new { N = n, Anio = anio, Id = salidaId, UsuarioId = _sesion.UsuarioActual?.Id }, tx);

        var lineas = (await cn.QueryAsync<LineaAprobar>(@"
            SELECT id AS Id, bien_id AS BienId, cantidad AS Cantidad,
                   COALESCE(origen_bodega, false) AS OrigenBodega,
                   placa_id AS PlacaId,
                   COALESCE(descripcion, '') AS Descripcion
            FROM salidas_detalle
            WHERE salida_id = @Id
            ORDER BY orden, id;", new { Id = salidaId }, tx)).ToList();

        if (lineas.Count == 0)
            throw new InvalidOperationException("La salida no tiene artículos; no se puede aprobar.");

        foreach (var l in lineas)
        {
            if (l.BienId <= 0)
                throw new InvalidOperationException("Hay líneas sin artículo válido; corríjalas antes de aprobar.");
            if (l.Cantidad <= 0)
                throw new InvalidOperationException(
                    $"'{l.Descripcion}': la cantidad debe ser mayor que cero.");
        }

        foreach (var l in lineas)
        {
            if (esDevolutivo)
            {
                await cn.ExecuteAsync(@"
                    UPDATE placas
                       SET estado = 'en_custodia',
                           dependencia_id = @DependenciaId,
                           updated_at = NOW()
                     WHERE id = @PlacaId;",
                    new { DependenciaId = cab.DependenciaId, l.PlacaId }, tx);
            }
            else
            {
                await AplicarSalidaAsync(cn, tx, salidaId, cab.Fecha.Date, n,
                    cab.DependenciaId, l.BienId, l.Cantidad, l.Descripcion);
            }
        }

        return n;
    }

    public async Task AnularAsync(int id, string motivo)
    {
        if (string.IsNullOrWhiteSpace(motivo))
            throw new InvalidOperationException("El motivo de la anulación es obligatorio.");

        using var cn = new NpgsqlConnection(_cs);
        await cn.OpenAsync();
        using var tx = await cn.BeginTransactionAsync();

        try
        {
            var cab = await cn.QueryFirstOrDefaultAsync<CabAprobar>(
                "SELECT id, estado, tipo_salida AS TipoSalida, fecha::timestamp AS Fecha, anio, dependencia_id AS DependenciaId, numero_salida AS NumeroSalida FROM salidas WHERE id = @Id FOR UPDATE;",
                new { Id = id }, tx);

            if (cab is null)
                throw new InvalidOperationException("La salida no existe.");

            if (string.Equals(cab.Estado, "ANULADO", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("La salida ya está anulada.");

            if (string.Equals(cab.Estado, "APROBADO", StringComparison.OrdinalIgnoreCase))
            {
                bool esDevolutivo = string.Equals(cab.TipoSalida, "DEVOLUTIVO", StringComparison.OrdinalIgnoreCase);

                if (esDevolutivo)
                {
                    await RevertirPlacasDeSalidaAsync(cn, tx, id);
                }
                else
                {
                    var lineas = (await cn.QueryAsync<LineaAprobar>(@"
                        SELECT id AS Id, bien_id AS BienId, cantidad AS Cantidad,
                               COALESCE(origen_bodega, false) AS OrigenBodega,
                               COALESCE(descripcion, '') AS Descripcion
                        FROM salidas_detalle WHERE salida_id = @Id;",
                        new { Id = id }, tx)).ToList();

                    foreach (var l in lineas)
                    {
                        await RevertirSalidaAsync(cn, tx, id, cab.Fecha.Date,
                            cab.NumeroSalida ?? 0, cab.DependenciaId,
                            l.BienId, l.Cantidad, motivo);
                    }
                }
            }

            await cn.ExecuteAsync(@"
                UPDATE salidas
                   SET estado = 'ANULADO',
                       anulada = true,
                       anulada_por = @UsuarioId,
                       anulada_fecha = now(),
                       anulada_motivo = @Motivo
                 WHERE id = @Id;",
                new { Id = id, Motivo = motivo, UsuarioId = _sesion.UsuarioActual?.Id }, tx);

            await tx.CommitAsync();
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    // ═════════════════ CADENA A22/A23 PAGINADA ═════════════════
    public async Task<ResultadoPaginado<DevolutivoDTO>> ObtenerCadenaPaginadoAsync(
        int pagina = 1, int tamano = 25, string? filtro = null)
    {
        if (pagina < 1) pagina = 1;
        if (tamano < 1) tamano = 25;
        if (tamano > 200) tamano = 200;

        const string docs = @"
            WITH docs AS (
                SELECT 'A22' AS Tipo,
                       s.id AS DocId, s.id AS SalidaId, NULL::int AS DevolucionId,
                       s.numero_salida AS Numero, s.anio AS Anio, s.fecha::timestamp AS Fecha,
                       COALESCE(f.nombre_completo,'') AS Funcionario,
                       TRIM(BOTH ' ·' FROM CONCAT_WS(' · ', d.nombre, s.oficina)) AS Ubicacion,
                       (SELECT COUNT(*)::int FROM salidas_detalle x WHERE x.salida_id = s.id) AS Items,
                       COALESCE((SELECT SUM(x.cantidad * x.valor_unitario)
                                 FROM salidas_detalle x WHERE x.salida_id = s.id), 0) AS Total,
                       COALESCE(s.estado,'') AS Estado,
                       COALESCE(s.anulada,false) AS Anulada,
                       EXISTS (
                           SELECT 1 FROM salidas_detalle x
                           WHERE x.salida_id = s.id
                             AND COALESCE(x.cantidad,0) > COALESCE((
                                 SELECT SUM(dd.cantidad)
                                 FROM devoluciones_detalle dd
                                 JOIN devoluciones dv ON dv.id = dd.devolucion_id
                                 WHERE dd.salida_detalle_id = x.id
                                   AND UPPER(dv.estado) IN ('APROBADO','APROBADA')
                                   AND NOT COALESCE(dv.anulada,false)), 0)
                       ) AS TienePendientes
                FROM salidas s
                LEFT JOIN dependencias d ON d.id = s.dependencia_id
                LEFT JOIN funcionarios f ON f.id = s.funcionario_recibe_id
                WHERE UPPER(COALESCE(s.tipo_salida,'')) = 'DEVOLUTIVO'

                UNION ALL

                SELECT 'A23',
                       dv.id, dv.salida_id, dv.id,
                       dv.numero, dv.anio, dv.fecha::timestamp,
                       COALESCE(f.nombre_completo,''),
                       TRIM(BOTH ' ·' FROM CONCAT_WS(' · ',
                            'Recibe: ' || COALESCE(dv.recibido_por,''), dv.oficina_recibe)),
                       (SELECT COUNT(*)::int FROM devoluciones_detalle x WHERE x.devolucion_id = dv.id),
                       COALESCE((SELECT SUM(x.cantidad * x.valor_unitario)
                                 FROM devoluciones_detalle x WHERE x.devolucion_id = dv.id), 0),
                       COALESCE(dv.estado,''),
                       COALESCE(dv.anulada,false),
                       false
                FROM devoluciones dv
                LEFT JOIN funcionarios f ON f.id = dv.funcionario_id
            )";

        const string filtroSql = @"
            WHERE (CAST(@Filtro AS text) IS NULL
                   OR CAST(Numero AS TEXT) = CAST(@Exacto AS text)
                   OR Funcionario ILIKE @Filtro
                   OR Ubicacion ILIKE @Filtro)";

        var p = new DynamicParameters();
        p.Add("Filtro", string.IsNullOrWhiteSpace(filtro) ? null : "%" + filtro.Trim() + "%", System.Data.DbType.String);
        p.Add("Exacto", string.IsNullOrWhiteSpace(filtro) ? null : filtro.Trim(), System.Data.DbType.String);
        p.Add("Tamano", tamano);
        p.Add("Offset", (pagina - 1) * tamano);

        var sqlCount = docs + " SELECT COUNT(*) FROM docs " + filtroSql + ";";

        var sqlData = docs + @"
            SELECT docs.*,
                   (ROW_NUMBER() OVER (
                       PARTITION BY SalidaId
                       ORDER BY CASE WHEN Tipo = 'A23' THEN 0 ELSE 1 END,
                                DocId DESC) = 1) AS EsUltimo
            FROM docs " + filtroSql + @"
            ORDER BY SalidaId DESC,
                     CASE WHEN Tipo = 'A22' THEN 0 ELSE 1 END,
                     DocId DESC
            LIMIT @Tamano OFFSET @Offset;";

        using var cn = new NpgsqlConnection(_cs);
        var total = await cn.ExecuteScalarAsync<int>(sqlCount, p);
        var items = (await cn.QueryAsync<DevolutivoDTO>(sqlData, p)).ToList();

        return new ResultadoPaginado<DevolutivoDTO>
        {
            Items = items,
            TotalRegistros = total,
            PaginaActual = pagina,
            TamanoPagina = tamano
        };
    }

    // ═════════════════ DOCUMENTOS A22 (pestaña "Por documento") ═════════════════
    public async Task<ResultadoPaginado<DevolutivoDTO>> ObtenerDocumentosA22PaginadoAsync(
        int pagina = 1, int tamano = 15, string? filtro = null)
    {
        if (pagina < 1) pagina = 1;
        if (tamano < 1) tamano = 15;
        if (tamano > 200) tamano = 200;

        const string docs = @"
            WITH docs AS (
                SELECT 'A22' AS Tipo,
                       s.id AS DocId, s.id AS SalidaId, NULL::int AS DevolucionId,
                       s.numero_salida AS Numero, s.anio AS Anio, s.fecha::timestamp AS Fecha,
                       COALESCE(f.nombre_completo,'') AS Funcionario,
                       TRIM(BOTH ' ·' FROM CONCAT_WS(' · ', d.nombre, s.oficina)) AS Ubicacion,
                       (SELECT COUNT(*)::int FROM salidas_detalle x WHERE x.salida_id = s.id) AS Items,
                       COALESCE((SELECT SUM(x.cantidad * x.valor_unitario)
                                 FROM salidas_detalle x WHERE x.salida_id = s.id), 0) AS Total,
                       COALESCE(s.estado,'') AS Estado,
                       COALESCE(s.anulada,false) AS Anulada,
                       EXISTS (
                           SELECT 1 FROM salidas_detalle x
                           WHERE x.salida_id = s.id
                             AND COALESCE(x.cantidad,0) > COALESCE((
                                 SELECT SUM(dd.cantidad)
                                 FROM devoluciones_detalle dd
                                 JOIN devoluciones dv ON dv.id = dd.devolucion_id
                                 WHERE dd.salida_detalle_id = x.id
                                   AND UPPER(dv.estado) IN ('APROBADO','APROBADA')
                                   AND NOT COALESCE(dv.anulada,false)), 0)
                       ) AS TienePendientes
                FROM salidas s
                LEFT JOIN dependencias d ON d.id = s.dependencia_id
                LEFT JOIN funcionarios f ON f.id = s.funcionario_recibe_id
                WHERE UPPER(COALESCE(s.tipo_salida,'')) = 'DEVOLUTIVO'
            )";

        const string filtroSql = @"
            WHERE (CAST(@Filtro AS text) IS NULL
                   OR CAST(Numero AS TEXT) = CAST(@Exacto AS text)
                   OR ('A22-' || LPAD(CAST(COALESCE(Numero,0) AS TEXT), 4, '0') || '/' || Anio) ILIKE @Filtro
                   OR Funcionario ILIKE @Filtro
                   OR Ubicacion ILIKE @Filtro)";

        var p = new DynamicParameters();
        p.Add("Filtro", string.IsNullOrWhiteSpace(filtro) ? null : "%" + filtro.Trim() + "%", System.Data.DbType.String);
        p.Add("Exacto", string.IsNullOrWhiteSpace(filtro) ? null : filtro.Trim(), System.Data.DbType.String);
        p.Add("Tamano", tamano);
        p.Add("Offset", (pagina - 1) * tamano);

        var sqlCount = docs + " SELECT COUNT(*) FROM docs " + filtroSql + ";";

        var sqlData = docs + @"
            SELECT docs.*,
                   FALSE AS EsUltimo
            FROM docs " + filtroSql + @"
            ORDER BY SalidaId DESC
            LIMIT @Tamano OFFSET @Offset;";

        using var cn = new NpgsqlConnection(_cs);
        var total = await cn.ExecuteScalarAsync<int>(sqlCount, p);
        var items = (await cn.QueryAsync<DevolutivoDTO>(sqlData, p)).ToList();

        return new ResultadoPaginado<DevolutivoDTO>
        {
            Items = items,
            TotalRegistros = total,
            PaginaActual = pagina,
            TamanoPagina = tamano
        };
    }

    // ═════════════════ DASHBOARD: RESUMEN POR PLACA ═════════════════
    private const string MovCte = @"
        WITH mov AS (
            SELECT TRIM(sd.placa) AS Placa, s.fecha::timestamp AS Fecha, 'A22' AS Tipo,
                   s.id AS DocId, COALESCE(s.anio, EXTRACT(YEAR FROM s.fecha)::int) AS Anio,
                   COALESCE(f.nombre_completo,'') AS Funcionario,
                   TRIM(BOTH ' ·' FROM CONCAT_WS(' · ', d.nombre, s.oficina)) AS Ubicacion,
                   sd.descripcion AS Bien
            FROM salidas s
            JOIN salidas_detalle sd ON sd.salida_id = s.id
            LEFT JOIN dependencias d ON d.id = s.dependencia_id
            LEFT JOIN funcionarios f ON f.id = s.funcionario_recibe_id
            WHERE UPPER(COALESCE(s.tipo_salida,'')) = 'DEVOLUTIVO'
              AND NOT COALESCE(s.anulada, false)
              AND sd.placa IS NOT NULL AND TRIM(sd.placa) <> ''
              AND (@SalidaId IS NULL OR s.id = @SalidaId)

            UNION ALL

            SELECT TRIM(dd.placa), dv.fecha::timestamp, 'A23',
                   dv.id, COALESCE(dv.anio, EXTRACT(YEAR FROM dv.fecha)::int),
                   COALESCE(f.nombre_completo,''),
                   TRIM(BOTH ' ·' FROM CONCAT_WS(' · ',
                        'Recibe: ' || COALESCE(dv.recibido_por,''), dv.oficina_recibe)),
                   dd.elemento
            FROM devoluciones dv
            JOIN devoluciones_detalle dd ON dd.devolucion_id = dv.id
            LEFT JOIN funcionarios f ON f.id = dv.funcionario_id
            WHERE NOT COALESCE(dv.anulada, false)
              AND dd.placa IS NOT NULL AND TRIM(dd.placa) <> ''
              AND (@SalidaId IS NULL OR dv.salida_id = @SalidaId)
        ),
        filtrado AS (
            SELECT * FROM mov
            WHERE CAST(@Filtro AS text) IS NULL
               OR Placa ILIKE @Filtro
               OR Funcionario ILIKE @Filtro
               OR Bien ILIKE @Filtro
        )";

    public async Task<ResultadoPaginado<DevolutivoPlacaDTO>> ObtenerDevolutivosPorPlacaPaginadoAsync(
        int pagina = 1, int tamano = 50, string? filtro = null, int? salidaId = null)
    {
        if (pagina < 1) pagina = 1;
        if (tamano < 1) tamano = 50;
        if (tamano > 200) tamano = 200;

        var p = new DynamicParameters();
        p.Add("Filtro", string.IsNullOrWhiteSpace(filtro) ? null : "%" + filtro.Trim() + "%", System.Data.DbType.String);
        p.Add("Anio", DateTime.Today.Year);
        p.Add("SalidaId", salidaId, System.Data.DbType.Int32);
        p.Add("Tamano", tamano);
        p.Add("Offset", (pagina - 1) * tamano);

        var sqlCount = MovCte + " SELECT COUNT(DISTINCT Placa) FROM filtrado;";

        var sqlData = MovCte + @"
            SELECT Placa,
                   (array_agg(Bien ORDER BY Fecha DESC,
                              CASE WHEN Tipo = 'A23' THEN 1 ELSE 0 END DESC, DocId DESC)
                    FILTER (WHERE Bien IS NOT NULL))[1] AS Bien,
                   (array_agg(Ubicacion ORDER BY Fecha DESC,
                              CASE WHEN Tipo = 'A23' THEN 1 ELSE 0 END DESC, DocId DESC))[1] AS Ubicacion,
                   (array_agg(Tipo ORDER BY Fecha DESC,
                              CASE WHEN Tipo = 'A23' THEN 1 ELSE 0 END DESC, DocId DESC))[1] AS UltimoTipo,
                   COUNT(*) AS Movimientos,
                   COUNT(*) FILTER (WHERE Anio = @Anio) AS MovimientosAnio,
                   MAX(Fecha) AS UltimaFecha,
                   (SELECT pl.estado FROM placas pl WHERE pl.placa = filtrado.Placa LIMIT 1) AS Estado
            FROM filtrado
            GROUP BY Placa
            ORDER BY Placa
            LIMIT @Tamano OFFSET @Offset;";

        using var cn = new NpgsqlConnection(_cs);
        var total = await cn.ExecuteScalarAsync<int>(sqlCount, p);
        var items = (await cn.QueryAsync<DevolutivoPlacaDTO>(sqlData, p)).ToList();

        return new ResultadoPaginado<DevolutivoPlacaDTO>
        {
            Items = items,
            TotalRegistros = total,
            PaginaActual = pagina,
            TamanoPagina = tamano
        };
    }

    public async Task<DevolutivoResumenDTO> ObtenerResumenDevolutivosAsync()
    {
        const string sql = @"
            WITH mov AS (
                SELECT TRIM(sd.placa) AS Placa, s.fecha::timestamp AS Fecha, 'A22' AS Tipo,
                       s.id AS DocId, COALESCE(s.anio, EXTRACT(YEAR FROM s.fecha)::int) AS Anio
                FROM salidas s
                JOIN salidas_detalle sd ON sd.salida_id = s.id
                WHERE UPPER(COALESCE(s.tipo_salida,'')) = 'DEVOLUTIVO'
                  AND NOT COALESCE(s.anulada, false)
                  AND sd.placa IS NOT NULL AND TRIM(sd.placa) <> ''

                UNION ALL

                SELECT TRIM(dd.placa), dv.fecha::timestamp, 'A23',
                       dv.id, COALESCE(dv.anio, EXTRACT(YEAR FROM dv.fecha)::int)
                FROM devoluciones dv
                JOIN devoluciones_detalle dd ON dd.devolucion_id = dv.id
                WHERE NOT COALESCE(dv.anulada, false)
                  AND dd.placa IS NOT NULL AND TRIM(dd.placa) <> ''
            ),
            ult AS (
                SELECT Placa,
                       (array_agg(Tipo ORDER BY Fecha DESC,
                                  CASE WHEN Tipo = 'A23' THEN 1 ELSE 0 END DESC, DocId DESC))[1] AS UltimoTipo
                FROM mov
                GROUP BY Placa
            )
            SELECT (SELECT COUNT(*) FROM ult) AS TotalPlacas,
                   (SELECT COUNT(*) FROM ult WHERE UltimoTipo = 'A22') AS EnCustodia,
                   (SELECT COUNT(*) FROM ult WHERE UltimoTipo = 'A23') AS EnBodega,
                   (SELECT COUNT(*) FROM mov WHERE Anio = @Anio) AS MovimientosAnio;";

        using var cn = new NpgsqlConnection(_cs);
        return await cn.QueryFirstAsync<DevolutivoResumenDTO>(sql, new { Anio = DateTime.Today.Year });
    }

    public async Task<List<DevolutivoMovimientoDTO>> ObtenerHojaRutaPlacaAsync(string placa)
    {
        const string sql = @"
            WITH mov AS (
                SELECT TRIM(sd.placa) AS Placa, s.fecha::timestamp AS Fecha, 'A22' AS Tipo,
                       s.id AS DocId, COALESCE(s.numero_salida,0) AS Numero,
                       COALESCE(s.anio, EXTRACT(YEAR FROM s.fecha)::int) AS Anio,
                       COALESCE(f.nombre_completo,'') AS Funcionario,
                       TRIM(BOTH ' ·' FROM CONCAT_WS(' · ', d.nombre, s.oficina)) AS Ubicacion,
                       sd.descripcion AS Bien,
                       s.id AS SalidaId,
                       NULL::int AS DevolucionId,
                       COALESCE(s.estado,'') AS Estado,
                       COALESCE(s.anulada,false) AS Anulada,
                       s.xmin::text::bigint AS Seq
                FROM salidas s
                JOIN salidas_detalle sd ON sd.salida_id = s.id
                LEFT JOIN dependencias d ON d.id = s.dependencia_id
                LEFT JOIN funcionarios f ON f.id = s.funcionario_recibe_id
                WHERE UPPER(COALESCE(s.tipo_salida,'')) = 'DEVOLUTIVO'
                  AND NOT COALESCE(s.anulada, false)

                UNION ALL

                SELECT TRIM(dd.placa), dv.fecha::timestamp, 'A23',
                       dv.id, COALESCE(dv.numero,0),
                       COALESCE(dv.anio, EXTRACT(YEAR FROM dv.fecha)::int),
                       COALESCE(f.nombre_completo,''),
                       TRIM(BOTH ' ·' FROM CONCAT_WS(' · ',
                            'Recibe: ' || COALESCE(dv.recibido_por,''), dv.oficina_recibe)),
                       dd.elemento,
                       dv.salida_id,
                       dv.id,
                       COALESCE(dv.estado,''),
                       COALESCE(dv.anulada,false),
                       dv.xmin::text::bigint AS Seq
                FROM devoluciones dv
                JOIN devoluciones_detalle dd ON dd.devolucion_id = dv.id
                LEFT JOIN funcionarios f ON f.id = dv.funcionario_id
                WHERE NOT COALESCE(dv.anulada, false)
            )
            SELECT Tipo, DocId, Numero, Anio, Fecha, Funcionario, Ubicacion, Bien,
                   SalidaId, DevolucionId, Estado, Anulada
            FROM mov
            WHERE Placa = @Placa
            ORDER BY Seq;";

        using var cn = new NpgsqlConnection(_cs);
        var r = await cn.QueryAsync<DevolutivoMovimientoDTO>(sql, new { Placa = placa.Trim() });
        return r.ToList();
    }

    public async Task EliminarLineaAsync(int salidaId, int detalleId)
    {
        using var cn = new NpgsqlConnection(_cs);
        await cn.OpenAsync();
        using var tx = await cn.BeginTransactionAsync();

        try
        {
            var estado = await cn.QueryFirstOrDefaultAsync<string>(
                "SELECT estado FROM salidas WHERE id = @Id FOR UPDATE;",
                new { Id = salidaId }, tx);

            if (estado is null)
                throw new InvalidOperationException("La salida no existe.");

            if (!string.Equals(estado, "BORRADOR", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Solo se puede editar una salida en BORRADOR.");

            await cn.ExecuteAsync(
                "DELETE FROM salidas_detalle WHERE id = @DetalleId AND salida_id = @SalidaId;",
                new { DetalleId = detalleId, SalidaId = salidaId }, tx);

            await cn.ExecuteAsync(@"
                UPDATE salidas
                   SET total = COALESCE((
                       SELECT SUM(cantidad * valor_unitario)
                       FROM salidas_detalle
                       WHERE salida_id = @SalidaId), 0)
                 WHERE id = @SalidaId;",
                new { SalidaId = salidaId }, tx);

            await tx.CommitAsync();
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    public async Task EliminarBorradorAsync(int id)
    {
        using var cn = new NpgsqlConnection(_cs);
        await cn.OpenAsync();
        using var tx = await cn.BeginTransactionAsync();

        try
        {
            var esBorrador = await cn.ExecuteScalarAsync<bool?>(@"
                SELECT UPPER(COALESCE(estado,'')) = 'BORRADOR'
                FROM salidas
                WHERE id = @Id
                FOR UPDATE;", new { Id = id }, tx);

            if (esBorrador != true)
            {
                await tx.RollbackAsync();
                return;
            }

            await cn.ExecuteAsync("DELETE FROM salidas_detalle WHERE salida_id = @Id;", new { Id = id }, tx);
            await cn.ExecuteAsync("DELETE FROM salidas WHERE id = @Id;", new { Id = id }, tx);

            await tx.CommitAsync();
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    // ═════════════════ HELPERS ═════════════════
    private static void Validar(SalidaDTO dto, bool esDevolutivo)
    {
        if (dto.DependenciaId <= 0)
            throw new InvalidOperationException("Seleccione la dependencia.");

        if (esDevolutivo)
        {
            if (dto.FuncionarioRecibeId is null or <= 0)
                throw new InvalidOperationException("Seleccione el funcionario que recibe.");
            if (string.IsNullOrWhiteSpace(dto.Motivo))
                dto.Motivo = "Entrega de devolutivo A22";
        }
        else
        {
            if (string.IsNullOrWhiteSpace(dto.Oficina))
                throw new InvalidOperationException("La oficina o dependencia es obligatoria.");
            if (string.IsNullOrWhiteSpace(dto.Solicitante))
                throw new InvalidOperationException("El nombre del solicitante es obligatorio.");
        }

        foreach (var l in dto.Lineas)
        {
            if (l.BienId <= 0)
                throw new InvalidOperationException("Hay líneas sin artículo válido.");
            if (l.Cantidad <= 0)
                throw new InvalidOperationException($"'{l.BienNombre}': la cantidad debe ser mayor que cero.");

            if (esDevolutivo)
            {
                if (l.PlacaId is null or <= 0)
                    throw new InvalidOperationException(
                        $"'{l.BienNombre}': debe seleccionar una placa del inventario (Agregar devolutivo).");

                if (l.Cantidad != 1)
                    throw new InvalidOperationException(
                        $"'{l.BienNombre}': cada línea es una placa; la cantidad debe ser 1.");

                if (l.ValorUnitario <= 0)
                    throw new InvalidOperationException(
                        $"'{l.BienNombre}': el valor debe ser mayor que cero; no se permite guardar el A22 con valor 0.");
            }
            else
            {
                if (l.CantidadSolicitada <= 0)
                    throw new InvalidOperationException($"'{l.BienNombre}': la cantidad solicitada debe ser mayor que cero.");
                if (l.Cantidad < l.CantidadSolicitada)
                    throw new InvalidOperationException(
                        $"'{l.BienNombre}': la cantidad entregada ({l.Cantidad}) no puede ser menor que la solicitada ({l.CantidadSolicitada}).");
            }
        }
    }

    private async Task<int> InsertarCabeceraAsync(
        NpgsqlConnection cn, NpgsqlTransaction tx, SalidaDTO dto, string estado, int? numeroOficial)
    {
        // ── La dependencia debe existir, estar activa y tener nombre ──
        var dependenciaValida = await cn.ExecuteScalarAsync<bool>(@"
            SELECT EXISTS(
                SELECT 1 FROM dependencias
                WHERE id = @Id
                  AND COALESCE(activo, TRUE) = TRUE
                  AND NULLIF(TRIM(nombre), '') IS NOT NULL);",
            new { Id = dto.DependenciaId }, tx);

        if (!dependenciaValida)
            throw new InvalidOperationException(
                "La dependencia seleccionada no existe o no tiene nombre. Corríjala en Maestros → Dependencias.");

        const string sql = @"
            INSERT INTO salidas
              (numero_salida, anio, fecha, tipo_salida, numero_solicitud, solicitud_id,
               centro_costos, dependencia_id, oficina_id, oficina, solicitante,
               funcionario_recibe_id, entrega_nombre, entrega_cargo,
               motivo, observaciones, total, estado, institucion_id,
               ciudad, funcionario_codigo, funcionario_grado, elaboro, cargo_elaboro, copia)
            VALUES
              (@NumeroSalida, @Anio, @Fecha, @TipoSalida, @NumeroSolicitud, @SolicitudId,
               @CentroCostos, @DependenciaId, @OficinaId, @Oficina, @Solicitante,
               @FuncionarioRecibeId, @EntregaNombre, @EntregaCargo,
               @Motivo, @Observaciones, @Total, @Estado, @InstitucionId,
               @Ciudad, @FuncionarioCodigo, @FuncionarioGrado, @Elaboro, @CargoElaboro, @Copia)
            RETURNING id;";

        return await cn.ExecuteScalarAsync<int>(sql, new
        {
            NumeroSalida = numeroOficial,
            Anio = dto.Anio ?? dto.Fecha.Year,
            Fecha = dto.Fecha.Date,
            dto.TipoSalida,
            dto.NumeroSolicitud,
            dto.SolicitudId,
            dto.CentroCostos,
            dto.DependenciaId,
            dto.OficinaId,
            dto.Oficina,
            dto.Solicitante,
            dto.FuncionarioRecibeId,
            dto.EntregaNombre,
            dto.EntregaCargo,
            dto.Motivo,
            dto.Observaciones,
            Total = dto.Lineas.Sum(l => l.Cantidad * l.ValorUnitario),
            Estado = estado,
            InstitucionId = dto.InstitucionId > 0 ? dto.InstitucionId : _sesion.InstitucionId,
            dto.Ciudad,
            dto.FuncionarioCodigo,
            dto.FuncionarioGrado,
            dto.Elaboro,
            dto.CargoElaboro,
            dto.Copia
        }, tx);
    }

    private async Task ActualizarCabeceraAsync(
        NpgsqlConnection cn, NpgsqlTransaction tx, SalidaDTO dto)
    {
        // ── NUEVO: la dependencia debe existir, estar activa y tener nombre ──
        var dependenciaValida = await cn.ExecuteScalarAsync<bool>(@"
            SELECT EXISTS(
                SELECT 1 FROM dependencias
                WHERE id = @Id
                  AND COALESCE(activo, TRUE) = TRUE
                  AND NULLIF(TRIM(nombre), '') IS NOT NULL);",
            new { Id = dto.DependenciaId }, tx);

        if (!dependenciaValida)
            throw new InvalidOperationException(
                "La dependencia seleccionada no existe o no tiene nombre. Corríjala en Maestros → Dependencias.");

        await cn.ExecuteAsync(@"
            UPDATE salidas SET
                anio = @Anio,
                fecha = @Fecha,
                tipo_salida = @TipoSalida,
                numero_solicitud = @NumeroSolicitud,
                solicitud_id = @SolicitudId,
                centro_costos = @CentroCostos,
                dependencia_id = @DependenciaId,
                oficina_id = @OficinaId,
                oficina = @Oficina,
                solicitante = @Solicitante,
                funcionario_recibe_id = @FuncionarioRecibeId,
                entrega_nombre = @EntregaNombre,
                entrega_cargo = @EntregaCargo,
                motivo = @Motivo,
                observaciones = @Observaciones,
                total = @Total,
                ciudad = @Ciudad,
                funcionario_codigo = @FuncionarioCodigo,
                funcionario_grado = @FuncionarioGrado,
                elaboro = @Elaboro,
                cargo_elaboro = @CargoElaboro,
                copia = @Copia
            WHERE id = @Id;",
            new
            {
                dto.Id,
                Anio = dto.Anio ?? dto.Fecha.Year,
                Fecha = dto.Fecha.Date,
                dto.TipoSalida,
                dto.NumeroSolicitud,
                dto.SolicitudId,
                dto.CentroCostos,
                dto.DependenciaId,
                dto.OficinaId,
                dto.Oficina,
                dto.Solicitante,
                dto.FuncionarioRecibeId,
                dto.EntregaNombre,
                dto.EntregaCargo,
                dto.Motivo,
                dto.Observaciones,
                Total = dto.Lineas.Sum(l => l.Cantidad * l.ValorUnitario),
                dto.Ciudad,
                dto.FuncionarioCodigo,
                dto.FuncionarioGrado,
                dto.Elaboro,
                dto.CargoElaboro,
                dto.Copia
            }, tx);
    }

    private static async Task InsertarLineasAsync(
        NpgsqlConnection cn, NpgsqlTransaction tx,
        int salidaId, List<SalidaDetalleDTO> lineas, bool esDevolutivo)
    {
        const string sqlDet = @"
            INSERT INTO salidas_detalle
              (salida_id, bien_id, codigo, descripcion, unidad_medida,
               cantidad_solicitada, cantidad, valor_unitario, valor_total, orden,
               placa, serie, marca, especificaciones, origen_bodega, placa_id)
            VALUES
              (@SalidaId, @BienId, @Codigo, @Descripcion, @UnidadMedida,
               @CantidadSolicitada, @Cantidad, @ValorUnitario, @ValorTotal, @Orden,
               @Placa, @Serie, @Marca, @Especificaciones, @OrigenBodega, @PlacaId);";

        var orden = 0;
        foreach (var l in lineas)
        {
            orden++;
            await cn.ExecuteAsync(sqlDet, new
            {
                SalidaId = salidaId,
                l.BienId,
                Codigo = l.BienCodigo,
                Descripcion = string.IsNullOrWhiteSpace(l.Descripcion) ? l.BienNombre : l.Descripcion,
                l.UnidadMedida,
                CantidadSolicitada = esDevolutivo ? l.Cantidad : l.CantidadSolicitada,
                l.Cantidad,
                l.ValorUnitario,
                ValorTotal = Math.Round(l.Cantidad * l.ValorUnitario, 2),
                Orden = orden,
                l.Placa,
                l.Serie,
                l.Marca,
                l.Especificaciones,
                OrigenBodega = esDevolutivo && l.OrigenBodega,
                l.PlacaId
            }, tx);
        }
    }

    // A22 por placa: toda línea debe traer placa_id, sin repetir, del mismo bien y disponible.
    private static async Task ValidarPlacasDeSalidaAsync(
        NpgsqlConnection cn, NpgsqlTransaction tx, int salidaId)
    {
        var sinPlaca = await cn.ExecuteScalarAsync<int>(@"
            SELECT COUNT(*) FROM salidas_detalle
            WHERE salida_id = @Id AND placa_id IS NULL;", new { Id = salidaId }, tx);

        if (sinPlaca > 0)
            throw new InvalidOperationException(
                "Hay líneas sin placa del inventario. Elimínelas y vuelva a agregar las placas.");

        var repetidas = (await cn.QueryAsync<string>(@"
            SELECT p.placa
            FROM salidas_detalle x
            JOIN placas p ON p.id = x.placa_id
            WHERE x.salida_id = @Id
            GROUP BY p.placa
            HAVING COUNT(*) > 1;", new { Id = salidaId }, tx)).ToList();

        if (repetidas.Count > 0)
            throw new InvalidOperationException("Placas repetidas en la entrega: " + string.Join(", ", repetidas) + ".");

        var malBien = (await cn.QueryAsync<string>(@"
            SELECT p.placa || ' → ' || b.nombre
            FROM salidas_detalle x
            JOIN placas p ON p.id = x.placa_id
            JOIN bienes b ON b.id = x.bien_id
            WHERE x.salida_id = @Id
              AND p.bien_id <> x.bien_id;", new { Id = salidaId }, tx)).ToList();

        if (malBien.Count > 0)
            throw new InvalidOperationException(
                "Hay placas que no corresponden al bien de la línea: " + string.Join("; ", malBien) + ".");

        var estados = (await cn.QueryAsync<PlacaEstado>(@"
            SELECT p.id AS Id, p.placa AS Placa, p.estado AS Estado
            FROM placas p
            JOIN salidas_detalle x ON x.placa_id = p.id
            WHERE x.salida_id = @Id
            ORDER BY p.placa
            FOR UPDATE OF p;", new { Id = salidaId }, tx)).ToList();

        var noDisponibles = estados
            .Where(e => !string.Equals(e.Estado, "en_bodega", StringComparison.OrdinalIgnoreCase)
                     && !string.Equals(e.Estado, "devuelta", StringComparison.OrdinalIgnoreCase))
            .Select(e => $"{e.Placa} ({e.Estado})")
            .ToList();

        if (noDisponibles.Count > 0)
            throw new InvalidOperationException(
                "Estas placas ya no están disponibles: " + string.Join("; ", noDisponibles) + ".");
    }

    // Anular un A22 aprobado: devuelve sus placas de en_custodia → en_bodega.
    private static async Task RevertirPlacasDeSalidaAsync(
        NpgsqlConnection cn, NpgsqlTransaction tx, int salidaId)
    {
        var estados = (await cn.QueryAsync<PlacaEstado>(@"
            SELECT p.id AS Id, p.placa AS Placa, p.estado AS Estado
            FROM placas p
            JOIN salidas_detalle x ON x.placa_id = p.id
            WHERE x.salida_id = @Id
            ORDER BY p.placa
            FOR UPDATE OF p;", new { Id = salidaId }, tx)).ToList();

        if (estados.Count == 0)
            throw new InvalidOperationException(
                "La salida no tiene placas asociadas (documento viejo); no se puede anular por este medio.");

        var noEnCustodia = estados
            .Where(e => !string.Equals(e.Estado, "en_custodia", StringComparison.OrdinalIgnoreCase))
            .Select(e => $"{e.Placa} ({e.Estado})")
            .ToList();

        if (noEnCustodia.Count > 0)
            throw new InvalidOperationException(
                "No se puede anular: estas placas ya no están en custodia: " + string.Join("; ", noEnCustodia) + ".");

        await cn.ExecuteAsync(@"
            UPDATE placas p
               SET estado = 'en_bodega',
                   updated_at = NOW()
              FROM salidas_detalle x
             WHERE x.salida_id = @Id
               AND x.placa_id = p.id
               AND p.estado = 'en_custodia';", new { Id = salidaId }, tx);
    }

    private async Task AplicarSalidaAsync(
     NpgsqlConnection cn, NpgsqlTransaction tx,
     int salidaId, DateTime fecha, int numeroSalida, int? dependenciaSalida,
     int bienId, decimal cantidad, string descripcion)
    {
        var bien = await cn.QueryFirstOrDefaultAsync<BienSalida>(@"
            SELECT id AS Id,
                   COALESCE(stock_actual, 0) AS StockActual,
                   COALESCE(cpp_actual, 0)   AS CppActual,
                   COALESCE(valor_stock, 0)  AS ValorStock,
                   tipo_bien                 AS TipoBien,
                   institucion_id            AS InstitucionId,
                   dependencia_id            AS DependenciaId
            FROM bienes
            WHERE id = @BienId AND activo = TRUE
            FOR UPDATE;",
            new { BienId = bienId }, tx);

        if (bien is null)
            throw new InvalidOperationException($"El artículo '{descripcion}' no existe en el catálogo.");

        bool esConsumo = string.Equals(bien.TipoBien, "consumo", StringComparison.OrdinalIgnoreCase);

        // Blindaje: una salida de consumo NO puede despachar devolutivos
        if (!esConsumo)
            throw new InvalidOperationException(
                $"'{descripcion}': no es un artículo de consumo. Regístrelo con una salida de devolutivo (A22).");

        // Blindaje: no se puede sacar más de lo que hay
        if (cantidad > bien.StockActual)
            throw new InvalidOperationException(
                $"'{descripcion}': stock insuficiente. Disponible {bien.StockActual:N2}, solicitado {cantidad:N2}.");

        decimal cpp = bien.CppActual;
        decimal saldoCant = bien.StockActual - cantidad;
        decimal saldoVal = Math.Round(saldoCant * cpp, 2);
        decimal valorMov = Math.Round(cantidad * cpp, 2);

        int depFinal = dependenciaSalida ?? bien.DependenciaId ?? _sesion.DependenciaId ?? 0;
        if (depFinal <= 0)
            throw new InvalidOperationException("No se pudo determinar la dependencia de la salida.");

        string referencia = ("SAL-" + numeroSalida + "/" + fecha.Year).Trim();
        if (referencia.Length > 100) referencia = referencia.Substring(0, 100);

        short anio = (short)fecha.Year;
        string periodo = fecha.ToString("yyyyMM");

        await cn.ExecuteAsync(@"
            INSERT INTO kardex
                (bien_id, institucion_id, dependencia_id, tipo_movimiento,
                 fecha_movimiento, cantidad, costo_unitario, valor_movimiento,
                 saldo_cantidad, saldo_valor, cpp,
                 documento_referencia, documento_tipo, observaciones,
                 anio, consecutivo, periodo, usuario_registra_id, origen_tipo, origen_id)
            VALUES
                (@BienId, @InstitucionId, @DependenciaId, 'SALIDA',
                 @FechaMovimiento, @Cantidad, @CostoUnitario, @ValorMovimiento,
                 @SaldoCantidad, @SaldoValor, @Cpp,
                 @DocumentoReferencia, 'SALIDA', 'Salida de almacén',
                 @Anio, fn_kardex_siguiente_consecutivo(@InstitucionId, @Anio),
                 @Periodo, @UsuarioId, 'SALIDA', @SalidaId);",
            new
            {
                BienId = bienId,
                InstitucionId = bien.InstitucionId,
                DependenciaId = depFinal,
                FechaMovimiento = fecha,
                Cantidad = cantidad,
                CostoUnitario = cpp,
                ValorMovimiento = valorMov,
                SaldoCantidad = saldoCant,
                SaldoValor = saldoVal,
                Cpp = cpp,
                DocumentoReferencia = referencia,
                Anio = anio,
                Periodo = periodo,
                UsuarioId = _sesion.UsuarioActual?.Id,
                SalidaId = salidaId
            }, tx);

        await cn.ExecuteAsync(@"
            UPDATE bienes
               SET stock_actual = @Saldo,
                   valor_stock  = @ValorStock,
                   updated_at   = NOW()
             WHERE id = @BienId;",
            new { Saldo = saldoCant, ValorStock = saldoVal, BienId = bienId }, tx);
    }

    private async Task RevertirSalidaAsync(
        NpgsqlConnection cn, NpgsqlTransaction tx,
        int salidaId, DateTime fecha, int numeroSalida, int? dependenciaSalida,
        int bienId, decimal cantidad, string motivo)
    {
        var bien = await cn.QueryFirstOrDefaultAsync<BienSalida>(@"
            SELECT id AS Id,
                   COALESCE(stock_actual, 0) AS StockActual,
                   COALESCE(cpp_actual, 0)   AS CppActual,
                   COALESCE(valor_stock, 0)  AS ValorStock,
                   tipo_bien                 AS TipoBien,
                   institucion_id            AS InstitucionId,
                   dependencia_id            AS DependenciaId
            FROM bienes
            WHERE id = @BienId
            FOR UPDATE;",
            new { BienId = bienId }, tx);

        if (bien is null) return;

        bool esConsumo = string.Equals(bien.TipoBien, "consumo", StringComparison.OrdinalIgnoreCase);

        if (!esConsumo)
        {
            await cn.ExecuteAsync(@"
                UPDATE bienes
                   SET stock_actual = COALESCE(stock_actual, 0) + @Cant,
                       cantidad     = COALESCE(cantidad, 0) + @Cant,
                       updated_at   = NOW()
                 WHERE id = @BienId;",
                new { Cant = cantidad, BienId = bienId }, tx);
            return;
        }

        decimal saldoCant = bien.StockActual + cantidad;
        decimal saldoVal = Math.Round(saldoCant * bien.CppActual, 2);

        int depFinal = dependenciaSalida ?? bien.DependenciaId ?? _sesion.DependenciaId ?? 0;
        if (depFinal <= 0)
            throw new InvalidOperationException("No se pudo determinar la dependencia de la anulación.");

        string referencia = ("ANU-SAL-" + numeroSalida + "/" + fecha.Year).Trim();
        if (referencia.Length > 100) referencia = referencia.Substring(0, 100);

        short anio = (short)fecha.Year;
        string periodo = fecha.ToString("yyyyMM");

        await cn.ExecuteAsync(@"
            INSERT INTO kardex
                (bien_id, institucion_id, dependencia_id, tipo_movimiento,
                 fecha_movimiento, cantidad, costo_unitario, valor_movimiento,
                 saldo_cantidad, saldo_valor, cpp,
                 documento_referencia, documento_tipo, observaciones,
                 anio, consecutivo, periodo, usuario_registra_id, origen_tipo, origen_id)
            VALUES
                (@BienId, @InstitucionId, @DependenciaId, 'DEVOLUCION',
                 @FechaMovimiento, @Cantidad, @CostoUnitario, @ValorMovimiento,
                 @SaldoCantidad, @SaldoValor, @Cpp,
                 @DocumentoReferencia, 'DEVOLUCION', @Observaciones,
                 @Anio, fn_kardex_siguiente_consecutivo(@InstitucionId, @Anio),
                 @Periodo, @UsuarioId, 'SALIDA', @SalidaId);",
            new
            {
                BienId = bienId,
                InstitucionId = bien.InstitucionId,
                DependenciaId = depFinal,
                FechaMovimiento = fecha,
                Cantidad = cantidad,
                CostoUnitario = bien.CppActual,
                ValorMovimiento = Math.Round(cantidad * bien.CppActual, 2),
                SaldoCantidad = saldoCant,
                SaldoValor = saldoVal,
                Cpp = bien.CppActual,
                DocumentoReferencia = referencia,
                Observaciones = ("Anulación salida: " + motivo).Trim(),
                Anio = anio,
                Periodo = periodo,
                UsuarioId = _sesion.UsuarioActual?.Id,
                SalidaId = salidaId
            }, tx);

        await cn.ExecuteAsync(@"
            UPDATE bienes
               SET stock_actual = COALESCE(stock_actual, 0) + @Cant,
                   cantidad = CASE WHEN LOWER(COALESCE(tipo_bien,'')) = 'devolutivo'
                                   THEN COALESCE(cantidad, 0) + @Cant
                                   ELSE cantidad END,
                   valor_stock = @ValorStock,
                   updated_at = NOW()
             WHERE id = @BienId;",
            new { Cant = cantidad, ValorStock = saldoVal, BienId = bienId }, tx);
    }

    private sealed class LineaAprobar
    {
        public int Id { get; set; }
        public int BienId { get; set; }
        public decimal Cantidad { get; set; }
        public bool OrigenBodega { get; set; }
        public int? PlacaId { get; set; }
        public string Descripcion { get; set; } = "";
    }

    private sealed class CabAprobar
    {
        public int Id { get; set; }
        public string Estado { get; set; } = "";
        public string TipoSalida { get; set; } = "";
        public DateTime Fecha { get; set; }
        public int? Anio { get; set; }
        public int? DependenciaId { get; set; }
        public int? NumeroSalida { get; set; }
    }

    private sealed class BienSalida
    {
        public int Id { get; set; }
        public decimal StockActual { get; set; }
        public decimal CppActual { get; set; }
        public decimal ValorStock { get; set; }
        public string? TipoBien { get; set; }
        public int InstitucionId { get; set; }
        public int? DependenciaId { get; set; }
    }

    private sealed class PlacaEstado
    {
        public int Id { get; set; }
        public string Placa { get; set; } = "";
        public string Estado { get; set; } = "";
    }
}
