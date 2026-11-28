using Almacen.DTOs;
using Almacen.Interfaces;
using Dapper;
using Npgsql;

namespace Almacen.Repositories;

public class EstructuraArticuloRepository : IEstructuraArticuloRepository
{
    private readonly string _cs;

    public EstructuraArticuloRepository(IConfiguration cfg)
        => _cs = cfg.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("Falta DefaultConnection.");

    public async Task<IEnumerable<EstructuraNodoDTO>> ObtenerCategoriasAsync()
    {
        const string sql = @"
            SELECT c.id,
                   COALESCE(c.codigo_grupo, c.codigo_cgn) AS CodigoGrupo,
                   c.codigo_cgn                            AS CodigoCgn,
                   c.nombre,
                   c.descripcion,
                   COALESCE(c.nivel, 1)                    AS Nivel,
                   COALESCE(c.estado, true)                AS Estado,
                   c.tipo_bien                             AS TipoBien,
                   COUNT(b.id)                             AS Bienes
            FROM categorias c
            LEFT JOIN bienes b ON b.categoria_id = c.id
            WHERE c.codigo_cgn IS NOT NULL AND c.codigo_cgn <> ''
            GROUP BY c.id, c.codigo_grupo, c.codigo_cgn, c.nombre,
                     c.descripcion, c.nivel, c.estado, c.tipo_bien
            ORDER BY COALESCE(c.codigo_grupo, c.codigo_cgn);";

        using var cn = new NpgsqlConnection(_cs);
        return await cn.QueryAsync<EstructuraNodoDTO>(sql);
    }

    public async Task<IEnumerable<CatalogoCgnDTO>> ObtenerCatalogoAsync()
    {
        const string sql = @"
            SELECT id,
                   codigo_cgn AS CodigoCgn,
                   descripcion,
                   clase,
                   tipo,
                   COALESCE(activo, true) AS Activo
            FROM catalogo_cgn
            WHERE COALESCE(activo, true) = true
            ORDER BY codigo_cgn;";

        using var cn = new NpgsqlConnection(_cs);
        return await cn.QueryAsync<CatalogoCgnDTO>(sql);
    }

    public async Task<string> SiguienteCodigoGrupoAsync(string codigoCgn)
    {
        using var cn = new NpgsqlConnection(_cs);

        var existentes = (await cn.QueryAsync<string>(
            @"SELECT codigo_grupo FROM categorias
              WHERE codigo_cgn = @Cgn
                AND codigo_grupo IS NOT NULL AND codigo_grupo <> '';",
            new { Cgn = codigoCgn })).ToList();

        if (existentes.Count == 0) return codigoCgn;

        var max = 0;
        foreach (var g in existentes)
        {
            if (!g.StartsWith(codigoCgn, StringComparison.OrdinalIgnoreCase)) continue;

            var resto = g.Length > codigoCgn.Length ? g[(codigoCgn.Length + 1)..] : string.Empty;
            if (int.TryParse(resto, out var n) && n > max) max = n;
        }

        return $"{codigoCgn}.{(max + 1):D2}";
    }

    public async Task<int> CrearAsync(EstructuraNodoDTO dto)
    {
        using var cn = new NpgsqlConnection(_cs);

        var existe = await cn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM catalogo_cgn WHERE codigo_cgn = @Cgn AND COALESCE(activo, true) = true;",
            new { Cgn = dto.CodigoCgn });

        if (existe == 0)
            throw new InvalidOperationException("El código CGN no existe o está inactivo en el catálogo.");

        var codigoGrupo = await SiguienteCodigoGrupoAsync(dto.CodigoCgn);
        var nivel = dto.CodigoCgn.Split('.').Length;

        const string sql = @"
            INSERT INTO categorias
                (codigo_cgn, codigo_grupo, nombre, descripcion, padre_id,
                 nivel, orden, tipo, tipo_bien, estado)
            VALUES
                (@CodigoCgn, @CodigoGrupo, @Nombre, @Descripcion, NULL,
                 @Nivel, 0, @Tipo, @TipoBien, @Estado)
            RETURNING id;";

        return await cn.ExecuteScalarAsync<int>(sql, new
        {
            dto.CodigoCgn,
            CodigoGrupo = codigoGrupo,
            Nombre = dto.Nombre.Trim(),
            dto.Descripcion,
            Nivel = nivel,
            Tipo = dto.TipoBien,
            dto.TipoBien,
            dto.Estado
        });
    }

    public async Task<bool> ActualizarAsync(EstructuraNodoDTO dto)
    {
        using var cn = new NpgsqlConnection(_cs);

        var actual = await cn.QueryFirstOrDefaultAsync<EstructuraNodoDTO>(
            @"SELECT id,
                     codigo_cgn   AS CodigoCgn,
                     codigo_grupo AS CodigoGrupo,
                     COALESCE(nivel, 1) AS Nivel
              FROM categorias WHERE id = @Id;",
            new { dto.Id });

        if (actual is null) return false;

        var codigoGrupo = actual.CodigoGrupo;
        var nivel = actual.Nivel;

        if (!string.Equals(actual.CodigoCgn, dto.CodigoCgn, StringComparison.OrdinalIgnoreCase))
        {
            var existe = await cn.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM catalogo_cgn WHERE codigo_cgn = @Cgn AND COALESCE(activo, true) = true;",
                new { Cgn = dto.CodigoCgn });

            if (existe == 0)
                throw new InvalidOperationException("El código CGN no existe o está inactivo en el catálogo.");

            codigoGrupo = await SiguienteCodigoGrupoAsync(dto.CodigoCgn);
            nivel = dto.CodigoCgn.Split('.').Length;
        }

        const string sql = @"
            UPDATE categorias
               SET codigo_cgn   = @CodigoCgn,
                   codigo_grupo = @CodigoGrupo,
                   nombre       = @Nombre,
                   descripcion  = @Descripcion,
                   nivel        = @Nivel,
                   tipo         = @Tipo,
                   tipo_bien    = @TipoBien,
                   estado       = @Estado
             WHERE id = @Id;";

        return await cn.ExecuteAsync(sql, new
        {
            dto.Id,
            dto.CodigoCgn,
            CodigoGrupo = codigoGrupo,
            Nombre = dto.Nombre.Trim(),
            dto.Descripcion,
            Nivel = nivel,
            Tipo = dto.TipoBien,
            dto.TipoBien,
            dto.Estado
        }) > 0;
    }

    public async Task<bool> EliminarAsync(int id)
    {
        using var cn = new NpgsqlConnection(_cs);

        var hijos = await cn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM categorias WHERE padre_id = @Id;", new { Id = id });

        var bienes = await cn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM bienes WHERE categoria_id = @Id;", new { Id = id });

        if (hijos > 0 || bienes > 0) return false;

        return await cn.ExecuteAsync(
            "DELETE FROM categorias WHERE id = @Id;", new { Id = id }) > 0;
    }

    public async Task<int> ContarBienesAsync(int id)
    {
        using var cn = new NpgsqlConnection(_cs);
        return await cn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM bienes WHERE categoria_id = @Id;", new { Id = id });
    }
}
