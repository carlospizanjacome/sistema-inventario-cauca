using Almacen.DTOs;
using Almacen.Helpers;
using Almacen.Interfaces;
using Almacen.Services;
using Dapper;
using Npgsql;

namespace Almacen.Repositories;

public class UbicacionRepository : IUbicacionRepository
{
    private readonly string _cs;
    private readonly UsuarioSesionService _sesion;

    public UbicacionRepository(IConfiguration cfg, UsuarioSesionService sesion)
    {
        _cs = cfg.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("Falta DefaultConnection.");
        _sesion = sesion;
    }

    private const string BaseSelect = @"
        SELECT u.id, u.dependencia_id AS DependenciaId, u.nombre, u.tipo, u.capacidad,
               u.activo, u.created_at AS CreatedAt,
               u.responsable_id AS ResponsableId,
               u.latitud, u.longitud,
               s.nombre AS DependenciaNombre,
               i.nombre AS InstitucionNombre
        FROM ubicaciones u
        LEFT JOIN dependencias s  ON s.id = u.dependencia_id
        LEFT JOIN instituciones i ON i.id = s.institucion_id";

    private bool DebeFiltrarPorDependencia() => !_sesion.VeTodasLasDependencias;

    private (string Sql, DynamicParameters Parametros) ConstruirFiltros()
    {
        var condiciones = new List<string>();
        var parametros = new DynamicParameters();

        if (!_sesion.EsSuperAdmin && _sesion.InstitucionId > 0)
        {
            condiciones.Add("s.institucion_id = @InstitucionId");
            parametros.Add("InstitucionId", _sesion.InstitucionId);
        }

        if (DebeFiltrarPorDependencia())
        {
            condiciones.Add("u.dependencia_id = @DependenciaId");
            parametros.Add("DependenciaId", _sesion.DependenciaId!.Value);
        }

        var sql = condiciones.Count > 0
            ? " AND " + string.Join(" AND ", condiciones)
            : string.Empty;

        return (sql, parametros);
    }

    private async Task ValidarDependenciaAsync(int dependenciaId)
    {
        if (dependenciaId <= 0)
        {
            throw new InvalidOperationException(
                "La dependencia es obligatoria. Seleccione una.");
        }

        if (!DebeFiltrarPorDependencia()) return;

        const string sql = @"
            SELECT COUNT(*) FROM dependencias
            WHERE id = @Id AND id = @DependenciaId;";

        using var cn = new NpgsqlConnection(_cs);
        var existe = await cn.ExecuteScalarAsync<int>(sql, new
        {
            Id = dependenciaId,
            DependenciaId = _sesion.DependenciaId!.Value
        });

        if (existe == 0)
        {
            throw new InvalidOperationException(
                "La dependencia seleccionada no pertenece a su usuario.");
        }
    }

    public async Task<IEnumerable<UbicacionDTO>> ObtenerTodasAsync()
    {
        var (filtro, parametros) = ConstruirFiltros();
        var sql = $"{BaseSelect} WHERE 1=1 {filtro} ORDER BY i.nombre, s.nombre, u.nombre;";

        using var cn = new NpgsqlConnection(_cs);
        return await cn.QueryAsync<UbicacionDTO>(sql, parametros);
    }

    public async Task<ResultadoPaginado<UbicacionDTO>> ObtenerPaginadoAsync(
        int pagina = 1,
        int tamano = 25,
        string? filtroTexto = null,
        int? dependenciaId = null,
        string? tipo = null)
    {
        if (pagina < 1) pagina = 1;
        if (tamano < 1) tamano = 25;
        if (tamano > 200) tamano = 200;

        var (filtroBase, parametros) = ConstruirFiltros();
        var condiciones = new List<string>();

        if (!string.IsNullOrWhiteSpace(filtroTexto))
        {
            condiciones.Add("u.nombre ILIKE @Buscar");
            parametros.Add("Buscar", $"%{filtroTexto}%");
        }

        if (dependenciaId.HasValue && dependenciaId.Value > 0)
        {
            condiciones.Add("u.dependencia_id = @DependenciaFiltroId");
            parametros.Add("DependenciaFiltroId", dependenciaId.Value);
        }

        if (!string.IsNullOrWhiteSpace(tipo))
        {
            condiciones.Add("u.tipo = @Tipo");
            parametros.Add("Tipo", tipo);
        }

        var whereExtra = condiciones.Count > 0
            ? " AND " + string.Join(" AND ", condiciones)
            : string.Empty;

        parametros.Add("Tamano", tamano);
        parametros.Add("Offset", (pagina - 1) * tamano);

        var sqlCount = $@"
            SELECT COUNT(*)
            FROM ubicaciones u
            LEFT JOIN dependencias s  ON s.id = u.dependencia_id
            LEFT JOIN instituciones i ON i.id = s.institucion_id
            WHERE 1=1 {filtroBase} {whereExtra};";

        var sqlData = $@"
            {BaseSelect}
            WHERE 1=1 {filtroBase} {whereExtra}
            ORDER BY i.nombre, s.nombre, u.nombre
            LIMIT @Tamano OFFSET @Offset;";

        using var cn = new NpgsqlConnection(_cs);

        var total = await cn.ExecuteScalarAsync<int>(sqlCount, parametros);
        var items = (await cn.QueryAsync<UbicacionDTO>(sqlData, parametros)).ToList();

        return new ResultadoPaginado<UbicacionDTO>
        {
            Items = items,
            TotalRegistros = total,
            PaginaActual = pagina,
            TamanoPagina = tamano
        };
    }

    public async Task<IEnumerable<UbicacionDTO>> ObtenerPorDependenciaAsync(int dependenciaId)
    {
        var (filtro, parametros) = ConstruirFiltros();
        parametros.Add("DependenciaParam", dependenciaId);

        var sql = $"{BaseSelect} WHERE u.dependencia_id = @DependenciaParam {filtro} ORDER BY u.nombre;";

        using var cn = new NpgsqlConnection(_cs);
        return await cn.QueryAsync<UbicacionDTO>(sql, parametros);
    }

    public async Task<UbicacionDTO?> ObtenerPorIdAsync(int id)
    {
        var (filtro, parametros) = ConstruirFiltros();
        parametros.Add("Id", id);

        var sql = $"{BaseSelect} WHERE u.id = @Id {filtro};";

        using var cn = new NpgsqlConnection(_cs);
        return await cn.QueryFirstOrDefaultAsync<UbicacionDTO>(sql, parametros);
    }

    public async Task<int> CrearAsync(UbicacionDTO dto)
    {
        await ValidarDependenciaAsync(dto.DependenciaId);

        const string sql = @"
            INSERT INTO ubicaciones
                (dependencia_id, nombre, tipo, capacidad, activo, responsable_id, latitud, longitud)
            VALUES
                (@DependenciaId, @Nombre, @Tipo, @Capacidad, @Activo, @ResponsableId, @Latitud, @Longitud)
            RETURNING id;";

        using var cn = new NpgsqlConnection(_cs);
        return await cn.ExecuteScalarAsync<int>(sql, dto);
    }

    public async Task<bool> ActualizarAsync(UbicacionDTO dto)
    {
        await ValidarDependenciaAsync(dto.DependenciaId);

        const string sql = @"
            UPDATE ubicaciones
            SET dependencia_id = @DependenciaId, nombre = @Nombre, tipo = @Tipo,
                capacidad = @Capacidad, activo = @Activo, responsable_id = @ResponsableId,
                latitud = @Latitud, longitud = @Longitud
            WHERE id = @Id;";

        using var cn = new NpgsqlConnection(_cs);
        return await cn.ExecuteAsync(sql, dto) > 0;
    }

    public async Task<bool> EliminarAsync(int id)
    {
        using var cn = new NpgsqlConnection(_cs);
        return await cn.ExecuteAsync("DELETE FROM ubicaciones WHERE id = @Id;",
            new { Id = id }) > 0;
    }

    public async Task<bool> TieneBienesAsync(int ubicacionId)
    {
        using var cn = new NpgsqlConnection(_cs);
        var n = await cn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM bienes WHERE ubicacion_id = @Id;", new { Id = ubicacionId });
        return n > 0;
    }
}
