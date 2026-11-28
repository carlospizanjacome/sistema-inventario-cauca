using Almacen.Helpers;
using Almacen.Interfaces;
using Almacen.Models;
using Almacen.Services;
using Dapper;
using Npgsql;

namespace Almacen.Repositories
{
    public class CategoriaRepository : ICategoriaRepository
    {
        private readonly IConfiguration _configuration;
        private readonly UsuarioSesionService _sesion;

        public CategoriaRepository(IConfiguration configuration, UsuarioSesionService sesion)
        {
            _configuration = configuration;
            _sesion = sesion;
        }

        private NpgsqlConnection Connection
            => new NpgsqlConnection(_configuration.GetConnectionString("DefaultConnection"));

        private const string BaseSelect = @"
            SELECT
                c.id,
                c.nombre,
                c.descripcion,
                c.codigo_cgn     AS CodigoCgn,
                c.codigo_grupo   AS CodigoGrupo,
                COALESCE(c.tipo_bien, c.tipo) AS TipoBien,
                c.padre_id       AS PadreId,
                p.nombre         AS PadreNombre,
                c.estado,
                c.fecha_creacion AS FechaCreacion,
                (SELECT COUNT(*)::int
                   FROM bienes b
                  WHERE b.categoria_id = c.id
                    AND b.activo = TRUE
                    AND b.institucion_id = @InstitucionId) AS TotalBienes
            FROM categorias c
            LEFT JOIN categorias p ON p.id = c.padre_id";

        public async Task<IEnumerable<Categoria>> ObtenerTodosAsync()
        {
            var sql = $"{BaseSelect} ORDER BY c.codigo_grupo NULLS LAST, c.nombre;";
            using var connection = Connection;
            return await connection.QueryAsync<Categoria>(sql,
                new { InstitucionId = _sesion.InstitucionId });
        }

        public async Task<IEnumerable<Categoria>> ObtenerArbolAsync()
        {
            var todas = (await ObtenerTodosAsync()).ToList();
            var porPadre = todas
                .GroupBy(c => c.PadreId ?? 0)
                .ToDictionary(g => g.Key, g => g.OrderBy(c => c.CodigoGrupo).ThenBy(c => c.Nombre).ToList());

            var visitados = new HashSet<int>();

            void Anidar(Categoria nodo, int nivel)
            {
                if (!visitados.Add(nodo.Id)) return; // corta ciclos

                nodo.Nivel = nivel;
                if (porPadre.TryGetValue(nodo.Id, out var hijas))
                {
                    nodo.Hijas = hijas;
                    foreach (var h in hijas) Anidar(h, nivel + 1);
                }
            }

            foreach (var raiz in porPadre.GetValueOrDefault(0) ?? new List<Categoria>())
                Anidar(raiz, 1);

            return todas;
        }

        public async Task<IEnumerable<Categoria>> ObtenerPorTipoBienAsync(string tipoBien)
        {
            var sql = $@"{BaseSelect}
                WHERE c.estado = TRUE
                  AND COALESCE(c.tipo_bien, c.tipo) = @Tipo
                ORDER BY c.codigo_grupo NULLS LAST, c.nombre;";

            using var connection = Connection;
            return await connection.QueryAsync<Categoria>(sql, new
            {
                Tipo = tipoBien,
                InstitucionId = _sesion.InstitucionId
            });
        }

        public async Task<ResultadoPaginado<Categoria>> ObtenerPaginadoAsync(
            int pagina = 1,
            int tamano = 25,
            string? filtroTexto = null,
            bool? estado = null,
            string? tipoBien = null)
        {
            if (pagina < 1) pagina = 1;
            if (tamano < 1) tamano = 25;
            if (tamano > 200) tamano = 200;

            var condiciones = new List<string>();
            var parametros = new DynamicParameters();
            parametros.Add("InstitucionId", _sesion.InstitucionId);

            if (!string.IsNullOrWhiteSpace(filtroTexto))
            {
                condiciones.Add(@"(
                    c.nombre       ILIKE @Buscar OR
                    c.descripcion  ILIKE @Buscar OR
                    c.codigo_cgn   ILIKE @Buscar OR
                    c.codigo_grupo ILIKE @Buscar)");
                parametros.Add("Buscar", $"%{filtroTexto.Trim()}%");
            }

            if (estado.HasValue)
            {
                condiciones.Add("c.estado = @Estado");
                parametros.Add("Estado", estado.Value);
            }

            if (!string.IsNullOrWhiteSpace(tipoBien))
            {
                condiciones.Add("COALESCE(c.tipo_bien, c.tipo) = @TipoBien");
                parametros.Add("TipoBien", tipoBien);
            }

            var whereExtra = condiciones.Any()
                ? " WHERE " + string.Join(" AND ", condiciones)
                : string.Empty;

            parametros.Add("Tamano", tamano);
            parametros.Add("Offset", (pagina - 1) * tamano);

            var sqlCount = $"SELECT COUNT(*) FROM categorias c {whereExtra};";
            var sqlData = $"{BaseSelect} {whereExtra} ORDER BY c.codigo_grupo NULLS LAST, c.nombre LIMIT @Tamano OFFSET @Offset;";

            using var connection = Connection;

            var total = await connection.ExecuteScalarAsync<int>(sqlCount, parametros);
            var items = (await connection.QueryAsync<Categoria>(sqlData, parametros)).ToList();

            return new ResultadoPaginado<Categoria>
            {
                Items = items,
                TotalRegistros = total,
                PaginaActual = pagina,
                TamanoPagina = tamano
            };
        }

        public async Task<Categoria?> ObtenerPorIdAsync(int id)
        {
            var sql = $"{BaseSelect} WHERE c.id = @Id;";
            using var connection = Connection;
            return await connection.QueryFirstOrDefaultAsync<Categoria>(sql, new
            {
                Id = id,
                InstitucionId = _sesion.InstitucionId
            });
        }

        public async Task<bool> ExisteCodigoGrupoAsync(string codigoGrupo, int? excluirId = null)
        {
            if (string.IsNullOrWhiteSpace(codigoGrupo)) return false;

            const string sql = @"
                SELECT COUNT(*)::int FROM categorias
                 WHERE codigo_grupo = @Codigo
                   AND (@ExcluirId IS NULL OR id <> @ExcluirId);";

            using var connection = Connection;
            return await connection.ExecuteScalarAsync<int>(sql,
                new { Codigo = codigoGrupo.Trim(), ExcluirId = excluirId }) > 0;
        }

        public async Task<int> CrearAsync(Categoria categoria)
        {
            using var connection = Connection;

            // El tipo NO viene de la UI: lo impone catalogo_cgn.tipo
            var tipoBien = await ValidarJerarquiaAsync(connection, categoria);

            const string sql = @"
                INSERT INTO categorias
                    (nombre, descripcion, codigo_cgn, codigo_grupo, padre_id, tipo, tipo_bien, estado)
                VALUES
                    (@Nombre, @Descripcion, @CodigoCgn, @CodigoGrupo, @PadreId, @TipoBien, @TipoBien, @Estado)
                RETURNING id;";

            return await connection.ExecuteScalarAsync<int>(sql, new
            {
                categoria.Nombre,
                categoria.Descripcion,
                categoria.CodigoCgn,
                CodigoGrupo = string.IsNullOrWhiteSpace(categoria.CodigoGrupo) ? null : categoria.CodigoGrupo.Trim(),
                categoria.PadreId,
                TipoBien = tipoBien,
                categoria.Estado
            });
        }

        public async Task<bool> ActualizarAsync(Categoria categoria)
        {
            using var connection = Connection;

            var tipoBien = await ValidarJerarquiaAsync(connection, categoria);

            // Evita ciclos: el nuevo padre no puede ser descendiente de esta categoría
            if (categoria.PadreId.HasValue)
            {
                const string sqlCiclo = @"
                    WITH RECURSIVE sub AS (
                        SELECT id FROM categorias WHERE padre_id = @Id
                        UNION ALL
                        SELECT c.id FROM categorias c JOIN sub s ON c.padre_id = s.id
                    )
                    SELECT COUNT(*)::int FROM sub WHERE id = @PadreId;";

                var esCiclo = await connection.ExecuteScalarAsync<int>(sqlCiclo,
                    new { Id = categoria.Id, PadreId = categoria.PadreId });

                if (esCiclo > 0)
                    throw new InvalidOperationException(
                        "No se puede asignar ese grupo como padre: crearía un ciclo en la estructura.");
            }

            // Si cambia el tipo, sus subcategorías quedarían en una rama mixta
            const string sqlHijasTipo = @"
                SELECT COUNT(*)::int FROM categorias
                 WHERE padre_id = @Id
                   AND COALESCE(tipo_bien, tipo) <> @TipoBien;";

            var hijasOtroTipo = await connection.ExecuteScalarAsync<int>(sqlHijasTipo,
                new { Id = categoria.Id, TipoBien = tipoBien });

            if (hijasOtroTipo > 0)
                throw new InvalidOperationException(
                    "No se puede cambiar el tipo de esta categoría: tiene subcategorías de otro tipo.");

            const string sql = @"
                UPDATE categorias
                   SET nombre       = @Nombre,
                       descripcion  = @Descripcion,
                       codigo_cgn   = @CodigoCgn,
                       codigo_grupo = @CodigoGrupo,
                       padre_id     = @PadreId,
                       tipo         = @TipoBien,
                       tipo_bien    = @TipoBien,
                       estado       = @Estado
                 WHERE id = @Id;";

            return await connection.ExecuteAsync(sql, new
            {
                categoria.Id,
                categoria.Nombre,
                categoria.Descripcion,
                categoria.CodigoCgn,
                CodigoGrupo = string.IsNullOrWhiteSpace(categoria.CodigoGrupo) ? null : categoria.CodigoGrupo.Trim(),
                categoria.PadreId,
                TipoBien = tipoBien,
                categoria.Estado
            }) > 0;
        }

        public async Task<bool> EliminarAsync(int id)
        {
            using var connection = Connection;

            const string sqlBienes = @"SELECT COUNT(*)::int FROM bienes
                                        WHERE categoria_id = @Id AND activo = TRUE;";
            if (await connection.ExecuteScalarAsync<int>(sqlBienes, new { Id = id }) > 0)
                return false;

            const string sqlHijas = @"SELECT COUNT(*)::int FROM categorias
                                       WHERE padre_id = @Id AND estado = TRUE;";
            if (await connection.ExecuteScalarAsync<int>(sqlHijas, new { Id = id }) > 0)
                return false;

            const string sql = "UPDATE categorias SET estado = FALSE WHERE id = @Id;";
            return await connection.ExecuteAsync(sql, new { Id = id }) > 0;
        }

        // ═══════════ Validaciones de estructura ═══════════

        /// <summary>
        /// Valida el CGN y el padre, y devuelve el tipo de bien que impone el catálogo CGN.
        /// </summary>
        private static async Task<string> ValidarJerarquiaAsync(NpgsqlConnection connection, Categoria categoria)
        {
            var tipoPropio = await ObtenerTipoPorCgnAsync(connection, categoria.CodigoCgn);
            if (tipoPropio is null)
                throw new InvalidOperationException(
                    $"El código CGN '{categoria.CodigoCgn}' no existe o está inactivo en el catálogo.");

            if (!categoria.PadreId.HasValue) return tipoPropio;

            const string sqlPadre = @"
                SELECT COALESCE(tipo_bien, tipo) AS TipoBien, estado
                  FROM categorias WHERE id = @PadreId;";

            var padre = await connection.QueryFirstOrDefaultAsync<dynamic>(sqlPadre,
                new { categoria.PadreId });

            if (padre is null)
                throw new InvalidOperationException("El grupo padre seleccionado no existe.");

            string? tipoPadre = padre.tipobien;
            bool padreActivo = padre.estado is bool b && b;

            if (!padreActivo)
                throw new InvalidOperationException("El grupo padre está inactivo; no puede recibir subcategorías.");

            if (!string.Equals(tipoPadre, tipoPropio, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException(
                    $"El grupo padre es de tipo '{tipoPadre}' y esta categoría es '{tipoPropio}'. " +
                    "No se pueden mezclar tipos en la misma rama.");

            return tipoPropio;
        }

        private static async Task<string?> ObtenerTipoPorCgnAsync(NpgsqlConnection connection, string? codigoCgn)
        {
            if (string.IsNullOrWhiteSpace(codigoCgn)) return null;

            const string sql = @"SELECT tipo FROM catalogo_cgn
                                  WHERE codigo_cgn = @Codigo AND activo = TRUE;";

            return await connection.ExecuteScalarAsync<string?>(sql, new { Codigo = codigoCgn.Trim() });
        }
    }
}
