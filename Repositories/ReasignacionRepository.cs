using Almacen.DTOs;
using Almacen.Interfaces;
using Almacen.Services;
using Dapper;
using Npgsql;

namespace Almacen.Repositories;

public class ReasignacionRepository : IReasignacionRepository
{
    private readonly string _cs;
    private readonly UsuarioSesionService _sesion;
    private readonly ConsecutivoRepository _consecutivos;

    private const string TipoSalidaDevolutivo = "DEVOLUTIVO";
    private const string TipoConsecutivoA22 = "A22";
    private const string TipoConsecutivoA23 = "A23";

    public ReasignacionRepository(
        IConfiguration cfg,
        UsuarioSesionService sesion,
        ConsecutivoRepository consecutivos)
    {
        _cs = cfg.GetConnectionString("DefaultConnection")
              ?? throw new InvalidOperationException("Falta DefaultConnection.");
        _sesion = sesion;
        _consecutivos = consecutivos;
    }

    public async Task<ReasignacionResultadoDTO> ReasignarAsync(
        int salidaId,
        int nuevoFuncionarioId,
        int nuevaDependenciaId,
        int nuevaOficinaId,
        DateTime fecha,
        string? observaciones = null)
    {
        if (salidaId <= 0)
            throw new InvalidOperationException("Falta el A22 de origen.");
        if (nuevoFuncionarioId <= 0)
            throw new InvalidOperationException("Seleccione el funcionario que recibe.");
        if (nuevaDependenciaId <= 0)
            throw new InvalidOperationException("Seleccione la dependencia.");

        fecha = fecha == default ? DateTime.Today : fecha.Date;
        int anio = fecha.Year;

        using var cn = new NpgsqlConnection(_cs);
        await cn.OpenAsync();
        using var tx = await cn.BeginTransactionAsync();

        try
        {
            var est = await ObtenerEstadosAsync(cn, tx);

            var cab = await cn.QueryFirstOrDefaultAsync<SalidaCab>(@"
                SELECT s.id,
                       s.estado,
                       s.tipo_salida        AS TipoSalida,
                       s.fecha::timestamp   AS Fecha,
                       s.anio               AS Anio,
                       s.funcionario_recibe_id AS FuncionarioId,
                       COALESCE(f.nombre_completo, '') AS FuncionarioNombre,
                       COALESCE(f.cedula, '')          AS FuncionarioCedula,
                       COALESCE(s.entrega_nombre, '')  AS EntregaNombre,
                       COALESCE(s.oficina, '')         AS Oficina,
                       COALESCE(s.institucion_id, 0)   AS InstitucionId,
                       COALESCE(s.ciudad, '')          AS Ciudad,
                       COALESCE(s.elaboro, '')         AS Elaboro,
                       COALESCE(s.cargo_elaboro, '')   AS CargoElaboro
                FROM salidas s
                LEFT JOIN funcionarios f ON f.id = s.funcionario_recibe_id
                WHERE s.id = @Id
                FOR UPDATE OF s;", new { Id = salidaId }, tx)
                ?? throw new InvalidOperationException("El A22 no existe.");

            if (!string.Equals(cab.TipoSalida, TipoSalidaDevolutivo, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Solo se reasignan salidas A22 de devolutivos.");

            if (!string.Equals(cab.Estado, est.Aprobado, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Solo se reasigna un A22 aprobado.");

            var lineas = (await cn.QueryAsync<LineaCab>(@"
                SELECT sd.id                        AS SalidaDetalleId,
                       sd.bien_id                   AS BienId,
                       COALESCE(sd.codigo, '')      AS Codigo,
                       COALESCE(sd.descripcion, '') AS Descripcion,
                       COALESCE(sd.unidad_medida, '') AS UnidadMedida,
                       COALESCE(sd.cantidad, 0)     AS Cantidad,
                       COALESCE(sd.valor_unitario, 0) AS ValorUnitario,
                       COALESCE(sd.placa, '')       AS Placa,
                       COALESCE(sd.serie, '')       AS Serie,
                       COALESCE(sd.marca, '')       AS Marca,
                       COALESCE(sd.especificaciones, '') AS Especificaciones,
                       COALESCE(sd.estado_fisico, '')    AS EstadoFisico,
                       COALESCE(sd.devuelto, false) AS Devuelto
                FROM salidas_detalle sd
                WHERE sd.salida_id = @Id
                ORDER BY sd.orden, sd.id;", new { Id = salidaId }, tx)).ToList();

            if (lineas.Count == 0)
                throw new InvalidOperationException("El A22 no tiene elementos.");

            if (lineas.Any(l => l.Devuelto))
                throw new InvalidOperationException("El A22 ya tiene elementos devueltos.");

            var nombreNuevo = await cn.ExecuteScalarAsync<string>(
                "SELECT nombre_completo FROM funcionarios WHERE id = @Id;",
                new { Id = nuevoFuncionarioId }, tx)
                ?? throw new InvalidOperationException("El funcionario destino no existe.");

            var oficinaNombre = await cn.ExecuteScalarAsync<string?>(
                "SELECT nombre FROM ubicaciones WHERE id = @Id;",
                new { Id = nuevaOficinaId }, tx) ?? "";

            // Quien entrega/recibe en la cadena es el almacenista del A22 de origen (Omaira).
            string almacenista = string.IsNullOrWhiteSpace(cab.EntregaNombre)
                ? cab.FuncionarioNombre
                : cab.EntregaNombre;

            // ── 1) A23: devuelve el custodio actual, recibe el almacenista ──
            int a23Numero = await _consecutivos.ObtenerSiguienteAsync(cn, tx, TipoConsecutivoA23, anio);

            int a23Id = await cn.ExecuteScalarAsync<int>(@"
                INSERT INTO devoluciones
                  (numero, anio, salida_id, fecha, ciudad, funcionario_id,
                   recibido_por, oficina_recibe, observaciones, estado, anulada,
                   institucion_id, usuario_registra_id, elaboro, cargo_elaboro, created_at)
                VALUES
                  (@Numero, @Anio, @SalidaId, @Fecha::date, @Ciudad, @FuncionarioId,
                   @RecibidoPor, @OficinaRecibe, @Observaciones, @Estado, false,
                   @InstitucionId, @UsuarioId, @Elaboro, @CargoElaboro, NOW())
                RETURNING id;",
                new
                {
                    Numero = a23Numero,
                    Anio = anio,
                    SalidaId = salidaId,
                    Fecha = fecha,
                    Ciudad = cab.Ciudad,
                    FuncionarioId = cab.FuncionarioId,
                    RecibidoPor = almacenista,
                    OficinaRecibe = cab.Oficina,
                    Observaciones = string.IsNullOrWhiteSpace(observaciones)
                        ? "Reasignación de custodio" : observaciones,
                    Estado = est.Aprobado,
                    InstitucionId = cab.InstitucionId > 0 ? cab.InstitucionId : _sesion.InstitucionId,
                    UsuarioId = _sesion.UsuarioActual?.Id,
                    Elaboro = cab.Elaboro,
                    CargoElaboro = cab.CargoElaboro
                }, tx);

            foreach (var l in lineas)
            {
                await cn.ExecuteAsync(@"
                    INSERT INTO devoluciones_detalle
                      (devolucion_id, salida_detalle_id, bien_id, placa, elemento, marca, serie,
                       especificaciones, cantidad, valor_unitario, estado_fisico)
                    VALUES
                      (@DevolucionId, @SalidaDetalleId, @BienId, @Placa, @Elemento, @Marca, @Serie,
                       @Especificaciones, @Cantidad, @ValorUnitario, @EstadoFisico);",
                    new
                    {
                        DevolucionId = a23Id,
                        l.SalidaDetalleId,
                        l.BienId,
                        l.Placa,
                        Elemento = l.Descripcion,
                        l.Marca,
                        l.Serie,
                        l.Especificaciones,
                        l.Cantidad,
                        l.ValorUnitario,
                        l.EstadoFisico
                    }, tx);

                await cn.ExecuteAsync(@"
                    UPDATE salidas_detalle
                       SET devuelto = true,
                           devolucion_id = @DevId
                     WHERE id = @Id;",
                    new { DevId = a23Id, Id = l.SalidaDetalleId }, tx);
            }

            // ── 2) A22 nuevo: entrega el almacenista (Omaira), recibe el nuevo funcionario ──
            int a22Numero = await _consecutivos.ObtenerSiguienteAsync(cn, tx, TipoConsecutivoA22, anio);
            decimal total = lineas.Sum(l => l.Cantidad * l.ValorUnitario);

            int a22Id = await cn.ExecuteScalarAsync<int>(@"
                INSERT INTO salidas
                  (numero_salida, anio, fecha, tipo_salida, dependencia_id, oficina_id, oficina,
                   funcionario_recibe_id, entrega_nombre, motivo, observaciones, total, estado,
                   institucion_id, ciudad, elaboro, cargo_elaboro, fecha_aprobacion,
                   reasignacion_a23_id)
                VALUES
                  (@Numero, @Anio, @Fecha::date, @TipoSalida, @DependenciaId, @OficinaId, @Oficina,
                   @FuncionarioId, @EntregaNombre, @Motivo, @Observaciones, @Total, @Estado,
                   @InstitucionId, @Ciudad, @Elaboro, @CargoElaboro, NOW(),
                   @A23Id)
                RETURNING id;",
                new
                {
                    Numero = a22Numero,
                    Anio = anio,
                    Fecha = fecha,
                    TipoSalida = TipoSalidaDevolutivo,
                    DependenciaId = nuevaDependenciaId,
                    OficinaId = nuevaOficinaId,
                    Oficina = oficinaNombre,
                    FuncionarioId = nuevoFuncionarioId,
                    EntregaNombre = almacenista,
                    Motivo = $"Reasignación de A23-{a23Numero:0000}/{anio}",
                    Observaciones = observaciones,
                    Total = total,
                    Estado = est.Aprobado,
                    InstitucionId = cab.InstitucionId > 0 ? cab.InstitucionId : _sesion.InstitucionId,
                    Ciudad = cab.Ciudad,
                    Elaboro = cab.Elaboro,
                    CargoElaboro = cab.CargoElaboro,
                    A23Id = a23Id
                }, tx);

            int orden = 0;
            foreach (var l in lineas)
            {
                orden++;
                await cn.ExecuteAsync(@"
                    INSERT INTO salidas_detalle
                      (salida_id, bien_id, codigo, descripcion, unidad_medida,
                       cantidad_solicitada, cantidad, valor_unitario, valor_total, orden,
                       placa, serie, marca, especificaciones, estado_fisico, origen_bodega, devuelto)
                    VALUES
                      (@SalidaId, @BienId, @Codigo, @Descripcion, @UnidadMedida,
                       @Cantidad, @Cantidad, @ValorUnitario, @ValorTotal, @Orden,
                       @Placa, @Serie, @Marca, @Especificaciones, @EstadoFisico, false, false);",
                    new
                    {
                        SalidaId = a22Id,
                        l.BienId,
                        l.Codigo,
                        l.Descripcion,
                        l.UnidadMedida,
                        l.Cantidad,
                        l.ValorUnitario,
                        ValorTotal = Math.Round(l.Cantidad * l.ValorUnitario, 2),
                        Orden = orden,
                        l.Placa,
                        l.Serie,
                        l.Marca,
                        l.Especificaciones,
                        l.EstadoFisico
                    }, tx);
            }

            await tx.CommitAsync();

            return new ReasignacionResultadoDTO
            {
                A23Id = a23Id,
                A23Numero = a23Numero,
                A22Id = a22Id,
                A22Numero = a22Numero,
                Anio = anio
            };
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    private sealed class EstadosCfg
    {
        public string Inicial { get; set; } = "";
        public string Aprobado { get; set; } = "";
        public string Anulado { get; set; } = "";
    }

    private static async Task<EstadosCfg> ObtenerEstadosAsync(
        NpgsqlConnection cn, NpgsqlTransaction tx)
    {
        const string sql = @"
            SELECT MAX(CASE WHEN COALESCE(es_inicial, false) THEN codigo END) AS Inicial,
                   MAX(CASE WHEN NOT COALESCE(es_inicial, false)
                             AND NOT COALESCE(es_anulacion, false) THEN codigo END) AS Aprobado,
                   MAX(CASE WHEN COALESCE(es_anulacion, false) THEN codigo END) AS Anulado
            FROM estados
            WHERE COALESCE(activo, true) = true;";

        var e = await cn.QuerySingleAsync<EstadosCfg>(sql, transaction: tx);

        if (string.IsNullOrWhiteSpace(e.Inicial) || string.IsNullOrWhiteSpace(e.Aprobado))
            throw new InvalidOperationException(
                "La tabla estados no tiene configurados los estados inicial/aprobado.");

        return e;
    }

    private sealed class SalidaCab
    {
        public int Id { get; set; }
        public string Estado { get; set; } = "";
        public string TipoSalida { get; set; } = "";
        public DateTime Fecha { get; set; }
        public int? Anio { get; set; }
        public int? FuncionarioId { get; set; }
        public string FuncionarioNombre { get; set; } = "";
        public string FuncionarioCedula { get; set; } = "";
        public string EntregaNombre { get; set; } = "";
        public string Oficina { get; set; } = "";
        public int InstitucionId { get; set; }
        public string Ciudad { get; set; } = "";
        public string Elaboro { get; set; } = "";
        public string CargoElaboro { get; set; } = "";
    }

    private sealed class LineaCab
    {
        public int SalidaDetalleId { get; set; }
        public int BienId { get; set; }
        public string Codigo { get; set; } = "";
        public string Descripcion { get; set; } = "";
        public string UnidadMedida { get; set; } = "";
        public decimal Cantidad { get; set; }
        public decimal ValorUnitario { get; set; }
        public string Placa { get; set; } = "";
        public string Serie { get; set; } = "";
        public string Marca { get; set; } = "";
        public string Especificaciones { get; set; } = "";
        public string EstadoFisico { get; set; } = "";
        public bool Devuelto { get; set; }
    }
}
