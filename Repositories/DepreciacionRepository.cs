using Almacen.DTOs;
using Almacen.Helpers;
using Almacen.Interfaces;
using Almacen.Services;
using Dapper;
using Npgsql;
using System.Data;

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

    // 🚀 CÁLCULO MASIVO EN 1 SEGUNDO (Actualiza todo en un solo viaje)
    public async Task<int> EjecutarCalculoMasivoAsync()
    {
        var (filtroSql, parametros) = ConstruirFiltros("b");

        var sql = $@"
            UPDATE bienes b
            SET 
                depreciacion_acumulada = GREATEST(0, 
                    ((b.valor_adquisicion - (b.valor_adquisicion * (COALESCE(v.valor_residual_pct, 0) / 100))) / v.vida_util_meses) 
                    * (EXTRACT(YEAR FROM AGE(CURRENT_DATE, b.fecha_adquisicion)) * 12 + EXTRACT(MONTH FROM AGE(CURRENT_DATE, b.fecha_adquisicion)))
                ),
                valor_neto = GREATEST(0, b.valor_adquisicion - 
                    ((b.valor_adquisicion - (b.valor_adquisicion * (COALESCE(v.valor_residual_pct, 0) / 100))) / v.vida_util_meses) 
                    * (EXTRACT(YEAR FROM AGE(CURRENT_DATE, b.fecha_adquisicion)) * 12 + EXTRACT(MONTH FROM AGE(CURRENT_DATE, b.fecha_adquisicion)))
                ),
                fecha_ultimo_calculo = NOW(),
                updated_at = NOW()
            FROM catalogo_cgn v
            WHERE b.vida_util_id = v.id 
              AND b.tipo_bien = 'devolutivo'
              AND b.activo = true
              AND b.fecha_adquisicion IS NOT NULL
              AND v.vida_util_meses > 0
              {filtroSql};";

        using var cn = new NpgsqlConnection(_cs);
        return await cn.ExecuteAsync(sql, parametros);
    }

    // 🚀 PAGINACIÓN REAL EN SQL (Trae solo 25 registros de la base de datos)
    public async Task<ResultadoPaginado<BienDepreciacionDTO>> ObtenerResumenBienesPaginadoAsync(int pagina, int tamano, string? filtroTexto, string? filtroEstado)
    {
        if (pagina < 1) pagina = 1;
        if (tamano < 1) tamano = 25;

        var (filtroSql, parametros) = ConstruirFiltros("b");

        var condiciones = new List<string> {
            "b.activo = TRUE",
            "b.tipo_bien = 'devolutivo'",
            "b.fecha_adquisicion IS NOT NULL"
        };

        if (!string.IsNullOrWhiteSpace(filtroTexto))
        {
            condiciones.Add("(b.codigo ILIKE @Buscar OR b.nombre ILIKE @Buscar)");
            parametros.Add("Buscar", $"%{filtroTexto}%");
        }

        if (!string.IsNullOrWhiteSpace(filtroEstado))
        {
            if (filtroEstado == "activos") condiciones.Add("b.depreciacion_acumulada = 0");
            else if (filtroEstado == "parcial") condiciones.Add("b.depreciacion_acumulada > 0 AND b.valor_neto > 0");
            else if (filtroEstado == "completos") condiciones.Add("b.valor_neto = 0");
        }

        var whereExtra = " AND " + string.Join(" AND ", condiciones);

        parametros.Add("Tamano", tamano);
        parametros.Add("Offset", (pagina - 1) * tamano);

        var sqlCount = $"SELECT COUNT(*) FROM bienes b WHERE 1=1 {filtroSql} {whereExtra};";

        var sqlData = $@"
            SELECT
                b.id                       AS BienId,
                b.codigo,
                b.nombre,
                c.nombre                   AS CategoriaNombre,
                v.codigo_cgn               AS CodigoCgn,
                b.fecha_adquisicion::timestamp AS FechaAdquisicion,
                COALESCE(v.vida_util_meses, 60) AS VidaUtilMeses,
                b.valor_adquisicion        AS ValorInicial,
                b.valor_residual           AS ValorResidual,
                b.depreciacion_acumulada   AS DepreciacionAcumulada,
                b.valor_neto               AS ValorNeto
            FROM bienes b
            LEFT JOIN categorias c ON c.id = b.categoria_id
            LEFT JOIN catalogo_cgn v ON v.id = b.vida_util_id
            WHERE 1=1 {filtroSql} {whereExtra}
            ORDER BY b.nombre 
            LIMIT @Tamano OFFSET @Offset;";

        using var cn = new NpgsqlConnection(_cs);

        var total = await cn.ExecuteScalarAsync<int>(sqlCount, parametros);
        var items = (await cn.QueryAsync<BienDepreciacionDTO>(sqlData, parametros)).ToList();

        // Calculamos los campos visuales SOLO para los 25 registros de esta página
        var hoy = DateTime.Today;
        foreach (var b in items)
        {
            var meses = b.VidaUtilMeses ?? 60;
            b.DepreciacionMensual = meses > 0 ? Math.Round((b.ValorInicial - b.ValorResidual) / meses, 2) : 0;
            b.MesesTranscurridos = b.FechaAdquisicion.HasValue ? ((hoy.Year - b.FechaAdquisicion.Value.Year) * 12) + (hoy.Month - b.FechaAdquisicion.Value.Month) + 1 : 0;

            var valorADepreciar = b.ValorInicial - b.ValorResidual;
            b.PorcentajeDepreciado = valorADepreciar > 0 ? Math.Round(b.DepreciacionAcumulada / valorADepreciar * 100, 2) : 0;
            b.CompletamenteDepreciado = b.DepreciacionAcumulada >= valorADepreciar;
        }

        return new ResultadoPaginado<BienDepreciacionDTO>
        {
            Items = items,
            TotalRegistros = total,
            PaginaActual = pagina,
            TamanoPagina = tamano
        };
    }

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
            SELECT COUNT(*) FROM bienes b
            WHERE b.activo = TRUE
              AND b.tipo_bien = 'devolutivo'
              AND b.fecha_adquisicion IS NOT NULL
              {filtroSql};";

        using var cn = new NpgsqlConnection(_cs);
        return await cn.ExecuteScalarAsync<int>(sql, parametros);
    }
}