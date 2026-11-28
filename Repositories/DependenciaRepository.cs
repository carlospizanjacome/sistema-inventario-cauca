using Almacen.DTOs;
using Almacen.Helpers;
using Almacen.Interfaces;
using Almacen.Services;
using Dapper;
using Npgsql;

namespace Almacen.Repositories;

public class DependenciaRepository : IDependenciaRepository
{
    private readonly string _cs;
    private readonly UsuarioSesionService _sesion;

    public DependenciaRepository(IConfiguration cfg, UsuarioSesionService sesion)
    {
        _cs = cfg.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("Falta DefaultConnection.");
        _sesion = sesion;
    }

    // ✅ CORREGIDO: Sin latitud, sin longitud, con tabla dependencias
    private const string BaseSelect = @"
        SELECT s.id, s.institucion_id AS InstitucionId, s.nombre, s.direccion, s.telefono,
               s.tipo, s.activo,
               s.created_at AS CreatedAt,
               i.nombre AS InstitucionNombre
        FROM dependencias s
        LEFT JOIN instituciones i ON i.id = s.institucion_id";

    private bool DebeFiltrarPorDependencia() => !_sesion.VeTodasLasDependencias;

    private (string Sql, DynamicParameters Parametros) ConstruirFiltros(string alias)
    {
        var condiciones = new List<string>();
        var parametros = new DynamicParameters();

        if (!_sesion.EsSuperAdmin && _sesion.InstitucionId > 0)
        {
            condiciones.Add($"{alias}.institucion_id = @InstitucionId");
            parametros.Add("InstitucionId", _sesion.InstitucionId);
        }

        if (DebeFiltrarPorDependencia())
        {
            condiciones.Add($"{alias}.id = @DependenciaId");
            parametros.Add("DependenciaId", _sesion.DependenciaId!.Value);
        }

        var sql = condiciones.Count > 0
            ? " AND " + string.Join(" AND ", condiciones)
            : string.Empty;

        return (sql, parametros);
    }

    public async Task<IEnumerable<DependenciaDTO>> ObtenerTodasAsync()
    {
        var (filtro, parametros) = ConstruirFiltros("s");
        var sql = $"{BaseSelect} WHERE 1=1 {filtro} ORDER BY i.nombre, s.nombre;";

        using var cn = new NpgsqlConnection(_cs);
        return await cn.QueryAsync<DependenciaDTO>(sql, parametros);
    }

    public async Task<DependenciaDTO?> ObtenerPorIdAsync(int id)
    {
        var (filtro, parametros) = ConstruirFiltros("s");
        parametros.Add("Id", id);

        var sql = $"{BaseSelect} WHERE s.id = @Id {filtro};";

        using var cn = new NpgsqlConnection(_cs);
        return await cn.QueryFirstOrDefaultAsync<DependenciaDTO>(sql, parametros);
    }

    // ✅ CORREGIDO: Tabla dependencias, sin lat/long
    public async Task<int> CrearAsync(DependenciaDTO dto)
    {
        if (!_sesion.VeTodasLasDependencias)
        {
            throw new InvalidOperationException("No tiene permisos para crear dependencias.");
        }

        if (!_sesion.EsSuperAdmin)
        {
            dto.InstitucionId = _sesion.InstitucionId;
        }

        const string sql = @"
            INSERT INTO dependencias (institucion_id, nombre, direccion, telefono, tipo, activo)
            VALUES (@InstitucionId, @Nombre, @Direccion, @Telefono, @Tipo, @Activo)
            RETURNING id;";

        using var cn = new NpgsqlConnection(_cs);
        return await cn.ExecuteScalarAsync<int>(sql, dto);
    }

    // ✅ CORREGIDO: Tabla dependencias, sin lat/long
    public async Task<bool> ActualizarAsync(DependenciaDTO dto)
    {
        if (!_sesion.VeTodasLasDependencias)
        {
            throw new InvalidOperationException("No tiene permisos para editar dependencias.");
        }

        if (!_sesion.EsSuperAdmin)
        {
            dto.InstitucionId = _sesion.InstitucionId;
        }

        const string sql = @"
            UPDATE dependencias
            SET institucion_id = @InstitucionId,
                nombre         = @Nombre,
                direccion      = @Direccion,
                telefono       = @Telefono,
                tipo           = @Tipo,
                activo         = @Activo
            WHERE id = @Id
              AND (@EsSuperAdmin = TRUE OR institucion_id = @InstitucionId);";

        using var cn = new NpgsqlConnection(_cs);
        return await cn.ExecuteAsync(sql, new
        {
            dto.Id,
            dto.InstitucionId,
            dto.Nombre,
            dto.Direccion,
            dto.Telefono,
            dto.Tipo,
            dto.Activo,
            EsSuperAdmin = _sesion.EsSuperAdmin
        }) > 0;
    }

    // ❌ ELIMINADO: ActualizarCoordenadasAsync ya no existe (las coordenadas son solo para ubicaciones)

    // ✅ CORREGIDO: Tabla dependencias
    public async Task<bool> EliminarAsync(int id)
    {
        if (!_sesion.VeTodasLasDependencias)
        {
            throw new InvalidOperationException("No tiene permisos para eliminar dependencias.");
        }

        const string sql = @"
            DELETE FROM dependencias
            WHERE id = @Id
              AND (@EsSuperAdmin = TRUE OR institucion_id = @InstitucionId);";

        using var cn = new NpgsqlConnection(_cs);
        return await cn.ExecuteAsync(sql, new
        {
            Id = id,
            InstitucionId = _sesion.InstitucionId,
            EsSuperAdmin = _sesion.EsSuperAdmin
        }) > 0;
    }

    // ✅ CORREGIDO: Ya no busca en 'bloques', busca en 'ubicaciones'
    public async Task<bool> TieneBloquesAsync(int dependenciaId)
    {
        using var cn = new NpgsqlConnection(_cs);
        var n = await cn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM ubicaciones WHERE dependencia_id = @Id;",
            new { Id = dependenciaId });
        return n > 0;
    }
}