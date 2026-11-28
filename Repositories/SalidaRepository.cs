using Almacen.DTOs;
using Almacen.Helpers;
using Almacen.Interfaces;
using Almacen.Services;
using Dapper;
using Npgsql;

namespace Almacen.Repositories;

public class SalidaRepository : ISalidaRepository
{
    private readonly string _cs;
    private readonly UsuarioSesionService _sesion;

    public SalidaRepository(IConfiguration cfg, UsuarioSesionService sesion)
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

        if (!_sesion.EsSuperAdmin && _sesion.InstitucionId > 0)
        {
            condiciones.Add($"{alias}.institucion_id = @InstitucionId");
            parametros.Add("InstitucionId", _sesion.InstitucionId);
        }

        if (DebeFiltrarPorDependencia())
        {
            condiciones.Add($"{alias}.dependencia_id = @DependenciaId");
            parametros.Add("DependenciaId", _sesion.DependenciaId!.Value);
        }

        var sql = condiciones.Count > 0
            ? " AND " + string.Join(" AND ", condiciones)
            : string.Empty;

        return (sql, parametros);
    }

    private const string BaseSelect = @"
        SELECT
            s.id,
            s.numero_salida             AS NumeroSalida,
            s.fecha::timestamp          AS Fecha,
            s.tipo_salida               AS TipoSalida,
            s.numero_solicitud          AS NumeroSolicitud,
            s.centro_costos             AS CentroCostos,
            s.dependencia_id            AS DependenciaId,
            s.funcionario_recibe_id     AS FuncionarioRecibeId,
            s.funcionario_aprueba_id    AS FuncionarioApruebaId,
            s.motivo,
            s.observaciones,
            s.total,
            s.estado,
            s.institucion_id            AS InstitucionId,
            s.anulada,
            s.anulada_por               AS AnuladaPor,
            s.anulada_fecha::timestamp  AS AnuladaFecha,
            s.anulada_motivo            AS AnuladaMotivo,
            s.created_at                AS CreatedAt,
            d.nombre                    AS DependenciaNombre,
            fr.nombre_completo          AS FuncionarioRecibeNombre,
            fr.cedula                   AS FuncionarioRecibeCedula,
            fa.nombre_completo          AS FuncionarioApruebaNombre,
            COALESCE(l.total_lineas, 0)   AS TotalLineas,
            COALESCE(l.total_unidades, 0) AS TotalUnidades
        FROM salidas s
        LEFT JOIN dependencias d  ON d.id  = s.dependencia_id
        LEFT JOIN funcionarios fr ON fr.id = s.funcionario_recibe_id
        LEFT JOIN funcionarios fa ON fa.id = s.funcionario_aprueba_id
        LEFT JOIN (
            SELECT salida_id,
                   COUNT(*)      AS total_lineas,
                   SUM(cantidad) AS total_unidades
            FROM salidas_detalle
            GROUP BY salida_id
        ) l ON l.salida_id = s.id";

    private const string LineasSelect = @"
        SELECT
            d.id,
            d.salida_id       AS SalidaId,
            d.bien_id         AS BienId,
            b.codigo          AS BienCodigo,
            b.nombre          AS BienNombre,
            d.descripcion,
            d.unidad_medida   AS UnidadMedida,
            d.cantidad,
            d.valor_unitario  AS ValorUnitario,
            d.valor_total     AS ValorTotal,
            d.orden           AS Orden,
            b.tipo_bien       AS TipoBien,
            b.stock_actual    AS StockActual
        FROM salidas_detalle d
        LEFT JOIN bienes b ON b.id = d.bien_id
        WHERE d.salida_id = @SalidaId
        ORDER BY d.orden, d.id;";

    // ─────────────────────────── Listado ───────────────────────────

    public async Task<ResultadoPaginado<SalidaDTO>> ObtenerPaginadoAsync(
        int pagina = 1, int tamano = 25, string? filtroTexto = null)
    {
        if (pagina < 1) pagina = 1;
        if (tamano < 1) tamano = 25;
        if (tamano > 200) tamano = 200;

        var (filtroInst, parametros) = ConstruirFiltros("s");
        var condiciones = new List<string> { "s.anulada = FALSE" };

        if (!string.IsNullOrWhiteSpace(filtroTexto))
        {
            condiciones.Add(@"(s.numero_solicitud ILIKE @Texto OR s.centro_costos ILIKE @Texto
                               OR d.nombre ILIKE @Texto OR fr.nombre_completo ILIKE @Texto)");
            parametros.Add("Texto", $"%{filtroTexto}%");
        }

        var whereExtra = " AND " + string.Join(" AND ", condiciones);
        parametros.Add("Tamano", tamano);
        parametros.Add("Offset", (pagina - 1) * tamano);

        var sqlCount = $@"
            SELECT COUNT(*)
            FROM salidas s
            LEFT JOIN dependencias d  ON d.id  = s.dependencia_id
            LEFT JOIN funcionarios fr ON fr.id = s.funcionario_recibe_id
            WHERE 1=1 {filtroInst} {whereExtra};";

        var sqlData = $@"{BaseSelect}
            WHERE 1=1 {filtroInst} {whereExtra}
            ORDER BY s.fecha DESC, s.numero_salida DESC, s.id DESC
            LIMIT @Tamano OFFSET @Offset;";

        using var cn = new NpgsqlConnection(_cs);
        var total = await cn.ExecuteScalarAsync<int>(sqlCount, parametros);
        var items = (await cn.QueryAsync<SalidaDTO>(sqlData, parametros)).ToList();

        return new ResultadoPaginado<SalidaDTO>
        {
            Items = items,
            TotalRegistros = total,
            PaginaActual = pagina,
            TamanoPagina = tamano
        };
    }

    public async Task<ResultadoPaginado<SalidaDTO>> ObtenerPaginadoConFiltrosAsync(
        FiltroMovimientoDTO filtro, int pagina = 1, int tamano = 25)
    {
        if (pagina < 1) pagina = 1;
        if (tamano < 1) tamano = 25;
        if (tamano > 200) tamano = 200;

        var (filtroInst, parametros) = ConstruirFiltros("s");
        var condiciones = new List<string> { "s.anulada = FALSE" };

        if (!string.IsNullOrWhiteSpace(filtro.Texto))
        {
            condiciones.Add(@"(s.numero_solicitud ILIKE @Texto OR s.centro_costos ILIKE @Texto
                               OR d.nombre ILIKE @Texto OR fr.nombre_completo ILIKE @Texto)");
            parametros.Add("Texto", $"%{filtro.Texto}%");
        }

        if (filtro.FechaDesde.HasValue)
        {
            condiciones.Add("s.fecha >= @FechaDesde");
            parametros.Add("FechaDesde", filtro.FechaDesde.Value.Date);
        }

        if (filtro.FechaHasta.HasValue)
        {
            condiciones.Add("s.fecha <= @FechaHasta");
            parametros.Add("FechaHasta", filtro.FechaHasta.Value.Date);
        }

        if (!string.IsNullOrWhiteSpace(filtro.Tipo))
        {
            condiciones.Add("s.tipo_salida = @Tipo");
            parametros.Add("Tipo", filtro.Tipo);
        }

        var whereExtra = " AND " + string.Join(" AND ", condiciones);
        parametros.Add("Tamano", tamano);
        parametros.Add("Offset", (pagina - 1) * tamano);

        var sqlCount = $@"
            SELECT COUNT(*)
            FROM salidas s
            LEFT JOIN dependencias d  ON d.id  = s.dependencia_id
            LEFT JOIN funcionarios fr ON fr.id = s.funcionario_recibe_id
            WHERE 1=1 {filtroInst} {whereExtra};";

        var sqlData = $@"{BaseSelect}
            WHERE 1=1 {filtroInst} {whereExtra}
            ORDER BY s.fecha DESC, s.numero_salida DESC, s.id DESC
            LIMIT @Tamano OFFSET @Offset;";

        using var cn = new NpgsqlConnection(_cs);
        var total = await cn.ExecuteScalarAsync<int>(sqlCount, parametros);
        var items = (await cn.QueryAsync<SalidaDTO>(sqlData, parametros)).ToList();

        return new ResultadoPaginado<SalidaDTO>
        {
            Items = items,
            TotalRegistros = total,
            PaginaActual = pagina,
            TamanoPagina = tamano
        };
    }

    public async Task<SalidaDTO?> ObtenerPorIdAsync(int id)
    {
        var (filtro, parametros) = ConstruirFiltros("s");
        parametros.Add("Id", id);

        using var cn = new NpgsqlConnection(_cs);
        var dto = await cn.QueryFirstOrDefaultAsync<SalidaDTO>(
            $"{BaseSelect} WHERE s.id = @Id {filtro};", parametros);

        if (dto is null) return null;

        dto.Lineas = (await cn.QueryAsync<SalidaDetalleDTO>(
            LineasSelect, new { SalidaId = id })).ToList();

        return dto;
    }

    public async Task<int> ObtenerSiguienteNumeroAsync(int anio)
    {
        const string sql = @"
            SELECT COALESCE(MAX(numero_salida), 0) + 1
            FROM salidas
            WHERE EXTRACT(YEAR FROM fecha) = @Anio;";

        using var cn = new NpgsqlConnection(_cs);
        return await cn.ExecuteScalarAsync<int>(sql, new { Anio = anio });
    }

    public async Task<List<EstadoSalidaDTO>> ObtenerEstadosAsync()
    {
        const string sql = @"
            SELECT codigo, nombre, es_inicial AS EsInicial
            FROM estados_salida
            WHERE activo = TRUE
            ORDER BY orden, codigo;";

        using var cn = new NpgsqlConnection(_cs);
        return (await cn.QueryAsync<EstadoSalidaDTO>(sql)).ToList();
    }

    // ─────────────────────── Solicitudes origen ───────────────────────

    public async Task<ResultadoPaginado<SolicitudPendienteEntregaDTO>> ObtenerSolicitudesAprobadasAsync(
        int pagina = 1, int tamano = 15, string? filtroTexto = null)
    {
        if (pagina < 1) pagina = 1;
        if (tamano < 1) tamano = 15;
        if (tamano > 200) tamano = 200;

        var condiciones = new List<string>
        {
            "LOWER(sb.estado) IN ('aprobada', 'aprobado')",
            @"NOT EXISTS (
                 SELECT 1 FROM salidas sa
                 WHERE sa.anulada = FALSE
                   AND sa.numero_solicitud = LPAD(sb.numero::text, 4, '0') || '/' || sb.anio
              )"
        };
        var parametros = new DynamicParameters();

        if (DebeFiltrarPorDependencia())
        {
            condiciones.Add("sb.dependencia_id = @DependenciaId");
            parametros.Add("DependenciaId", _sesion.DependenciaId!.Value);
        }

        if (!string.IsNullOrWhiteSpace(filtroTexto))
        {
            condiciones.Add(@"((LPAD(sb.numero::text, 4, '0') || '/' || sb.anio) ILIKE @Texto
                              OR f.nombre_completo ILIKE @Texto
                              OR f.cedula ILIKE @Texto
                              OR d.nombre ILIKE @Texto)");
            parametros.Add("Texto", $"%{filtroTexto}%");
        }

        var where = string.Join(" AND ", condiciones);
        parametros.Add("Tamano", tamano);
        parametros.Add("Offset", (pagina - 1) * tamano);

        var sqlCount = $@"
            SELECT COUNT(*)
            FROM solicitudes_bienes sb
            LEFT JOIN dependencias d ON d.id = sb.dependencia_id
            LEFT JOIN funcionarios f ON f.id = sb.funcionario_id
            WHERE {where};";

        var sqlData = $@"
            SELECT
                sb.id,
                sb.numero,
                sb.anio,
                sb.fecha_solicitud::timestamp AS FechaSolicitud,
                sb.dependencia_id             AS DependenciaId,
                d.nombre                      AS DependenciaNombre,
                sb.funcionario_id             AS FuncionarioId,
                f.cedula                      AS FuncionarioCedula,
                f.nombre_completo             AS FuncionarioNombre,
                sb.cargo,
                sb.observaciones,
                COALESCE(x.lineas, 0)         AS TotalLineas,
                COALESCE(x.unidades, 0)       AS TotalUnidades
            FROM solicitudes_bienes sb
            LEFT JOIN dependencias d ON d.id = sb.dependencia_id
            LEFT JOIN funcionarios f ON f.id = sb.funcionario_id
            LEFT JOIN (
                SELECT solicitud_id,
                       COUNT(*) FILTER (WHERE aprobada) AS lineas,
                       SUM(CASE WHEN aprobada THEN cantidad_aprobada ELSE 0 END) AS unidades
                FROM solicitudes_bienes_detalle
                GROUP BY solicitud_id
            ) x ON x.solicitud_id = sb.id
            WHERE {where}
            ORDER BY sb.fecha_solicitud DESC, sb.id DESC
            LIMIT @Tamano OFFSET @Offset;";

        using var cn = new NpgsqlConnection(_cs);
        var total = await cn.ExecuteScalarAsync<int>(sqlCount, parametros);
        var items = (await cn.QueryAsync<SolicitudPendienteEntregaDTO>(sqlData, parametros)).ToList();

        return new ResultadoPaginado<SolicitudPendienteEntregaDTO>
        {
            Items = items,
            TotalRegistros = total,
            PaginaActual = pagina,
            TamanoPagina = tamano
        };
    }

    public async Task<List<SalidaDetalleDTO>> ObtenerLineasSolicitudAsync(int solicitudId)
    {
        const string sql = @"
            SELECT
                d.id,
                d.bien_id                        AS BienId,
                b.codigo                         AS BienCodigo,
                b.nombre                         AS BienNombre,
                COALESCE(NULLIF(d.descripcion, ''), b.nombre) AS Descripcion,
                COALESCE(NULLIF(d.unidad_medida, ''), b.unidad_medida) AS UnidadMedida,
                d.cantidad_aprobada              AS Cantidad,
                d.cantidad_aprobada              AS CantidadSolicitada,
                d.valor_unitario                 AS ValorUnitario,
                ROUND(d.cantidad_aprobada * d.valor_unitario, 2) AS ValorTotal,
                d.orden                          AS Orden,
                b.tipo_bien                      AS TipoBien,
                b.stock_actual                   AS StockActual
            FROM solicitudes_bienes_detalle d
            JOIN bienes b ON b.id = d.bien_id
            WHERE d.solicitud_id = @SolicitudId
              AND d.aprobada = TRUE
              AND d.cantidad_aprobada > 0
            ORDER BY d.orden, d.id;";

        using var cn = new NpgsqlConnection(_cs);
        return (await cn.QueryAsync<SalidaDetalleDTO>(sql, new { SolicitudId = solicitudId })).ToList();
    }

    // ───────────────────────── Crear entrega ─────────────────────────

    public async Task<int> CrearEntregaAsync(SalidaDTO dto)
    {
        if (!_sesion.EsSuperAdmin)
            dto.InstitucionId = _sesion.InstitucionId;

        if (!_sesion.VeTodasLasDependencias && _sesion.DependenciaId.HasValue)
            dto.DependenciaId = _sesion.DependenciaId.Value;

        if (dto.DependenciaId <= 0)
            throw new InvalidOperationException("La dependencia es obligatoria para registrar la salida.");

        var lineas = dto.Lineas.Where(l => l.Incluir && l.Cantidad > 0).ToList();
        if (lineas.Count == 0)
            throw new InvalidOperationException("Debe incluir al menos una línea con cantidad mayor a cero.");

        var total = lineas.Sum(l => Math.Round(l.Cantidad * l.ValorUnitario, 2));

        using var cn = new NpgsqlConnection(_cs);
        await cn.OpenAsync();
        using var tx = await cn.BeginTransactionAsync();

        try
        {
            if (!string.IsNullOrWhiteSpace(dto.NumeroSolicitud))
            {
                var existe = await cn.ExecuteScalarAsync<int>(
                    @"SELECT COUNT(*) FROM salidas
                      WHERE anulada = FALSE AND numero_solicitud = @NumeroSolicitud;",
                    new { dto.NumeroSolicitud }, tx);

                if (existe > 0)
                    throw new InvalidOperationException(
                        $"La solicitud {dto.NumeroSolicitud} ya tiene una salida registrada.");
            }

            // ── Estado normalizado contra el catálogo estados_salida ──
            string? codigoEstado = string.IsNullOrWhiteSpace(dto.Estado) ? null : dto.Estado.Trim();

            var estado = codigoEstado is null
                ? await cn.ExecuteScalarAsync<string>(
                    @"SELECT codigo FROM estados_salida
                      WHERE activo AND es_inicial
                      ORDER BY orden LIMIT 1;", null, tx)
                : await cn.ExecuteScalarAsync<string>(
                    @"SELECT codigo FROM estados_salida
                      WHERE activo AND codigo = @Codigo;",
                    new { Codigo = codigoEstado }, tx);

            if (estado is null)
                throw new InvalidOperationException(
                    $"El estado '{dto.Estado}' no existe en el catálogo estados_salida.");

            const string sqlCabecera = @"
                INSERT INTO salidas
                    (numero_salida, fecha, tipo_salida, numero_solicitud, centro_costos,
                     dependencia_id, funcionario_recibe_id, funcionario_aprueba_id,
                     motivo, observaciones, total, estado, institucion_id, anulada)
                VALUES
                    (@NumeroSalida, @Fecha, @TipoSalida, @NumeroSolicitud, @CentroCostos,
                     @DependenciaId, @FuncionarioRecibeId, @FuncionarioApruebaId,
                     @Motivo, @Observaciones, @Total, 'ENTREGADA', @InstitucionId, FALSE)
                RETURNING id;";

            var id = await cn.ExecuteScalarAsync<int>(sqlCabecera, new
            {
                dto.NumeroSalida,
                dto.Fecha,
                TipoSalida = string.IsNullOrWhiteSpace(dto.TipoSalida) ? "ENTREGA" : dto.TipoSalida,
                dto.NumeroSolicitud,
                dto.CentroCostos,
                dto.DependenciaId,
                dto.FuncionarioRecibeId,
                dto.FuncionarioApruebaId,
                dto.Motivo,
                dto.Observaciones,
                Total = total,
                dto.InstitucionId
            }, tx);


            const string sqlDetalle = @"
                INSERT INTO salidas_detalle
                    (salida_id, bien_id, descripcion, unidad_medida,
                     cantidad, valor_unitario, valor_total, orden)
                VALUES
                    (@SalidaId, @BienId, @Descripcion, @UnidadMedida,
                     @Cantidad, @ValorUnitario, @ValorTotal, @Orden);";

            const string sqlStock = @"
                UPDATE bienes
                   SET stock_actual = stock_actual - @Cantidad,
                       cantidad = CASE WHEN tipo_bien = 'devolutivo'
                                       THEN GREATEST(cantidad - @Cantidad, 0)
                                       ELSE cantidad END,
                       updated_at = NOW()
                 WHERE id = @BienId;";

            var orden = 0;
            foreach (var l in lineas)
            {
                await cn.ExecuteAsync(sqlDetalle, new
                {
                    SalidaId = id,
                    l.BienId,
                    Descripcion = string.IsNullOrWhiteSpace(l.Descripcion) ? l.BienNombre : l.Descripcion,
                    l.UnidadMedida,
                    l.Cantidad,
                    l.ValorUnitario,
                    ValorTotal = Math.Round(l.Cantidad * l.ValorUnitario, 2),
                    Orden = ++orden
                }, tx);

                await cn.ExecuteAsync(sqlStock, new { l.BienId, l.Cantidad }, tx);
            }

            await tx.CommitAsync();

            dto.Id = id;
            dto.Total = total;
            dto.Estado = estado;
            return id;
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    // ───────────────────────── Anulación ─────────────────────────

    public async Task AnularAsync(int id, string motivo)
    {
        using var cn = new NpgsqlConnection(_cs);
        await cn.OpenAsync();
        using var tx = await cn.BeginTransactionAsync();

        try
        {
            var cab = await cn.QueryFirstOrDefaultAsync<dynamic>(
                @"SELECT anulada, numero_acta_comite, numero_denuncia
                  FROM salidas WHERE id = @Id;",
                new { Id = id }, tx);

            if (cab is null)
                throw new InvalidOperationException("La salida no existe.");

            if ((bool)cab.anulada)
                throw new InvalidOperationException("La salida ya está anulada.");

            string? acta = cab.numero_acta_comite as string;
            string? denuncia = cab.numero_denuncia as string;

            if (!string.IsNullOrWhiteSpace(acta) || !string.IsNullOrWhiteSpace(denuncia))
                throw new InvalidOperationException(
                    "No se puede anular una salida formal: tiene acta de comité o denuncia. " +
                    "Use el proceso administrativo de anulación de baja.");

            var lineas = (await cn.QueryAsync<dynamic>(
                "SELECT bien_id, cantidad FROM salidas_detalle WHERE salida_id = @Id;",
                new { Id = id }, tx)).ToList();

            foreach (var l in lineas)
            {
                int bienId = (int)l.bien_id;
                decimal cantidad = (decimal)l.cantidad;

                await cn.ExecuteAsync(@"
                    UPDATE bienes
                       SET stock_actual = stock_actual + @Cantidad,
                           cantidad = CASE WHEN tipo_bien = 'devolutivo'
                                           THEN cantidad + @Cantidad
                                           ELSE cantidad END,
                           updated_at = NOW()
                     WHERE id = @BienId;",
                    new { BienId = bienId, Cantidad = cantidad }, tx);
            }

            await cn.ExecuteAsync(@"
                UPDATE salidas
                   SET anulada = TRUE,
                       estado = (SELECT codigo FROM estados_salida
                                 WHERE es_anulacion AND activo
                                 ORDER BY orden LIMIT 1),
                       anulada_por = @UsuarioId,
                       anulada_fecha = NOW(),
                       anulada_motivo = @Motivo
                 WHERE id = @Id;",
                new
                {
                    Id = id,
                    UsuarioId = _sesion.UsuarioActual?.Id,
                    Motivo = motivo
                }, tx);

            await tx.CommitAsync();
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }
}
