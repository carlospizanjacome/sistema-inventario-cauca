using Almacen.DTOs;
using Almacen.Interfaces;
using Dapper;
using Npgsql;

namespace Almacen.Repositories;

public class UnidadMedidaRepository : IUnidadMedidaRepository
{
    private readonly string _cs;

    public UnidadMedidaRepository(IConfiguration cfg)
        => _cs = cfg.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("Falta DefaultConnection.");

    public async Task<IEnumerable<UnidadMedidaDTO>> ObtenerTodasAsync()
    {
        const string sql = @"
            SELECT id, nombre, activo, orden
            FROM unidades_medida
            WHERE activo = true
            ORDER BY orden, nombre;";

        using var cn = new NpgsqlConnection(_cs);
        return await cn.QueryAsync<UnidadMedidaDTO>(sql);
    }
}
