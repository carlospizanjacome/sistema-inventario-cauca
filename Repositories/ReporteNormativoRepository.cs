using Almacen.DTOs;
using Almacen.Helpers;
using Almacen.Interfaces;
using Almacen.Services;
using Dapper;
using Npgsql;
using System.Data;

namespace Almacen.Repositories;

public class ReporteNormativoRepository : IReporteNormativoRepository
{
    private readonly string _cs;
    private readonly UsuarioSesionService _sesion;

    public ReporteNormativoRepository(IConfiguration cfg, UsuarioSesionService sesion)
    {
        _cs = cfg.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("Falta DefaultConnection.");
        _sesion = sesion;
    }

    private const string BaseSelect = @"
        SELECT
            id,
            entidad_receptora   AS EntidadReceptora,
            nombre_reporte      AS NombreReporte,
            descripcion,
            sujeto_obligado     AS SujetoObligado,
            periodicidad,
            fecha_limite        AS FechaLimite,
            vigencia_desde::timestamp AS VigenciaDesde,
            vigencia_hasta::timestamp AS VigenciaHasta,
            version_formato     AS VersionFormato,
            formato_salida      AS FormatoSalida,
            campos_requeridos   AS CamposRequeridos,
            reglas_validacion   AS ReglasValidacion,
            fuente_oficial      AS FuenteOficial,
            url_oficial         AS UrlOficial,
            responsable_interno AS ResponsableInterno,
            estado,
            plantilla_ruta      AS PlantillaRuta,
            created_at          AS CreatedAt,
            updated_at          AS UpdatedAt
        FROM configuracion_reportes_normativos";

    public async Task<IEnumerable<ReporteNormativoDTO>> ObtenerTodosAsync(
        string? filtroTexto = null,
        string? filtroEstado = null,
        string? filtroPeriodicidad = null)
    {
        var condiciones = new List<string> { "1=1" };
        var parametros = new DynamicParameters();

        if (!string.IsNullOrWhiteSpace(filtroTexto))
        {
            condiciones.Add(@"(entidad_receptora ILIKE @Buscar 
                             OR nombre_reporte ILIKE @Buscar 
                             OR descripcion ILIKE @Buscar 
                             OR sujeto_obligado ILIKE @Buscar)");
            parametros.Add("Buscar", $"%{filtroTexto}%");
        }

        if (!string.IsNullOrWhiteSpace(filtroEstado))
        {
            condiciones.Add("estado = @Estado");
            parametros.Add("Estado", filtroEstado);
        }

        if (!string.IsNullOrWhiteSpace(filtroPeriodicidad))
        {
            condiciones.Add("periodicidad = @Periodicidad");
            parametros.Add("Periodicidad", filtroPeriodicidad);
        }

        var whereExtra = string.Join(" AND ", condiciones);

        var sql = $@"{BaseSelect}
                     WHERE {whereExtra}
                     ORDER BY 
                        CASE estado
                            WHEN 'VIGENTE'  THEN 1
                            WHEN 'BORRADOR' THEN 2
                            WHEN 'RETIRADO' THEN 3
                            ELSE 4
                        END,
                        entidad_receptora,
                        nombre_reporte;";

        using var cn = new NpgsqlConnection(_cs);
        return await cn.QueryAsync<ReporteNormativoDTO>(sql, parametros);
    }

    public async Task<ReporteNormativoDTO?> ObtenerPorIdAsync(int id)
    {
        var sql = $"{BaseSelect} WHERE id = @Id;";
        using var cn = new NpgsqlConnection(_cs);
        return await cn.QueryFirstOrDefaultAsync<ReporteNormativoDTO>(sql, new { Id = id });
    }

    public async Task<int> CrearAsync(ReporteNormativoDTO dto)
    {
        const string sql = @"
            INSERT INTO configuracion_reportes_normativos
                (entidad_receptora, nombre_reporte, descripcion, sujeto_obligado,
                 periodicidad, fecha_limite, vigencia_desde, vigencia_hasta,
                 version_formato, formato_salida, campos_requeridos, reglas_validacion,
                 fuente_oficial, url_oficial, responsable_interno, estado,
                 plantilla_ruta, created_at, updated_at)
            VALUES
                (@EntidadReceptora, @NombreReporte, @Descripcion, @SujetoObligado,
                 @Periodicidad, @FechaLimite, @VigenciaDesde, @VigenciaHasta,
                 @VersionFormato, @FormatoSalida, @CamposRequeridos, @ReglasValidacion,
                 @FuenteOficial, @UrlOficial, @ResponsableInterno, @Estado,
                 @PlantillaRuta, NOW(), NOW())
            RETURNING id;";

        using var cn = new NpgsqlConnection(_cs);
        return await cn.ExecuteScalarAsync<int>(sql, dto);
    }

    public async Task ActualizarAsync(ReporteNormativoDTO dto)
    {
        const string sql = @"
            UPDATE configuracion_reportes_normativos
            SET entidad_receptora = @EntidadReceptora,
                nombre_reporte = @NombreReporte,
                descripcion = @Descripcion,
                sujeto_obligado = @SujetoObligado,
                periodicidad = @Periodicidad,
                fecha_limite = @FechaLimite,
                vigencia_desde = @VigenciaDesde,
                vigencia_hasta = @VigenciaHasta,
                version_formato = @VersionFormato,
                formato_salida = @FormatoSalida,
                campos_requeridos = @CamposRequeridos,
                reglas_validacion = @ReglasValidacion,
                fuente_oficial = @FuenteOficial,
                url_oficial = @UrlOficial,
                responsable_interno = @ResponsableInterno,
                estado = @Estado,
                updated_at = NOW()
            WHERE id = @Id;";

        using var cn = new NpgsqlConnection(_cs);
        await cn.ExecuteAsync(sql, dto);
    }

    public async Task CambiarEstadoAsync(int id, string nuevoEstado)
    {
        const string sql = @"
            UPDATE configuracion_reportes_normativos
            SET estado = @Estado, updated_at = NOW()
            WHERE id = @Id;";

        using var cn = new NpgsqlConnection(_cs);
        await cn.ExecuteAsync(sql, new { Id = id, Estado = nuevoEstado });
    }

    public async Task ActualizarPlantillaAsync(int id, byte[] contenido, string nombreArchivo)
    {
        const string sql = @"
            UPDATE configuracion_reportes_normativos
            SET plantilla_contenido = @Contenido,
                plantilla_nombre_archivo = @Nombre,
                plantilla_ruta = 'db',
                updated_at = NOW()
            WHERE id = @Id;";

        using var cn = new NpgsqlConnection(_cs);
        await cn.ExecuteAsync(sql, new { Id = id, Contenido = contenido, Nombre = nombreArchivo });
    }

    public async Task<byte[]?> ObtenerContenidoPlantillaAsync(int id)
    {
        const string sql = @"
            SELECT plantilla_contenido 
            FROM configuracion_reportes_normativos 
            WHERE id = @Id;";

        using var cn = new NpgsqlConnection(_cs);
        return await cn.ExecuteScalarAsync<byte[]?>(sql, new { Id = id });
    }

    public async Task EliminarAsync(int id)
    {
        const string sql = @"DELETE FROM configuracion_reportes_normativos WHERE id = @Id;";
        using var cn = new NpgsqlConnection(_cs);
        await cn.ExecuteAsync(sql, new { Id = id });
    }

    // ═══════════════════════════════════════════════════════════
    // ENTRADAS (devolutivos) — F06 FUB
    // ═══════════════════════════════════════════════════════════
    public async Task<IEnumerable<EntradaConBienDTO>> ObtenerEntradasAsync()
    {
        var (filtro, paramBase) = FiltroInstitucion.Construir(
            _sesion.EsSuperAdmin,
            _sesion.InstitucionId,
            tabla: "e");

        var parametros = new DynamicParameters(paramBase);

        if (!_sesion.VeTodasLasDependencias && _sesion.DependenciaId.HasValue)
        {
            filtro += " AND e.dependencia_id = @DependenciaId";
            parametros.Add("DependenciaId", _sesion.DependenciaId.Value);
        }

        // ✅ CORREGIDO: Hacemos JOIN con bienes y filtramos para que solo salgan bienes Activos
        var sql = $@"
            SELECT
                e.bien_id                    AS BienId,
                e.tipo_fuente                AS TipoFuente,
                e.numero_factura             AS NumeroFactura,
                e.fecha_entrada::timestamp   AS FechaEntrada,
                e.valor                      AS Valor,
                COALESCE(p.nombre, e.proveedor) AS ProveedorNombre,
                p.nit                        AS ProveedorNit,
                e.observaciones              AS Observaciones,
                f.nombre_completo            AS FuncionarioRecibeNombre
            FROM entradas e
            INNER JOIN bienes b ON b.id = e.bien_id -- ✅ JOIN AGREGADO
            LEFT JOIN proveedores p ON p.id = e.proveedor_id
            LEFT JOIN funcionarios f ON f.id = e.funcionario_recibe_id
            WHERE e.anulada = FALSE
              AND b.activo = TRUE -- ✅ FILTRO AGREGADO
              {filtro}
            ORDER BY e.fecha_entrada DESC;";

        using var cn = new NpgsqlConnection(_cs);
        return await cn.QueryAsync<EntradaConBienDTO>(sql, parametros);
    }

    // ═══════════════════════════════════════════════════════════
    // MOVIMIENTOS DEL KARDEX (consumibles) — CGN-001 + F06 FUB
    // ═══════════════════════════════════════════════════════════
    public async Task<IEnumerable<MovimientoKardexReporteDTO>> ObtenerMovimientosKardexAsync()
    {
        var (filtro, paramBase) = FiltroInstitucion.Construir(
            _sesion.EsSuperAdmin,
            _sesion.InstitucionId,
            tabla: "m");

        var parametros = new DynamicParameters(paramBase);

        if (!_sesion.VeTodasLasDependencias && _sesion.DependenciaId.HasValue)
        {
            filtro += " AND m.dependencia_id = @DependenciaId";
            parametros.Add("DependenciaId", _sesion.DependenciaId.Value);
        }

        var sql = $@"
        SELECT
            m.id                        AS Id,
            m.bien_id                   AS BienId,
            b.codigo                    AS BienCodigo,
            b.nombre                    AS BienNombre,
            c.codigo_cgn                AS CodigoCgn,
            c.nombre                    AS CategoriaNombre,
            m.tipo_movimiento           AS TipoMovimiento,
            m.fecha_movimiento::timestamp AS FechaMovimiento,
            m.cantidad                  AS Cantidad,
            m.costo_unitario            AS CostoUnitario,
            m.valor_movimiento          AS ValorMovimiento,
            m.documento_referencia      AS DocumentoReferencia,
            p.nombre                    AS ProveedorNombre,
            p.nit                       AS ProveedorNit,
            f.nombre_completo           AS FuncionarioNombre,
            m.observaciones             AS Observaciones
        FROM movimientos_consumo m
        INNER JOIN bienes b       ON b.id = m.bien_id
        LEFT JOIN categorias c   ON c.id = b.categoria_id
        LEFT JOIN proveedores p  ON p.id = m.proveedor_id
        LEFT JOIN funcionarios f ON f.id = m.funcionario_recibe_id
        WHERE m.anulada = FALSE
          {filtro}
        ORDER BY m.fecha_movimiento ASC, m.id ASC;";

        using var cn = new NpgsqlConnection(_cs);
        return await cn.QueryAsync<MovimientoKardexReporteDTO>(sql, parametros);
    }

    public async Task<(int Borradores, int Vigentes, int Retirados, int Total)> ObtenerMetricasAsync()
    {
        const string sql = @"
            SELECT
                COUNT(*) FILTER (WHERE estado = 'BORRADOR')::int AS Borradores,
                COUNT(*) FILTER (WHERE estado = 'VIGENTE')::int  AS Vigentes,
                COUNT(*) FILTER (WHERE estado = 'RETIRADO')::int AS Retirados,
                COUNT(*)::int                                    AS Total
            FROM configuracion_reportes_normativos;";

        using var cn = new NpgsqlConnection(_cs);
        return await cn.QueryFirstAsync<(int Borradores, int Vigentes, int Retirados, int Total)>(sql);
    }
}