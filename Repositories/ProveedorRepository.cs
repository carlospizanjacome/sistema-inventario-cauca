using Almacen.DTOs;
using Almacen.Helpers;
using Almacen.Interfaces;
using Dapper;
using Npgsql;

namespace Almacen.Repositories;

public class ProveedorRepository : IProveedorRepository
{
    private readonly string _cs;

    public ProveedorRepository(IConfiguration cfg)
        => _cs = cfg.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("Falta DefaultConnection.");

    private const string BaseSelect = @"
        SELECT p.id, p.codigo,
               p.tipo_identificacion AS TipoIdentificacion,
               p.nit, p.dv, p.nombre,
               p.fecha_constitucion AS FechaConstitucion,
               p.representante_legal AS RepresentanteLegal,
               p.direccion, p.telefono, p.ciudad, p.web, p.email,
               p.forma_pago AS FormaPago,
               p.banco,
               p.cuenta_bancaria AS CuentaBancaria,
               p.contacto, p.activo,
               p.created_at AS CreatedAt, p.updated_at AS UpdatedAt
        FROM proveedores p";

    public async Task<IEnumerable<ProveedorDTO>> ObtenerTodosAsync()
    {
        using var cn = new NpgsqlConnection(_cs);
        return await cn.QueryAsync<ProveedorDTO>(BaseSelect + " ORDER BY p.nombre;");
    }

    public async Task<ProveedorDTO?> ObtenerPorIdAsync(int id)
    {
        using var cn = new NpgsqlConnection(_cs);
        return await cn.QueryFirstOrDefaultAsync<ProveedorDTO>(
            BaseSelect + " WHERE p.id = @Id;", new { Id = id });
    }

    public async Task<int> CrearAsync(ProveedorDTO dto)
    {
        const string sql = @"
            INSERT INTO proveedores
                (codigo, tipo_identificacion, nit, dv, nombre, fecha_constitucion,
                 representante_legal, direccion, telefono, ciudad, web, email,
                 forma_pago, banco, cuenta_bancaria, contacto, activo)
            VALUES
                (@Codigo, @TipoIdentificacion, @Nit, @Dv, @Nombre, @FechaConstitucion,
                 @RepresentanteLegal, @Direccion, @Telefono, @Ciudad, @Web, @Email,
                 @FormaPago, @Banco, @CuentaBancaria, @Contacto, @Activo)
            RETURNING id;";

        using var cn = new NpgsqlConnection(_cs);
        return await cn.ExecuteScalarAsync<int>(sql, dto);
    }

    public async Task<bool> ActualizarAsync(ProveedorDTO dto)
    {
        const string sql = @"
            UPDATE proveedores SET
                codigo = @Codigo,
                tipo_identificacion = @TipoIdentificacion,
                nit = @Nit, dv = @Dv, nombre = @Nombre,
                fecha_constitucion = @FechaConstitucion,
                representante_legal = @RepresentanteLegal,
                direccion = @Direccion, telefono = @Telefono,
                ciudad = @Ciudad, web = @Web, email = @Email,
                forma_pago = @FormaPago, banco = @Banco,
                cuenta_bancaria = @CuentaBancaria, contacto = @Contacto,
                activo = @Activo, updated_at = NOW()
            WHERE id = @Id;";

        using var cn = new NpgsqlConnection(_cs);
        return await cn.ExecuteAsync(sql, dto) > 0;
    }

    public async Task<bool> EliminarAsync(int id)
    {
        using var cn = new NpgsqlConnection(_cs);
        return await cn.ExecuteAsync("DELETE FROM proveedores WHERE id = @Id;", new { Id = id }) > 0;
    }

    public async Task<bool> ExisteNitAsync(string nit, int? excluirId = null)
    {
        const string sql = @"
            SELECT COUNT(*) FROM proveedores
            WHERE nit = @Nit AND (@ExcluirId IS NULL OR id <> @ExcluirId);";

        using var cn = new NpgsqlConnection(_cs);
        var n = await cn.ExecuteScalarAsync<int>(sql, new { Nit = nit, ExcluirId = excluirId });
        return n > 0;
    }

    public async Task<bool> TieneEntradasAsync(int proveedorId)
    {
        const string sql = @"
            SELECT COUNT(*)
            FROM entradas e
            JOIN proveedores p ON p.id = @Id
            WHERE e.proveedor IS NOT NULL
              AND (e.proveedor ILIKE '%' || p.nombre || '%'
                   OR (p.nit IS NOT NULL AND e.proveedor ILIKE '%' || p.nit || '%'));";

        using var cn = new NpgsqlConnection(_cs);
        var n = await cn.ExecuteScalarAsync<int>(sql, new { Id = proveedorId });
        return n > 0;
    }

    public async Task<ResultadoPaginado<ProveedorDTO>> ObtenerPaginadoAsync(
        int pagina = 1, int tamano = 25, string? filtroTexto = null)
    {
        if (pagina < 1) pagina = 1;
        if (tamano < 1) tamano = 25;
        if (tamano > 200) tamano = 200;

        var where = string.Empty;
        if (!string.IsNullOrWhiteSpace(filtroTexto))
        {
            where = @" WHERE (p.nit ILIKE @Buscar OR p.nombre ILIKE @Buscar
                              OR p.email ILIKE @Buscar OR p.contacto ILIKE @Buscar
                              OR p.ciudad ILIKE @Buscar)";
        }

        var sqlCount = "SELECT COUNT(*) FROM proveedores p" + where + ";";
        var sqlData = BaseSelect + where + " ORDER BY p.nombre LIMIT @Tamano OFFSET @Offset;";

        using var cn = new NpgsqlConnection(_cs);
        var parametros = new
        {
            Buscar = "%" + (filtroTexto ?? string.Empty) + "%",
            Tamano = tamano,
            Offset = (pagina - 1) * tamano
        };

        var total = await cn.ExecuteScalarAsync<int>(sqlCount, parametros);
        var items = (await cn.QueryAsync<ProveedorDTO>(sqlData, parametros)).ToList();

        return new ResultadoPaginado<ProveedorDTO>
        {
            Items = items,
            TotalRegistros = total,
            PaginaActual = pagina,
            TamanoPagina = tamano
        };
    }

    // ── Catálogo de ciudades ──
    public async Task<IEnumerable<ItemCatalogoDTO>> ObtenerTodasLasCiudadesAsync()
    {
        const string sql = @"
            SELECT MIN(id)     AS id,
                   nombre,
                   MIN(codigo) AS codigo
            FROM ciudades
            WHERE activo = TRUE
            GROUP BY nombre
            ORDER BY nombre;";

        using var cn = new NpgsqlConnection(_cs);
        return await cn.QueryAsync<ItemCatalogoDTO>(sql);
    }
}
