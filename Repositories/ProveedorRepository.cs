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
        SELECT p.id, p.codigo, p.nit, p.dv, p.nombre,
               p.tipo_identificacion AS TipoIdentificacion, p.tipo_persona AS TipoPersona,
               p.apellido1 AS Apellido1, p.apellido2 AS Apellido2,
               p.nombre1 AS Nombre1, p.nombre2 AS Nombre2, p.nombres AS Nombres,
               p.direccion, p.telefono, p.email, p.contacto, p.observaciones, p.activo,
               p.fax AS Fax, p.celular AS Celular, p.web AS Web,
               p.aeropuerto AS Aeropuerto, p.actividad_economica AS ActividadEconomica,
               p.cargo_contacto AS CargoContacto,
               p.pais_id AS PaisId, p.departamento_id AS DepartamentoId, p.ciudad_id AS CiudadId,
               p.dependencia_id AS DependenciaId,
               pa.nombre AS PaisNombre, de.nombre AS DepartamentoNombre, ci.nombre AS CiudadNombre,
               dp.nombre AS DependenciaNombre,
               p.tipo_tercero AS TipoTercero,
               p.responsable_iva AS ResponsableIva,
               p.autorretenedor_renta AS AutorretenedorRenta,
               p.autorretenedor_ica AS AutorretenedorIca,
               p.autorretenedor_iva AS AutorretenedorIva,
               p.gran_contribuyente AS GranContribuyente,
               p.retiene_ica AS RetieneIca,
               p.numero_autorretenedor AS NumeroAutorretenedor,
               p.tipo_vinculo AS TipoVinculo, p.tipo_regimen AS TipoRegimen,
               p.codigo_contraloria AS CodigoContraloria,
               p.clasificacion_proveedor AS ClasificacionProveedor
        FROM proveedores p
        LEFT JOIN paises        pa ON pa.id = p.pais_id
        LEFT JOIN departamentos de ON de.id = p.departamento_id
        LEFT JOIN ciudades      ci ON ci.id = p.ciudad_id
        LEFT JOIN dependencias  dp ON dp.id = p.dependencia_id";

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
                (codigo, nit, dv, nombre, tipo_identificacion, tipo_persona,
                 apellido1, apellido2, nombre1, nombre2, nombres,
                 pais_id, departamento_id, ciudad_id, direccion, aeropuerto,
                 telefono, fax, celular, email, web, contacto, cargo_contacto,
                 actividad_economica, dependencia_id, tipo_tercero,
                 responsable_iva, autorretenedor_renta, autorretenedor_ica, autorretenedor_iva,
                 gran_contribuyente, retiene_ica, numero_autorretenedor,
                 tipo_vinculo, tipo_regimen, codigo_contraloria, clasificacion_proveedor,
                 observaciones, activo)
            VALUES
                (@Codigo, @Nit, @Dv, @Nombre, @TipoIdentificacion, @TipoPersona,
                 @Apellido1, @Apellido2, @Nombre1, @Nombre2, @Nombres,
                 @PaisId, @DepartamentoId, @CiudadId, @Direccion, @Aeropuerto,
                 @Telefono, @Fax, @Celular, @Email, @Web, @Contacto, @CargoContacto,
                 @ActividadEconomica, @DependenciaId, @TipoTercero,
                 @ResponsableIva, @AutorretenedorRenta, @AutorretenedorIca, @AutorretenedorIva,
                 @GranContribuyente, @RetieneIca, @NumeroAutorretenedor,
                 @TipoVinculo, @TipoRegimen, @CodigoContraloria, @ClasificacionProveedor,
                 @Observaciones, @Activo)
            RETURNING id;";

        using var cn = new NpgsqlConnection(_cs);
        return await cn.ExecuteScalarAsync<int>(sql, dto);
    }

    public async Task<bool> ActualizarAsync(ProveedorDTO dto)
    {
        const string sql = @"
            UPDATE proveedores SET
                codigo = @Codigo, nit = @Nit, dv = @Dv, nombre = @Nombre,
                tipo_identificacion = @TipoIdentificacion, tipo_persona = @TipoPersona,
                apellido1 = @Apellido1, apellido2 = @Apellido2,
                nombre1 = @Nombre1, nombre2 = @Nombre2, nombres = @Nombres,
                pais_id = @PaisId, departamento_id = @DepartamentoId, ciudad_id = @CiudadId,
                direccion = @Direccion, aeropuerto = @Aeropuerto,
                telefono = @Telefono, fax = @Fax, celular = @Celular, email = @Email, web = @Web,
                contacto = @Contacto, cargo_contacto = @CargoContacto,
                actividad_economica = @ActividadEconomica, dependencia_id = @DependenciaId,
                tipo_tercero = @TipoTercero,
                responsable_iva = @ResponsableIva, autorretenedor_renta = @AutorretenedorRenta,
                autorretenedor_ica = @AutorretenedorIca, autorretenedor_iva = @AutorretenedorIva,
                gran_contribuyente = @GranContribuyente, retiene_ica = @RetieneIca,
                numero_autorretenedor = @NumeroAutorretenedor,
                tipo_vinculo = @TipoVinculo, tipo_regimen = @TipoRegimen,
                codigo_contraloria = @CodigoContraloria,
                clasificacion_proveedor = @ClasificacionProveedor,
                observaciones = @Observaciones, activo = @Activo, updated_at = NOW()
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
                              OR p.email ILIKE @Buscar OR p.contacto ILIKE @Buscar)";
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

    public async Task<IEnumerable<ItemCatalogoDTO>> ObtenerPaisesAsync()
    {
        using var cn = new NpgsqlConnection(_cs);
        return await cn.QueryAsync<ItemCatalogoDTO>(
            "SELECT id, nombre, codigo FROM paises WHERE activo = TRUE ORDER BY nombre;");
    }

    public async Task<IEnumerable<ItemCatalogoDTO>> ObtenerDepartamentosAsync(int paisId)
    {
        using var cn = new NpgsqlConnection(_cs);
        return await cn.QueryAsync<ItemCatalogoDTO>(
            "SELECT id, nombre, codigo, pais_id AS PadreId FROM departamentos " +
            "WHERE pais_id = @PaisId AND activo = TRUE ORDER BY nombre;",
            new { PaisId = paisId });
    }

    public async Task<IEnumerable<ItemCatalogoDTO>> ObtenerCiudadesAsync(int departamentoId)
    {
        using var cn = new NpgsqlConnection(_cs);
        return await cn.QueryAsync<ItemCatalogoDTO>(
            "SELECT id, nombre, codigo, departamento_id AS PadreId FROM ciudades " +
            "WHERE departamento_id = @DepartamentoId AND activo = TRUE ORDER BY nombre;",
            new { DepartamentoId = departamentoId });
    }
}
