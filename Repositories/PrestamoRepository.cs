using Almacen.DTOs;
using Almacen.Helpers;
using Almacen.Interfaces;
using Almacen.Services;
using Dapper;
using Npgsql;

namespace Almacen.Repositories;

public class PrestamoRepository : IPrestamoRepository
{
    private readonly string _cs;
    private readonly UsuarioSesionService _sesion;

    public PrestamoRepository(IConfiguration cfg, UsuarioSesionService sesion)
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

        var sql = condiciones.Count > 0 ? " AND " + string.Join(" AND ", condiciones) : string.Empty;
        return (sql, parametros);
    }

    private const string BaseSelect = @"
        SELECT
            p.id, 
            p.bien_id AS BienId, 
            p.funcionario_solicita_id AS FuncionarioSolicitaId,
            p.fecha_devolucion_prevista::timestamp AS FechaDevolucionPrevista,
            p.motivo, 
            p.observaciones_entrega AS ObservacionesEntrega, 
            p.observaciones_devolucion AS ObservacionesDevolucion,
            p.estado_bien_entrega AS EstadoBienEntrega, 
            p.estado_bien_devolucion AS EstadoBienDevolucion,
            p.institucion_id AS InstitucionId, 
            p.dependencia_id AS DependenciaId,
            p.estado AS Estado, 
            p.fecha_solicitud::timestamp AS FechaSolicitud,
            p.fecha_aprobacion::timestamp AS FechaAprobacion,
            p.fecha_prestamo::timestamp AS FechaPrestamo,
            p.fecha_devolucion_real::timestamp AS FechaDevolucionReal,
            p.anulada AS Anulada, 
            p.anulada_por AS AnuladaPor, 
            p.anulada_fecha::timestamp AS AnuladaFecha, 
            p.anulada_motivo AS AnuladaMotivo,
            p.anulada_por_email AS AnuladaPorEmail,
            p.anulada_por_nombre AS AnuladaPorNombre,
            p.funcionario_aprueba_id AS FuncionarioApruebaId,
            b.codigo AS BienCodigo, 
            b.nombre AS BienNombre,
            c.nombre AS BienCategoriaNombre,
            fs.nombre_completo AS FuncionarioSolicitaNombre, 
            fs.cedula AS FuncionarioSolicitaCedula,
            fa.nombre_completo AS FuncionarioApruebaNombre,
            d.nombre AS DependenciaNombre
        FROM prestamos p
        LEFT JOIN bienes b ON b.id = p.bien_id
        LEFT JOIN categorias c ON c.id = b.categoria_id
        LEFT JOIN funcionarios fs ON fs.id = p.funcionario_solicita_id
        LEFT JOIN funcionarios fa ON fa.id = p.funcionario_aprueba_id
        LEFT JOIN dependencias d ON d.id = p.dependencia_id";

    public async Task<ResultadoPaginado<PrestamoDTO>> ObtenerPaginadoAsync(
        int pagina, int tamano, string? filtroTexto, string? filtroEstado,
        DateTime? filtroFechaDesde, DateTime? filtroFechaHasta)
    {
        if (pagina < 1) pagina = 1;
        if (tamano < 1) tamano = 25;

        var (filtroInst, parametros) = ConstruirFiltros("p");
        var condiciones = new List<string> { "p.anulada = FALSE" };

        bool tieneBusqueda = !string.IsNullOrWhiteSpace(filtroTexto);
        if (tieneBusqueda)
        {
            condiciones.Add(@"(b.codigo ILIKE @Buscar OR b.nombre ILIKE @Buscar 
                              OR p.motivo ILIKE @Buscar OR fs.nombre_completo ILIKE @Buscar)");
            parametros.Add("Buscar", $"%{filtroTexto}%");
        }

        if (!string.IsNullOrWhiteSpace(filtroEstado))
        {
            if (filtroEstado == "ACTIVOS")
            {
                condiciones.Add("p.estado IN ('SOLICITADO', 'APROBADO', 'PRESTADO', 'VENCIDO')");
            }
            else if (filtroEstado == "HISTORICO")
            {
                condiciones.Add("p.estado IN ('DEVUELTO', 'RECHAZADO', 'ANULADO')");
            }
            else
            {
                condiciones.Add("p.estado = @Estado");
                parametros.Add("Estado", filtroEstado);
            }
        }

        if (filtroFechaDesde.HasValue)
        {
            condiciones.Add("p.fecha_solicitud >= @FechaDesde");
            parametros.Add("FechaDesde", filtroFechaDesde.Value.Date);
        }

        if (filtroFechaHasta.HasValue)
        {
            condiciones.Add("p.fecha_solicitud <= @FechaHasta");
            parametros.Add("FechaHasta", filtroFechaHasta.Value.Date);
        }

        var whereExtra = " AND " + string.Join(" AND ", condiciones);
        parametros.Add("Tamano", tamano);
        parametros.Add("Offset", (pagina - 1) * tamano);

        string sqlCount = tieneBusqueda
            ? $@"SELECT COUNT(*) FROM prestamos p LEFT JOIN bienes b ON b.id = p.bien_id LEFT JOIN funcionarios fs ON fs.id = p.funcionario_solicita_id WHERE 1=1 {filtroInst} {whereExtra};"
            : $@"SELECT COUNT(*) FROM prestamos p WHERE 1=1 {filtroInst} {whereExtra};";

        var sqlData = $@"{BaseSelect} WHERE 1=1 {filtroInst} {whereExtra} ORDER BY p.fecha_solicitud DESC, p.id DESC LIMIT @Tamano OFFSET @Offset;";

        using var cn = new NpgsqlConnection(_cs);
        var total = await cn.ExecuteScalarAsync<int>(sqlCount, parametros);
        var items = (await cn.QueryAsync<PrestamoDTO>(sqlData, parametros)).ToList();

        return new ResultadoPaginado<PrestamoDTO> { Items = items, TotalRegistros = total, PaginaActual = pagina, TamanoPagina = tamano };
    }

    private class MetricasDb
    {
        public long Activos { get; set; }
        public long Vencidos { get; set; }
        public long Devueltos { get; set; }
        public long Total { get; set; }
    }

    public async Task<(int Activos, int Vencidos, int Devueltos, int Total)> ObtenerMetricasAsync()
    {
        var (filtro, parametros) = ConstruirFiltros("p");
        var sql = $@"
            SELECT 
                COUNT(CASE WHEN p.estado IN ('SOLICITADO', 'APROBADO', 'PRESTADO') THEN 1 END) AS Activos,
                COUNT(CASE WHEN p.estado = 'VENCIDO' THEN 1 END) AS Vencidos,
                COUNT(CASE WHEN p.estado = 'DEVUELTO' THEN 1 END) AS Devueltos,
                COUNT(*) AS Total
            FROM prestamos p
            WHERE p.anulada = FALSE {filtro};";

        using var cn = new NpgsqlConnection(_cs);
        var m = await cn.QueryFirstOrDefaultAsync<MetricasDb>(sql, parametros);

        if (m == null) return (0, 0, 0, 0);
        return ((int)m.Activos, (int)m.Vencidos, (int)m.Devueltos, (int)m.Total);
    }

    public async Task<PrestamoDTO?> ObtenerPorIdAsync(int id)
    {
        var (filtro, param) = ConstruirFiltros("p");
        param.Add("Id", id);
        var sql = $"{BaseSelect} WHERE p.id = @Id {filtro};";
        using var cn = new NpgsqlConnection(_cs);
        return await cn.QueryFirstOrDefaultAsync<PrestamoDTO>(sql, param);
    }

    public async Task<int> CrearAsync(PrestamoDTO dto)
    {
        if (!_sesion.EsSuperAdmin) dto.InstitucionId = _sesion.InstitucionId;
        if (!_sesion.VeTodasLasDependencias) dto.DependenciaId = _sesion.DependenciaId;

        const string sql = @"
            INSERT INTO prestamos (bien_id, funcionario_solicita_id, fecha_devolucion_prevista, motivo, observaciones_entrega, institucion_id, dependencia_id, estado, fecha_solicitud, anulada)
            VALUES (@BienId, @FuncionarioSolicitaId, @FechaDevolucionPrevista, @Motivo, @ObservacionesEntrega, @InstitucionId, @DependenciaId, 'SOLICITADO', NOW(), FALSE)
            RETURNING id;";
        using var cn = new NpgsqlConnection(_cs);
        return await cn.ExecuteScalarAsync<int>(sql, dto);
    }

    public async Task AprobarAsync(int id, int funcionarioApruebaId)
    {
        const string sql = "UPDATE prestamos SET estado = 'APROBADO', funcionario_aprueba_id = @FuncId, fecha_aprobacion = NOW() WHERE id = @Id AND estado = 'SOLICITADO';";
        using var cn = new NpgsqlConnection(_cs);
        await cn.ExecuteAsync(sql, new { Id = id, FuncId = funcionarioApruebaId });
    }

    public async Task RechazarAsync(int id, string motivo)
    {
        const string sql = "UPDATE prestamos SET estado = 'RECHAZADO', observaciones_entrega = COALESCE(observaciones_entrega || ' | ', '') || 'Rechazado: ' || @Motivo WHERE id = @Id AND estado = 'SOLICITADO';";
        using var cn = new NpgsqlConnection(_cs);
        await cn.ExecuteAsync(sql, new { Id = id, Motivo = motivo });
    }

    public async Task EntregarAsync(int id, string estadoBienEntrega, string? observaciones)
    {
        const string sql = "UPDATE prestamos SET estado = 'PRESTADO', fecha_prestamo = NOW(), estado_bien_entrega = @Estado, observaciones_entrega = @Obs WHERE id = @Id AND estado = 'APROBADO';";
        using var cn = new NpgsqlConnection(_cs);
        await cn.ExecuteAsync(sql, new { Id = id, Estado = estadoBienEntrega, Obs = observaciones });
    }

    public async Task DevolverAsync(int id, string estadoBienDevolucion, string? observaciones)
    {
        const string sql = "UPDATE prestamos SET estado = 'DEVUELTO', fecha_devolucion_real = NOW(), estado_bien_devolucion = @Estado, observaciones_devolucion = @Obs WHERE id = @Id AND (estado = 'PRESTADO' OR estado = 'VENCIDO');";
        using var cn = new NpgsqlConnection(_cs);
        await cn.ExecuteAsync(sql, new { Id = id, Estado = estadoBienDevolucion, Obs = observaciones });
    }

    public async Task AnularAsync(int id)
    {
        const string sql = "UPDATE prestamos SET estado = 'ANULADO', anulada = TRUE, anulada_fecha = NOW() WHERE id = @Id AND estado IN ('SOLICITADO', 'APROBADO');";
        using var cn = new NpgsqlConnection(_cs);
        await cn.ExecuteAsync(sql, new { Id = id });
    }

    public async Task AnularRegistroAsync(int id, string motivo)
    {
        const string sql = @"
            UPDATE prestamos 
            SET anulada = TRUE, anulada_por = @UsuarioId, anulada_fecha = NOW(), anulada_motivo = @Motivo, anulada_por_email = @Email, anulada_por_nombre = @Nombre
            WHERE id = @Id AND estado IN ('DEVUELTO', 'RECHAZADO', 'ANULADO');";
        using var cn = new NpgsqlConnection(_cs);
        await cn.ExecuteAsync(sql, new { Id = id, UsuarioId = _sesion.UsuarioActual?.Id, Motivo = motivo, Email = _sesion.UsuarioActual?.Email, Nombre = _sesion.UsuarioActual?.NombreCompleto });
    }

    public async Task<int> ActualizarVencidosAsync()
    {
        const string sql = @"
            UPDATE prestamos 
            SET estado = 'VENCIDO' 
            WHERE estado = 'PRESTADO' 
              AND fecha_devolucion_prevista < CURRENT_DATE;";
        using var cn = new NpgsqlConnection(_cs);
        return await cn.ExecuteAsync(sql);
    }
}