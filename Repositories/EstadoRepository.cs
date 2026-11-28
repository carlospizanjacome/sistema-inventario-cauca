using Almacen.DTOs;
using Almacen.Interfaces;
using Dapper;
using Npgsql;

namespace Almacen.Repositories;

public class EstadoRepository : IEstadoRepository
{
    private readonly string _cs;

    public EstadoRepository(IConfiguration cfg)
    {
        _cs = cfg.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("Falta DefaultConnection.");
    }

    public async Task<List<EstadoDTO>> ObtenerTodosAsync()
    {
        const string sql = @"
            SELECT codigo, nombre, clase,
                   valor_solicitud AS ValorSolicitud,
                   es_inicial      AS EsInicial,
                   es_anulacion    AS EsAnulacion
            FROM estados
            WHERE activo = TRUE
            ORDER BY orden, codigo;";

        using var cn = new NpgsqlConnection(_cs);
        return (await cn.QueryAsync<EstadoDTO>(sql)).ToList();
    }

}
