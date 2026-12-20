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

            // Sigue validando CGN y que el padre sea del mismo tipo.
            _ = await ValidarJerarquiaAsync(connection, categoria);

            // NO se envía codigo_grupo, nivel ni tipo_bien: los pone el trigger
            // trg_categorias_codigo_auto a partir de padre_id.
            const string sql = @"
                INSERT INTO categorias
                    (nombre, descripcion, codigo_cgn, padre_id, estado, orden, fecha_creacion)
                VALUES
                    (@Nombre, @Descripcion, @CodigoCgn, @PadreId, @Estado, 0, NOW())
                RETURNING id;";

            var parametros = new
            {
                categoria.Nombre,
                categoria.Descripcion,
                categoria.CodigoCgn,
                categoria.PadreId,
                categoria.Estado
            };

            // El bloqueo por padre en la base evita códigos repetidos; si aun así
            // ocurre una colisión (23505), se reintenta recalculando el código.
            for (var intento = 1; ; intento++)
            {
                try
                {
                    return await connection.ExecuteScalarAsync<int>(sql, parametros);
                }
                catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation && intento < 3)
                {
                    await Task.Delay(50 * intento);
                }
                catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.RaiseException)
                {
                    // Mensajes propios del trigger (padre inactivo, clase sin hijos, 98 hijos...)
                    throw new InvalidOperationException(ex.MessageText);
                }
            }
        }

        public async Task<bool> ActualizarAsync(Categoria categoria)
        {
            using var connection = Connection;

            // codigo_grupo, padre_id y tipo_bien son inmutables (trg_categorias_inmutable).
            const string sql = @"
                UPDATE categorias
                   SET nombre      = @Nombre,
                       descripcion = @Descripcion,
                       codigo_cgn  = @CodigoCgn,
                       estado      = @Estado
                 WHERE id = @Id;";

            try
            {
                return await connection.ExecuteAsync(sql, new
                {
                    categoria.Id,
                    categoria.Nombre,
                    categoria.Descripcion,
                    categoria.CodigoCgn,
                    categoria.Estado
                }) > 0;
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.RaiseException)
            {
                throw new InvalidOperationException(ex.MessageText);
            }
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

        /// <summary>
        /// Vista previa del codigo_grupo que la base asignaría a un hijo de este padre. No reserva el código.
        /// </summary>
        public async Task<string?> SiguienteCodigoGrupoAsync(int padreId)
        {
            const string sql = "SELECT public.fn_siguiente_codigo_categoria(@PadreId);";
            using var connection = Connection;

            try
            {
                return await connection.ExecuteScalarAsync<string>(sql, new { PadreId = padreId });
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.RaiseException)
            {
                // Mensaje limpio para mostrar bajo el campo (sin el prefijo P0001)
                throw new InvalidOperationException(ex.MessageText);
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UndefinedFunction)
            {
                throw new InvalidOperationException(
                    "Falta instalar la función fn_siguiente_codigo_categoria en la base de datos (ejecute autocodigo_categorias.sql).");
            }
        }
    }
}