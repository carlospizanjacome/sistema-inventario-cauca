// ═══════════════════════════════════════════════════════════════════════════
// Repositories/OficinaRepository.cs  (lee de ubicaciones WHERE tipo='Oficina')
// ═══════════════════════════════════════════════════════════════════════════
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Almacen.DTOs;
using Almacen.Interfaces;
using Almacen.Services;
using Dapper;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace Almacen.Repositories;

public class OficinaRepository : IOficinaRepository
{
    private readonly string _cn;
    private readonly UsuarioSesionService _sesion;

    private const string SqlSelect = @"
        SELECT u.id             AS Id,
               u.dependencia_id AS DependenciaId,
               COALESCE(d.nombre, '') AS DependenciaNombre,
               u.nombre         AS Nombre,
               u.capacidad      AS Capacidad,
               u.activo         AS Activo,
               u.created_at     AS CreatedAt
        FROM ubicaciones u
        LEFT JOIN dependencias d ON d.id = u.dependencia_id
        WHERE LOWER(TRIM(COALESCE(u.tipo, ''))) LIKE 'oficina%'";

    private const string SqlCount = @"
        SELECT COUNT(*)
        FROM ubicaciones u
        LEFT JOIN dependencias d ON d.id = u.dependencia_id
        WHERE LOWER(TRIM(COALESCE(u.tipo, ''))) LIKE 'oficina%'";

    public OficinaRepository(IConfiguration cfg, UsuarioSesionService sesion)
    {
        _cn = cfg.GetConnectionString("DefaultConnection")!;
        _sesion = sesion;
    }

    private void AgregarFiltros(StringBuilder sb, DynamicParameters p, FiltroOficinaDTO f)
    {
        if (!_sesion.EsSuperAdmin)
        {
            sb.Append(@" AND u.dependencia_id IN
                         (SELECT id FROM dependencias WHERE institucion_id = @InstitucionId)");
            p.Add("InstitucionId", _sesion.InstitucionId);
        }

        if (!_sesion.VeTodasLasDependencias && _sesion.DependenciaId is int depSesion)
        {
            sb.Append(" AND u.dependencia_id = @DepSesion");
            p.Add("DepSesion", depSesion);
        }

        if (f.DependenciaId is int dId)
        {
            sb.Append(" AND u.dependencia_id = @DependenciaId");
            p.Add("DependenciaId", dId);
        }

        if (f.Activo.HasValue)
        {
            sb.Append(" AND u.activo = @Activo");
            p.Add("Activo", f.Activo.Value);
        }

        if (!string.IsNullOrWhiteSpace(f.Busqueda))
        {
            sb.Append(" AND u.nombre ILIKE @Q");
            p.Add("Q", $"%{f.Busqueda.Trim()}%");
        }
    }

    public async Task<PaginadoOficinas> ObtenerTodasAsync(FiltroOficinaDTO filtro)
    {
        var pagina = filtro.Pagina <= 0 ? 1 : filtro.Pagina;
        var tam = filtro.TamanoPagina <= 0 ? 10 : filtro.TamanoPagina;

        var p = new DynamicParameters();

        var sbCount = new StringBuilder(SqlCount);
        AgregarFiltros(sbCount, p, filtro);

        var sqlSelect = new StringBuilder(SqlSelect);
        AgregarFiltros(sqlSelect, p, filtro);
        sqlSelect.Append(" ORDER BY d.nombre NULLS LAST, u.nombre LIMIT @Take OFFSET @Skip");
        p.Add("Take", tam);
        p.Add("Skip", (pagina - 1) * tam);

        using var cn = new NpgsqlConnection(_cn);
        var total = await cn.ExecuteScalarAsync<int>(sbCount.ToString(), p);
        var items = (await cn.QueryAsync<OficinaDTO>(sqlSelect.ToString(), p)).ToList();

        return new PaginadoOficinas
        {
            Items = items,
            TotalRegistros = total,
            Pagina = pagina,
            TamanoPagina = tam
        };
    }

    public async Task<List<OficinaDTO>> ObtenerPorDependenciaAsync(int dependenciaId)
    {
        const string sql = @"
            SELECT u.id AS Id, u.dependencia_id AS DependenciaId,
                   COALESCE(d.nombre, '') AS DependenciaNombre,
                   u.nombre AS Nombre, u.capacidad AS Capacidad, u.activo AS Activo,
                   u.created_at AS CreatedAt
            FROM ubicaciones u
            LEFT JOIN dependencias d ON d.id = u.dependencia_id
            WHERE LOWER(TRIM(COALESCE(u.tipo, ''))) LIKE 'oficina%'
              AND u.dependencia_id = @DependenciaId
              AND COALESCE(u.activo, true) = true
            ORDER BY u.nombre";

        using var cn = new NpgsqlConnection(_cn);
        var r = await cn.QueryAsync<OficinaDTO>(sql, new { DependenciaId = dependenciaId });
        return r.ToList();
    }

    public async Task<OficinaDTO?> ObtenerPorIdAsync(int id)
    {
        var sql = SqlSelect + " AND u.id = @Id";
        using var cn = new NpgsqlConnection(_cn);
        return await cn.QueryFirstOrDefaultAsync<OficinaDTO>(sql, new { Id = id });
    }

    public async Task<List<DependenciaComboDTO>> ObtenerDependenciasAsync()
    {
        var sql = "SELECT id AS Id, nombre AS Nombre FROM dependencias WHERE activo = true";
        var p = new DynamicParameters();

        if (!_sesion.EsSuperAdmin)
        {
            sql += " AND institucion_id = @Inst";
            p.Add("Inst", _sesion.InstitucionId);
        }

        sql += " ORDER BY nombre";

        using var cn = new NpgsqlConnection(_cn);
        var r = await cn.QueryAsync<DependenciaComboDTO>(sql, p);
        return r.ToList();
    }

    public async Task<int> CrearAsync(OficinaDTO dto)
    {
        const string sql = @"
            INSERT INTO ubicaciones (dependencia_id, nombre, tipo, capacidad, activo, created_at)
            VALUES (@DependenciaId, @Nombre, 'Oficina', @Capacidad, @Activo, now())
            RETURNING id";

        using var cn = new NpgsqlConnection(_cn);
        return await cn.ExecuteScalarAsync<int>(sql, new
        {
            dto.DependenciaId,
            Nombre = dto.Nombre.Trim(),
            dto.Capacidad,
            dto.Activo
        });
    }

    public async Task<bool> ActualizarAsync(OficinaDTO dto)
    {
        const string sql = @"
            UPDATE ubicaciones
               SET dependencia_id = @DependenciaId,
                   nombre         = @Nombre,
                   capacidad      = @Capacidad,
                   activo         = @Activo
             WHERE id = @Id
               AND LOWER(TRIM(COALESCE(tipo, ''))) LIKE 'oficina%'";

        using var cn = new NpgsqlConnection(_cn);
        var filas = await cn.ExecuteAsync(sql, new
        {
            dto.Id,
            dto.DependenciaId,
            Nombre = dto.Nombre.Trim(),
            dto.Capacidad,
            dto.Activo
        });
        return filas > 0;
    }

    public async Task<bool> CambiarEstadoAsync(int id, bool activo)
    {
        const string sql = @"
            UPDATE ubicaciones
               SET activo = @Activo
             WHERE id = @Id
               AND LOWER(TRIM(COALESCE(tipo, ''))) LIKE 'oficina%'";

        using var cn = new NpgsqlConnection(_cn);
        var filas = await cn.ExecuteAsync(sql, new { Id = id, Activo = activo });
        return filas > 0;
    }

    public async Task<bool> ExisteNombreAsync(int dependenciaId, string nombre, int? excluirId = null)
    {
        const string sql = @"
            SELECT COUNT(*)
            FROM ubicaciones
            WHERE LOWER(TRIM(COALESCE(tipo, ''))) LIKE 'oficina%'
              AND dependencia_id = @DependenciaId
              AND upper(trim(nombre)) = upper(trim(@Nombre))
              AND (@ExcluirId IS NULL OR id <> @ExcluirId)";

        using var cn = new NpgsqlConnection(_cn);
        var n = await cn.ExecuteScalarAsync<int>(sql, new
        {
            DependenciaId = dependenciaId,
            Nombre = nombre.Trim(),
            ExcluirId = excluirId
        });
        return n > 0;
    }
}
