using Almacen.Interfaces;
using Almacen.Models;
using Almacen.Services;
using Dapper;
using Npgsql;
using BCrypt.Net;

namespace Almacen.Repositories
{
    public class UsuarioRepository : IUsuarioRepository
    {
        private readonly IConfiguration _configuration;
        private readonly UsuarioSesionService _sesion;

        public UsuarioRepository(IConfiguration configuration, UsuarioSesionService sesion)
        {
            _configuration = configuration;
            _sesion = sesion;
        }

        private NpgsqlConnection Connection =>
            new NpgsqlConnection(_configuration.GetConnectionString("DefaultConnection"));

        private const string SelectBase = @"
            SELECT
                u.id,
                u.nombre_completo  AS NombreCompleto,
                u.email,
                u.password_hash    AS PasswordHash,
                u.activo,
                u.rol_id           AS RolId,
                r.nombre           AS NombreRol,
                u.institucion_id   AS InstitucionId,
                u.es_super_admin   AS EsSuperAdmin,
                i.nombre           AS InstitucionNombre,
                u.dependencia_id   AS DependenciaId,
                s.nombre           AS DependenciaNombre
            FROM usuarios u
            LEFT JOIN roles r         ON r.id = u.rol_id
            LEFT JOIN instituciones i ON i.id = u.institucion_id
            LEFT JOIN dependencias s  ON s.id = u.dependencia_id";

        private bool DebeFiltrarPorInstitucion()
            => !_sesion.EsSuperAdmin && _sesion.InstitucionId > 0;

        private static void ValidarUsuario(Usuario usuario)
        {
            if (string.IsNullOrWhiteSpace(usuario.NombreCompleto))
                throw new InvalidOperationException("El nombre es obligatorio.");

            if (string.IsNullOrWhiteSpace(usuario.Email))
                throw new InvalidOperationException("El email es obligatorio.");

            if (!usuario.EsSuperAdmin && usuario.InstitucionId <= 0)
                throw new InvalidOperationException("La entidad es obligatoria.");

            if (!usuario.EsSuperAdmin && usuario.RolId == null)
                throw new InvalidOperationException("Debe asignar un rol al usuario.");

            if (!usuario.EsSuperAdmin && usuario.DependenciaId == null)
                throw new InvalidOperationException("La dependencia es obligatoria. Seleccione una dependencia para el usuario.");
        }

        private static void HashearPassword(Usuario usuario)
        {
            if (!string.IsNullOrWhiteSpace(usuario.PasswordHash) && !usuario.PasswordHash.StartsWith("$2"))
                usuario.PasswordHash = BCrypt.Net.BCrypt.HashPassword(usuario.PasswordHash);
        }

        public async Task<IEnumerable<Usuario>> ObtenerTodosAsync()
        {
            string sql;
            object? parametros = null;

            if (DebeFiltrarPorInstitucion())
            {
                sql = $"{SelectBase} WHERE u.institucion_id = @InstitucionId ORDER BY u.nombre_completo";
                parametros = new { InstitucionId = _sesion.InstitucionId };
            }
            else
            {
                sql = $"{SelectBase} ORDER BY u.nombre_completo";
            }

            using var connection = Connection;
            return await connection.QueryAsync<Usuario>(sql, parametros);
        }

        public async Task<IEnumerable<Usuario>> ObtenerPorInstitucionAsync(int institucionId)
        {
            var sql = $"{SelectBase} WHERE u.institucion_id = @InstitucionId ORDER BY u.nombre_completo";
            using var connection = Connection;
            return await connection.QueryAsync<Usuario>(sql, new { InstitucionId = institucionId });
        }

        public async Task<Usuario?> ObtenerPorIdAsync(int id)
        {
            string sql;
            object parametros;

            if (DebeFiltrarPorInstitucion())
            {
                sql = $"{SelectBase} WHERE u.id = @Id AND u.institucion_id = @InstitucionId";
                parametros = new { Id = id, InstitucionId = _sesion.InstitucionId };
            }
            else
            {
                sql = $"{SelectBase} WHERE u.id = @Id";
                parametros = new { Id = id };
            }

            using var connection = Connection;
            return await connection.QueryFirstOrDefaultAsync<Usuario>(sql, parametros);
        }

        public async Task<Usuario?> ObtenerPorEmailAsync(string email)
        {
            var sql = $"{SelectBase} WHERE lower(u.email) = lower(@Email)";

            using var connection = Connection;
            return await connection.QueryFirstOrDefaultAsync<Usuario>(sql, new { Email = email });
        }

        public async Task<int> CrearAsync(Usuario usuario)
        {
            if (!_sesion.EsSuperAdmin)
            {
                usuario.InstitucionId = _sesion.InstitucionId;
                usuario.EsSuperAdmin = false;
            }

            if (string.IsNullOrWhiteSpace(usuario.PasswordHash))
                throw new InvalidOperationException("La contraseña es obligatoria para crear el usuario.");

            ValidarUsuario(usuario);
            usuario.Email = usuario.Email.Trim().ToLowerInvariant();

            HashearPassword(usuario);

            const string sql = @"
                INSERT INTO usuarios
                (nombre_completo, email, password_hash, activo, rol_id, institucion_id, es_super_admin, dependencia_id)
                VALUES (@NombreCompleto, @Email, @PasswordHash, @Activo, @RolId, @InstitucionId, @EsSuperAdmin, @DependenciaId)
                RETURNING id;";

            using var connection = Connection;
            var nuevoId = await connection.ExecuteScalarAsync<int>(sql, usuario);

            if (!usuario.EsSuperAdmin)
                await SincronizarMobileAsync(usuario);

            return nuevoId;
        }

        public async Task ActualizarAsync(Usuario usuario)
        {
            if (!_sesion.EsSuperAdmin)
            {
                usuario.InstitucionId = _sesion.InstitucionId;
                usuario.EsSuperAdmin = false;
            }

            ValidarUsuario(usuario);
            usuario.Email = usuario.Email.Trim().ToLowerInvariant();

            HashearPassword(usuario);

            const string sql = @"
                UPDATE usuarios
                SET nombre_completo = @NombreCompleto,
                    email           = @Email,
                    password_hash   = COALESCE(NULLIF(@PasswordHash, ''), password_hash),
                    activo          = @Activo,
                    rol_id          = @RolId,
                    institucion_id  = @InstitucionId,
                    es_super_admin  = @EsSuperAdmin,
                    dependencia_id  = @DependenciaId
                WHERE id = @Id
                  AND (@EsSuperAdminUser = TRUE OR institucion_id = @InstitucionId);";

            using var connection = Connection;
            var filas = await connection.ExecuteAsync(sql, new
            {
                usuario.Id,
                usuario.NombreCompleto,
                usuario.Email,
                usuario.PasswordHash,
                usuario.Activo,
                usuario.RolId,
                usuario.InstitucionId,
                usuario.EsSuperAdmin,
                usuario.DependenciaId,
                EsSuperAdminUser = _sesion.EsSuperAdmin
            });

            if (filas == 0)
                throw new InvalidOperationException("No se actualizó el usuario. Verifique permisos o entidad.");

            if (!usuario.EsSuperAdmin)
                await SincronizarMobileAsync(usuario);
        }

        public async Task<bool> EliminarAsync(int id)
        {
            string sql;
            object parametros;

            if (DebeFiltrarPorInstitucion())
            {
                sql = "DELETE FROM usuarios WHERE id = @Id AND institucion_id = @InstitucionId";
                parametros = new { Id = id, InstitucionId = _sesion.InstitucionId };
            }
            else
            {
                sql = "DELETE FROM usuarios WHERE id = @Id";
                parametros = new { Id = id };
            }

            using var connection = Connection;
            var filas = await connection.ExecuteAsync(sql, parametros);
            return filas > 0;
        }

        public async Task<bool> ExisteEmailAsync(string email, int? excluirId = null)
        {
            const string sql = @"SELECT COUNT(*) FROM usuarios WHERE email = @Email AND (@ExcluirId IS NULL OR id <> @ExcluirId);";
            using var connection = Connection;
            var n = await connection.ExecuteScalarAsync<int>(sql, new { Email = email, ExcluirId = excluirId });
            return n > 0;
        }

        // Sincronización con la app móvil: best-effort, no rompe el guardado web
        private async Task SincronizarMobileAsync(Usuario usuario)
        {
            try
            {
                using var cn = Connection;

                var existe = await cn.ExecuteScalarAsync<int>(
                    "SELECT COUNT(*) FROM mobile.usuarios_mobile WHERE email = @Email", usuario);

                if (existe > 0)
                {
                    await cn.ExecuteAsync(@"
                        UPDATE mobile.usuarios_mobile
                        SET password_hash   = COALESCE(NULLIF(@PasswordHash, ''), password_hash),
                            nombre_completo = @NombreCompleto,
                            institucion_id  = @InstitucionId,
                            dependencia_id  = @DependenciaId,
                            rol_id          = @RolId,
                            activo          = @Activo,
                            updated_at      = NOW()
                        WHERE email = @Email;", usuario);
                }
                else
                {
                    await cn.ExecuteAsync(@"
                        INSERT INTO mobile.usuarios_mobile
                        (email, password_hash, nombre_completo, institucion_id, dependencia_id, rol_id, activo, created_at, updated_at)
                        VALUES (@Email, @PasswordHash, @NombreCompleto, @InstitucionId, @DependenciaId, @RolId, @Activo, NOW(), NOW());", usuario);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("Aviso: no se pudo sincronizar usuario móvil: " + ex.Message);
            }
        }
    }
}
