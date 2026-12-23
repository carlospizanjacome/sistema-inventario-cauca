using Almacen.DTOs;
using Almacen.Helpers;
using Almacen.Interfaces;
using Almacen.Models;
using Almacen.Services;
using Dapper;
using Npgsql;

namespace Almacen.Repositories
{
    public class BienRepository : IBienRepository
    {
        private const string TIPO_DEVOLUTIVO = "devolutivo";
        private const string TIPO_CONSUMO = "consumo";
        private const string PREFIJO_DEVO = "DEVO";
        private const string PREFIJO_CONS = "CONS";
        private const string SQLSTATE_UNIQUE_VIOLATION = "23505";
        private const string INDICE_NOMBRE_UNICO = "ux_bienes_nombre_unico";

        private readonly IConfiguration _configuration;
        private readonly UsuarioSesionService _sesion;

        public BienRepository(IConfiguration configuration, UsuarioSesionService sesion)
        {
            _configuration = configuration;
            _sesion = sesion;
        }

        private NpgsqlConnection Connection
            => new NpgsqlConnection(_configuration.GetConnectionString("DefaultConnection"));

        private const string BaseSelect = @"
            SELECT
                b.id, b.codigo, b.nombre, b.descripcion,
                b.categoria_id       AS CategoriaId,
                b.tipo_bien          AS TipoBien,
                b.activo,
                b.unidad_medida      AS UnidadMedida,
                b.codigo_barras      AS CodigoBarras,
                b.observaciones,
                b.stock_actual       AS StockActual,
                b.cpp_actual         AS CppActual,
                b.valor_stock        AS ValorStock,
                b.cantidad,
                b.valor_adquisicion  AS ValorAdquisicion,
                b.fecha_adquisicion::timestamp AS FechaAdquisicion,
                b.valor_residual     AS ValorResidual,
                b.valor_neto         AS ValorNeto,
                b.depreciacion_acumulada AS DepreciacionAcumulada,
                b.institucion_id     AS InstitucionId,
                b.dependencia_id     AS DependenciaId,
                b.vida_util_id       AS VidaUtilId,
                b.created_at         AS CreatedAt,
                b.updated_at         AS UpdatedAt,
                c.nombre             AS CategoriaNombre,
                c.codigo_cgn         AS CodigoCgn,
                vu.vida_util_meses   AS VidaUtilMeses,
                s.nombre             AS DependenciaNombre
            FROM bienes b
            LEFT JOIN categorias c    ON c.id = b.categoria_id
            LEFT JOIN catalogo_cgn vu ON vu.id = b.vida_util_id
            LEFT JOIN dependencias s  ON s.id = b.dependencia_id";

        // El catálogo NO se filtra por dependencia: solo por institución.
        private (string Sql, DynamicParameters Parametros) ConstruirFiltros(string alias)
        {
            var parametros = new DynamicParameters();

            if (!_sesion.EsSuperAdmin && _sesion.InstitucionId > 0)
            {
                parametros.Add("InstitucionId", _sesion.InstitucionId);
                return ($" AND {alias}.institucion_id = @InstitucionId", parametros);
            }

            return (string.Empty, parametros);
        }

        public async Task<IEnumerable<BienBusquedaDTO>> BuscarParaEntradaAsync(string? filtro, int limite = 20)
        {
            var (filtroSql, parametros) = ConstruirFiltros("b");
            parametros.Add("Limite", limite);

            var condicionBusqueda = "";
            if (!string.IsNullOrWhiteSpace(filtro))
            {
                condicionBusqueda = " AND (b.codigo ILIKE @Buscar OR b.nombre ILIKE @Buscar)";
                parametros.Add("Buscar", $"%{filtro}%");
            }

            var sql = $@"
                SELECT
                    b.id AS Id,
                    b.codigo AS Codigo,
                    b.nombre AS Nombre,
                    b.cpp_actual AS ValorAdquisicion,
                    b.categoria_id AS CategoriaId,
                    c.nombre AS CategoriaNombre,
                    b.dependencia_id AS DependenciaId
                FROM bienes b
                LEFT JOIN categorias c ON c.id = b.categoria_id
                WHERE b.activo = TRUE
                  {filtroSql}
                  {condicionBusqueda}
                ORDER BY b.codigo
                LIMIT @Limite;";

            using var connection = Connection;
            return await connection.QueryAsync<BienBusquedaDTO>(sql, parametros);
        }

        public async Task<IEnumerable<Bien>> ObtenerTodosAsync()
        {
            var (filtro, parametros) = ConstruirFiltros("b");
            var sql = $"{BaseSelect} WHERE 1 = 1 {filtro} ORDER BY b.codigo;";

            using var connection = Connection;
            return await connection.QueryAsync<Bien>(sql, parametros);
        }

        public async Task<Bien?> ObtenerPorIdAsync(int id)
        {
            var (filtro, parametros) = ConstruirFiltros("b");
            parametros.Add("Id", id);
            var sql = $"{BaseSelect} WHERE b.id = @Id {filtro};";

            using var connection = Connection;
            return await connection.QueryFirstOrDefaultAsync<Bien>(sql, parametros);
        }

        public async Task<Bien?> ObtenerPorCodigoAsync(string codigo)
        {
            if (string.IsNullOrWhiteSpace(codigo)) return null;

            var (filtro, parametros) = ConstruirFiltros("b");
            parametros.Add("Codigo", codigo.Trim());
            var sql = $"{BaseSelect} WHERE b.codigo = @Codigo {filtro};";

            using var connection = Connection;
            return await connection.QueryFirstOrDefaultAsync<Bien>(sql, parametros);
        }

        public async Task<bool> ExisteCodigoAsync(string codigo)
        {
            if (string.IsNullOrWhiteSpace(codigo)) return false;

            const string sql = @"
                SELECT EXISTS(
                    SELECT 1 FROM bienes
                    WHERE institucion_id = @InstitucionId AND codigo = @Codigo
                );";

            using var connection = Connection;
            return await connection.ExecuteScalarAsync<bool>(sql,
                new { Codigo = codigo.Trim(), InstitucionId = _sesion.InstitucionId });
        }

        public async Task<int> CrearAsync(Bien bien)
        {
            if (!_sesion.EsSuperAdmin)
                bien.InstitucionId = _sesion.InstitucionId;

            const string sql = @"
                INSERT INTO bienes
                (codigo, nombre, descripcion, categoria_id, tipo_bien, activo,
                 institucion_id, vida_util_id, unidad_medida, codigo_barras, observaciones,
                 stock_actual, cpp_actual, valor_stock, cantidad,
                 valor_adquisicion, valor_residual, valor_neto, depreciacion_acumulada,
                 created_at, updated_at)
                VALUES
                (@Codigo, @Nombre, @Descripcion, @CategoriaId, @TipoBien, @Activo,
                 @InstitucionId, @VidaUtilId, @UnidadMedida, @CodigoBarras, @Observaciones,
                 0, 0, 0, 0,
                 0, 0, 0, 0,
                 NOW(), NOW())
                RETURNING id;";

            bool codigoVinoDelUsuario = !string.IsNullOrWhiteSpace(bien.Codigo);

            if (!codigoVinoDelUsuario)
            {
                const int maxIntentos = 3;
                for (int intento = 1; intento <= maxIntentos; intento++)
                {
                    try
                    {
                        bien.Codigo = bien.CategoriaId is int catId
                            ? await GenerarCodigoArticuloAsync(catId)
                            : await GenerarSiguienteCodigoAsync(bien.TipoBien ?? TIPO_DEVOLUTIVO);

                        using var connection = Connection;
                        return await connection.ExecuteScalarAsync<int>(sql, bien);
                    }
                    catch (PostgresException ex)
                        when (ex.SqlState == SQLSTATE_UNIQUE_VIOLATION
                              && ex.ConstraintName == INDICE_NOMBRE_UNICO)
                    {
                        throw new InvalidOperationException(
                            $"Ya existe un artículo activo con el nombre '{bien.Nombre}'. No se puede duplicar.");
                    }
                    catch (PostgresException ex)
                        when (ex.SqlState == SQLSTATE_UNIQUE_VIOLATION && intento < maxIntentos)
                    {
                        bien.Codigo = string.Empty;
                        await Task.Delay(50);
                    }
                }

                throw new InvalidOperationException("No se pudo generar un código único después de 3 intentos.");
            }

            try
            {
                using var connection = Connection;
                return await connection.ExecuteScalarAsync<int>(sql, bien);
            }
            catch (PostgresException ex) when (ex.SqlState == SQLSTATE_UNIQUE_VIOLATION)
            {
                if (ex.ConstraintName == INDICE_NOMBRE_UNICO)
                    throw new InvalidOperationException(
                        $"Ya existe un artículo activo con el nombre '{bien.Nombre}'. No se puede duplicar.");

                throw new InvalidOperationException(
                    $"El código '{bien.Codigo}' ya existe. No se puede duplicar un artículo.");
            }
        }

        private async Task<string> GenerarSiguienteCodigoAsync(string tipoBien)
        {
            var prefijo = tipoBien == TIPO_CONSUMO ? PREFIJO_CONS : PREFIJO_DEVO;
            var anio = DateTime.Now.Year;
            var patron = $"{prefijo}-{anio}-%";
            var regex = $"^{prefijo}-{anio}-\\d+$";

            const string sql = @"
                SELECT COALESCE(MAX(CAST(SUBSTRING(codigo FROM '[0-9]+$') AS INTEGER)), 0)
                FROM bienes
                WHERE institucion_id = @InstitucionId
                  AND tipo_bien = @TipoBien
                  AND codigo LIKE @Patron
                  AND codigo ~ @Regex;";

            using var connection = Connection;
            var ultimo = await connection.ExecuteScalarAsync<int>(sql, new
            {
                InstitucionId = _sesion.InstitucionId,
                TipoBien = tipoBien,
                Patron = patron,
                Regex = regex
            });

            return $"{prefijo}-{anio}-{(ultimo + 1):D3}";
        }

        public async Task ActualizarAsync(Bien bien)
        {
            if (!_sesion.EsSuperAdmin)
                bien.InstitucionId = _sesion.InstitucionId;

            const string sql = @"
                UPDATE bienes
                SET codigo = @Codigo, nombre = @Nombre, descripcion = @Descripcion,
                    categoria_id = @CategoriaId, tipo_bien = @TipoBien, activo = @Activo,
                    vida_util_id = @VidaUtilId, unidad_medida = @UnidadMedida,
                    codigo_barras = @CodigoBarras, observaciones = @Observaciones,
                    updated_at = NOW()
                WHERE id = @Id;";

            using var connection = Connection;
            await connection.ExecuteAsync(sql, bien);
        }

        public async Task<bool> EliminarAsync(int id)
        {
            using var connection = Connection;
            var filas = await connection.ExecuteAsync("DELETE FROM bienes WHERE id = @Id;", new { Id = id });
            return filas > 0;
        }

        public async Task<CompromisoDTO> VerificarCompromisoAsync(int bienId)
        {
            const string sql = @"
                SELECT 'Entrada' AS Tipo, COUNT(*)::int AS Cantidad, MAX(numero_factura) AS Referencia
                FROM entradas WHERE bien_id = @BienId HAVING COUNT(*) > 0
                UNION ALL
                SELECT 'Salida', COUNT(*)::int, MAX(tipo_baja)
                FROM salidas WHERE bien_id = @BienId HAVING COUNT(*) > 0
                UNION ALL
                SELECT 'Traslado', COUNT(*)::int, NULL
                FROM traslados WHERE bien_id = @BienId HAVING COUNT(*) > 0
                UNION ALL
                SELECT 'Movimiento de kárdex', COUNT(*)::int, NULL
                FROM movimientos_consumo WHERE bien_id = @BienId HAVING COUNT(*) > 0
                UNION ALL
                SELECT 'Toma física', COUNT(*)::int, MAX(codigo_snapshot)
                FROM toma_fisica_detalle WHERE bien_id = @BienId AND tipo <> 'PENDIENTE' HAVING COUNT(*) > 0
                UNION ALL
                SELECT 'Depreciación', COUNT(*)::int, NULL
                FROM depreciacion WHERE bien_id = @BienId HAVING COUNT(*) > 0;";

            using var connection = Connection;
            var rows = (await connection.QueryAsync<(string Tipo, int Cantidad, string? Referencia)>(
                sql, new { BienId = bienId })).ToList();

            var dto = new CompromisoDTO();
            foreach (var r in rows)
            {
                dto.Detalles.Add(new DetalleCompromiso
                {
                    Tipo = r.Tipo,
                    Cantidad = r.Cantidad,
                    Referencia = r.Referencia,
                    Icono = r.Tipo switch
                    {
                        "Entrada" => "bi-box-arrow-in-down",
                        "Salida" => "bi-box-arrow-up",
                        "Traslado" => "bi-arrow-left-right",
                        "Movimiento de kárdex" => "bi-journal-text",
                        "Toma física" => "bi-clipboard-check",
                        "Depreciación" => "bi-graph-down-arrow",
                        _ => "bi-info-circle"
                    }
                });
            }
            return dto;
        }

        public async Task<ResultadoPaginado<Bien>> ObtenerPaginadoAsync(
            int pagina = 1, int tamano = 25, string? filtroTexto = null)
        {
            if (pagina < 1) pagina = 1;
            if (tamano < 1) tamano = 25;
            if (tamano > 200) tamano = 200;

            var (filtroFiltros, parametros) = ConstruirFiltros("b");

            var filtroBusqueda = string.Empty;
            if (!string.IsNullOrWhiteSpace(filtroTexto))
            {
                filtroBusqueda = " AND (b.codigo ILIKE @Buscar OR b.nombre ILIKE @Buscar)";
                parametros.Add("Buscar", $"%{filtroTexto}%");
            }

            parametros.Add("Tamano", tamano);
            parametros.Add("Offset", (pagina - 1) * tamano);

            var sqlCount = $@"SELECT COUNT(*) FROM bienes b WHERE 1 = 1 {filtroFiltros} {filtroBusqueda};";
            var sqlData = $@"{BaseSelect} WHERE 1 = 1 {filtroFiltros} {filtroBusqueda}
                             ORDER BY b.codigo LIMIT @Tamano OFFSET @Offset;";

            using var connection = Connection;
            var total = await connection.ExecuteScalarAsync<int>(sqlCount, parametros);
            var items = (await connection.QueryAsync<Bien>(sqlData, parametros)).ToList();

            return new ResultadoPaginado<Bien>
            {
                Items = items,
                TotalRegistros = total,
                PaginaActual = pagina,
                TamanoPagina = tamano
            };
        }

        public async Task<ResultadoPaginado<Bien>> ObtenerPaginadoConFiltrosAsync(
            FiltroBienDTO filtro, int pagina = 1, int tamano = 25)
        {
            if (pagina < 1) pagina = 1;
            if (tamano < 1) tamano = 25;
            if (tamano > 200) tamano = 200;

            var (filtroBase, parametros) = ConstruirFiltros("b");
            var condiciones = new List<string>();

            if (!string.IsNullOrWhiteSpace(filtro.TipoBien))
            {
                condiciones.Add("b.tipo_bien = @TipoBienFiltro");
                parametros.Add("TipoBienFiltro", filtro.TipoBien);
            }
            if (!string.IsNullOrWhiteSpace(filtro.Texto))
            {
                condiciones.Add("(b.codigo ILIKE @Texto OR b.nombre ILIKE @Texto OR b.codigo_barras ILIKE @Texto)");
                parametros.Add("Texto", $"%{filtro.Texto}%");
            }
            if (filtro.CategoriaId.HasValue)
            {
                condiciones.Add("b.categoria_id = @CategoriaId");
                parametros.Add("CategoriaId", filtro.CategoriaId.Value);
            }
            if (filtro.Activo.HasValue)
            {
                condiciones.Add("b.activo = @Activo");
                parametros.Add("Activo", filtro.Activo.Value);
            }

            var whereExtra = condiciones.Count > 0
                ? " AND " + string.Join(" AND ", condiciones)
                : string.Empty;

            parametros.Add("Tamano", tamano);
            parametros.Add("Offset", (pagina - 1) * tamano);

            var sqlCount = $@"SELECT COUNT(*) FROM bienes b WHERE 1 = 1 {filtroBase} {whereExtra};";
            var sqlData = $@"{BaseSelect} WHERE 1 = 1 {filtroBase} {whereExtra}
                             ORDER BY b.codigo LIMIT @Tamano OFFSET @Offset;";

            using var connection = Connection;
            var total = await connection.ExecuteScalarAsync<int>(sqlCount, parametros);
            var items = (await connection.QueryAsync<Bien>(sqlData, parametros)).ToList();

            return new ResultadoPaginado<Bien>
            {
                Items = items,
                TotalRegistros = total,
                PaginaActual = pagina,
                TamanoPagina = tamano
            };
        }

        public async Task<ResultadoPaginado<Bien>> ObtenerEtiquetasQrAsync(
        FiltroBienDTO filtro, int pagina = 1, int tamano = 25)
        {
            if (pagina < 1) pagina = 1;
            if (tamano < 1) tamano = 25;
            if (tamano > 200) tamano = 200;

            var (filtroBase, parametros) = ConstruirFiltros("b");
            var condiciones = new List<string>();

            if (!string.IsNullOrWhiteSpace(filtro.Texto))
            {
                condiciones.Add("(p.placa ILIKE @Texto OR b.nombre ILIKE @Texto OR b.codigo ILIKE @Texto)");
                parametros.Add("Texto", $"%{filtro.Texto}%");
            }
            if (filtro.CategoriaId.HasValue)
            {
                condiciones.Add("b.categoria_id = @CategoriaId");
                parametros.Add("CategoriaId", filtro.CategoriaId.Value);
            }
            if (filtro.Activo.HasValue)
            {
                condiciones.Add("b.activo = @Activo");
                parametros.Add("Activo", filtro.Activo.Value);
            }

            var whereExtra = condiciones.Count > 0 ? " AND " + string.Join(" AND ", condiciones) : "";

            parametros.Add("Tamano", tamano);
            parametros.Add("Offset", (pagina - 1) * tamano);

            var fromWhere = $@"
        FROM placas p
        JOIN bienes b ON b.id = p.bien_id
        LEFT JOIN ubicaciones u ON u.id = p.bodega_id
        WHERE b.tipo_bien = 'devolutivo' {filtroBase} {whereExtra}";

            var sqlCount = $"SELECT COUNT(*) {fromWhere};";
            var sqlData = $@"
        SELECT p.id                AS Id,
               p.placa             AS Codigo,
               b.nombre            AS Nombre,
               b.tipo_bien         AS TipoBien,
               b.stock_actual      AS StockActual,
               u.nombre            AS UbicacionNombre
        {fromWhere}
        ORDER BY p.placa
        LIMIT @Tamano OFFSET @Offset;";

            using var connection = Connection;
            var total = await connection.ExecuteScalarAsync<int>(sqlCount, parametros);
            var items = (await connection.QueryAsync<Bien>(sqlData, parametros)).ToList();

            return new ResultadoPaginado<Bien>
            {
                Items = items,
                TotalRegistros = total,
                PaginaActual = pagina,
                TamanoPagina = tamano
            };
        }



        [Obsolete("El responsable ya no vive en el artículo; se obtiene de asignaciones/salidas.")]
        public Task<IEnumerable<Bien>> ObtenerPorFuncionarioAsync(int funcionarioId)
            => Task.FromResult<IEnumerable<Bien>>(Enumerable.Empty<Bien>());

        public async Task<string> GenerarCodigoArticuloAsync(int categoriaId)
        {
            using var connection = Connection;

            var codigoGrupo = await connection.ExecuteScalarAsync<string>(
                "SELECT codigo_grupo FROM categorias WHERE id = @Id;", new { Id = categoriaId });

            if (string.IsNullOrWhiteSpace(codigoGrupo))
                throw new InvalidOperationException("La categoría no tiene código de clasificación.");

            var baseCodigo = new string(codigoGrupo.Where(char.IsDigit).ToArray());
            if (baseCodigo.Length == 0)
                throw new InvalidOperationException("El código de clasificación debe ser numérico.");

            var ultimo = await connection.ExecuteScalarAsync<int>(@"
                SELECT COALESCE(MAX(CAST(SUBSTR(codigo, @Largo + 1) AS INTEGER)), 0)
                FROM bienes
                WHERE institucion_id = @InstitucionId
                  AND codigo LIKE @Patron
                  AND codigo ~ @Regex;",
                new
                {
                    Largo = baseCodigo.Length,
                    InstitucionId = _sesion.InstitucionId,
                    Patron = baseCodigo + "%",
                    Regex = "^" + baseCodigo + "\\d+$"
                });

            return $"{baseCodigo}{(ultimo + 1):D3}";
        }
    }
}
