using Almacen.DTOs;
using Almacen.Helpers;
using Almacen.Interfaces;
using Almacen.Services;
using Dapper;
using Npgsql;

namespace Almacen.Repositories;

public class DepreciacionRepository : IDepreciacionRepository
{
    private const int TimeoutCalculoSeg = 300;   // Neon puede tardar en arrancar en frío
    private const long LockBase = 910_000;       // clave base del advisory lock (se suma institucion_id)

    private readonly string _cs;
    private readonly UsuarioSesionService _sesion;

    public DepreciacionRepository(IConfiguration cfg, UsuarioSesionService sesion)
    {
        _cs = cfg.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("Falta DefaultConnection.");
        _sesion = sesion;
    }

    // ═══════════════════════════════════════════════════════════
    // Utilidades de alcance / sesión
    // ═══════════════════════════════════════════════════════════
    private bool DebeFiltrarPorSede() => !_sesion.VeTodasLasDependencias;

    /// <summary>
    /// La depreciación es un proceso de TODA la institución: nunca se limita por dependencia.
    /// </summary>
    private int InstitucionRequerida()
    {
        if (_sesion.InstitucionId <= 0)
            throw new InvalidOperationException("No hay una institución seleccionada en la sesión.");
        return _sesion.InstitucionId;
    }

    private string UsuarioActual() => _sesion.UsuarioActual?.NombreCompleto ?? "N/A";

    /// <summary>Filtros de VISUALIZACIÓN (institución y, si aplica, dependencia).</summary>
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
    // Fragmentos SQL compartidos (una sola definición para cálculo y listado)
    // ═══════════════════════════════════════════════════════════

    // Condición base tolerante (mayúsculas y nulos)
    private const string CondBase =
        " COALESCE(b.activo, TRUE) = TRUE " +
        " AND LOWER(TRIM(COALESCE(b.tipo_bien, ''))) = 'devolutivo' ";

    // Residual: el del bien si es > 0; si no, el % del catálogo sobre el costo.
    private const string ResidualExpr =
        "(CASE WHEN COALESCE(b.valor_residual, 0) > 0 THEN b.valor_residual " +
        "      ELSE COALESCE(b.valor_adquisicion, 0) * COALESCE(v.valor_residual_pct, 0) / 100.0 END)";

    // Inicio de depreciación: puesta en servicio; si no existe, fecha de adquisición.
    private const string FechaInicioExpr = "COALESCE(b.fecha_servicio, b.fecha_adquisicion)";

    // ═══════════════════════════════════════════════════════════
    // CÁLCULO POR PERÍODO
    // ═══════════════════════════════════════════════════════════
    //
    // Modelo (línea recta, prospectivo):
    //   Para cada bien se toma su ÚLTIMO estado conocido L (última fila de `depreciacion`
    //   <= período; o el saldo de migración dep_acum_inicial/dep_corte; o "antes del inicio").
    //   cuota = (costo - residual - acumulada_L) / meses_restantes_L
    //   meses_restantes_L = vida_util_actual - meses_transcurridos_hasta_L   (mínimo 1)
    //   acumulada(L + j) = acumulada_L + (base - acumulada_L) * j / meses_restantes_L
    //
    //   Así, si cambian vida útil / residual / costo, el cambio aplica HACIA ADELANTE
    //   (cambio de estimación) y nunca reescribe lo ya causado.
    //
    //   Convención de cierre de mes: se deprecia el mes si el bien estaba en servicio al
    //   final del mes (el mes de inicio cuenta completo; el mes de baja no). Un bien dado
    //   de baja se deprecia hasta el mes anterior a la baja, aunque se calcule un período posterior.
    //   Períodos CONTABILIZADOS/CERRADOS no reciben filas: el rezago (bien registrado tarde)
    //   se causa completo en la primera fila de un período abierto.
    private const string SqlCalculo = @"
WITH p AS (SELECT make_date(@Anio, @Mes, 1) AS periodo),
elegibles AS (
    SELECT b.id::int                                   AS bien_id,
           b.valor_adquisicion::numeric                AS costo,
           LEAST(b.valor_adquisicion::numeric,
                 " + ResidualExpr + @"::numeric)       AS residual,
           v.vida_util_meses::int                      AS vida,
           date_trunc('month', " + FechaInicioExpr + @"::timestamp)::date AS inicio,
           b.dep_corte,
           COALESCE(b.dep_acum_inicial, 0)::numeric    AS dep_acum_inicial,
           CASE WHEN b.fecha_baja IS NULL THEN p.periodo
                ELSE LEAST(p.periodo,
                           (date_trunc('month', b.fecha_baja::timestamp) - interval '1 month')::date)
           END                                         AS hasta   -- último mes a depreciar
    FROM bienes b
    JOIN catalogo_cgn v ON v.id = b.vida_util_id
    CROSS JOIN p
    WHERE " + CondBase + @"
      AND b.institucion_id = @InstitucionId
      AND COALESCE(b.valor_adquisicion, 0) > 0
      AND " + FechaInicioExpr + @" IS NOT NULL
      AND v.depreciable = TRUE
      AND COALESCE(v.vida_util_meses, 0) > 0
      AND date_trunc('month', " + FechaInicioExpr + @"::timestamp)::date <= p.periodo
),
ultimo AS (
    SELECT DISTINCT ON (d.bien_id)
           d.bien_id,
           make_date(d.periodo_anio, d.periodo_mes, 1) AS periodo_l,
           d.depreciacion_acumulada                    AS acum_l
    FROM depreciacion d
    JOIN elegibles e ON e.bien_id = d.bien_id
    CROSS JOIN p
    WHERE make_date(d.periodo_anio, d.periodo_mes, 1) <= p.periodo
    ORDER BY d.bien_id, d.periodo_anio DESC, d.periodo_mes DESC
),
estado AS (
    SELECT e.bien_id, e.costo, e.residual, e.vida, e.inicio, e.hasta,
           CASE WHEN u.bien_id IS NOT NULL
                    THEN u.periodo_l
                WHEN e.dep_corte IS NOT NULL
                     AND date_trunc('month', e.dep_corte::timestamp)::date >= e.inicio
                    THEN date_trunc('month', e.dep_corte::timestamp)::date
                ELSE (e.inicio - interval '1 month')::date
           END AS l,
           CASE WHEN u.bien_id IS NOT NULL
                    THEN u.acum_l
                WHEN e.dep_corte IS NOT NULL
                     AND date_trunc('month', e.dep_corte::timestamp)::date >= e.inicio
                    THEN LEAST(e.dep_acum_inicial, e.costo - e.residual)
                ELSE 0::numeric
           END AS acum_l
    FROM elegibles e
    LEFT JOIN ultimo u ON u.bien_id = e.bien_id
),
calc AS (
    SELECT s.bien_id, s.costo, s.residual, s.l, s.acum_l,
           (s.costo - s.residual) AS base,
           GREATEST(s.vida - (
               (EXTRACT(YEAR  FROM s.l)::int - EXTRACT(YEAR  FROM s.inicio)::int) * 12
             + (EXTRACT(MONTH FROM s.l)::int - EXTRACT(MONTH FROM s.inicio)::int) + 1), 1) AS restantes,
           ((EXTRACT(YEAR  FROM s.hasta)::int - EXTRACT(YEAR  FROM s.l)::int) * 12
          + (EXTRACT(MONTH FROM s.hasta)::int - EXTRACT(MONTH FROM s.l)::int)) AS j_total
    FROM estado s
    WHERE (s.costo - s.residual) - s.acum_l > 0
      AND s.hasta >= s.inicio
),
meses AS (
    SELECT c.bien_id, c.costo, c.residual, c.acum_l, c.j,
           (c.l + make_interval(months => c.j))::date AS periodo,
           ROUND(c.acum_l + (c.base - c.acum_l) * c.j::numeric / c.restantes, 2) AS acumulada
    FROM (
        SELECT cc.*, g.j
        FROM calc cc
        CROSS JOIN LATERAL generate_series(1, LEAST(cc.j_total, cc.restantes)) AS g(j)
    ) c
),
abiertos AS (
    SELECT m.*
    FROM meses m
    WHERE NOT EXISTS (
        SELECT 1 FROM depreciacion_periodo dp
        WHERE dp.institucion_id = @InstitucionId
          AND dp.anio = EXTRACT(YEAR  FROM m.periodo)::int
          AND dp.mes  = EXTRACT(MONTH FROM m.periodo)::int
          AND dp.estado IN ('CONTABILIZADO', 'CERRADO'))
),
filas AS (
    SELECT a.*,
           a.acumulada - COALESCE(LAG(a.acumulada) OVER (PARTITION BY a.bien_id ORDER BY a.j),
                                  a.acum_l) AS cuota
    FROM abiertos a
),
ins AS (
    INSERT INTO depreciacion
        (bien_id, periodo_anio, periodo_mes, valor_inicial, valor_residual,
         depreciacion_mes, depreciacion_acumulada, valor_neto)
    SELECT f.bien_id,
           EXTRACT(YEAR  FROM f.periodo)::int,
           EXTRACT(MONTH FROM f.periodo)::int,
           f.costo, f.residual, f.cuota, f.acumulada, f.costo - f.acumulada
    FROM filas f
    ON CONFLICT (bien_id, periodo_anio, periodo_mes) DO NOTHING
    RETURNING bien_id
)
SELECT COUNT(*)::int                AS FilasInsertadas,
       COUNT(DISTINCT bien_id)::int AS BienesAfectados
FROM ins;";

    // Campos denormalizados del bien (último período registrado). Valor neto = costo - dep. acumulada - deterioro.
    private const string SqlActualizarBienes = @"
UPDATE bienes b
SET depreciacion_acumulada = u.acum,
    valor_neto = COALESCE(b.valor_adquisicion, 0) - u.acum - COALESCE(b.deterioro_acumulado, 0),
    fecha_ultimo_calculo = NOW(),
    updated_at = NOW()
FROM (
    SELECT DISTINCT ON (d.bien_id) d.bien_id, d.depreciacion_acumulada AS acum
    FROM depreciacion d
    JOIN bienes x ON x.id = d.bien_id
    WHERE x.institucion_id = @InstitucionId
    ORDER BY d.bien_id, d.periodo_anio DESC, d.periodo_mes DESC
) u
WHERE b.id = u.bien_id
  AND ( b.depreciacion_acumulada IS DISTINCT FROM u.acum
     OR b.valor_neto IS DISTINCT FROM
        (COALESCE(b.valor_adquisicion, 0) - u.acum - COALESCE(b.deterioro_acumulado, 0)) );";

    // Registra/actualiza los períodos CALCULADOS (incluye meses completados hacia atrás).
    // Nunca toca períodos CONTABILIZADOS/CERRADOS ni cambia autor/fecha si los totales no cambiaron.
    private const string SqlUpsertPeriodos = @"
INSERT INTO depreciacion_periodo
    (institucion_id, anio, mes, estado, total_bienes, total_depreciacion, calculado_por, calculado_en)
SELECT @InstitucionId, d.periodo_anio, d.periodo_mes, 'CALCULADO',
       COUNT(*)::int, COALESCE(SUM(d.depreciacion_mes), 0), @Usuario, NOW()
FROM depreciacion d
JOIN bienes b ON b.id = d.bien_id
WHERE b.institucion_id = @InstitucionId
  AND make_date(d.periodo_anio, d.periodo_mes, 1) <= make_date(@Anio, @Mes, 1)
GROUP BY d.periodo_anio, d.periodo_mes
ON CONFLICT (institucion_id, anio, mes) DO UPDATE
   SET total_bienes       = EXCLUDED.total_bienes,
       total_depreciacion = EXCLUDED.total_depreciacion,
       calculado_por      = EXCLUDED.calculado_por,
       calculado_en       = EXCLUDED.calculado_en
 WHERE depreciacion_periodo.estado = 'CALCULADO'
   AND ( depreciacion_periodo.total_bienes       IS DISTINCT FROM EXCLUDED.total_bienes
      OR depreciacion_periodo.total_depreciacion IS DISTINCT FROM EXCLUDED.total_depreciacion );";

    public async Task<ResultadoCalculoPeriodoDTO> EjecutarCalculoPeriodoAsync(int anio, int mes)
    {
        if (mes is < 1 or > 12) throw new ArgumentOutOfRangeException(nameof(mes), "Mes inválido.");

        var hoy = DateTime.Today;
        if (new DateTime(anio, mes, 1) > new DateTime(hoy.Year, hoy.Month, 1))
            throw new InvalidOperationException("No se puede calcular un período futuro.");

        var inst = InstitucionRequerida();
        var usuario = UsuarioActual();

        using var cn = new NpgsqlConnection(_cs);
        await cn.OpenAsync();
        using var tx = await cn.BeginTransactionAsync();

        // Evita dos cálculos simultáneos de la misma institución
        await cn.ExecuteAsync("SELECT pg_advisory_xact_lock(@k);", new { k = LockBase + inst }, tx);

        var estado = await cn.ExecuteScalarAsync<string?>(
            "SELECT estado FROM depreciacion_periodo WHERE institucion_id=@i AND anio=@a AND mes=@m;",
            new { i = inst, a = anio, m = mes }, tx);

        if (estado is "CONTABILIZADO" or "CERRADO")
            throw new InvalidOperationException(
                $"El período {mes:00}/{anio} está {estado.ToLowerInvariant()}; no se puede recalcular.");

        var p = new DynamicParameters();
        p.Add("Anio", anio);
        p.Add("Mes", mes);
        p.Add("InstitucionId", inst);
        p.Add("Usuario", usuario);

        var resultado = await cn.QuerySingleAsync<ResultadoCalculoPeriodoDTO>(
            SqlCalculo, p, tx, TimeoutCalculoSeg);

        await cn.ExecuteAsync(SqlActualizarBienes, p, tx, TimeoutCalculoSeg);
        await cn.ExecuteAsync(SqlUpsertPeriodos, p, tx, TimeoutCalculoSeg);

        var totales = await cn.QuerySingleAsync<ResultadoCalculoPeriodoDTO>(@"
            SELECT COUNT(*)::int AS BienesEnPeriodo,
                   COALESCE(SUM(d.depreciacion_mes), 0) AS DepreciacionPeriodo
            FROM depreciacion d
            JOIN bienes b ON b.id = d.bien_id
            WHERE b.institucion_id = @InstitucionId
              AND d.periodo_anio = @Anio AND d.periodo_mes = @Mes;", p, tx);

        await cn.ExecuteAsync(@"
            INSERT INTO depreciacion_log (institucion_id, anio, mes, usuario, filas_insertadas, bienes_afectados)
            VALUES (@InstitucionId, @Anio, @Mes, @Usuario, @Filas, @Bienes);",
            new
            {
                InstitucionId = inst,
                Anio = anio,
                Mes = mes,
                Usuario = usuario,
                Filas = resultado.FilasInsertadas,
                Bienes = resultado.BienesAfectados
            }, tx);

        await tx.CommitAsync();

        totales.FilasInsertadas = resultado.FilasInsertadas;
        totales.BienesAfectados = resultado.BienesAfectados;
        return totales;
    }

    // ═══════════════════════════════════════════════════════════
    // PERÍODOS: consulta, contabilizar y cerrar
    // ═══════════════════════════════════════════════════════════
    public async Task<IEnumerable<PeriodoDepreciacionDTO>> ObtenerPeriodosAsync()
    {
        var inst = InstitucionRequerida();

        const string sql = @"
            SELECT anio AS Anio, mes AS Mes, estado AS Estado,
                   total_bienes AS TotalBienes, total_depreciacion AS TotalDepreciacion,
                   calculado_por AS CalculadoPor, calculado_en AS CalculadoEn,
                   contabilizado_por AS ContabilizadoPor, contabilizado_en AS ContabilizadoEn,
                   cerrado_por AS CerradoPor, cerrado_en AS CerradoEn
            FROM depreciacion_periodo
            WHERE institucion_id = @Inst
            ORDER BY anio DESC, mes DESC;";

        using var cn = new NpgsqlConnection(_cs);
        return await cn.QueryAsync<PeriodoDepreciacionDTO>(sql, new { Inst = inst });
    }

    public async Task ContabilizarPeriodoAsync(int anio, int mes)
    {
        var inst = InstitucionRequerida();

        const string sql = @"
            UPDATE depreciacion_periodo
            SET estado = 'CONTABILIZADO', contabilizado_por = @U, contabilizado_en = NOW()
            WHERE institucion_id = @I AND anio = @A AND mes = @M AND estado = 'CALCULADO';";

        using var cn = new NpgsqlConnection(_cs);
        var n = await cn.ExecuteAsync(sql, new { I = inst, A = anio, M = mes, U = UsuarioActual() });
        if (n == 0)
            throw new InvalidOperationException("El período no existe o no está en estado CALCULADO.");
    }

    public async Task CerrarPeriodoAsync(int anio, int mes)
    {
        var inst = InstitucionRequerida();

        const string sql = @"
            UPDATE depreciacion_periodo
            SET estado = 'CERRADO', cerrado_por = @U, cerrado_en = NOW()
            WHERE institucion_id = @I AND anio = @A AND mes = @M AND estado = 'CONTABILIZADO';";

        using var cn = new NpgsqlConnection(_cs);
        var n = await cn.ExecuteAsync(sql, new { I = inst, A = anio, M = mes, U = UsuarioActual() });
        if (n == 0)
            throw new InvalidOperationException("El período no existe o no está CONTABILIZADO.");
    }

    /// <summary>
    /// Comprobante: Débito cuenta de gasto (5.3.60.xx) / Crédito depreciación acumulada (1.6.85.xx),
    /// agrupado por dependencia (centro de costos).
    /// </summary>
    public async Task<IEnumerable<ComprobanteDepreciacionDTO>> ObtenerComprobanteAsync(int anio, int mes)
    {
        var inst = InstitucionRequerida();

        const string sql = @"
            SELECT v.cuenta_gasto   AS CuentaGasto,
                   v.cuenta_dep_acum AS CuentaDepAcum,
                   b.dependencia_id AS DependenciaId,
                   COUNT(*)::int    AS Bienes,
                   COALESCE(SUM(d.depreciacion_mes), 0) AS Valor
            FROM depreciacion d
            JOIN bienes b       ON b.id = d.bien_id
            JOIN catalogo_cgn v ON v.id = b.vida_util_id
            WHERE b.institucion_id = @Inst
              AND d.periodo_anio = @Anio AND d.periodo_mes = @Mes
            GROUP BY v.cuenta_gasto, v.cuenta_dep_acum, b.dependencia_id
            HAVING COALESCE(SUM(d.depreciacion_mes), 0) <> 0
            ORDER BY v.cuenta_gasto, b.dependencia_id;";

        using var cn = new NpgsqlConnection(_cs);
        return await cn.QueryAsync<ComprobanteDepreciacionDTO>(sql, new { Inst = inst, Anio = anio, Mes = mes });
    }

    // ═══════════════════════════════════════════════════════════
    // LISTADO — solo bienes realmente depreciables
    // ═══════════════════════════════════════════════════════════
    private (string Where, DynamicParameters Parametros) ConstruirWhereListado(
        string? filtroTexto, string? filtroEstado)
    {
        var (filtroSql, parametros) = ConstruirFiltros("b");

        var condiciones = new List<string>
        {
            CondBase,
            "COALESCE(b.valor_adquisicion, 0) > 0",
            FechaInicioExpr + " IS NOT NULL",
            "b.vida_util_id IS NOT NULL",
            "v.depreciable = TRUE",
            "COALESCE(v.vida_util_meses, 0) > 0"
        };

        if (!string.IsNullOrWhiteSpace(filtroTexto))
        {
            condiciones.Add("(b.codigo ILIKE @Buscar OR b.nombre ILIKE @Buscar)");
            parametros.Add("Buscar", $"%{filtroTexto.Trim()}%");
        }

        var baseDep = $"(COALESCE(b.valor_adquisicion, 0) - {ResidualExpr})";

        switch (filtroEstado)
        {
            case "sin_depreciar":
                condiciones.Add("COALESCE(b.depreciacion_acumulada, 0) = 0");
                break;
            case "parcial":
                condiciones.Add($"COALESCE(b.depreciacion_acumulada, 0) > 0 " +
                                $"AND COALESCE(b.depreciacion_acumulada, 0) < {baseDep} - 0.01");
                break;
            case "completos":
                condiciones.Add($"COALESCE(b.depreciacion_acumulada, 0) >= {baseDep} - 0.01");
                break;
        }

        var where = " WHERE 1=1 " + filtroSql + " AND " + string.Join(" AND ", condiciones);
        return (where, parametros);
    }

    public async Task<ResultadoPaginado<BienDepreciacionDTO>> ObtenerResumenBienesPaginadoAsync(
        int pagina, int tamano, string? filtroTexto, string? filtroEstado)
    {
        if (pagina < 1) pagina = 1;
        if (tamano < 1) tamano = 25;
        if (tamano > 100000) tamano = 100000;

        var (where, parametros) = ConstruirWhereListado(filtroTexto, filtroEstado);
        parametros.Add("Tamano", tamano);
        parametros.Add("Offset", (pagina - 1) * tamano);

        var sqlCount = $@"
            SELECT COUNT(*)
            FROM bienes b
            JOIN catalogo_cgn v ON v.id = b.vida_util_id
            {where};";

        var sqlData = $@"
            SELECT
                b.id                            AS BienId,
                b.codigo                        AS Codigo,
                b.nombre                        AS Nombre,
                c.nombre                        AS CategoriaNombre,
                b.fecha_adquisicion::timestamp  AS FechaAdquisicion,
                b.fecha_servicio::timestamp     AS FechaServicio,
                v.vida_util_meses               AS VidaUtilMeses,
                COALESCE(b.valor_adquisicion, 0)::numeric AS ValorInicial,
                {ResidualExpr}::numeric         AS ValorResidual,
                COALESCE(b.depreciacion_acumulada, 0)::numeric AS DepreciacionAcumulada,
                COALESCE(b.valor_neto,
                         COALESCE(b.valor_adquisicion, 0) - COALESCE(b.depreciacion_acumulada, 0))::numeric AS ValorNeto
            FROM bienes b
            JOIN catalogo_cgn v      ON v.id = b.vida_util_id
            LEFT JOIN categorias c   ON c.id = b.categoria_id
            {where}
            ORDER BY b.nombre
            LIMIT @Tamano OFFSET @Offset;";

        using var cn = new NpgsqlConnection(_cs);

        var total = await cn.ExecuteScalarAsync<int>(sqlCount, parametros);
        var items = (await cn.QueryAsync<BienDepreciacionDTO>(sqlData, parametros)).ToList();

        var hoy = DateTime.Today;
        foreach (var b in items)
        {
            var baseDep = Math.Max(0m, b.ValorInicial - b.ValorResidual);

            b.DepreciacionMensual = b.VidaUtilMeses is > 0
                ? Math.Round(baseDep / b.VidaUtilMeses.Value, 2)
                : 0m;

            var inicio = b.FechaServicio ?? b.FechaAdquisicion;
            b.MesesTranscurridos = inicio.HasValue
                ? Math.Max(0, ((hoy.Year - inicio.Value.Year) * 12)
                              + (hoy.Month - inicio.Value.Month) + 1)
                : 0;

            if (b.VidaUtilMeses is > 0 && b.MesesTranscurridos > b.VidaUtilMeses.Value)
                b.MesesTranscurridos = b.VidaUtilMeses.Value;

            b.PorcentajeDepreciado = baseDep > 0
                ? Math.Min(100m, Math.Round(b.DepreciacionAcumulada / baseDep * 100m, 2))
                : 0m;

            b.CompletamenteDepreciado = baseDep > 0 && b.DepreciacionAcumulada >= baseDep - 0.01m;
        }

        return new ResultadoPaginado<BienDepreciacionDTO>
        {
            Items = items,
            TotalRegistros = total,
            PaginaActual = pagina,
            TamanoPagina = tamano
        };
    }

    public async Task<TotalesDepreciacionDTO> ObtenerTotalesAsync(string? filtroTexto, string? filtroEstado)
    {
        var (where, parametros) = ConstruirWhereListado(filtroTexto, filtroEstado);

        var sql = $@"
            SELECT COALESCE(SUM(b.valor_adquisicion), 0)::numeric              AS ValorHistorico,
                   COALESCE(SUM(b.depreciacion_acumulada), 0)::numeric         AS DepreciacionAcumulada,
                   COALESCE(SUM(COALESCE(b.valor_neto,
                        COALESCE(b.valor_adquisicion, 0) - COALESCE(b.depreciacion_acumulada, 0))), 0)::numeric AS ValorNeto
            FROM bienes b
            JOIN catalogo_cgn v ON v.id = b.vida_util_id
            {where};";

        using var cn = new NpgsqlConnection(_cs);
        return await cn.QuerySingleAsync<TotalesDepreciacionDTO>(sql, parametros);
    }

    // ═══════════════════════════════════════════════════════════
    // DIAGNÓSTICO — bienes que NO entran al cálculo
    // ═══════════════════════════════════════════════════════════
    public async Task<DiagnosticoDepreciacionDTO> ObtenerDiagnosticoAsync()
    {
        var (filtroSql, parametros) = ConstruirFiltros("b");

        var sql = $@"
            SELECT COUNT(*)::int AS TotalDevolutivos,
                   COUNT(*) FILTER (WHERE b.vida_util_id IS NULL)::int AS SinClasificar,
                   COUNT(*) FILTER (WHERE v.id IS NOT NULL AND v.depreciable = FALSE)::int AS ClaseNoDepreciable,
                   COUNT(*) FILTER (WHERE v.depreciable = TRUE AND COALESCE(v.vida_util_meses, 0) <= 0)::int AS SinVidaUtil,
                   COUNT(*) FILTER (WHERE COALESCE(b.valor_adquisicion, 0) <= 0)::int AS SinValor,
                   COUNT(*) FILTER (WHERE {FechaInicioExpr} IS NULL)::int AS SinFecha,
                   COUNT(*) FILTER (WHERE v.id IS NOT NULL AND v.imputable = FALSE)::int AS ClaseNoImputable,
                   COUNT(*) FILTER (WHERE v.id IS NULL
                                       OR v.imputable = FALSE
                                       OR (v.depreciable = TRUE AND COALESCE(v.vida_util_meses, 0) <= 0)
                                       OR COALESCE(b.valor_adquisicion, 0) <= 0
                                       OR {FechaInicioExpr} IS NULL)::int AS TotalConProblemas
            FROM bienes b
            LEFT JOIN catalogo_cgn v ON v.id = b.vida_util_id
            WHERE {CondBase} {filtroSql};";

        using var cn = new NpgsqlConnection(_cs);
        return await cn.QuerySingleAsync<DiagnosticoDepreciacionDTO>(sql, parametros);
    }

    // ═══════════════════════════════════════════════════════════
    // HISTÓRICO
    // ═══════════════════════════════════════════════════════════
    public async Task<IEnumerable<DepreciacionDTO>> ObtenerHistoricoAsync(int bienId)
    {
        const string sql = @"
            SELECT id, bien_id AS BienId, periodo_anio AS PeriodoAnio,
                   periodo_mes AS PeriodoMes, valor_inicial AS ValorInicial,
                   valor_residual AS ValorResidual,
                   depreciacion_mes AS DepreciacionMes,
                   depreciacion_acumulada AS DepreciacionAcumulada,
                   valor_neto AS ValorNeto
            FROM depreciacion
            WHERE bien_id = @BienId
            ORDER BY periodo_anio DESC, periodo_mes DESC;";

        using var cn = new NpgsqlConnection(_cs);
        return await cn.QueryAsync<DepreciacionDTO>(sql, new { BienId = bienId });
    }
}