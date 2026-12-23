using Almacen.DTOs;
using Almacen.Helpers;
using Almacen.Interfaces;
using Almacen.Services;
using Dapper;
using Npgsql;

namespace Almacen.Repositories;

public class DevolucionRepository : IDevolucionRepository
{
    private readonly string _cs;
    private readonly UsuarioSesionService _sesion;
    private readonly ConsecutivoRepository _consecutivos;

    // Códigos de dominio SIN catálogo en BD
    private const string TipoSalidaDevolutivo = "DEVOLUTIVO";
    private const string DocumentoA22 = "A22";
    private const string DocumentoA23 = "A23";
    private const string TipoConsecutivoA23 = "A23";

    public DevolucionRepository(
        IConfiguration cfg,
        UsuarioSesionService sesion,
        ConsecutivoRepository consecutivos)
    {
        _cs = cfg.GetConnectionString("DefaultConnection")
              ?? throw new InvalidOperationException("Falta DefaultConnection.");
        _sesion = sesion;
        _consecutivos = consecutivos;
    }

    // ═════════════════ ESTADOS DESDE LA TABLA ═════════════════
    private sealed class EstadosDevolucion
    {
        public string Inicial { get; set; } = "";
        public string Aprobado { get; set; } = "";
        public string Anulado { get; set; } = "";
    }

    private static async Task<EstadosDevolucion> ObtenerEstadosAsync(
        NpgsqlConnection cn, NpgsqlTransaction? tx = null)
    {
        const string sql = @"
            SELECT MAX(CASE WHEN COALESCE(es_inicial, false) THEN codigo END) AS Inicial,
                   MAX(CASE WHEN NOT COALESCE(es_inicial, false)
                             AND NOT COALESCE(es_anulacion, false) THEN codigo END) AS Aprobado,
                   MAX(CASE WHEN COALESCE(es_anulacion, false) THEN codigo END) AS Anulado
            FROM estados
            WHERE COALESCE(activo, true) = true;";

        var e = await cn.QuerySingleAsync<EstadosDevolucion>(sql, transaction: tx);

        if (string.IsNullOrWhiteSpace(e.Inicial) || string.IsNullOrWhiteSpace(e.Aprobado)
            || string.IsNullOrWhiteSpace(e.Anulado))
            throw new InvalidOperationException(
                "La tabla estados no tiene configurados los estados inicial/aprobado/anulación.");

        return e;
    }

    // ═════════════════ PENDIENTES DE UN A22 ═════════════════
    public async Task<List<DevolucionDetalleDTO>> ObtenerPendientesAsync(int salidaId)
    {
        using var cn = new NpgsqlConnection(_cs);
        var est = await ObtenerEstadosAsync(cn);

        const string sql = @"
            SELECT d.id                        AS SalidaDetalleId,
                   d.salida_id                 AS SalidaId,
                   d.bien_id                   AS BienId,
                   d.placa_id                  AS PlacaId,
                   COALESCE(d.placa, '')       AS Placa,
                   COALESCE(d.descripcion, '') AS Elemento,
                   COALESCE(d.marca, '')       AS Marca,
                   COALESCE(d.serie, '')       AS Serie,
                   COALESCE(d.especificaciones, '') AS Especificaciones,
                   p.Pendiente                 AS Cantidad,
                   p.Pendiente                 AS CantidadPendiente,
                   COALESCE(d.valor_unitario, 0) AS ValorUnitario,
                   COALESCE(d.estado_fisico, '') AS EstadoFisico
            FROM salidas_detalle d
            INNER JOIN salidas s ON s.id = d.salida_id
            CROSS JOIN LATERAL (
                SELECT d.cantidad - COALESCE(SUM(dd.cantidad), 0) AS Pendiente
                FROM devoluciones_detalle dd
                INNER JOIN devoluciones dv ON dv.id = dd.devolucion_id
                WHERE dd.salida_detalle_id = d.id
                  AND UPPER(dv.estado) = UPPER(@Aprobado)
                  AND NOT COALESCE(dv.anulada, false)
            ) p
            WHERE d.salida_id = @Id
              AND s.tipo_salida = @TipoDevolutivo
              AND p.Pendiente > 0
            ORDER BY d.bien_id, d.placa;";

        return (await cn.QueryAsync<DevolucionDetalleDTO>(sql, new
        {
            Id = salidaId,
            Aprobado = est.Aprobado,
            TipoDevolutivo = TipoSalidaDevolutivo
        })).ToList();
    }

    // ═════════════════ LISTADO ═════════════════
    public async Task<ResultadoPaginado<DevolucionDTO>> ObtenerPaginadoAsync(
        int pagina = 1, int tamano = 25, string? filtro = null)
    {
        if (pagina < 1) pagina = 1;
        if (tamano < 1) tamano = 25;
        if (tamano > 200) tamano = 200;

        var p = new DynamicParameters();
        var where = "";

        if (!string.IsNullOrWhiteSpace(filtro))
        {
            where = @" AND (CAST(d.numero AS TEXT) = @Exacto
                            OR CAST(s.numero_salida AS TEXT) = @Exacto
                            OR f.nombre_completo ILIKE @Buscar)";
            p.Add("Buscar", "%" + filtro.Trim() + "%");
            p.Add("Exacto", filtro.Trim());
        }

        p.Add("Tamano", tamano);
        p.Add("Offset", (pagina - 1) * tamano);

        var sqlCount = @"
            SELECT COUNT(*)
            FROM devoluciones d
            LEFT JOIN funcionarios f ON f.id = d.funcionario_id
            LEFT JOIN salidas s ON s.id = d.salida_id
            WHERE 1 = 1 " + where + ";";

        var sqlData = @"
            SELECT d.id,
                   d.numero,
                   d.anio,
                   d.salida_id       AS SalidaId,
                   s.numero_salida   AS NumeroSalida,
                   s.numero_salida || '/' || s.anio AS NumeroA22,
                   d.fecha::timestamp AS Fecha,
                   d.ciudad,
                   d.funcionario_id  AS FuncionarioId,
                   f.nombre_completo AS FuncionarioNombre,
                   f.cedula          AS FuncionarioCedula,
                   d.recibido_por    AS RecibidoPor,
                   d.oficina_recibe  AS OficinaRecibe,
                   d.observaciones,
                   d.estado,
                   d.anulada,
                   d.anulada_motivo  AS AnuladaMotivo,
                   d.elaboro,
                   d.cargo_elaboro   AS CargoElaboro,
                   d.institucion_id  AS InstitucionId
            FROM devoluciones d
            LEFT JOIN funcionarios f ON f.id = d.funcionario_id
            LEFT JOIN salidas s ON s.id = d.salida_id
            WHERE 1 = 1 " + where + @"
            ORDER BY d.fecha DESC, d.numero DESC NULLS LAST
            LIMIT @Tamano OFFSET @Offset;";

        using var cn = new NpgsqlConnection(_cs);
        var total = await cn.ExecuteScalarAsync<int>(sqlCount, p);
        var items = (await cn.QueryAsync<DevolucionDTO>(sqlData, p)).ToList();

        return new ResultadoPaginado<DevolucionDTO>
        {
            Items = items,
            TotalRegistros = total,
            PaginaActual = pagina,
            TamanoPagina = tamano
        };
    }

    // ═════════════════ POR ID ═════════════════
    public async Task<DevolucionDTO?> ObtenerPorIdAsync(int id)
    {
        const string sql = @"
            SELECT d.id,
                   d.numero,
                   d.anio,
                   d.salida_id       AS SalidaId,
                   s.numero_salida   AS NumeroSalida,
                   s.numero_salida || '/' || s.anio AS NumeroA22,
                   d.fecha::timestamp AS Fecha,
                   d.ciudad,
                   d.funcionario_id  AS FuncionarioId,
                   f.nombre_completo AS FuncionarioNombre,
                   f.cedula          AS FuncionarioCedula,
                   d.recibido_por    AS RecibidoPor,
                   d.oficina_recibe  AS OficinaRecibe,
                   d.observaciones,
                   d.estado,
                   d.anulada,
                   d.anulada_motivo  AS AnuladaMotivo,
                   d.elaboro,
                   d.cargo_elaboro   AS CargoElaboro,
                   d.institucion_id  AS InstitucionId
            FROM devoluciones d
            LEFT JOIN funcionarios f ON f.id = d.funcionario_id
            LEFT JOIN salidas s ON s.id = d.salida_id
            WHERE d.id = @Id;";

        const string sqlDet = @"
            SELECT id,
                   devolucion_id     AS DevolucionId,
                   salida_detalle_id AS SalidaDetalleId,
                   bien_id           AS BienId,
                   placa_id          AS PlacaId,
                   placa,
                   elemento          AS Elemento,
                   marca,
                   serie,
                   especificaciones,
                   cantidad          AS Cantidad,
                   valor_unitario    AS ValorUnitario,
                   estado_fisico     AS EstadoFisico
            FROM devoluciones_detalle
            WHERE devolucion_id = @Id
            ORDER BY id;";

        using var cn = new NpgsqlConnection(_cs);
        var cab = await cn.QueryFirstOrDefaultAsync<DevolucionDTO>(sql, new { Id = id });
        if (cab is null) return null;

        cab.Lineas = (await cn.QueryAsync<DevolucionDetalleDTO>(sqlDet, new { Id = id })).ToList();
        return cab;
    }

    // ═════════════════ DEVOLUCIÓN EXISTENTE DE UNA SALIDA ═════════════════

    // Prioriza el BORRADOR (para editarlo); si no hay, devuelve la última aprobada.
    public async Task<DevolucionDTO?> ObtenerPorSalidaAsync(int salidaId)
    {
        using var cn = new NpgsqlConnection(_cs);
        var est = await ObtenerEstadosAsync(cn);

        var id = await cn.ExecuteScalarAsync<int?>(@"
            SELECT id
            FROM devoluciones
            WHERE salida_id = @SalidaId
              AND NOT COALESCE(anulada, false)
            ORDER BY CASE WHEN UPPER(estado) = UPPER(@Inicial) THEN 0 ELSE 1 END,
                     id DESC
            LIMIT 1;",
            new { SalidaId = salidaId, Inicial = est.Inicial });

        if (id is null) return null;
        return await ObtenerPorIdAsync(id.Value);
    }


    // ═════════════════ CREAR (BORRADOR) ═════════════════
    // numero NOT NULL: se guarda un temporal (-id). El oficial A23 se asigna al aprobar.
    public async Task<int> CrearAsync(DevolucionDTO dto)
    {
        Validar(dto);

        using var cn = new NpgsqlConnection(_cs);
        await cn.OpenAsync();
        using var tx = await cn.BeginTransactionAsync();

        try
        {
            var est = await ObtenerEstadosAsync(cn, tx);
            await ValidarCantidadesAsync(cn, tx, dto, null, est.Aprobado);

            const string sqlCab = @"
                INSERT INTO devoluciones
                  (numero, anio, salida_id, fecha, ciudad, funcionario_id,
                   recibido_por, oficina_recibe, observaciones, estado, anulada,
                   institucion_id, usuario_registra_id, elaboro, cargo_elaboro)
                VALUES
                  (0, @Anio, @SalidaId, @Fecha::date, @Ciudad, @FuncionarioId,
                   @RecibidoPor, @OficinaRecibe, @Observaciones, @Estado, false,
                   @InstitucionId, @UsuarioId, @Elaboro, @CargoElaboro)
                RETURNING id;";

            int id = await cn.ExecuteScalarAsync<int>(sqlCab, new
            {
                Anio = dto.Anio ?? dto.Fecha.Year,
                dto.SalidaId,
                Fecha = dto.Fecha.Date,
                dto.Ciudad,
                dto.FuncionarioId,
                dto.RecibidoPor,
                dto.OficinaRecibe,
                dto.Observaciones,
                Estado = est.Inicial,
                InstitucionId = dto.InstitucionId > 0 ? dto.InstitucionId : _sesion.InstitucionId,
                UsuarioId = _sesion.UsuarioActual?.Id,
                dto.Elaboro,
                dto.CargoElaboro
            }, tx);

            // Temporal único y negativo: no choca con un consecutivo real.
            await cn.ExecuteAsync(
                "UPDATE devoluciones SET numero = -@Id WHERE id = @Id;",
                new { Id = id }, tx);

            await InsertarDetalleAsync(cn, tx, id, dto.Lineas);
            await tx.CommitAsync();
            return id;
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    // ═════════════════ ACTUALIZAR BORRADOR ═════════════════
    public async Task ActualizarAsync(DevolucionDTO dto)
    {
        if (dto.Id <= 0)
            throw new InvalidOperationException("Devolución inválida.");

        Validar(dto);

        using var cn = new NpgsqlConnection(_cs);
        await cn.OpenAsync();
        using var tx = await cn.BeginTransactionAsync();

        try
        {
            var est = await ObtenerEstadosAsync(cn, tx);

            var estado = await cn.QueryFirstOrDefaultAsync<string>(
                "SELECT estado FROM devoluciones WHERE id = @Id FOR UPDATE;",
                new { dto.Id }, tx);

            if (estado is null)
                throw new InvalidOperationException("La devolución no existe.");

            if (!string.Equals(estado, est.Inicial, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Solo se edita en estado inicial.");

            await ValidarCantidadesAsync(cn, tx, dto, dto.Id, est.Aprobado);

            await cn.ExecuteAsync(@"
                UPDATE devoluciones SET
                    anio = @Anio,
                    fecha = @Fecha::date,
                    ciudad = @Ciudad,
                    funcionario_id = @FuncionarioId,
                    recibido_por = @RecibidoPor,
                    oficina_recibe = @OficinaRecibe,
                    observaciones = @Observaciones,
                    elaboro = @Elaboro,
                    cargo_elaboro = @CargoElaboro,
                    updated_at = now()
                WHERE id = @Id;",
                new
                {
                    dto.Id,
                    Anio = dto.Anio ?? dto.Fecha.Year,
                    Fecha = dto.Fecha.Date,
                    dto.Ciudad,
                    dto.FuncionarioId,
                    dto.RecibidoPor,
                    dto.OficinaRecibe,
                    dto.Observaciones,
                    dto.Elaboro,
                    dto.CargoElaboro
                }, tx);

            await cn.ExecuteAsync(
                "DELETE FROM devoluciones_detalle WHERE devolucion_id = @Id;",
                new { dto.Id }, tx);

            await InsertarDetalleAsync(cn, tx, dto.Id, dto.Lineas);
            await tx.CommitAsync();
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    // ═════════════════ APROBAR (consecutivo A23) ═════════════════
    public async Task<int> AprobarAsync(int id)
    {
        using var cn = new NpgsqlConnection(_cs);
        await cn.OpenAsync();
        using var tx = await cn.BeginTransactionAsync();

        try
        {
            var est = await ObtenerEstadosAsync(cn, tx);

            var d = await cn.QueryFirstOrDefaultAsync<CabA23>(@"
                SELECT id, estado, anio, fecha::timestamp AS Fecha, salida_id AS SalidaId
                FROM devoluciones
                WHERE id = @Id
                FOR UPDATE;", new { Id = id }, tx)
                ?? throw new InvalidOperationException("La devolución no existe.");

            if (!string.Equals(d.Estado, est.Inicial, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Solo se aprueba en estado inicial.");

            int anio = d.Anio ?? d.Fecha.Year;
            int n = await SiguienteNumeroA23Async(cn, tx, anio);


            await cn.ExecuteAsync(@"
                UPDATE devoluciones
                   SET estado = @EstadoAprobado,
                       numero = @N,
                       anio = @Anio,
                       updated_at = now()
                 WHERE id = @Id;",
                new { EstadoAprobado = est.Aprobado, N = n, Anio = anio, Id = id }, tx);

            // Marcar devueltas las líneas del A22 que quedaron completas.
            // Sin stock ni kardex: la existencia devolutiva se maneja por placas.
            await cn.ExecuteAsync(@"
                UPDATE salidas_detalle sd
                   SET devuelto = true,
                       devolucion_id = @Id
                 WHERE sd.id IN (
                        SELECT dd.salida_detalle_id
                        FROM devoluciones_detalle dd
                        WHERE dd.devolucion_id = @Id)
                   AND sd.cantidad <= COALESCE((
                        SELECT SUM(dd2.cantidad)
                        FROM devoluciones_detalle dd2
                        INNER JOIN devoluciones dv2 ON dv2.id = dd2.devolucion_id
                        WHERE dd2.salida_detalle_id = sd.id
                          AND UPPER(dv2.estado) = UPPER(@EstadoAprobado)
                          AND NOT COALESCE(dv2.anulada, false)), 0);",
                new { Id = id, EstadoAprobado = est.Aprobado }, tx);

            // ── Placas: en_custodia → devuelta ──
            var sinPlaca = await cn.ExecuteScalarAsync<int>(@"
                SELECT COUNT(*) FROM devoluciones_detalle
                WHERE devolucion_id = @Id AND placa_id IS NULL;", new { Id = id }, tx);

            if (sinPlaca > 0)
                throw new InvalidOperationException(
                    "La devolución tiene líneas sin placa_id; elimínelas y vuelva a registrarlas.");

            var placasA23 = (await cn.QueryAsync<PlacaEstadoA23>(@"
                SELECT p.id AS Id, p.placa AS Placa, p.estado AS Estado
                FROM devoluciones_detalle dd
                JOIN placas p ON p.id = dd.placa_id
                WHERE dd.devolucion_id = @Id
                ORDER BY p.placa
                FOR UPDATE OF p;", new { Id = id }, tx)).ToList();

            var noCustodia = placasA23
                .Where(x => !string.Equals(x.Estado, "en_custodia", StringComparison.OrdinalIgnoreCase))
                .Select(x => $"{x.Placa} ({x.Estado})")
                .ToList();

            if (noCustodia.Count > 0)
                throw new InvalidOperationException(
                    "No se puede aprobar: estas placas no están en custodia: " + string.Join("; ", noCustodia) + ".");

            await cn.ExecuteAsync(@"
                UPDATE placas
                   SET estado = 'devuelta',
                       updated_at = NOW()
                 WHERE id IN (
                        SELECT placa_id
                        FROM devoluciones_detalle
                        WHERE devolucion_id = @Id
                          AND placa_id IS NOT NULL);",
                new { Id = id }, tx);

            await tx.CommitAsync();
            return n;
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    // ═════════════════ ANULAR ═════════════════
    public async Task AnularAsync(int id, string motivo)
    {
        if (string.IsNullOrWhiteSpace(motivo))
            throw new InvalidOperationException("El motivo es obligatorio.");

        using var cn = new NpgsqlConnection(_cs);
        await cn.OpenAsync();
        using var tx = await cn.BeginTransactionAsync();

        try
        {
            var est = await ObtenerEstadosAsync(cn, tx);

            var cab = await cn.QueryFirstOrDefaultAsync<CabA23>(@"
                SELECT id, estado, anio, fecha::timestamp AS Fecha, salida_id AS SalidaId
                FROM devoluciones
                WHERE id = @Id
                FOR UPDATE;", new { Id = id }, tx)
                ?? throw new InvalidOperationException("La devolución no existe.");

            if (string.Equals(cab.Estado, est.Anulado, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("La devolución ya está anulada.");

            // Si estaba aprobada, liberar las líneas del A22 que dejaron de estar completas
            if (string.Equals(cab.Estado, est.Aprobado, StringComparison.OrdinalIgnoreCase))
            {
                await cn.ExecuteAsync(@"
                    UPDATE salidas_detalle sd
                       SET devuelto = false,
                           devolucion_id = NULL
                     WHERE sd.id IN (
                            SELECT dd.salida_detalle_id
                            FROM devoluciones_detalle dd
                            WHERE dd.devolucion_id = @Id)
                       AND sd.cantidad > COALESCE((
                            SELECT SUM(dd2.cantidad)
                            FROM devoluciones_detalle dd2
                            INNER JOIN devoluciones dv2 ON dv2.id = dd2.devolucion_id
                            WHERE dd2.salida_detalle_id = sd.id
                              AND UPPER(dv2.estado) = UPPER(@EstadoAprobado)
                              AND NOT COALESCE(dv2.anulada, false)
                              AND dv2.id <> @Id), 0);",
                    new { Id = id, EstadoAprobado = est.Aprobado }, tx);

                // ── Placas: devuelta → en_custodia ──
                await cn.ExecuteAsync(@"
                    UPDATE placas p
                       SET estado = 'en_custodia',
                           updated_at = NOW()
                     WHERE p.id IN (
                            SELECT dd.placa_id
                            FROM devoluciones_detalle dd
                            WHERE dd.devolucion_id = @Id
                              AND dd.placa_id IS NOT NULL)
                       AND p.estado = 'devuelta';",
                    new { Id = id }, tx);
            }

            await cn.ExecuteAsync(@"
                UPDATE devoluciones
                   SET estado = @EstadoAnulado,
                       anulada = true,
                       anulada_por = @UsuarioId,
                       anulada_fecha = now(),
                       anulada_motivo = @Motivo,
                       updated_at = now()
                 WHERE id = @Id
                   AND NOT COALESCE(anulada, false);",
                new
                {
                    Id = id,
                    EstadoAnulado = est.Anulado,
                    Motivo = motivo,
                    UsuarioId = _sesion.UsuarioActual?.Id
                }, tx);

            await tx.CommitAsync();
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    // ═════════════════ HOJA DE RUTA (A22 → A23 …) ═════════════════
    public async Task<List<HojaRutaMovimientoDTO>> ObtenerHojaRutaAsync(string placa)
    {
        if (string.IsNullOrWhiteSpace(placa))
            return new List<HojaRutaMovimientoDTO>();

        using var cn = new NpgsqlConnection(_cs);
        var est = await ObtenerEstadosAsync(cn);

        const string sql = @"
            SELECT sd.bien_id            AS BienId,
                   COALESCE(sd.placa, '') AS Placa,
                   COALESCE(sd.serie, '') AS Serie,
                   s.fecha::timestamp     AS Fecha,
                   @DocA22                AS DocumentoTipo,
                   s.numero_salida        AS Numero,
                   s.anio                 AS Anio,
                   NULL::integer          AS FuncionarioOrigenId,
                   s.funcionario_recibe_id AS FuncionarioDestinoId,
                   s.dependencia_id       AS DependenciaId,
                   s.oficina_id           AS OficinaId,
                   COALESCE(sd.estado_fisico, '') AS EstadoFisico,
                   COALESCE(s.observaciones, '')  AS Observaciones,
                   s.id                   AS SalidaId,
                   NULL::integer          AS DevolucionId
            FROM salidas_detalle sd
            INNER JOIN salidas s ON s.id = sd.salida_id
            WHERE s.tipo_salida = @TipoDevolutivo
              AND UPPER(s.estado) = UPPER(@Aprobado)
              AND NOT COALESCE(s.anulada, false)
              AND UPPER(COALESCE(sd.placa, '')) = UPPER(@Placa)

            UNION ALL

            SELECT dd.bien_id,
                   COALESCE(dd.placa, ''),
                   COALESCE(dd.serie, ''),
                   dv.fecha::timestamp,
                   @DocA23,
                   dv.numero,
                   dv.anio,
                   dv.funcionario_id,
                   NULL::integer,
                   s.dependencia_id,
                   s.oficina_id,
                   COALESCE(dd.estado_fisico, ''),
                   COALESCE(dv.observaciones, ''),
                   dv.salida_id,
                   dv.id
            FROM devoluciones_detalle dd
            INNER JOIN devoluciones dv ON dv.id = dd.devolucion_id
            LEFT JOIN salidas s ON s.id = dv.salida_id
            WHERE UPPER(dv.estado) = UPPER(@Aprobado)
              AND NOT COALESCE(dv.anulada, false)
              AND UPPER(COALESCE(dd.placa, '')) = UPPER(@Placa)

            ORDER BY Fecha, Numero;";

        return (await cn.QueryAsync<HojaRutaMovimientoDTO>(sql, new
        {
            Placa = placa,
            Aprobado = est.Aprobado,
            TipoDevolutivo = TipoSalidaDevolutivo,
            DocA22 = DocumentoA22,
            DocA23 = DocumentoA23
        })).ToList();
    }


    // Consecutivo A23 por año sin depender de la tabla consecutivos.
    // MAX(numero)+1 de los aprobados (numero > 0) + lock de transacción.
    private static async Task<int> SiguienteNumeroA23Async(
        NpgsqlConnection cn, NpgsqlTransaction tx, int anio)
    {
        await cn.ExecuteAsync(
            "SELECT pg_advisory_xact_lock(hashtext(@Tipo), @Anio::int);",
            new { Tipo = TipoConsecutivoA23, Anio = anio }, tx);

        return await cn.ExecuteScalarAsync<int>(@"
            SELECT COALESCE(MAX(numero), 0) + 1
            FROM devoluciones
            WHERE anio = @Anio
              AND numero > 0;",
            new { Anio = anio }, tx);
    }

    // ═════════════════ HELPERS ═════════════════
    private static void Validar(DevolucionDTO dto)
    {
        if (dto.SalidaId <= 0)
            throw new InvalidOperationException("Falta el A22 de origen.");

        if (dto.Lineas is null || dto.Lineas.Count == 0)
            throw new InvalidOperationException("Agregue al menos un elemento.");

        if (string.IsNullOrWhiteSpace(dto.RecibidoPor))
            throw new InvalidOperationException("Indique quién recibe.");

        foreach (var l in dto.Lineas)
        {
            if (l.Cantidad <= 0)
                throw new InvalidOperationException($"'{l.Elemento}': cantidad inválida.");

            if (l.Cantidad > l.CantidadPendiente)
                throw new InvalidOperationException(
                    $"'{l.Elemento}': no puede devolver más de lo pendiente ({l.CantidadPendiente}).");
        }
    }

    private static async Task ValidarCantidadesAsync(
        NpgsqlConnection cn, NpgsqlTransaction tx,
        DevolucionDTO dto, int? devolucionActual, string estadoAprobado)
    {
        foreach (var l in dto.Lineas)
        {
            var devuelto = await cn.ExecuteScalarAsync<decimal>(@"
                SELECT COALESCE(SUM(dd.cantidad), 0)
                FROM devoluciones_detalle dd
                JOIN devoluciones d ON d.id = dd.devolucion_id
                WHERE dd.salida_detalle_id = @Sd
                  AND UPPER(d.estado) = UPPER(@EstadoAprobado)
                  AND NOT COALESCE(d.anulada, false)
                  AND (@Actual IS NULL OR d.id <> @Actual);",
                new { Sd = l.SalidaDetalleId, Actual = devolucionActual, EstadoAprobado = estadoAprobado }, tx);

            if (devuelto + l.Cantidad > l.CantidadPendiente)
                throw new InvalidOperationException(
                    $"'{l.Elemento}': ya se devolvió {devuelto} de {l.CantidadPendiente}.");
        }
    }

    private static async Task InsertarDetalleAsync(
        NpgsqlConnection cn, NpgsqlTransaction tx,
        int devolucionId, List<DevolucionDetalleDTO> lineas)
    {
        const string sql = @"
            INSERT INTO devoluciones_detalle
              (devolucion_id, salida_detalle_id, bien_id, placa, elemento, marca, serie,
               especificaciones, cantidad, valor_unitario, estado_fisico, placa_id)
            VALUES
              (@DevolucionId, @SalidaDetalleId, @BienId, @Placa, @Elemento, @Marca, @Serie,
               @Especificaciones, @Cantidad, @ValorUnitario, @EstadoFisico,
               (SELECT sd.placa_id FROM salidas_detalle sd WHERE sd.id = @SalidaDetalleId));";

        foreach (var l in lineas)
        {
            await cn.ExecuteAsync(sql, new
            {
                DevolucionId = devolucionId,
                l.SalidaDetalleId,
                l.BienId,
                l.Placa,
                l.Elemento,
                l.Marca,
                l.Serie,
                l.Especificaciones,
                l.Cantidad,
                l.ValorUnitario,
                l.EstadoFisico
            }, tx);
        }
    }

    private sealed class CabA23
    {
        public int Id { get; set; }
        public string Estado { get; set; } = "";
        public int? Anio { get; set; }
        public DateTime Fecha { get; set; }
        public int SalidaId { get; set; }
    }

    private sealed class PlacaEstadoA23
    {
        public int Id { get; set; }
        public string Placa { get; set; } = "";
        public string Estado { get; set; } = "";
    }
}
