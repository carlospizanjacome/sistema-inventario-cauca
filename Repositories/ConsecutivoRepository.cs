using System.Data;
using Dapper;

namespace Almacen.Repositories;

public class ConsecutivoRepository
{
    public async Task<int> ObtenerSiguienteAsync(
        IDbConnection cn, IDbTransaction tx, string tipo, int anio)
    {
        // Salidas (A22 y consumo) comparten una única secuencia y un único lock.
        bool esSalida = tipo is "A22" or "SALIDA_CONSUMO" or "SC";

        string lockKey = esSalida ? "SALIDAS" : tipo;

        await cn.ExecuteAsync(
            "SELECT pg_advisory_xact_lock(hashtext(@k));",
            new { k = lockKey }, tx);

        string sql = esSalida
            ? @"
                SELECT COALESCE(MAX(numero_salida), 0) + 1
                FROM salidas
                WHERE numero_salida IS NOT NULL;"
            : tipo switch
            {
                "A23" => @"
                    SELECT COALESCE(MAX(numero), 0) + 1
                    FROM devoluciones
                    WHERE anio = @anio
                      AND numero > 0;",

                _ => throw new InvalidOperationException(
                         $"Tipo de consecutivo no soportado: '{tipo}'.")
            };

        return await cn.ExecuteScalarAsync<int>(sql, new { anio }, tx);
    }
}
