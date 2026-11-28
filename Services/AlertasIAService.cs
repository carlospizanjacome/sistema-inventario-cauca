using Dapper;
using Almacen.DTOs;
using Almacen.Helpers;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Npgsql;
using System.Collections.Generic;
using System.Linq;

namespace Almacen.Services;

public class AlertasIAService
{
    private readonly string _connectionString;
    private readonly ILogger<AlertasIAService> _logger;
    private readonly UsuarioSesionService _sesion;

    public AlertasIAService(
        IConfiguration configuration,
        ILogger<AlertasIAService> logger,
        UsuarioSesionService sesion)
    {
        _connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("Cadena de conexión 'DefaultConnection' no configurada.");
        _logger = logger;
        _sesion = sesion;
    }

    private async Task<NpgsqlConnection> CrearConexionAsync()
    {
        var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        return connection;
    }

    private (string Sql, DynamicParameters Parametros) GenerarFiltro(int? DependenciaIdFiltro)
    {
        var sql = "";
        var p = new DynamicParameters();
        p.Add("InstitucionId", _sesion.InstitucionId);

        if (DependenciaIdFiltro.HasValue && DependenciaIdFiltro > 0)
        {
            sql = " AND dependencia_id = @SedeFiltro";
            p.Add("SedeFiltro", DependenciaIdFiltro.Value);
        }
        else if (!_sesion.VeTodasLasDependencias && _sesion.DependenciaId.HasValue)
        {
            sql = " AND dependencia_id = @SedeFiltro";
            p.Add("SedeFiltro", _sesion.DependenciaId.Value);
        }

        return (sql, p);
    }

    // ====================================================================
    // NUEVO MÉTODO: RESUMEN GLOBAL (Para los contadores de arriba)
    // ====================================================================
    public async Task<ResumenAlertasDTO> ObtenerResumenAsync(int? DependenciaIdFiltro = null)
    {
        var (filtro, parametros) = GenerarFiltro(DependenciaIdFiltro);
        var sql = $@"
            SELECT 
                (SELECT COUNT(*) FROM v_alertas_stock WHERE institucion_id = @InstitucionId {filtro}) as TotalStock,
                (SELECT COUNT(*) FROM v_alertas_prestamos WHERE institucion_id = @InstitucionId {filtro}) as TotalPrestamos,
                (SELECT COUNT(*) FROM v_alertas_sin_responsable WHERE institucion_id = @InstitucionId {filtro}) as TotalSinResponsable,
                (SELECT COUNT(*) FROM v_alertas_sin_ubicacion WHERE institucion_id = @InstitucionId {filtro}) as TotalSinUbicacion,
                (SELECT COUNT(*) FROM v_alertas_stock WHERE institucion_id = @InstitucionId {filtro} AND severidad = 'CRITICO') + 
                (SELECT COUNT(*) FROM v_alertas_prestamos WHERE institucion_id = @InstitucionId {filtro} AND severidad = 'CRITICO') as Criticas,
                (SELECT COUNT(*) FROM v_alertas_stock WHERE institucion_id = @InstitucionId {filtro} AND severidad = 'ALTO') + 
                (SELECT COUNT(*) FROM v_alertas_prestamos WHERE institucion_id = @InstitucionId {filtro} AND severidad = 'ALTO') as Altas,
                (SELECT COUNT(*) FROM v_alertas_stock WHERE institucion_id = @InstitucionId {filtro} AND severidad = 'MEDIO') + 
                (SELECT COUNT(*) FROM v_alertas_prestamos WHERE institucion_id = @InstitucionId {filtro} AND severidad = 'MEDIO') as Medias
        ";

        await using var db = await CrearConexionAsync();
        return await db.QuerySingleAsync<ResumenAlertasDTO>(sql, parametros);
    }

    // ====================================================================
    // MÉTODOS MODIFICADOS CON PAGINACIÓN
    // ====================================================================
    public async Task<ResultadoPaginado<AlertaStockDTO>> ObtenerAlertasStockAsync(int pagina, int tamano, int? DependenciaIdFiltro = null)
    {
        if (pagina < 1) pagina = 1;
        if (tamano < 1) tamano = 25;

        var (filtro, parametros) = GenerarFiltro(DependenciaIdFiltro);

        var sqlCount = $"SELECT COUNT(*) FROM v_alertas_stock WHERE institucion_id = @InstitucionId {filtro}";

        var sqlData = $@"
            SELECT 
                bien_id AS BienId,
                codigo AS Codigo,
                nombre AS Nombre,
                stock_actual AS StockActual,
                stock_minimo AS StockMinimo,
                faltante AS Faltante,
                cpp_actual AS Cpp,
                severidad AS Severidad
            FROM v_alertas_stock
            WHERE institucion_id = @InstitucionId {filtro}
            ORDER BY 
                CASE severidad WHEN 'CRITICO' THEN 1 WHEN 'ALTO' THEN 2 ELSE 3 END,
                faltante DESC
            LIMIT @Tamano OFFSET @Offset";

        parametros.Add("Tamano", tamano);
        parametros.Add("Offset", (pagina - 1) * tamano);

        await using var db = await CrearConexionAsync();
        var total = await db.ExecuteScalarAsync<int>(sqlCount, parametros);
        var items = (await db.QueryAsync<AlertaStockDTO>(sqlData, parametros)).ToList();

        return new ResultadoPaginado<AlertaStockDTO> { Items = items, TotalRegistros = total, PaginaActual = pagina, TamanoPagina = tamano };
    }

    public async Task<ResultadoPaginado<AlertaPrestamoDTO>> ObtenerAlertasPrestamosAsync(int pagina, int tamano, int? DependenciaIdFiltro = null)
    {
        if (pagina < 1) pagina = 1;
        if (tamano < 1) tamano = 25;

        var (filtro, parametros) = GenerarFiltro(DependenciaIdFiltro);

        var sqlCount = $"SELECT COUNT(*) FROM v_alertas_prestamos WHERE institucion_id = @InstitucionId {filtro}";

        var sqlData = $@"
            SELECT 
                prestamo_id AS PrestamoId,
                bien_id AS BienId,
                bien_codigo AS BienCodigo,
                bien_nombre AS BienNombre,
                funcionario AS Funcionario,
                fecha_prestamo AS FechaPrestamo,
                fecha_devolucion_prevista AS FechaDevolucionPrevista,
                dias_retraso AS DiasRetraso,
                severidad AS Severidad
            FROM v_alertas_prestamos
            WHERE institucion_id = @InstitucionId {filtro}
            ORDER BY dias_retraso DESC
            LIMIT @Tamano OFFSET @Offset";

        parametros.Add("Tamano", tamano);
        parametros.Add("Offset", (pagina - 1) * tamano);

        await using var db = await CrearConexionAsync();
        var total = await db.ExecuteScalarAsync<int>(sqlCount, parametros);
        var items = (await db.QueryAsync<AlertaPrestamoDTO>(sqlData, parametros)).ToList();

        return new ResultadoPaginado<AlertaPrestamoDTO> { Items = items, TotalRegistros = total, PaginaActual = pagina, TamanoPagina = tamano };
    }

    public async Task<ResultadoPaginado<AlertaSinResponsableDTO>> ObtenerAlertasSinResponsableAsync(int pagina, int tamano, int? DependenciaIdFiltro = null)
    {
        if (pagina < 1) pagina = 1;
        if (tamano < 1) tamano = 25;

        var (filtro, parametros) = GenerarFiltro(DependenciaIdFiltro);

        var sqlCount = $"SELECT COUNT(*) FROM v_alertas_sin_responsable WHERE institucion_id = @InstitucionId {filtro}";

        var sqlData = $@"
            SELECT 
                bien_id AS BienId,
                codigo AS Codigo,
                nombre AS Nombre,
                valor_adquisicion AS ValorAdquisicion,
                categoria AS Categoria,
                aula AS Aula
            FROM v_alertas_sin_responsable
            WHERE institucion_id = @InstitucionId {filtro}
            ORDER BY valor_adquisicion DESC
            LIMIT @Tamano OFFSET @Offset";

        parametros.Add("Tamano", tamano);
        parametros.Add("Offset", (pagina - 1) * tamano);

        await using var db = await CrearConexionAsync();
        var total = await db.ExecuteScalarAsync<int>(sqlCount, parametros);
        var items = (await db.QueryAsync<AlertaSinResponsableDTO>(sqlData, parametros)).ToList();

        return new ResultadoPaginado<AlertaSinResponsableDTO> { Items = items, TotalRegistros = total, PaginaActual = pagina, TamanoPagina = tamano };
    }

    public async Task<ResultadoPaginado<AlertaSinUbicacionDTO>> ObtenerAlertasSinUbicacionAsync(int pagina, int tamano, int? DependenciaIdFiltro = null)
    {
        if (pagina < 1) pagina = 1;
        if (tamano < 1) tamano = 25;

        var (filtro, parametros) = GenerarFiltro(DependenciaIdFiltro);

        var sqlCount = $"SELECT COUNT(*) FROM v_alertas_sin_ubicacion WHERE institucion_id = @InstitucionId {filtro}";

        var sqlData = $@"
            SELECT 
                bien_id AS BienId,
                codigo AS Codigo,
                nombre AS Nombre,
                valor_adquisicion AS ValorAdquisicion,
                categoria AS Categoria,
                responsable AS Responsable
            FROM v_alertas_sin_ubicacion
            WHERE institucion_id = @InstitucionId {filtro}
            ORDER BY valor_adquisicion DESC
            LIMIT @Tamano OFFSET @Offset";

        parametros.Add("Tamano", tamano);
        parametros.Add("Offset", (pagina - 1) * tamano);

        await using var db = await CrearConexionAsync();
        var total = await db.ExecuteScalarAsync<int>(sqlCount, parametros);
        var items = (await db.QueryAsync<AlertaSinUbicacionDTO>(sqlData, parametros)).ToList();

        return new ResultadoPaginado<AlertaSinUbicacionDTO> { Items = items, TotalRegistros = total, PaginaActual = pagina, TamanoPagina = tamano };
    }

    public async Task RefrescarVistasAsync()
    {
        const string sql = @"
            REFRESH MATERIALIZED VIEW v_alertas_stock;
            REFRESH MATERIALIZED VIEW v_alertas_prestamos;
            REFRESH MATERIALIZED VIEW v_alertas_sin_responsable;
            REFRESH MATERIALIZED VIEW v_alertas_sin_ubicacion;";

        await using var db = await CrearConexionAsync();
        await db.ExecuteAsync(sql);
        _logger.LogInformation("Vistas de alertas refrescadas");
    }
}