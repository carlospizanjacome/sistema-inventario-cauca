using Almacen.DTOs;
using Almacen.Helpers;
using Almacen.Interfaces;
using Almacen.Services;
using Dapper;
using Npgsql;

namespace Almacen.Repositories;

public class SolicitudRepository : ISolicitudRepository
{
    private readonly string _cs;
    private readonly UsuarioSesionService _sesion;

    public SolicitudRepository(IConfiguration cfg, UsuarioSesionService sesion)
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
        "SELECT s.id, s.numero AS Numero, s.anio AS Anio, " +
        "s.fecha_solicitud::timestamp AS FechaSolicitud, " +
        "s.dependencia_id AS DependenciaId, d.nombre AS DependenciaNombre, " +
        "s.oficina_id AS OficinaId, COALESCE(u.nombre, '') AS OficinaNombre, " +
        "s.funcionario_id AS FuncionarioId, f.cedula AS FuncionarioCedula, " +
        "f.nombre_completo AS FuncionarioNombre, s.cargo AS Cargo, " +
        "s.usuario_id AS UsuarioId, s.observaciones AS Observaciones, " +
        "s.estado AS Estado, s.created_at AS CreatedAt, " +
        "s.fecha_aprobacion::timestamp AS FechaAprobacion, " +
        "s.usuario_aprobacion_id AS UsuarioAprobacionId, " +
        "s.observaciones_aprobacion AS ObservacionesAprobacion, " +
        "COALESCE(t.lineas, 0) AS TotalLineas, " +
        "COALESCE(t.unidades, 0) AS TotalUnidades, " +
        "COALESCE(t.valor, 0) AS TotalValor " +
        "FROM solicitudes_bienes s " +
        "LEFT JOIN dependencias d ON d.id = s.dependencia_id " +
        "LEFT JOIN ubicaciones u ON u.id = s.oficina_id " +
        "LEFT JOIN funcionarios f ON f.id = s.funcionario_id " +
        "LEFT JOIN LATERAL (" +
        "  SELECT COUNT(*)::int AS lineas, " +
        "         COALESCE(SUM(x.cantidad), 0) AS unidades, " +
        "         COALESCE(SUM(x.cantidad * x.valor_unitario), 0) AS valor " +
        "  FROM solicitudes_bienes_detalle x WHERE x.solicitud_id = s.id" +
        ") t ON TRUE";

    private const string SelectLineas =
        "SELECT x.id AS Id, x.solicitud_id AS SolicitudId, x.bien_id AS BienId, " +
        "b.codigo AS Codigo, COALESCE(x.descripcion, b.nombre) AS Descripcion, " +
        "x.unidad_medida AS UnidadMedida, x.cantidad AS Cantidad, " +
        "x.valor_unitario AS ValorUnitario, " +
        "ROUND(x.cantidad * x.valor_unitario, 2) AS ValorTotal, " +
        "x.cantidad_entregada AS CantidadEntregada, " +
        "x.orden AS Orden, x.aprobada AS Aprobada, " +
        "x.cantidad_aprobada AS CantidadAprobada, " +
        "b.stock_actual AS StockActual, b.tipo_bien AS TipoBien " +
        "FROM solicitudes_bienes_detalle x " +
        "LEFT JOIN bienes b ON b.id = x.bien_id " +
        "WHERE x.solicitud_id = @Id ORDER BY x.orden, x.id";

    // ═══════════════════════════════════════════════════════════
    // LISTADO
    // ═══════════════════════════════════════════════════════════
    public async Task<ResultadoPaginado<SolicitudDTO>> ObtenerPaginadoAsync(
        int pagina = 1, int tamano = 25, string? filtroTexto = null)
    {
        if (pagina < 1) pagina = 1;
        if (tamano < 1) tamano = 25;
        if (tamano > 200) tamano = 200;

        var (filtro, p) = ConstruirFiltros("s");
        var condiciones = new List<string>();

        if (!string.IsNullOrWhiteSpace(filtroTexto))
        {
            condiciones.Add(
                "(CAST(s.numero AS TEXT) = @NumeroExacto " +
                "OR f.cedula ILIKE @Buscar " +
                "OR f.nombre_completo ILIKE @Buscar " +
                "OR d.nombre ILIKE @Buscar)");
            p.Add("Buscar", "%" + filtroTexto.Trim() + "%");
            p.Add("NumeroExacto", filtroTexto.Trim());
        }

        var where = condiciones.Count > 0 ? " AND " + string.Join(" AND ", condiciones) : "";
        p.Add("Tamano", tamano);
        p.Add("Offset", (pagina - 1) * tamano);

        var sqlCount =
            "SELECT COUNT(*) FROM solicitudes_bienes s " +
            "LEFT JOIN dependencias d ON d.id = s.dependencia_id " +
            "LEFT JOIN funcionarios f ON f.id = s.funcionario_id " +
            "WHERE 1=1 " + filtro + where + ";";

        var sqlData = BaseSelect + " WHERE 1=1 " + filtro + where +
                      " ORDER BY s.anio DESC, s.numero DESC LIMIT @Tamano OFFSET @Offset;";

        using var cn = new NpgsqlConnection(_cs);
        var total = await cn.ExecuteScalarAsync<int>(sqlCount, p);
        var items = (await cn.QueryAsync<SolicitudDTO>(sqlData, p)).ToList();

        return new ResultadoPaginado<SolicitudDTO>
        {
            Items = items,
            TotalRegistros = total,
            PaginaActual = pagina,
            TamanoPagina = tamano
        };
    }

    public async Task<ResultadoPaginado<SolicitudDTO>> ObtenerPaginadoConFiltrosAsync(
        FiltroSolicitudDTO filtro, int pagina = 1, int tamano = 25)
    {
        if (pagina < 1) pagina = 1;
        if (tamano < 1) tamano = 25;
        if (tamano > 200) tamano = 200;

        var (filtroSql, p) = ConstruirFiltros("s");
        var condiciones = new List<string>();

        if (!string.IsNullOrWhiteSpace(filtro.Texto))
        {
            condiciones.Add(
                "(CAST(s.numero AS TEXT) = @NumeroExacto " +
                "OR f.cedula ILIKE @Texto " +
                "OR f.nombre_completo ILIKE @Texto " +
                "OR d.nombre ILIKE @Texto)");
            p.Add("Texto", "%" + filtro.Texto.Trim() + "%");
            p.Add("NumeroExacto", filtro.Texto.Trim());
        }

        if (!string.IsNullOrWhiteSpace(filtro.Estado))
        {
            condiciones.Add("s.estado = @Estado");
            p.Add("Estado", filtro.Estado);
        }

        if (filtro.DependenciaId.HasValue)
        {
            condiciones.Add("s.dependencia_id = @FiltroDependenciaId");
            p.Add("FiltroDependenciaId", filtro.DependenciaId.Value);
        }

        if (filtro.FechaDesde.HasValue)
        {
            condiciones.Add("s.fecha_solicitud >= @FechaDesde");
            p.Add("FechaDesde", filtro.FechaDesde.Value.Date);
        }

        if (filtro.FechaHasta.HasValue)
        {
            condiciones.Add("s.fecha_solicitud <= @FechaHasta");
            p.Add("FechaHasta", filtro.FechaHasta.Value.Date);
        }

        var where = condiciones.Count > 0 ? " AND " + string.Join(" AND ", condiciones) : "";
        p.Add("Tamano", tamano);
        p.Add("Offset", (pagina - 1) * tamano);

        var sqlCount =
            "SELECT COUNT(*) FROM solicitudes_bienes s " +
            "LEFT JOIN dependencias d ON d.id = s.dependencia_id " +
            "LEFT JOIN funcionarios f ON f.id = s.funcionario_id " +
            "WHERE 1=1 " + filtroSql + where + ";";

        var sqlData = BaseSelect + " WHERE 1=1 " + filtroSql + where +
                      " ORDER BY s.anio DESC, s.numero DESC LIMIT @Tamano OFFSET @Offset;";

        using var cn = new NpgsqlConnection(_cs);
        var total = await cn.ExecuteScalarAsync<int>(sqlCount, p);
        var items = (await cn.QueryAsync<SolicitudDTO>(sqlData, p)).ToList();

        return new ResultadoPaginado<SolicitudDTO>
        {
            Items = items,
            TotalRegistros = total,
            PaginaActual = pagina,
            TamanoPagina = tamano
        };
    }

    // ═══════════════════════════════════════════════════════════
    // APROBACIÓN
    // ═══════════════════════════════════════════════════════════
    public async Task<ResultadoPaginado<SolicitudDTO>> ObtenerPendientesAprobacionAsync(
        FiltroSolicitudDTO filtro, int pagina = 1, int tamano = 25)
    {
        if (pagina < 1) pagina = 1;
        if (tamano < 1) tamano = 25;
        if (tamano > 200) tamano = 200;

        var (filtroSql, p) = ConstruirFiltros("s");
        var condiciones = new List<string>();

        var estado = string.IsNullOrWhiteSpace(filtro.Estado)
            ? "pendientes"
            : filtro.Estado.Trim().ToLowerInvariant();

        if (estado == "pendientes")
        {
            condiciones.Add("s.estado IN ('borrador', 'enviada')");
        }
        else if (estado != "todas")
        {
            condiciones.Add("s.estado = @EstadoFiltro");
            p.Add("EstadoFiltro", estado);
        }

        if (!string.IsNullOrWhiteSpace(filtro.Texto))
        {
            condiciones.Add(
                "(CAST(s.numero AS TEXT) = @NumeroExacto " +
                "OR f.cedula ILIKE @Texto " +
                "OR f.nombre_completo ILIKE @Texto " +
                "OR d.nombre ILIKE @Texto)");
            p.Add("Texto", "%" + filtro.Texto.Trim() + "%");
            p.Add("NumeroExacto", filtro.Texto.Trim());
        }

        if (filtro.DependenciaId.HasValue)
        {
            condiciones.Add("s.dependencia_id = @FiltroDependenciaId");
            p.Add("FiltroDependenciaId", filtro.DependenciaId.Value);
        }

        if (filtro.FechaDesde.HasValue)
        {
            condiciones.Add("s.fecha_solicitud >= @FechaDesde");
            p.Add("FechaDesde", filtro.FechaDesde.Value.Date);
        }

        if (filtro.FechaHasta.HasValue)
        {
            condiciones.Add("s.fecha_solicitud <= @FechaHasta");
            p.Add("FechaHasta", filtro.FechaHasta.Value.Date);
        }

        var where = condiciones.Count > 0
            ? " AND " + string.Join(" AND ", condiciones)
            : "";

        p.Add("Tamano", tamano);
        p.Add("Offset", (pagina - 1) * tamano);

        var sqlCount =
            "SELECT COUNT(*) FROM solicitudes_bienes s " +
            "LEFT JOIN dependencias d ON d.id = s.dependencia_id " +
            "LEFT JOIN funcionarios f ON f.id = s.funcionario_id " +
            "WHERE 1=1 " + filtroSql + where + ";";

        var sqlData = BaseSelect + " WHERE 1=1 " + filtroSql + where +
                      " ORDER BY s.fecha_solicitud DESC, s.numero DESC LIMIT @Tamano OFFSET @Offset;";

        using var cn = new NpgsqlConnection(_cs);
        var total = await cn.ExecuteScalarAsync<int>(sqlCount, p);
        var items = (await cn.QueryAsync<SolicitudDTO>(sqlData, p)).ToList();

        return new ResultadoPaginado<SolicitudDTO>
        {
            Items = items,
            TotalRegistros = total,
            PaginaActual = pagina,
            TamanoPagina = tamano
        };
    }


    public async Task<bool> AprobarAsync(
        int solicitudId, IEnumerable<SolicitudDetalleDTO> lineas, string? observaciones)
    {
        var lista = lineas?.ToList() ?? new List<SolicitudDetalleDTO>();

        if (lista.Count == 0)
            throw new InvalidOperationException("La solicitud no tiene líneas para aprobar.");

        if (!lista.Any(l => (l.CantidadAprobada ?? 0) > 0))
            throw new InvalidOperationException("Debe aprobar al menos una cantidad.");

        using var cn = new NpgsqlConnection(_cs);
        await cn.OpenAsync();
        using var tx = await cn.BeginTransactionAsync();

        try
        {
            var estado = await cn.QueryFirstOrDefaultAsync<string>(
                "SELECT estado FROM solicitudes_bienes WHERE id = @Id FOR UPDATE;",
                new { Id = solicitudId }, tx);

            if (estado is null)
                throw new InvalidOperationException("La solicitud no existe.");

            if (estado != "borrador" && estado != "enviada")
                throw new InvalidOperationException(
                    "La solicitud ya fue aprobada, despachada o anulada.");

            foreach (var l in lista)
            {
                var cant = l.CantidadAprobada ?? 0m;
                if (cant < 0) cant = 0;

                await cn.ExecuteAsync(@"
UPDATE solicitudes_bienes_detalle
   SET aprobada = CASE WHEN @C > 0 THEN TRUE ELSE FALSE END,
       cantidad_aprobada = LEAST(GREATEST(@C, 0), cantidad)
 WHERE id = @Id AND solicitud_id = @S;",
                    new { Id = l.Id, S = solicitudId, C = cant }, tx);
            }

            await cn.ExecuteAsync(@"
UPDATE solicitudes_bienes
   SET estado = 'aprobada',
       fecha_aprobacion = CURRENT_DATE,
       usuario_aprobacion_id = @UsuarioId,
       observaciones_aprobacion = @Observaciones,
       updated_at = now()
 WHERE id = @Id;",
                new
                {
                    Id = solicitudId,
                    UsuarioId = _sesion.UsuarioActual?.Id,
                    Observaciones = observaciones
                }, tx);

            await tx.CommitAsync();
            return true;
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    // ═══════════════════════════════════════════════════════════
    // DETALLE
    // ═══════════════════════════════════════════════════════════
    public async Task<SolicitudDTO?> ObtenerPorIdAsync(int id)
    {
        var (filtro, p) = ConstruirFiltros("s");
        p.Add("Id", id);

        var sql = BaseSelect + " WHERE s.id = @Id" + filtro + ";";

        using var cn = new NpgsqlConnection(_cs);

        var cab = await cn.QueryFirstOrDefaultAsync<SolicitudDTO>(sql, p);
        if (cab is null) return null;

        cab.Lineas = (await cn.QueryAsync<SolicitudDetalleDTO>(
            SelectLineas, new { Id = id })).ToList();

        return cab;
    }

    public async Task<int> ObtenerSiguienteNumeroAsync(int anio)
    {
        using var cn = new NpgsqlConnection(_cs);
        return await cn.ExecuteScalarAsync<int>(
            "SELECT COALESCE(MAX(numero), 0) + 1 FROM solicitudes_bienes WHERE anio = @Anio;",
            new { Anio = anio });
    }

    // ═══════════════════════════════════════════════════════════
    // CREAR DOCUMENTO: cabecera + líneas
    // ═══════════════════════════════════════════════════════════
    public async Task<int> CrearDocumentoAsync(SolicitudDTO dto)
    {
        if (!_sesion.VeTodasLasDependencias)
            dto.DependenciaId = _sesion.DependenciaId;

        if (dto.DependenciaId == null)
            throw new InvalidOperationException("El centro de costos es obligatorio.");

        if (dto.OficinaId == null)
            throw new InvalidOperationException("La oficina que solicita es obligatoria.");

        if (dto.FuncionarioId == null || dto.FuncionarioId <= 0)
            throw new InvalidOperationException("El solicitante es obligatorio.");

        if (dto.Lineas is null || dto.Lineas.Count == 0)
            throw new InvalidOperationException("Debe asignar al menos un artículo a la solicitud.");

        foreach (var l in dto.Lineas)
        {
            if (l.BienId <= 0)
                throw new InvalidOperationException("Hay líneas sin artículo seleccionado.");
            if (l.Cantidad <= 0)
                throw new InvalidOperationException("Cantidad inválida en '" + l.Descripcion + "'.");
        }

        var anio = dto.Anio > 0 ? dto.Anio : DateTime.Today.Year;

        using var cn = new NpgsqlConnection(_cs);
        await cn.OpenAsync();
        using var tx = await cn.BeginTransactionAsync();

        try
        {
            var fun = await cn.QueryFirstOrDefaultAsync<FuncionarioBasico>(
                "SELECT cargo, dependencia_id FROM funcionarios WHERE id = @Id;",
                new { Id = dto.FuncionarioId.Value }, tx);

            if (fun is null)
                throw new InvalidOperationException("El funcionario solicitante no existe.");

            var cargo = string.IsNullOrWhiteSpace(dto.Cargo) ? fun.Cargo : dto.Cargo;

            var numero = dto.Numero.GetValueOrDefault(0) > 0
                ? dto.Numero!.Value
                : await cn.ExecuteScalarAsync<int>(
                    "SELECT COALESCE(MAX(numero), 0) + 1 FROM solicitudes_bienes WHERE anio = @Anio;",
                    new { Anio = anio }, tx);

            const string sqlCabecera =
                "INSERT INTO solicitudes_bienes " +
                "(numero, anio, fecha_solicitud, dependencia_id, oficina_id, funcionario_id, cargo, " +
                " usuario_id, observaciones, estado) " +
                "VALUES (@Numero, @Anio, @Fecha, @DependenciaId, @OficinaId, @FuncionarioId, @Cargo, " +
                " @UsuarioId, @Observaciones, 'borrador') " +
                "RETURNING id;";

            var solicitudId = await cn.ExecuteScalarAsync<int>(sqlCabecera, new
            {
                Numero = numero,
                Anio = anio,
                Fecha = (dto.FechaSolicitud ?? DateTime.Today).Date,
                dto.DependenciaId,
                dto.OficinaId,
                dto.FuncionarioId,
                Cargo = cargo,
                UsuarioId = _sesion.UsuarioActual?.Id,
                dto.Observaciones
            }, tx);

            foreach (var linea in dto.Lineas)
            {
                await InsertarLineaAsync(cn, tx, solicitudId, linea);
            }

            await tx.CommitAsync();
            return solicitudId;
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
    public async Task<bool> ActualizarDocumentoAsync(SolicitudDTO dto)
    {
        if (!_sesion.VeTodasLasDependencias)
            dto.DependenciaId = _sesion.DependenciaId;

        if (dto.DependenciaId == null)
            throw new InvalidOperationException("El centro de costos es obligatorio.");

        const string sql =
            "UPDATE solicitudes_bienes SET " +
            "fecha_solicitud = @Fecha, dependencia_id = @DependenciaId, " +
            "oficina_id = @OficinaId, " +
            "funcionario_id = @FuncionarioId, cargo = @Cargo, observaciones = @Observaciones " +
            "WHERE id = @Id AND estado IN ('borrador', 'enviada');";

        using var cn = new NpgsqlConnection(_cs);
        return await cn.ExecuteAsync(sql, new
        {
            dto.Id,
            Fecha = (dto.FechaSolicitud ?? DateTime.Today).Date,
            dto.DependenciaId,
            dto.OficinaId,
            dto.FuncionarioId,
            dto.Cargo,
            dto.Observaciones
        }) > 0;
    }

    // ═══════════════════════════════════════════════════════════
    // LÍNEAS
    // ═══════════════════════════════════════════════════════════
    public async Task<int> AgregarLineaAsync(int solicitudId, SolicitudDetalleDTO linea)
    {
        if (linea.BienId <= 0)
            throw new InvalidOperationException("Debe seleccionar un artículo.");
        if (linea.Cantidad <= 0)
            throw new InvalidOperationException("La cantidad debe ser mayor a cero.");

        using var cn = new NpgsqlConnection(_cs);
        await cn.OpenAsync();
        using var tx = await cn.BeginTransactionAsync();

        try
        {
            var estado = await cn.QueryFirstOrDefaultAsync<string>(
                "SELECT estado FROM solicitudes_bienes WHERE id = @Id FOR UPDATE;",
                new { Id = solicitudId }, tx);

            if (estado is null)
                throw new InvalidOperationException("La solicitud no existe.");

            if (estado != "borrador" && estado != "enviada")
                throw new InvalidOperationException("La solicitud ya no se puede modificar.");

            var existente = await cn.ExecuteScalarAsync<int?>(
                "SELECT id FROM solicitudes_bienes_detalle WHERE solicitud_id = @S AND bien_id = @B;",
                new { S = solicitudId, B = linea.BienId }, tx);

            int detalleId;

            if (existente.HasValue)
            {
                await cn.ExecuteAsync(
                    "UPDATE solicitudes_bienes_detalle " +
                    "SET cantidad = cantidad + @C, " +
                    "    valor_unitario = CASE WHEN @V > 0 THEN @V ELSE valor_unitario END, " +
                    "    cantidad_entregada = CASE WHEN @CE > 0 THEN @CE ELSE cantidad_entregada END " +
                    "WHERE id = @Id;",
                    new
                    {
                        C = linea.Cantidad,
                        V = linea.ValorUnitario,
                        CE = linea.CantidadEntregada ?? 0m,
                        Id = existente.Value
                    }, tx);

                detalleId = existente.Value;
            }
            else
            {
                detalleId = await InsertarLineaAsync(cn, tx, solicitudId, linea);
            }

            await tx.CommitAsync();
            return detalleId;
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    public async Task ActualizarCantidadAsync(int detalleId, decimal cantidad)
    {
        if (cantidad <= 0)
            throw new InvalidOperationException("La cantidad debe ser mayor a cero.");

        using var cn = new NpgsqlConnection(_cs);
        await cn.ExecuteAsync(
            "UPDATE solicitudes_bienes_detalle SET cantidad = @C WHERE id = @Id;",
            new { Id = detalleId, C = cantidad });
    }

    public async Task ActualizarValorUnitarioAsync(int detalleId, decimal valorUnitario)
    {
        if (valorUnitario < 0)
            throw new InvalidOperationException("El valor unitario no puede ser negativo.");

        using var cn = new NpgsqlConnection(_cs);
        await cn.ExecuteAsync(
            "UPDATE solicitudes_bienes_detalle SET valor_unitario = @V WHERE id = @Id;",
            new { Id = detalleId, V = valorUnitario });
    }

    public async Task ActualizarCantidadEntregadaAsync(int detalleId, decimal cantidadEntregada)
    {
        if (cantidadEntregada < 0)
            throw new InvalidOperationException("La cantidad entregada no puede ser negativa.");

        using var cn = new NpgsqlConnection(_cs);
        await cn.ExecuteAsync(
            "UPDATE solicitudes_bienes_detalle SET cantidad_entregada = @C WHERE id = @Id;",
            new { Id = detalleId, C = cantidadEntregada });
    }

    public async Task<bool> EliminarLineaAsync(int detalleId)
    {
        using var cn = new NpgsqlConnection(_cs);
        await cn.OpenAsync();
        using var tx = await cn.BeginTransactionAsync();

        try
        {
            var solicitudId = await cn.ExecuteScalarAsync<int?>(
                "SELECT solicitud_id FROM solicitudes_bienes_detalle WHERE id = @Id;",
                new { Id = detalleId }, tx);

            if (solicitudId is null) return false;

            var estado = await cn.QueryFirstOrDefaultAsync<string>(
                "SELECT estado FROM solicitudes_bienes WHERE id = @Id FOR UPDATE;",
                new { Id = solicitudId.Value }, tx);

            if (estado is null)
                throw new InvalidOperationException("La solicitud no existe.");

            if (estado != "borrador" && estado != "enviada")
                throw new InvalidOperationException("La solicitud ya no se puede modificar.");

            await cn.ExecuteAsync(
                "DELETE FROM solicitudes_bienes_detalle WHERE id = @Id;",
                new { Id = detalleId }, tx);

            await tx.CommitAsync();
            return true;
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
            var estado = await cn.QueryFirstOrDefaultAsync<string>(
                "SELECT estado FROM solicitudes_bienes WHERE id = @Id FOR UPDATE;",
                new { Id = id }, tx);

            if (estado is null)
                throw new InvalidOperationException("La solicitud no existe.");

            if (string.Equals(estado, "anulada", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("La solicitud ya está anulada.");

            await cn.ExecuteAsync(
                "UPDATE solicitudes_bienes SET estado = 'anulada', " +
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

    // ═══════════════════════════════════════════════════════════
    // CAMBIO DE ESTADO (aprobar / anular desde el formulario)
    // ═══════════════════════════════════════════════════════════
    public async Task CambiarEstadoAsync(int id, string estado, int? usuarioId = null)
    {
        var destino = (estado ?? "").Trim().ToLowerInvariant();

        if (destino != "aprobada" && destino != "anulada")
            throw new InvalidOperationException("Estado no válido. Use 'aprobada' o 'anulada'.");

        using var cn = new NpgsqlConnection(_cs);
        await cn.OpenAsync();
        using var tx = await cn.BeginTransactionAsync();

        try
        {
            var actual = await cn.QueryFirstOrDefaultAsync<string>(
                "SELECT estado FROM solicitudes_bienes WHERE id = @Id FOR UPDATE;",
                new { Id = id }, tx);

            if (actual is null)
                throw new InvalidOperationException("La solicitud no existe.");

            if (string.Equals(actual, "anulada", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("La solicitud está anulada; no se puede cambiar.");

            if (destino == "aprobada")
            {
                if (actual == "aprobada")
                    throw new InvalidOperationException("La solicitud ya está aprobada.");

                await cn.ExecuteAsync(@"
UPDATE solicitudes_bienes
   SET estado = 'aprobada',
       fecha_aprobacion = CURRENT_DATE,
       usuario_aprobacion_id = @UsuarioId,
       updated_at = now()
 WHERE id = @Id;",
                    new { Id = id, UsuarioId = usuarioId ?? _sesion.UsuarioActual?.Id }, tx);
            }
            else
            {
                await cn.ExecuteAsync(@"
UPDATE solicitudes_bienes
   SET estado = 'anulada',
       updated_at = now()
 WHERE id = @Id;",
                    new { Id = id }, tx);
            }

            await tx.CommitAsync();
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    // ═══════════════════════════════════════════════════════════
    // BUSCADOR DEL MODAL "ASIGNAR ARTÍCULOS" (paginado en servidor)
    // ═══════════════════════════════════════════════════════════
    public async Task<ResultadoPaginado<SolicitudDetalleDTO>> BuscarArticulosParaSolicitudAsync(
        string? filtro, string? tipoBien, int pagina = 1, int tamano = 15)
    {
        if (pagina < 1) pagina = 1;
        if (tamano < 1) tamano = 15;
        if (tamano > 100) tamano = 100;

        var condiciones = new List<string> { "b.activo = TRUE" };
        var parametros = new DynamicParameters();

        if (!_sesion.EsSuperAdmin && _sesion.InstitucionId > 0)
        {
            condiciones.Add("b.institucion_id = @InstitucionId");
            parametros.Add("InstitucionId", _sesion.InstitucionId);
        }

        if (!string.IsNullOrWhiteSpace(filtro))
        {
            condiciones.Add("(b.codigo ILIKE @Buscar OR b.nombre ILIKE @Buscar)");
            parametros.Add("Buscar", "%" + filtro.Trim() + "%");
        }

        if (!string.IsNullOrWhiteSpace(tipoBien))
        {
            condiciones.Add("b.tipo_bien = @TipoBien");
            parametros.Add("TipoBien", tipoBien);
        }

        var where = string.Join(" AND ", condiciones);

        var sqlCount = "SELECT COUNT(*) FROM bienes b WHERE " + where + ";";

        var sqlData =
            "SELECT b.id AS BienId, b.codigo AS Codigo, b.nombre AS Descripcion, " +
            "b.unidad_medida AS UnidadMedida, " +
            "COALESCE(b.stock_actual, 0) AS StockActual, " +
            "COALESCE(NULLIF(b.cpp_actual, 0), b.valor_adquisicion, 0) AS ValorUnitario, " +
            "b.tipo_bien AS TipoBien " +
            "FROM bienes b WHERE " + where +
            " ORDER BY b.nombre LIMIT @Tamano OFFSET @Offset;";

        parametros.Add("Tamano", tamano);
        parametros.Add("Offset", (pagina - 1) * tamano);

        using var cn = new NpgsqlConnection(_cs);
        var total = await cn.ExecuteScalarAsync<int>(sqlCount, parametros);
        var items = (await cn.QueryAsync<SolicitudDetalleDTO>(sqlData, parametros)).ToList();

        return new ResultadoPaginado<SolicitudDetalleDTO>
        {
            Items = items,
            TotalRegistros = total,
            PaginaActual = pagina,
            TamanoPagina = tamano
        };
    }

    // ═══════════════════════════════════════════════════════════
    // BUSCAR ARTÍCULO POR CÓDIGO (captura estilo Excel)
    // ═══════════════════════════════════════════════════════════
    public async Task<SolicitudDetalleDTO?> ObtenerBienPorCodigoAsync(string codigo)
    {
        if (string.IsNullOrWhiteSpace(codigo)) return null;

        const string sql = @"
            SELECT b.id AS BienId,
                   b.codigo AS Codigo,
                   b.nombre AS Descripcion,
                   b.unidad_medida AS UnidadMedida,
                   COALESCE(b.stock_actual, 0) AS StockActual,
                   COALESCE(NULLIF(b.cpp_actual, 0), b.valor_adquisicion, 0) AS ValorUnitario,
                   b.tipo_bien AS TipoBien
            FROM bienes b
            WHERE b.activo = TRUE
              AND b.codigo = @Codigo
            LIMIT 1;";

        using var cn = new NpgsqlConnection(_cs);
        return await cn.QueryFirstOrDefaultAsync<SolicitudDetalleDTO>(sql, new { Codigo = codigo.Trim() });
    }


    // ═══════════════════════════════════════════════════════════
    // HELPERS
    // ═══════════════════════════════════════════════════════════
    private async Task<int> InsertarLineaAsync(
        NpgsqlConnection cn, NpgsqlTransaction tx,
        int solicitudId, SolicitudDetalleDTO linea)
    {
        const string sql =
            "INSERT INTO solicitudes_bienes_detalle " +
            "(solicitud_id, bien_id, descripcion, unidad_medida, cantidad, cantidad_entregada, valor_unitario, orden) " +
            "SELECT @SolicitudId, b.id, " +
            "       COALESCE(NULLIF(@Descripcion, ''), b.nombre), " +
            "       COALESCE(NULLIF(@Unidad, ''), b.unidad_medida), " +
            "       @Cantidad, " +
            "       COALESCE(@CantidadEntregada, 0), " +
            "       COALESCE(NULLIF(@ValorUnitario, 0), NULLIF(b.cpp_actual, 0), b.valor_adquisicion, 0), " +
            "       COALESCE((SELECT MAX(x.orden) + 1 FROM solicitudes_bienes_detalle x " +
            "                 WHERE x.solicitud_id = @SolicitudId), 1) " +
            "FROM bienes b WHERE b.id = @BienId " +
            "RETURNING id;";

        var detalleId = await cn.ExecuteScalarAsync<int?>(sql, new
        {
            SolicitudId = solicitudId,
            linea.BienId,
            Descripcion = linea.Descripcion ?? string.Empty,
            Unidad = linea.UnidadMedida ?? string.Empty,
            linea.Cantidad,
            CantidadEntregada = linea.CantidadEntregada ?? 0m,
            linea.ValorUnitario
        }, tx);

        if (detalleId is null || detalleId.Value == 0)
            throw new InvalidOperationException(
                "El artículo " + linea.BienId + " no existe en el catálogo.");

        return detalleId.Value;
    }

    private class FuncionarioBasico
    {
        public string? Cargo { get; set; }
        public int? DependenciaId { get; set; }
    }
}
