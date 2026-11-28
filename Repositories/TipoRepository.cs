using Almacen.Interfaces;
using Dapper;
using Npgsql;

namespace Almacen.Repositories
{
    public class TipoRepository : ITipoRepository
    {
        private readonly string _cs;
        public TipoRepository(IConfiguration cfg)
        {
            _cs = cfg.GetConnectionString("DefaultConnection")!;
        }

        public async Task<IEnumerable<string>> ObtenerTiposDependenciaAsync()
        {
            using var cn = new NpgsqlConnection(_cs);
            return await cn.QueryAsync<string>("SELECT nombre FROM tipos_dependencia WHERE activo = TRUE ORDER BY id;");
        }

        public async Task<IEnumerable<string>> ObtenerTiposUbicacionAsync()
        {
            using var cn = new NpgsqlConnection(_cs);
            return await cn.QueryAsync<string>("SELECT nombre FROM tipos_ubicacion WHERE activo = TRUE ORDER BY id;");
        }
    }
}