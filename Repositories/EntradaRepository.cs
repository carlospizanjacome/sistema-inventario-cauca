using Almacen.DTOs;
using Almacen.Helpers;
using Almacen.Interfaces;
using Almacen.Services;
using Dapper;
using Npgsql;

namespace Almacen.Repositories;

public class EntradaRepository : IEntradaRepository
{
    private readonly string _cs;
    private readonly UsuarioSesionService _sesion;

    public EntradaRepository(IConfiguration cfg, UsuarioSesionService sesion)
    {
        _cs = cfg.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("Falta DefaultConnection.");
        _sesion = sesion;
    }

    private bool DebeFiltrarPorDependencia() => !_sesion.VeTodasLasDependencias;

    private (string Sql, DynamicParameters Parametros) ConstruirFiltros(string alias)
    {
        var condiciones = new List<string>();
        var parametros = new DynamicParameters();

        if (DebeFiltrarPorDependencia())
        {
            condiciones.Add(alias + ".dependencia_id = @DependenciaId");
            parametros.Add("DependenciaId", _sesion.DependenciaId!.Value);
        }

        var sql = condiciones.Count > 0
            ? " AND " + string.Join(" AND ", condiciones)
            : string.Empty;

        return (sql, parametros);
    }

    private const string BaseSelect =
        "SELECT e.id, e.numero AS Numero, e.anio AS Anio, e.fecha::timestamp AS Fecha, " +
        "e.tipo_fuente AS TipoFuente, e.proveedor AS Proveedor, e.proveedor_id AS ProveedorId, " +
        "COALESCE(e.proveedor_nit, p.nit) AS ProveedorNit, p.nombre AS ProveedorNombre, " +
        "e.factura AS Factura, " +
        "e.orden_compra AS OrdenCompra, " +
        "e.fecha_expedicion::timestamp AS FechaExpedicion, " +
        "e.fecha_vencimiento::timestamp AS FechaVencimiento, " +
        "e.valor_factura AS ValorFactura, e.valor_total AS ValorTotal, " +
        "e.dependencia_id AS DependenciaId, d.nombre AS DependenciaNombre, " +
        "e.bodega_id AS BodegaId, u.nombre AS BodegaNombre, " +
        "e.recibe AS Recibe, e.observaciones AS Observaciones, e.estado AS Estado, " +
        "(SELECT COUNT(*) FROM entradas_detalle x WHERE x.entrada_id = e.id) AS TotalLineas " +
        "FROM entradas e " +
        "LEFT JOIN dependencias d ON d.id = e.dependencia_id " +
        "LEFT JOIN ubicaciones u ON u.id = e.bodega_id " +
        "LEFT JOIN proveedores p ON p.id = e.proveedor_id";

    private const string SelectLineas =
        "SELECT x.id AS Id, x.entrada_id AS EntradaId, x.bien_id AS BienId, " +
        "x.descripcion AS Descripcion, x.anexo AS Anexo, x.tipo_bien AS TipoBien, " +
        "x.cantidad AS Cantidad, x.valor_unitario AS ValorUnitario, x.iva AS Iva, " +
        "x.valor_total AS ValorTotal, " +
        "b.codigo AS BienCodigo, b.nombre AS BienNombre, " +
        "b.unidad_medida AS UnidadMedida, b.stock_actual AS StockActual " +
        "FROM entradas_detalle x " +
        "LEFT JOIN bienes b ON b.id = x.bien_id " +
        "WHERE x.entrada_id = @Id ORDER BY x.id";

    public async Task<ResultadoPaginado<EntradaDTO>> ObtenerPaginadoAsync(
        int pagina = 1, int tamano = 25, string? filtroTexto = null)
    {
        if (pagina < 1) pagina = 1;
        if (tamano < 1) tamano = 25;
        if (tamano > 200) tamano = 200;

        var (filtro, p) = ConstruirFiltros("e");
        var condiciones = new List<string> { "e.estado <> 'ANULADA'" };

        if (!string.IsNullOrWhiteSpace(filtroTexto))
        {
            condiciones.Add(
                "(e.factura ILIKE @Buscar OR e.proveedor ILIKE @Buscar OR p.nit ILIKE @Buscar " +
                "OR e.recibe ILIKE @Buscar " +
                "OR CAST(e.numero AS TEXT) = @NumeroExacto " +
                "OR EXISTS (SELECT 1 FROM entradas_detalle x " +
                "           JOIN bienes b ON b.id = x.bien_id " +
                "           WHERE x.entrada_id = e.id " +
                "             AND (b.codigo ILIKE @Buscar OR b.nombre ILIKE @Buscar)))");
            p.Add("Buscar", "%" + filtroTexto.Trim() + "%");
            p.Add("NumeroExacto", filtroTexto.Trim());
        }

        var where = " AND " + string.Join(" AND ", condiciones);
        p.Add("Tamano", tamano);
        p.Add("Offset", (pagina - 1) * tamano);

        var sqlCount =
            "SELECT COUNT(*) FROM entradas e " +
            "LEFT JOIN proveedores p ON p.id = e.proveedor_id " +
            "WHERE 1=1 " + filtro + where + ";";

        var sqlData = BaseSelect + " WHERE 1=1 " + filtro + where +
                      " ORDER BY e.fecha DESC, e.numero DESC LIMIT @Tamano OFFSET @Offset;";

        using var cn = new NpgsqlConnection(_cs);
        var total = await cn.ExecuteScalarAsync<int>(sqlCount, p);
        var items = (await cn.QueryAsync<EntradaDTO>(sqlData, p)).ToList();

        return new ResultadoPaginado<EntradaDTO>
        {
            Items = items,
            TotalRegistros = total,
            PaginaActual = pagina,
            TamanoPagina = tamano
        };
    }

    public async Task<ResultadoPaginado<EntradaDTO>> ObtenerPaginadoConFiltrosAsync(
        FiltroMovimientoDTO filtro, int pagina = 1, int tamano = 25)
    {
        if (pagina < 1) pagina = 1;
        if (tamano < 1) tamano = 25;
        if (tamano > 200) tamano = 200;

        var (filtroSql, p) = ConstruirFiltros("e");
        var condiciones = new List<string> { "e.estado <> 'ANULADA'" };

        if (!string.IsNullOrWhiteSpace(filtro.Texto))
        {
            condiciones.Add(
                "(e.factura ILIKE @Texto OR e.proveedor ILIKE @Texto OR p.nit ILIKE @Texto " +
                "OR e.recibe ILIKE @Texto " +
                "OR CAST(e.numero AS TEXT) = @NumeroExacto " +
                "OR EXISTS (SELECT 1 FROM entradas_detalle x " +
                "           JOIN bienes b ON b.id = x.bien_id " +
                "           WHERE x.entrada_id = e.id " +
                "             AND (b.codigo ILIKE @Texto OR b.nombre ILIKE @Texto)))");
            p.Add("Texto", "%" + filtro.Texto.Trim() + "%");
            p.Add("NumeroExacto", filtro.Texto.Trim());
        }

        if (filtro.FechaDesde.HasValue)
        {
            condiciones.Add("e.fecha >= @FechaDesde");
            p.Add("FechaDesde", filtro.FechaDesde.Value.Date);
        }

        if (filtro.FechaHasta.HasValue)
        {
            condiciones.Add("e.fecha <= @FechaHasta");
            p.Add("FechaHasta", filtro.FechaHasta.Value.Date);
        }

        if (!string.IsNullOrWhiteSpace(filtro.Tipo))
        {
            condiciones.Add("e.tipo_fuente = @Tipo");
            p.Add("Tipo", filtro.Tipo);
        }

        var where = " AND " + string.Join(" AND ", condiciones);
        p.Add("Tamano", tamano);
        p.Add("Offset", (pagina - 1) * tamano);

        var sqlCount =
            "SELECT COUNT(*) FROM entradas e " +
            "LEFT JOIN proveedores p ON p.id = e.proveedor_id " +
            "WHERE 1=1 " + filtroSql + where + ";";

        var sqlData = BaseSelect + " WHERE 1=1 " + filtroSql + where +
                      " ORDER BY e.fecha DESC, e.numero DESC LIMIT @Tamano OFFSET @Offset;";

        using var cn = new NpgsqlConnection(_cs);
        var total = await cn.ExecuteScalarAsync<int>(sqlCount, p);
        var items = (await cn.QueryAsync<EntradaDTO>(sqlData, p)).ToList();

        return new ResultadoPaginado<EntradaDTO>
        {
            Items = items,
            TotalRegistros = total,
            PaginaActual = pagina,
            TamanoPagina = tamano
        };
    }

    public async Task<EntradaDTO?> ObtenerPorIdAsync(int id)
    {
        var (filtro, p) = ConstruirFiltros("e");
        p.Add("Id", id);

        var sql = BaseSelect + " WHERE e.id = @Id" + filtro + ";";

        using var cn = new NpgsqlConnection(_cs);

        var cab = await cn.QueryFirstOrDefaultAsync<EntradaDTO>(sql, p);
        if (cab is null) return null;

        cab.Lineas = (await cn.QueryAsync<EntradaDetalleDTO>(
            SelectLineas, new { Id = id })).ToList();

        return cab;
    }

    public async Task<int> ObtenerSiguienteNumeroAsync(int anio)
    {
        using var cn = new NpgsqlConnection(_cs);
        return await cn.ExecuteScalarAsync<int>(
            "SELECT COALESCE(MAX(numero), 0) + 1 FROM entradas WHERE anio = @Anio;",
            new { Anio = anio });
    }

    public async Task<IEnumerable<UbicacionDTO>> ListarBodegasAsync()
    {
        using var cn = new NpgsqlConnection(_cs);
        return await cn.QueryAsync<UbicacionDTO>(
            "SELECT id AS Id, nombre AS Nombre, tipo AS Tipo " +
            "FROM ubicaciones " +
            "WHERE activo = TRUE AND tipo ILIKE 'Bodega' " +
            "ORDER BY nombre;");
    }

    public async Task<int> CrearDocumentoAsync(EntradaDTO dto)
    {
        if (!_sesion.VeTodasLasDependencias)
            dto.DependenciaId = _sesion.DependenciaId;

        if (dto.DependenciaId == null)
            throw new InvalidOperationException("El centro de costos es obligatorio.");

        if (dto.BodegaId == null || dto.BodegaId <= 0)
            throw new InvalidOperationException("La bodega es obligatoria.");

        if (string.IsNullOrWhiteSpace(dto.Factura))
            throw new InvalidOperationException("El número de factura es obligatorio.");

        if ((dto.ProveedorId is null || dto.ProveedorId <= 0) && string.IsNullOrWhiteSpace(dto.Proveedor))
            throw new InvalidOperationException("El proveedor es obligatorio.");

        if (dto.Fecha == null)
            throw new InvalidOperationException("La fecha es obligatoria.");

        if (string.IsNullOrWhiteSpace(dto.TipoFuente))
            dto.TipoFuente = "FSE";

        if (dto.Lineas is null || dto.Lineas.Count == 0)
            throw new InvalidOperationException("Debe agregar al menos un ítem a la entrada.");

        foreach (var l in dto.Lineas)
        {
            if (l.BienId <= 0)
                throw new InvalidOperationException("Hay líneas sin bien seleccionado.");
            if (l.Cantidad <= 0)
                throw new InvalidOperationException("Cantidad inválida en '" + l.Descripcion + "'.");
            if (l.ValorUnitario <= 0)
                throw new InvalidOperationException(
                    "El ítem '" + l.Descripcion + "' no tiene valor unitario: no se puede guardar con valor en cero.");
        }

        var total = Math.Round(dto.Lineas.Sum(l => l.Cantidad * l.ValorUnitario), 2);

        if (dto.ValorFactura <= 0)
            throw new InvalidOperationException("El valor factura es obligatorio y debe ser mayor que cero.");

        if (Math.Abs(Math.Round(dto.ValorFactura, 2) - total) > 0.01m)
            throw new InvalidOperationException(
                $"El valor factura ({dto.ValorFactura:N2}) debe ser igual al total de los ítems ({total:N2}).");

        var anio = dto.Anio > 0 ? dto.Anio : DateTime.Today.Year;

        using var cn = new NpgsqlConnection(_cs);
        await cn.OpenAsync();
        using var tx = await cn.BeginTransactionAsync();

        try
        {
            // ── NUEVO: la factura no se puede repetir ──
            await ValidarFacturaUnicaAsync(cn, tx, dto, 0);

            var numero = dto.Numero.GetValueOrDefault(0) > 0
                ? dto.Numero!.Value
                : await cn.ExecuteScalarAsync<int>(
                    "SELECT COALESCE(MAX(numero), 0) + 1 FROM entradas WHERE anio = @Anio;",
                    new { Anio = anio }, tx);

            const string sqlCabecera =
                "INSERT INTO entradas " +
                "(numero, anio, fecha, tipo_fuente, proveedor, proveedor_id, proveedor_nit, factura, orden_compra, " +
                " fecha_expedicion, fecha_vencimiento, valor_factura, valor_total, " +
                " dependencia_id, bodega_id, recibe, observaciones, estado, usuario_id) " +
                "VALUES (@Numero, @Anio, @Fecha, @TipoFuente, @Proveedor, @ProveedorId, @ProveedorNit, @Factura, @OrdenCompra, " +
                " @FechaExpedicion, @FechaVencimiento, @ValorFactura, @ValorTotal, " +
                " @DependenciaId, @BodegaId, @Recibe, @Observaciones, 'BORRADOR', @UsuarioId) " +
                "RETURNING id;";

            var entradaId = await cn.ExecuteScalarAsync<int>(sqlCabecera, new
            {
                Numero = numero,
                Anio = anio,
                Fecha = dto.Fecha.Value.Date,
                dto.TipoFuente,
                dto.Proveedor,
                dto.ProveedorId,
                dto.ProveedorNit,
                dto.Factura,
                dto.OrdenCompra,
                FechaExpedicion = dto.FechaExpedicion?.Date,
                FechaVencimiento = dto.FechaVencimiento?.Date,
                dto.ValorFactura,
                ValorTotal = total,
                dto.DependenciaId,
                dto.BodegaId,
                dto.Recibe,
                dto.Observaciones,
                UsuarioId = _sesion.UsuarioActual?.Id
            }, tx);

            foreach (var linea in dto.Lineas)
            {
                await InsertarLineaAsync(cn, tx, entradaId, linea, dto.BodegaId);
            }

            await RecalcularTotalAsync(cn, tx, entradaId);
            await tx.CommitAsync();
            return entradaId;
        }
        catch (PostgresException pg) when (pg.SqlState == "23505" &&
                                           pg.ConstraintName == "ux_entradas_factura")
        {
            await tx.RollbackAsync();
            throw new InvalidOperationException(
                $"La factura '{dto.Factura?.Trim()}' ya está registrada. No se puede repetir.");
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    public async Task<bool> ActualizarDocumentoAsync(EntradaDTO dto)
    {
        if (!_sesion.VeTodasLasDependencias)
            dto.DependenciaId = _sesion.DependenciaId;

        if (dto.DependenciaId == null)
            throw new InvalidOperationException("El centro de costos es obligatorio.");

        if (dto.BodegaId == null || dto.BodegaId <= 0)
            throw new InvalidOperationException("La bodega es obligatoria.");

        if (string.IsNullOrWhiteSpace(dto.Factura))
            throw new InvalidOperationException("El número de factura es obligatorio.");

        if ((dto.ProveedorId is null || dto.ProveedorId <= 0) && string.IsNullOrWhiteSpace(dto.Proveedor))
            throw new InvalidOperationException("El proveedor es obligatorio.");

        const string sql =
            "UPDATE entradas SET " +
            "fecha = @Fecha, tipo_fuente = @TipoFuente, proveedor = @Proveedor, " +
            "proveedor_id = @ProveedorId, proveedor_nit = @ProveedorNit, " +
            "factura = @Factura, orden_compra = @OrdenCompra, " +
            "fecha_expedicion = @FechaExpedicion, fecha_vencimiento = @FechaVencimiento, " +
            "valor_factura = @ValorFactura, dependencia_id = @DependenciaId, " +
            "bodega_id = @BodegaId, recibe = @Recibe, observaciones = @Observaciones " +
            "WHERE id = @Id AND estado = 'BORRADOR';";

        using var cn = new NpgsqlConnection(_cs);
        await cn.OpenAsync();

        // ── NUEVO: la factura no se puede repetir ──
        await ValidarFacturaUnicaAsync(cn, null, dto, dto.Id);

        int filas;
        try
        {
            filas = await cn.ExecuteAsync(sql, new
            {
                dto.Id,
                Fecha = dto.Fecha ?? DateTime.Today,
                dto.TipoFuente,
                dto.Proveedor,
                dto.ProveedorId,
                dto.ProveedorNit,
                dto.Factura,
                dto.OrdenCompra,
                FechaExpedicion = dto.FechaExpedicion?.Date,
                FechaVencimiento = dto.FechaVencimiento?.Date,
                dto.ValorFactura,
                dto.DependenciaId,
                dto.BodegaId,
                dto.Recibe,
                dto.Observaciones
            });
        }
        catch (PostgresException pg) when (pg.SqlState == "23505" &&
                                           pg.ConstraintName == "ux_entradas_factura")
        {
            throw new InvalidOperationException(
                $"La factura '{dto.Factura.Trim()}' ya está registrada. No se puede repetir.");
        }

        if (filas == 0)
            throw new InvalidOperationException("La entrada no está en borrador o no existe; no se puede modificar.");

        return true;
    }

    public async Task<int> AgregarLineaAsync(int entradaId, EntradaDetalleDTO linea)
    {
        if (linea.BienId <= 0)
            throw new InvalidOperationException("Debe seleccionar un bien.");
        if (linea.Cantidad <= 0)
            throw new InvalidOperationException("La cantidad debe ser mayor a cero.");
        if (linea.ValorUnitario <= 0)
            throw new InvalidOperationException("El valor unitario debe ser mayor a cero.");

        using var cn = new NpgsqlConnection(_cs);
        await cn.OpenAsync();
        using var tx = await cn.BeginTransactionAsync();

        try
        {
            var cab = await cn.QueryFirstOrDefaultAsync<dynamic>(
                "SELECT id, estado, bodega_id FROM entradas WHERE id = @Id FOR UPDATE;",
                new { Id = entradaId }, tx);

            if (cab is null)
                throw new InvalidOperationException("La entrada no existe.");

            var estado = (string)cab.estado;

            if (string.Equals(estado, "ANULADA", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("No se puede modificar una entrada anulada.");

            if (!string.Equals(estado, "BORRADOR", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Solo se puede modificar una entrada en estado BORRADOR.");

            var detalleId = await InsertarLineaAsync(cn, tx, entradaId, linea,
                (int?)cab.bodega_id);

            await RecalcularTotalAsync(cn, tx, entradaId);
            await tx.CommitAsync();
            return detalleId;
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    public async Task EliminarLineaAsync(int detalleId, string motivo)
    {
        using var cn = new NpgsqlConnection(_cs);
        await cn.OpenAsync();
        using var tx = await cn.BeginTransactionAsync();

        try
        {
            var det = await cn.QueryFirstOrDefaultAsync<dynamic>(
                "SELECT entrada_id FROM entradas_detalle WHERE id = @Id;",
                new { Id = detalleId }, tx);

            if (det is null)
                throw new InvalidOperationException("La línea no existe.");

            int entradaId = (int)det.entrada_id;

            var cab = await cn.QueryFirstOrDefaultAsync<dynamic>(
                "SELECT estado FROM entradas WHERE id = @Id FOR UPDATE;",
                new { Id = entradaId }, tx);

            if (cab is null)
                throw new InvalidOperationException("La entrada no existe.");

            var estado = (string)cab.estado;

            if (string.Equals(estado, "ANULADA", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("No se puede modificar una entrada anulada.");

            if (!string.Equals(estado, "BORRADOR", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Solo se puede modificar una entrada en estado BORRADOR.");

            await cn.ExecuteAsync("DELETE FROM entradas_detalle WHERE id = @Id;",
                new { Id = detalleId }, tx);

            await RecalcularTotalAsync(cn, tx, entradaId);
            await tx.CommitAsync();
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    public async Task<IReadOnlyList<EntradaDetalleDTO>> BuscarBienesPorCodigosAsync(IEnumerable<string> codigos)
    {
        var lista = (codigos ?? Enumerable.Empty<string>())
            .Where(c => !string.IsNullOrWhiteSpace(c))
            .Select(c => c.Trim())
            .Distinct()
            .ToArray();

        if (lista.Length == 0) return Array.Empty<EntradaDetalleDTO>();

        const string sql = @"
            SELECT b.id AS BienId,
                   b.codigo AS BienCodigo,
                   b.nombre AS BienNombre,
                   b.nombre AS Descripcion,
                   b.unidad_medida AS UnidadMedida,
                   COALESCE(b.stock_actual, 0) AS StockActual,
                   COALESCE(NULLIF(b.cpp_actual, 0), b.valor_adquisicion, 0) AS ValorUnitario,
                   b.tipo_bien AS TipoBien
            FROM bienes b
            WHERE b.activo = TRUE
              AND b.codigo = ANY(@Codigos);";

        using var cn = new NpgsqlConnection(_cs);
        var r = await cn.QueryAsync<EntradaDetalleDTO>(sql, new { Codigos = lista });
        return r.ToList();
    }

    public async Task<IReadOnlyList<EntradaDetalleDTO>> BuscarBienesPorSufijoAsync(string sufijo, int limite = 10)
    {
        if (string.IsNullOrWhiteSpace(sufijo)) return Array.Empty<EntradaDetalleDTO>();

        const string sql = @"
            SELECT b.id AS BienId,
                   b.codigo AS BienCodigo,
                   b.nombre AS BienNombre,
                   b.nombre AS Descripcion,
                   b.unidad_medida AS UnidadMedida,
                   COALESCE(b.stock_actual, 0) AS StockActual,
                   COALESCE(NULLIF(b.cpp_actual, 0), b.valor_adquisicion, 0) AS ValorUnitario,
                   b.tipo_bien AS TipoBien
            FROM bienes b
            WHERE b.activo = TRUE
              AND b.codigo LIKE '%' || @Sufijo
            ORDER BY b.codigo
            LIMIT @Limite;";

        using var cn = new NpgsqlConnection(_cs);
        var r = await cn.QueryAsync<EntradaDetalleDTO>(sql, new { Sufijo = sufijo.Trim(), Limite = limite });
        return r.ToList();
    }

    public async Task<int> ImportarLineasAsync(int entradaId, IEnumerable<EntradaDetalleDTO> lineas)
    {
        var lista = (lineas ?? Enumerable.Empty<EntradaDetalleDTO>())
            .Where(l => l.BienId > 0 && l.Cantidad > 0)
            .ToList();

        if (lista.Count == 0) return 0;

        using var cn = new NpgsqlConnection(_cs);
        await cn.OpenAsync();
        using var tx = await cn.BeginTransactionAsync();

        try
        {
            var estado = await cn.QueryFirstOrDefaultAsync<string>(
                "SELECT estado FROM entradas WHERE id = @Id FOR UPDATE;",
                new { Id = entradaId }, tx);

            if (estado is null)
                throw new InvalidOperationException("La entrada no existe.");

            if (!string.Equals(estado, "BORRADOR", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Solo se puede importar sobre una entrada en BORRADOR.");

            foreach (var l in lista)
            {
                var filas = await cn.ExecuteAsync(@"
INSERT INTO entradas_detalle
    (entrada_id, bien_id, descripcion, anexo, tipo_bien, cantidad, valor_unitario, iva)
SELECT @EntradaId, b.id,
       COALESCE(NULLIF(@Descripcion, ''), b.nombre),
       @Anexo, b.tipo_bien,
       @Cantidad, @ValorUnitario, @Iva
FROM bienes b
WHERE b.id = @BienId;",
                    new
                    {
                        EntradaId = entradaId,
                        l.BienId,
                        Descripcion = l.Descripcion ?? string.Empty,
                        l.Anexo,
                        Cantidad = (int)l.Cantidad,
                        l.ValorUnitario,
                        Iva = l.Iva
                    }, tx);

                if (filas == 0)
                    throw new InvalidOperationException($"El artículo con id {l.BienId} no existe en el catálogo.");
            }

            await RecalcularTotalAsync(cn, tx, entradaId);
            await tx.CommitAsync();
            return lista.Count;
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    public async Task AprobarAsync(int id)
    {
        using var cn = new NpgsqlConnection(_cs);
        await cn.OpenAsync();
        using var tx = await cn.BeginTransactionAsync();

        try
        {
            var cab = await cn.QueryFirstOrDefaultAsync<dynamic>(
                "SELECT estado, numero, anio, fecha, dependencia_id, bodega_id, factura, orden_compra, " +
                "proveedor_id, proveedor, valor_factura " +
                "FROM entradas WHERE id = @Id FOR UPDATE;",
                new { Id = id }, tx);

            if (cab is null)
                throw new InvalidOperationException("La entrada no existe.");

            var estado = (string)cab.estado;

            if (string.Equals(estado, "APROBADA", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("La entrada ya está aprobada.");

            if (string.Equals(estado, "ANULADA", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("No se puede aprobar una entrada anulada.");

            if (cab.dependencia_id is null || cab.dependencia_id is DBNull)
                throw new InvalidOperationException("La entrada está incompleta: falta el centro de costos.");

            if (cab.bodega_id is null || cab.bodega_id is DBNull)
                throw new InvalidOperationException("La entrada está incompleta: falta asignar la bodega.");

            if (cab.factura is null || cab.factura is DBNull || string.IsNullOrWhiteSpace((string)cab.factura))
                throw new InvalidOperationException("La entrada está incompleta: falta el número de factura.");

            int? provId = (cab.proveedor_id is null || cab.proveedor_id is DBNull)
                ? (int?)null
                : (int)cab.proveedor_id;

            string? provNombre = (cab.proveedor is null || cab.proveedor is DBNull)
                ? null
                : (string)cab.proveedor;

            if ((provId is null || provId <= 0) && string.IsNullOrWhiteSpace(provNombre))
                throw new InvalidOperationException("La entrada está incompleta: falta el proveedor.");

            var lineas = (await cn.QueryAsync<dynamic>(
                "SELECT bien_id, tipo_bien, cantidad, valor_unitario, iva, valor_total, descripcion " +
                "FROM entradas_detalle WHERE entrada_id = @Id;",
                new { Id = id }, tx)).ToList();

            if (lineas.Count == 0)
                throw new InvalidOperationException(
                    "La entrada está incompleta: no tiene ítems. Agrega al menos una línea antes de aprobar.");

            decimal valorFactura = (cab.valor_factura is null || cab.valor_factura is DBNull)
                ? 0m : (decimal)cab.valor_factura;

            decimal totalLineas = 0m;
            foreach (var l in lineas)
            {
                int cantLinea = (l.cantidad is null || l.cantidad is DBNull) ? 0 : (int)l.cantidad;
                decimal vuLinea = (l.valor_unitario is null || l.valor_unitario is DBNull)
                    ? 0m : (decimal)l.valor_unitario;
                totalLineas += cantLinea * vuLinea;
            }
            totalLineas = Math.Round(totalLineas, 2);

            if (valorFactura <= 0)
                throw new InvalidOperationException("La entrada está incompleta: falta el valor factura.");

            if (Math.Abs(Math.Round(valorFactura, 2) - totalLineas) > 0.01m)
                throw new InvalidOperationException(
                    $"La entrada está incompleta: el valor factura ({valorFactura:N2}) no coincide con el total de los ítems ({totalLineas:N2}).");

            foreach (var l in lineas)
            {
                int bienIdLinea = (l.bien_id is null || l.bien_id is DBNull) ? 0 : (int)l.bien_id;
                string tipoBienLinea = (l.tipo_bien is null || l.tipo_bien is DBNull)
                    ? string.Empty
                    : ((string)l.tipo_bien).ToLowerInvariant();

                int cantidad = (int)l.cantidad;
                string desc = (string?)l.descripcion ?? "sin descripción";

                if (bienIdLinea <= 0)
                    throw new InvalidOperationException(
                        $"La entrada está incompleta: la línea '{desc}' no tiene un artículo asociado.");

                if (tipoBienLinea != "consumo" && tipoBienLinea != "devolutivo")
                    throw new InvalidOperationException(
                        $"La entrada está incompleta: la línea '{desc}' no tiene tipo de bien válido.");

                if (cantidad <= 0)
                    throw new InvalidOperationException(
                        $"La entrada está incompleta: la línea '{desc}' tiene cantidad inválida ({cantidad}).");

                decimal vu = (l.valor_unitario is null || l.valor_unitario is DBNull)
                    ? 0m : (decimal)l.valor_unitario;
                decimal vt = (l.valor_total is null || l.valor_total is DBNull)
                    ? 0m : (decimal)l.valor_total;

                if (vu <= 0 && vt <= 0)
                    throw new InvalidOperationException(
                        $"La entrada está incompleta: la línea '{desc}' no tiene costo unitario (no se permiten valores en cero).");
            }

            string obs = "Entrada N° " + cab.numero + "/" + cab.anio;
            int? dep = (int?)cab.dependencia_id;

            foreach (var l in lineas)
            {
                int cantidad = (int)l.cantidad;

                if ((string)l.tipo_bien == "consumo")
                {
                    decimal costoConIva = cantidad > 0
                        ? Math.Round((decimal)l.valor_total / cantidad, 6)
                        : (decimal)l.valor_unitario;

                    await RegistrarMovimientoAsync(cn, tx, (int)l.bien_id, id,
                        "entrada", cantidad, costoConIva, dep, obs);
                }
                else
                {
                    await cn.ExecuteAsync(
        "UPDATE bienes SET " +
        "cantidad = COALESCE(cantidad, 0) + @Cantidad, " +
        "stock_actual = COALESCE(stock_actual, 0) + @Cantidad, " +
        "dependencia_id = COALESCE(dependencia_id, @DependenciaId), " +
        "valor_adquisicion = COALESCE(NULLIF(valor_adquisicion, 0), @ValorUnitario), " +
        "fecha_adquisicion = COALESCE(fecha_adquisicion, @Fecha), " +
        "updated_at = NOW() WHERE id = @BienId;",
        new
        {
            Cantidad = cantidad,
            BienId = (int)l.bien_id,
            DependenciaId = dep,
            ValorUnitario = (decimal)l.valor_unitario,

            Fecha = ((DateOnly)cab.fecha).ToDateTime(TimeOnly.MinValue)

        }, tx);

                }
            }

            await cn.ExecuteAsync(
                "UPDATE entradas SET estado = 'APROBADA' WHERE id = @Id;",
                new { Id = id }, tx);

            // Genera una placa por cada unidad de las líneas devolutivas (idempotente).
            await cn.ExecuteAsync(
                "SELECT public.fn_generar_placas_entrada(@EntradaId);",
                new { EntradaId = id }, tx);

            await tx.CommitAsync();
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }


    public async Task AnularAsync(int id, string motivo)
    {
        if (string.IsNullOrWhiteSpace(motivo))
            throw new InvalidOperationException("El motivo de la anulación es obligatorio.");

        using var cn = new NpgsqlConnection(_cs);
        await cn.OpenAsync();
        using var tx = await cn.BeginTransactionAsync();

        try
        {
            var cab = await cn.QueryFirstOrDefaultAsync<dynamic>(
                "SELECT estado, numero, anio, dependencia_id FROM entradas WHERE id = @Id FOR UPDATE;",
                new { Id = id }, tx);

            if (cab is null)
                throw new InvalidOperationException("La entrada no existe.");

            var estado = (string)cab.estado;

            if (string.Equals(estado, "ANULADA", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("La entrada ya está anulada.");

            bool estabaAprobada = string.Equals(estado, "APROBADA", StringComparison.OrdinalIgnoreCase);

            if (estabaAprobada)
            {
                var lineas = (await cn.QueryAsync<dynamic>(
                    "SELECT bien_id, tipo_bien, cantidad, valor_unitario " +
                    "FROM entradas_detalle WHERE entrada_id = @Id;",
                    new { Id = id }, tx)).ToList();

                string referencia = "Anulación entrada N° " + cab.numero + "/" + cab.anio + ": " + motivo;

                foreach (var l in lineas)
                {
                    if ((string)l.tipo_bien == "consumo")
                    {
                        await RegistrarMovimientoAsync(cn, tx, (int)l.bien_id, id,
                            "salida", (int)l.cantidad, (decimal)l.valor_unitario,
                            (int?)cab.dependencia_id, referencia);
                    }
                    else
                    {
                        await cn.ExecuteAsync(
                            "UPDATE bienes SET " +
                            "cantidad = GREATEST(COALESCE(cantidad, 0) - @Cantidad, 0), " +
                            "stock_actual = GREATEST(COALESCE(stock_actual, 0) - @Cantidad, 0), " +
                            "updated_at = NOW() WHERE id = @BienId;",
                            new { Cantidad = (int)l.cantidad, BienId = (int)l.bien_id }, tx);
                    }
                }

                var noEnBodega = await cn.ExecuteScalarAsync<int>(
                    "SELECT COUNT(*)::int FROM placas WHERE entrada_id = @Id AND estado <> 'en_bodega';",
                    new { Id = id }, tx);

                if (noEnBodega > 0)
                    throw new InvalidOperationException(
                        "No se puede anular la entrada: hay placas que no están en bodega.");

                await cn.ExecuteAsync(
                    "UPDATE placas SET estado = 'anulada', updated_at = NOW() " +
                    "WHERE entrada_id = @Id AND estado = 'en_bodega';",
                    new { Id = id }, tx);
            }

            await cn.ExecuteAsync(
                "UPDATE entradas SET estado = 'ANULADA', " +
                "observaciones = COALESCE(observaciones, '') || ' | ANULADA: ' || @Motivo " +
                "WHERE id = @Id;",
                new { Id = id, Motivo = motivo }, tx);

            await tx.CommitAsync();
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    public async Task<IEnumerable<ProveedorDTO>> BuscarProveedoresAsync(string? filtro, int limite = 20)
    {
        const string sql = @"
            SELECT id AS Id, nit AS Nit, nombre AS Nombre
            FROM proveedores
            WHERE activo IS TRUE
              AND (@Filtro IS NULL OR nit ILIKE @Filtro OR nombre ILIKE @Filtro)
            ORDER BY nombre
            LIMIT @Limite;";

        using var cn = new NpgsqlConnection(_cs);
        return await cn.QueryAsync<ProveedorDTO>(sql, new
        {
            Filtro = string.IsNullOrWhiteSpace(filtro) ? null : "%" + filtro.Trim() + "%",
            Limite = limite
        });
    }

    public async Task<List<PlacaEntradaDTO>> ObtenerPlacasDeEntradaAsync(int entradaId)
    {
        const string sql = @"
            SELECT p.id                AS Id,
                   p.placa             AS Placa,
                   p.bien_id           AS BienId,
                   b.codigo            AS BienCodigo,
                   b.nombre            AS BienNombre,
                   p.valor_adquisicion AS ValorAdquisicion,
                   p.serie             AS Serie,
                   p.estado            AS Estado
              FROM placas p
              JOIN bienes b ON b.id = p.bien_id
             WHERE p.entrada_id = @EntradaId
             ORDER BY p.id;";

        using var cn = new NpgsqlConnection(_cs);
        return (await cn.QueryAsync<PlacaEntradaDTO>(sql, new { EntradaId = entradaId })).ToList();
    }

    public async Task<ResultadoPaginado<EntradaDetalleDTO>> BuscarArticulosParaEntradaAsync(
        string? filtro, string? tipoBien, int pagina = 1, int tamano = 15)
    {
        if (pagina < 1) pagina = 1;
        if (tamano < 1) tamano = 15;
        if (tamano > 100) tamano = 100;

        var condiciones = new List<string> { "b.activo = TRUE" };
        var p = new DynamicParameters();

        if (!_sesion.EsSuperAdmin && _sesion.InstitucionId > 0)
        {
            condiciones.Add("b.institucion_id = @InstitucionId");
            p.Add("InstitucionId", _sesion.InstitucionId);
        }

        if (!string.IsNullOrWhiteSpace(filtro))
        {
            condiciones.Add("(b.codigo ILIKE @Buscar OR b.nombre ILIKE @Buscar)");
            p.Add("Buscar", "%" + filtro.Trim() + "%");
        }

        if (!string.IsNullOrWhiteSpace(tipoBien))
        {
            condiciones.Add("b.tipo_bien = @TipoBien");
            p.Add("TipoBien", tipoBien);
        }

        var where = string.Join(" AND ", condiciones);

        var sqlCount = "SELECT COUNT(*) FROM bienes b WHERE " + where + ";";

        var sqlData =
            "SELECT b.id AS BienId, b.codigo AS BienCodigo, b.nombre AS BienNombre, " +
            "b.nombre AS Descripcion, b.unidad_medida AS UnidadMedida, " +
            "COALESCE(b.stock_actual, 0) AS StockActual, " +
            "COALESCE(NULLIF(b.cpp_actual, 0), b.valor_adquisicion, 0) AS ValorUnitario, " +
            "b.tipo_bien AS TipoBien " +
            "FROM bienes b WHERE " + where +
            " ORDER BY b.nombre LIMIT @Tamano OFFSET @Offset;";

        p.Add("Tamano", tamano);
        p.Add("Offset", (pagina - 1) * tamano);

        using var cn = new NpgsqlConnection(_cs);
        var total = await cn.ExecuteScalarAsync<int>(sqlCount, p);
        var items = (await cn.QueryAsync<EntradaDetalleDTO>(sqlData, p)).ToList();

        return new ResultadoPaginado<EntradaDetalleDTO>
        {
            Items = items,
            TotalRegistros = total,
            PaginaActual = pagina,
            TamanoPagina = tamano
        };
    }

    private static async Task ValidarFacturaUnicaAsync(
        NpgsqlConnection cn, NpgsqlTransaction? tx, EntradaDTO dto, int idExcluir)
    {
        if (string.IsNullOrWhiteSpace(dto.Factura)) return;

        const string sql = @"
            SELECT EXISTS(
                SELECT 1
                FROM entradas
                WHERE UPPER(BTRIM(COALESCE(factura, ''))) = UPPER(BTRIM(CAST(@Factura AS text)))
                  AND id <> @Id
                  AND UPPER(COALESCE(estado, '')) <> 'ANULADA');";

        var repetida = await cn.ExecuteScalarAsync<bool>(sql,
            new { Factura = dto.Factura.Trim(), Id = idExcluir }, tx);

        if (repetida)
            throw new InvalidOperationException(
                $"La factura '{dto.Factura.Trim()}' ya está registrada en otra entrada. " +
                "El número de factura no se puede repetir.");
    }

    private async Task<int> InsertarLineaAsync(
        NpgsqlConnection cn, NpgsqlTransaction tx,
        int entradaId, EntradaDetalleDTO linea, int? bodegaId)
    {
        var info = await cn.QueryFirstOrDefaultAsync<dynamic>(
            "SELECT tipo_bien, categoria_id, nombre FROM bienes WHERE id = @BienId;",
            new { linea.BienId }, tx);

        if (info is null)
            throw new InvalidOperationException("El bien " + linea.BienId + " no existe en el catálogo.");

        string tipoBien = (string)info.tipo_bien;
        int? categoriaId = (int?)info.categoria_id;
        string nombreBien = (string)info.nombre;
        int cantidad = (int)linea.Cantidad;

        if (cantidad <= 0)
            throw new InvalidOperationException("La cantidad debe ser mayor que cero.");

        if (linea.ValorUnitario <= 0)
            throw new InvalidOperationException(
                $"El ítem '{nombreBien}' no tiene valor unitario: no se puede guardar con valor en cero.");

        return await cn.ExecuteScalarAsync<int>(
            "INSERT INTO entradas_detalle " +
            "(entrada_id, bien_id, categoria_id, descripcion, anexo, tipo_bien, " +
            " cantidad, valor_unitario, iva) " +
            "VALUES (@EntradaId, @BienId, @CategoriaId, @Descripcion, @Anexo, @TipoBien, " +
            " @Cantidad, @ValorUnitario, @Iva) " +
            "RETURNING id;",
            new
            {
                EntradaId = entradaId,
                linea.BienId,
                CategoriaId = categoriaId,
                Descripcion = string.IsNullOrWhiteSpace(linea.Descripcion) ? nombreBien : linea.Descripcion,
                Anexo = string.IsNullOrWhiteSpace(linea.Anexo) ? null : linea.Anexo.Trim(),
                TipoBien = tipoBien,
                Cantidad = cantidad,
                linea.ValorUnitario,
                linea.Iva
            }, tx);
    }

    private async Task RecalcularTotalAsync(NpgsqlConnection cn, NpgsqlTransaction tx, int entradaId)
    {
        await cn.ExecuteAsync(
            "UPDATE entradas SET valor_total = COALESCE(" +
            "(SELECT SUM(valor_total) FROM entradas_detalle WHERE entrada_id = @Id), 0) " +
            "WHERE id = @Id;",
            new { Id = entradaId }, tx);
    }

    private async Task RegistrarMovimientoAsync(
        NpgsqlConnection cn, NpgsqlTransaction tx,
        int bienId, int? entradaId, string tipoMovimiento,
        int cantidad, decimal valorUnitario, int? dependenciaId, string observacion)
    {
        if (tipoMovimiento != "entrada" && tipoMovimiento != "salida")
            throw new InvalidOperationException("Tipo de movimiento inválido.");

        var bien = await cn.QueryFirstOrDefaultAsync<dynamic>(
            "SELECT id, COALESCE(stock_actual,0) AS stock_actual, COALESCE(cpp_actual,0) AS cpp_actual, " +
            "COALESCE(valor_stock,0) AS valor_stock, institucion_id, dependencia_id, tipo_bien " +
            "FROM bienes WHERE id = @BienId AND activo = TRUE FOR UPDATE;",
            new { BienId = bienId }, tx);

        if (bien is null)
            throw new InvalidOperationException("El bien " + bienId + " no existe o está inactivo.");

        if (!string.Equals((string)bien.tipo_bien, "consumo", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(
                "El Kárdex solo admite bienes de consumo. El bien " + bienId +
                " es de tipo " + (string)bien.tipo_bien + ".");

        decimal saldoCantAnterior = (decimal)bien.stock_actual;
        decimal saldoValAnterior = (decimal)bien.valor_stock;
        decimal cppAnterior = (decimal)bien.cpp_actual;

        decimal cant = cantidad;
        bool esEntrada = tipoMovimiento == "entrada";

        decimal costoUnitario = esEntrada
            ? Math.Round(valorUnitario > 0 ? valorUnitario : cppAnterior, 6)
            : cppAnterior;

        decimal saldoCantNuevo;
        decimal saldoValNuevo;
        decimal cppNuevo;

        if (esEntrada)
        {
            saldoCantNuevo = saldoCantAnterior + cant;
            saldoValNuevo = Math.Round(saldoValAnterior + (cant * costoUnitario), 2);
            cppNuevo = saldoCantNuevo > 0
                ? Math.Round(saldoValNuevo / saldoCantNuevo, 6)
                : 0;
        }
        else
        {
            if (cant > saldoCantAnterior)
                throw new InvalidOperationException(
                    "El movimiento dejaría el stock del bien " + bienId + " en negativo.");

            saldoCantNuevo = saldoCantAnterior - cant;
            saldoValNuevo = Math.Round(saldoCantNuevo * cppAnterior, 2);
            cppNuevo = cppAnterior;
        }

        decimal valorMovimiento = Math.Round(cant * costoUnitario, 2);

        var fecha = DateTime.Today;
        short anio = (short)fecha.Year;
        string periodo = fecha.ToString("yyyyMM");

        string referencia = string.IsNullOrWhiteSpace(observacion)
            ? (esEntrada ? "Entrada de almacén" : "Salida de almacén")
            : observacion;

        if (referencia.Length > 100) referencia = referencia.Substring(0, 100);

        int institucionId = (int?)bien.institucion_id ?? _sesion.InstitucionId;

        int dependenciaFinal = dependenciaId
                               ?? (int?)bien.dependencia_id
                               ?? _sesion.DependenciaId
                               ?? 0;

        if (dependenciaFinal <= 0)
            throw new InvalidOperationException("No se pudo determinar la dependencia del movimiento.");

        await cn.ExecuteAsync(@"
            INSERT INTO kardex
                (bien_id, institucion_id, dependencia_id, tipo_movimiento,
                 fecha_movimiento, cantidad, costo_unitario, valor_movimiento,
                 saldo_cantidad, saldo_valor, cpp,
                 documento_referencia, documento_tipo, observaciones,
                 anio, consecutivo, periodo, usuario_registra_id, origen_tipo, origen_id)
            VALUES
                (@BienId, @InstitucionId, @DependenciaId, @TipoMovimiento,
                 @FechaMovimiento, @Cantidad, @CostoUnitario, @ValorMovimiento,
                 @SaldoCantidad, @SaldoValor, @Cpp,
                 @DocumentoReferencia, @DocumentoTipo, @Observaciones,
                 @Anio, fn_kardex_siguiente_consecutivo(@InstitucionId, @Anio),
                 @Periodo, @UsuarioId, @OrigenTipo, @OrigenId);",
            new
            {
                BienId = bienId,
                InstitucionId = institucionId,
                DependenciaId = dependenciaFinal,
                TipoMovimiento = esEntrada ? "ENTRADA" : "SALIDA",
                FechaMovimiento = fecha,
                Cantidad = cant,
                CostoUnitario = costoUnitario,
                ValorMovimiento = valorMovimiento,
                SaldoCantidad = saldoCantNuevo,
                SaldoValor = saldoValNuevo,
                Cpp = cppNuevo,
                DocumentoReferencia = referencia,
                DocumentoTipo = esEntrada ? "ENTRADA" : "SALIDA",
                Observaciones = observacion,
                Anio = anio,
                Periodo = periodo,
                UsuarioId = _sesion.UsuarioActual?.Id,
                OrigenTipo = esEntrada ? "ENTRADA" : "SALIDA",
                OrigenId = entradaId
            }, tx);

        await cn.ExecuteAsync(
            "UPDATE bienes SET stock_actual = @Saldo, cpp_actual = @Cpp, " +
            "valor_stock = @ValorStock, dependencia_id = COALESCE(dependencia_id, @DependenciaId), " +
            "updated_at = NOW() WHERE id = @BienId;",
            new
            {
                Saldo = saldoCantNuevo,
                Cpp = cppNuevo,
                ValorStock = saldoValNuevo,
                DependenciaId = dependenciaFinal,
                BienId = bienId
            }, tx);
    }
}
