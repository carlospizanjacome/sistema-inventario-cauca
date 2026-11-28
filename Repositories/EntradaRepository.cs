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
        "p.nit AS ProveedorNit, p.nombre AS ProveedorNombre, " +
        "e.factura AS Factura, " +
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

    // ═══════════════════════════════════════════════════════════
    // LISTADO
    // ═══════════════════════════════════════════════════════════
    public async Task<ResultadoPaginado<EntradaDTO>> ObtenerPaginadoAsync(
        int pagina = 1, int tamano = 25, string? filtroTexto = null)
    {
        if (pagina < 1) pagina = 1;
        if (tamano < 1) tamano = 25;
        if (tamano > 200) tamano = 200;

        var (filtro, p) = ConstruirFiltros("e");
        var condiciones = new List<string> { "e.estado <> 'anulada'" };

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
        var condiciones = new List<string> { "e.estado <> 'anulada'" };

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

    // ═══════════════════════════════════════════════════════════
    // DETALLE
    // ═══════════════════════════════════════════════════════════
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

    // ═══════════════════════════════════════════════════════════
    // CREAR DOCUMENTO: cabecera + líneas + efectos de inventario
    // ═══════════════════════════════════════════════════════════
    public async Task<int> CrearDocumentoAsync(EntradaDTO dto)
    {
        if (!_sesion.VeTodasLasDependencias)
            dto.DependenciaId = _sesion.DependenciaId;

        if (dto.DependenciaId == null)
            throw new InvalidOperationException("El centro de costos es obligatorio.");

        if (dto.BodegaId == null || dto.BodegaId <= 0)
            throw new InvalidOperationException("La bodega es obligatoria.");

        if (dto.Fecha == null)
            throw new InvalidOperationException("La fecha es obligatoria.");

        if (dto.Lineas is null || dto.Lineas.Count == 0)
            throw new InvalidOperationException("Debe agregar al menos un ítem a la entrada.");

        foreach (var l in dto.Lineas)
        {
            if (l.BienId <= 0)
                throw new InvalidOperationException("Hay líneas sin bien seleccionado.");
            if (l.Cantidad <= 0)
                throw new InvalidOperationException("Cantidad inválida en '" + l.Descripcion + "'.");
        }

        var total = Math.Round(dto.Lineas.Sum(l => l.ValorTotal), 2);
        var anio = dto.Anio > 0 ? dto.Anio : DateTime.Today.Year;

        using var cn = new NpgsqlConnection(_cs);
        await cn.OpenAsync();
        using var tx = await cn.BeginTransactionAsync();

        try
        {
            var numero = dto.Numero.GetValueOrDefault(0) > 0
                ? dto.Numero!.Value
                : await cn.ExecuteScalarAsync<int>(
                    "SELECT COALESCE(MAX(numero), 0) + 1 FROM entradas WHERE anio = @Anio;",
                    new { Anio = anio }, tx);

            const string sqlCabecera =
                "INSERT INTO entradas " +
                "(numero, anio, fecha, tipo_fuente, proveedor, proveedor_id, factura, " +
                " fecha_expedicion, fecha_vencimiento, valor_factura, valor_total, " +
                " dependencia_id, bodega_id, recibe, observaciones, estado, usuario_id) " +
                "VALUES (@Numero, @Anio, @Fecha, @TipoFuente, @Proveedor, @ProveedorId, @Factura, " +
                " @FechaExpedicion, @FechaVencimiento, @ValorFactura, @ValorTotal, " +
                " @DependenciaId, @BodegaId, @Recibe, @Observaciones, 'registrada', @UsuarioId) " +
                "RETURNING id;";

            var entradaId = await cn.ExecuteScalarAsync<int>(sqlCabecera, new
            {
                Numero = numero,
                Anio = anio,
                Fecha = dto.Fecha.Value.Date,
                dto.TipoFuente,
                dto.Proveedor,
                dto.ProveedorId,
                dto.Factura,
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
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    // ═══════════════════════════════════════════════════════════
    // ACTUALIZAR: solo cabecera
    // ═══════════════════════════════════════════════════════════
    public async Task<bool> ActualizarDocumentoAsync(EntradaDTO dto)
    {
        if (!_sesion.VeTodasLasDependencias)
            dto.DependenciaId = _sesion.DependenciaId;

        if (dto.DependenciaId == null)
            throw new InvalidOperationException("El centro de costos es obligatorio.");

        if (dto.BodegaId == null || dto.BodegaId <= 0)
            throw new InvalidOperationException("La bodega es obligatoria.");

        const string sql =
            "UPDATE entradas SET " +
            "fecha = @Fecha, tipo_fuente = @TipoFuente, proveedor = @Proveedor, " +
            "proveedor_id = @ProveedorId, factura = @Factura, " +
            "fecha_expedicion = @FechaExpedicion, fecha_vencimiento = @FechaVencimiento, " +
            "valor_factura = @ValorFactura, dependencia_id = @DependenciaId, " +
            "bodega_id = @BodegaId, recibe = @Recibe, observaciones = @Observaciones " +
            "WHERE id = @Id AND estado <> 'anulada';";

        using var cn = new NpgsqlConnection(_cs);
        return await cn.ExecuteAsync(sql, new
        {
            dto.Id,
            Fecha = dto.Fecha ?? DateTime.Today,
            dto.TipoFuente,
            dto.Proveedor,
            dto.ProveedorId,
            dto.Factura,
            FechaExpedicion = dto.FechaExpedicion?.Date,
            FechaVencimiento = dto.FechaVencimiento?.Date,
            dto.ValorFactura,
            dto.DependenciaId,
            dto.BodegaId,
            dto.Recibe,
            dto.Observaciones
        }) > 0;
    }

    // ═══════════════════════════════════════════════════════════
    // AGREGAR / RETIRAR ÍTEM DE UN DOCUMENTO YA REGISTRADO
    // ═══════════════════════════════════════════════════════════
    public async Task<int> AgregarLineaAsync(int entradaId, EntradaDetalleDTO linea)
    {
        if (linea.BienId <= 0)
            throw new InvalidOperationException("Debe seleccionar un bien.");
        if (linea.Cantidad <= 0)
            throw new InvalidOperationException("La cantidad debe ser mayor a cero.");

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

            if (string.Equals((string)cab.estado, "anulada", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("No se puede modificar una entrada anulada.");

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
                "SELECT entrada_id, bien_id, tipo_bien, cantidad, valor_unitario " +
                "FROM entradas_detalle WHERE id = @Id;",
                new { Id = detalleId }, tx);

            if (det is null)
                throw new InvalidOperationException("La línea no existe.");

            int entradaId = (int)det.entrada_id;

            var cab = await cn.QueryFirstOrDefaultAsync<dynamic>(
                "SELECT estado, numero, anio, bodega_id FROM entradas WHERE id = @Id FOR UPDATE;",
                new { Id = entradaId }, tx);

            if (cab is null)
                throw new InvalidOperationException("La entrada no existe.");

            if (string.Equals((string)cab.estado, "anulada", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("No se puede modificar una entrada anulada.");

            if ((string)det.tipo_bien == "consumo")
            {
                await RegistrarMovimientoAsync(cn, tx, (int)det.bien_id, entradaId, "salida",
                    (int)det.cantidad, (decimal)det.valor_unitario, null,
                    "Retiro de ítem de entrada N° " + cab.numero + "/" + cab.anio + ": " + motivo);
            }
            else
            {
                await cn.ExecuteAsync(
                    "UPDATE bienes SET " +
                    "cantidad = GREATEST(COALESCE(cantidad, 0) - @Cantidad, 0), " +
                    "stock_actual = GREATEST(COALESCE(stock_actual, 0) - @Cantidad, 0), " +
                    "updated_at = NOW() WHERE id = @BienId;",
                    new { Cantidad = (int)det.cantidad, BienId = (int)det.bien_id }, tx);
            }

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

    // ═══════════════════════════════════════════════════════════
    // ANULAR
    // ═══════════════════════════════════════════════════════════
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
                "SELECT estado, numero, anio FROM entradas WHERE id = @Id FOR UPDATE;",
                new { Id = id }, tx);

            if (cab is null)
                throw new InvalidOperationException("La entrada no existe.");

            if (string.Equals((string)cab.estado, "anulada", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("La entrada ya está anulada.");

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
                        "salida", (int)l.cantidad, (decimal)l.valor_unitario, null, referencia);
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

            await cn.ExecuteAsync(
                "UPDATE entradas SET estado = 'anulada', " +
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


    // ═══════════════════════════════════════════════════════════
    // HELPERS
    // ═══════════════════════════════════════════════════════════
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

        var detalleId = await cn.ExecuteScalarAsync<int>(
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

        if (tipoBien == "consumo")
        {
            string obs = "Entrada de almacén";
            if (bodegaId.HasValue)
            {
                var cab = await cn.QueryFirstOrDefaultAsync<dynamic>(
                    "SELECT numero, anio FROM entradas WHERE id = @Id;", new { Id = entradaId }, tx);
                if (cab is not null) obs = "Entrada N° " + cab.numero + "/" + cab.anio;
            }

            await RegistrarMovimientoAsync(cn, tx, linea.BienId, entradaId, "entrada",
                cantidad, linea.ValorUnitario, null, obs);
        }
        else
        {
            await cn.ExecuteAsync(
                "UPDATE bienes SET " +
                "cantidad = COALESCE(cantidad, 0) + @Cantidad, " +
                "stock_actual = COALESCE(stock_actual, 0) + @Cantidad, " +
                "updated_at = NOW() WHERE id = @BienId;",
                new { Cantidad = cantidad, linea.BienId }, tx);
        }

        return detalleId;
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

        var saldoAnterior = await cn.ExecuteScalarAsync<int>(
            "SELECT COALESCE(SUM(CASE WHEN tipo_movimiento = 'entrada' THEN cantidad " +
            "WHEN tipo_movimiento = 'salida' THEN -cantidad ELSE 0 END), 0) " +
            "FROM movimientos_consumo WHERE bien_id = @BienId;",
            new { BienId = bienId }, tx);

        var nuevoSaldo = tipoMovimiento == "entrada"
            ? saldoAnterior + cantidad
            : saldoAnterior - cantidad;

        if (nuevoSaldo < 0)
            throw new InvalidOperationException(
                "El movimiento dejaría el stock de consumo del bien " + bienId + " en negativo.");

        const string sqlMovimiento =
            "INSERT INTO movimientos_consumo " +
            "(bien_id, fecha, tipo_movimiento, cantidad, valor_unitario, saldo, " +
            " entrada_id, dependencia_id, observacion, usuario_id) " +
            "VALUES (@BienId, CURRENT_DATE, @TipoMovimiento, @Cantidad, @ValorUnitario, @Saldo, " +
            " @EntradaId, @DependenciaId, @Observacion, @UsuarioId);";

        await cn.ExecuteAsync(sqlMovimiento, new
        {
            BienId = bienId,
            TipoMovimiento = tipoMovimiento,
            Cantidad = cantidad,
            ValorUnitario = valorUnitario,
            Saldo = nuevoSaldo,
            EntradaId = entradaId,
            DependenciaId = dependenciaId,
            Observacion = observacion,
            UsuarioId = _sesion.UsuarioActual?.Id
        }, tx);

        await cn.ExecuteAsync(
            "UPDATE bienes SET stock_actual = @Saldo, updated_at = NOW() WHERE id = @BienId;",
            new { Saldo = nuevoSaldo, BienId = bienId }, tx);
    }
}
