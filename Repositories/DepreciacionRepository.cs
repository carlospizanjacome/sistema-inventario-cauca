using Almacen.DTOs;
using Almacen.Helpers;
using Almacen.Interfaces;
using Almacen.Services;
using Dapper;
using Npgsql;

namespace Almacen.Repositories;

public class DepreciacionRepository : IDepreciacionRepository
{
    private readonly string _cs;
    private readonly UsuarioSesionService _sesion;

    public DepreciacionRepository(IConfiguration cfg, UsuarioSesionService sesion)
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

    // Condición base tolerante (mayúsculas y nulos)
    private const string CondBase =
        " COALESCE(b.activo, TRUE) = TRUE " +
        " AND LOWER(TRIM(COALESCE(b.tipo_bien, ''))) = 'devolutivo' ";

    // ═══════════════════════════════════════════════════════════
    // CÁLCULO MASIVO — todo en un solo viaje a Neon
    // ═══════════════════════════════════════════════════════════
    public async Task<int> EjecutarCalculoMasivoAsync()
    {
        var (filtroSql, parametros) = ConstruirFiltros("b");

        var sql = $@"
WITH base_calc AS (
    SELECT b.id::int                                   AS bien_id,
           b.valor_adquisicion::numeric                AS costo,
           (CASE WHEN COALESCE(b.valor_residual, 0) > 0
                 THEN b.valor_residual
                 ELSE b.valor_adquisicion * COALESCE(v.valor_residual_pct, 0) / 100.0
            END)::numeric                              AS residual,
           v.vida_util_meses::int                      AS vida,
           date_trunc('month', b.fecha_adquisicion)::date AS mes_inicio
    FROM bienes b
    JOIN catalogo_cgn v ON v.id = b.vida_util_id
    WHERE {CondBase}
      AND COALESCE(b.valor_adquisicion, 0) > 0
      AND b.fecha_adquisicion IS NOT NULL
      AND v.vida_util_meses > 0
      {filtroSql}
),
meses AS (
    SELECT c.bien_id, c.costo, c.residual, c.vida,
           g.mes::date AS periodo,
           ROW_NUMBER() OVER (PARTITION BY c.bien_id ORDER BY g.mes) AS n_mes
    FROM base_calc c
    CROSS JOIN LATERAL generate_series(
        c.mes_inicio::timestamp,
        LEAST(
            date_trunc('month', CURRENT_DATE)::timestamp,
            (c.mes_inicio + ((c.vida - 1) || ' months')::interval)::timestamp
        ),
        interval '1 month') AS g(mes)
),
cuotas AS (
    SELECT m.bien_id, m.costo, m.residual, m.periodo,
           ROUND(GREATEST(m.costo - m.residual, 0) / m.vida, 2) AS cuota,
           ROUND(LEAST(GREATEST(m.costo - m.residual, 0),
                 (GREATEST(m.costo - m.residual, 0) / m.vida) * m.n_mes), 2)      AS acumulada,
           ROUND(LEAST(GREATEST(m.costo - m.residual, 0),
                 (GREATEST(m.costo - m.residual, 0) / m.vida) * (m.n_mes - 1)), 2) AS acumulada_ant
    FROM meses m
),
guardado AS (
    INSERT INTO depreciacion
        (bien_id, periodo_anio, periodo_mes, valor_inicial, valor_residual,
         depreciacion_mes, depreciacion_acumulada, valor_neto)
    SELECT c.bien_id,
           EXTRACT(YEAR  FROM c.periodo)::int,
           EXTRACT(MONTH FROM c.periodo)::int,
           c.costo,
           c.residual,
           (c.acumulada - c.acumulada_ant),
           c.acumulada,
           (c.costo - c.acumulada)
    FROM cuotas c
    ON CONFLICT (bien_id, periodo_anio, periodo_mes) DO UPDATE
        SET valor_inicial          = EXCLUDED.valor_inicial,
            valor_residual         = EXCLUDED.valor_residual,
            depreciacion_mes       = EXCLUDED.depreciacion_mes,
            depreciacion_acumulada = EXCLUDED.depreciacion_acumulada,
            valor_neto             = EXCLUDED.valor_neto
    RETURNING bien_id, periodo_anio, periodo_mes, depreciacion_acumulada, valor_neto
),
ultimo AS (
    SELECT DISTINCT ON (bien_id)
           bien_id, depreciacion_acumulada, valor_neto
    FROM guardado
    ORDER BY bien_id, periodo_anio DESC, periodo_mes DESC
)
UPDATE bienes b
SET depreciacion_acumulada = u.depreciacion_acumulada,
    valor_neto             = u.valor_neto,
    fecha_ultimo_calculo   = NOW(),
    updated_at             = NOW()
FROM ultimo u
WHERE b.id = u.bien_id;";

        var sqlCount = $@"
SELECT COUNT(*)
FROM bienes b
JOIN catalogo_cgn v ON v.id = b.vida_util_id
WHERE {CondBase}
  AND COALESCE(b.valor_adquisicion, 0) > 0
  AND b.fecha_adquisicion IS NOT NULL
  AND v.vida_util_meses > 0
  {filtroSql};";

        using var cn = new NpgsqlConnection(_cs);
        await cn.OpenAsync();
        using var tx = await cn.BeginTransactionAsync();

        await cn.ExecuteAsync(sql, parametros, tx);
        var total = await cn.ExecuteScalarAsync<int>(sqlCount, parametros, tx);

        await tx.CommitAsync();
        return total;
    }

    // ═══════════════════════════════════════════════════════════
    // LISTADO — solo bienes realmente depreciables
    // ═══════════════════════════════════════════════════════════
    public async Task<ResultadoPaginado<BienDepreciacionDTO>> ObtenerResumenBienesPaginadoAsync(
        int pagina, int tamano, string? filtroTexto, string? filtroEstado)
    {
        if (pagina < 1) pagina = 1;
        if (tamano < 1) tamano = 25;
        if (tamano > 100000) tamano = 100000;

        var (filtroSql, parametros) = ConstruirFiltros("b");

        var condiciones = new List<string> { "1=1" };
        condiciones.Add(CondBase);
        condiciones.Add("COALESCE(b.valor_adquisicion, 0) > 0");
        condiciones.Add("b.fecha_adquisicion IS NOT NULL");
        condiciones.Add("b.vida_util_id IS NOT NULL");

        if (!string.IsNullOrWhiteSpace(filtroTexto))
        {
            condiciones.Add("(b.codigo ILIKE @Buscar OR b.nombre ILIKE @Buscar)");
            parametros.Add("Buscar", $"%{filtroTexto.Trim()}%");
        }

        if (!string.IsNullOrWhiteSpace(filtroEstado))
        {
            if (filtroEstado == "activos")
                condiciones.Add("COALESCE(b.depreciacion_acumulada, 0) = 0");
            else if (filtroEstado == "parcial")
                condiciones.Add(@"COALESCE(b.depreciacion_acumulada, 0) > 0
                                  AND COALESCE(b.valor_neto, b.valor_adquisicion)
                                      > COALESCE(b.valor_residual, 0) + 0.01");
            else if (filtroEstado == "completos")
                condiciones.Add(@"COALESCE(b.valor_neto, b.valor_adquisicion)
                                  <= COALESCE(b.valor_residual, 0) + 0.01");
        }

        var whereExtra = " AND " + string.Join(" AND ", condiciones);

        parametros.Add("Tamano", tamano);
        parametros.Add("Offset", (pagina - 1) * tamano);

        var sqlCount = $"SELECT COUNT(*) FROM bienes b WHERE 1=1 {filtroSql} {whereExtra};";

        var sqlData = $@"
            SELECT
                b.id                            AS BienId,
                b.codigo                        AS Codigo,
                b.nombre                        AS Nombre,
                c.nombre                        AS CategoriaNombre,
                b.fecha_adquisicion::timestamp  AS FechaAdquisicion,
                v.vida_util_meses               AS VidaUtilMeses,
                COALESCE(b.valor_adquisicion, 0)::numeric AS ValorInicial,
                (CASE WHEN COALESCE(b.valor_residual, 0) > 0
                      THEN b.valor_residual
                      ELSE COALESCE(b.valor_adquisicion, 0) * COALESCE(v.valor_residual_pct, 0) / 100
                 END)::numeric                  AS ValorResidual,
                COALESCE(b.depreciacion_acumulada, 0)::numeric AS DepreciacionAcumulada,
                COALESCE(b.valor_neto,
                         COALESCE(b.valor_adquisicion, 0) - COALESCE(b.depreciacion_acumulada, 0))::numeric AS ValorNeto
            FROM bienes b
            LEFT JOIN categorias   c ON c.id = b.categoria_id
            LEFT JOIN catalogo_cgn v ON v.id = b.vida_util_id
            WHERE 1=1 {filtroSql} {whereExtra}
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

            b.MesesTranscurridos = b.FechaAdquisicion.HasValue
                ? Math.Max(0, ((hoy.Year - b.FechaAdquisicion.Value.Year) * 12)
                              + (hoy.Month - b.FechaAdquisicion.Value.Month) + 1)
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

    public async Task<DepreciacionDTO?> ObtenerUltimoPeriodoAsync(int bienId)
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
            ORDER BY periodo_anio DESC, periodo_mes DESC
            LIMIT 1;";

        using var cn = new NpgsqlConnection(_cs);
        return await cn.QueryFirstOrDefaultAsync<DepreciacionDTO>(sql, new { BienId = bienId });
    }

    public async Task GuardarDepreciacionAsync(int bienId, IEnumerable<DepreciacionDTO> registros)
    {
        const string sql = @"
            INSERT INTO depreciacion
                (bien_id, periodo_anio, periodo_mes, valor_inicial, valor_residual,
                 depreciacion_mes, depreciacion_acumulada, valor_neto)
            VALUES
                (@BienId, @PeriodoAnio, @PeriodoMes, @ValorInicial, @ValorResidual,
                 @DepreciacionMes, @DepreciacionAcumulada, @ValorNeto)
            ON CONFLICT (bien_id, periodo_anio, periodo_mes) DO NOTHING;";

        using var cn = new NpgsqlConnection(_cs);
        await cn.ExecuteAsync(sql, registros);
    }

    public async Task ActualizarCamposBienAsync(int bienId, decimal depreciacionAcumulada, decimal valorNeto)
    {
        const string sql = @"
            UPDATE bienes
            SET depreciacion_acumulada = @Dep,
                valor_neto = @ValorNeto,
                fecha_ultimo_calculo = NOW(),
                updated_at = NOW()
            WHERE id = @Id;";

        using var cn = new NpgsqlConnection(_cs);
        await cn.ExecuteAsync(sql, new
        {
            Id = bienId,
            Dep = depreciacionAcumulada,
            ValorNeto = valorNeto
        });
    }

    public async Task<int> ContarBienesDepreciablesAsync()
    {
        var (filtroSql, parametros) = ConstruirFiltros("b");

        var sql = $@"
            SELECT COUNT(*)
            FROM bienes b
            WHERE {CondBase}
              AND COALESCE(b.valor_adquisicion, 0) > 0
              AND b.fecha_adquisicion IS NOT NULL
              AND b.vida_util_id IS NOT NULL
              {filtroSql};";

        using var cn = new NpgsqlConnection(_cs);
        return await cn.ExecuteScalarAsync<int>(sql, parametros);
    }
}
