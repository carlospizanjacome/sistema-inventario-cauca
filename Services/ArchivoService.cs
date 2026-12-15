using Dapper;
using Npgsql;

namespace Almacen.Services;

public class ArchivoAdjuntoDTO
{
    public int Id { get; set; }
    public string EntidadTipo { get; set; } = string.Empty;
    public int EntidadId { get; set; }
    public string NombreOriginal { get; set; } = string.Empty;
    public string RutaAlmacen { get; set; } = string.Empty;
    public string? MimeType { get; set; }
    public long? TamanoBytes { get; set; }
    public DateTime CreatedAt { get; set; }

    public string TamanoFormateado => TamanoBytes switch
    {
        < 1024 => $"{TamanoBytes} B",
        < 1024 * 1024 => $"{TamanoBytes / 1024.0:F1} KB",
        _ => $"{TamanoBytes / (1024.0 * 1024):F1} MB"
    };
}

/// <summary>
/// Gestiona archivos adjuntos (PDFs, imágenes).
/// Guarda el contenido en la BD (columna bytea `contenido`) para que no dependa
/// del disco del servidor al publicar. Mantiene compatibilidad de lectura con
/// archivos viejos guardados en disco (ruta_almacen).
/// </summary>
public class ArchivoService
{
    private readonly string _carpetaBase;
    private readonly NpgsqlConnectionFactory _factory;

    // Tamaño máximo: 10 MB
    public const long TamanoMaximoBytes = 10 * 1024 * 1024;

    // Tipos permitidos
    private static readonly string[] MimesPermitidos =
    {
        "application/pdf",
        "image/jpeg",
        "image/png",
        "image/jpg"
    };

    public ArchivoService(IWebHostEnvironment env, NpgsqlConnectionFactory factory)
    {
        _carpetaBase = Path.Combine(env.WebRootPath, "uploads");
        _factory = factory;

        if (!Directory.Exists(_carpetaBase))
            Directory.CreateDirectory(_carpetaBase);
    }

    /// <summary>
    /// Mapea el nombre lógico de la entidad a la columna FK real de la tabla.
    /// Whitelist estricta para prevenir SQL Injection.
    /// </summary>
    private static string MapearColumnaFk(string entidadTipo) => entidadTipo.ToLowerInvariant() switch
    {
        "entrada" => "entrada_id",
        "salida" => "salida_id",
        "traslado" => "traslado_id",
        "mantenimiento" => "mantenimiento_id",
        "prestamo" => "prestamo_id",
        "garantia" => "garantia_id",
        "toma_fisica" => "toma_fisica_id",
        "solicitud" => "solicitud_id",
        _ => throw new ArgumentException($"Tipo de entidad no soportado: '{entidadTipo}'. " +
            "Los válidos son: entrada, salida, traslado, mantenimiento, prestamo, garantia, toma_fisica, solicitud.")
    };

    /// <summary>
    /// Valida un archivo antes de subirlo.
    /// </summary>
    public (bool Ok, string Mensaje) Validar(string nombre, long tamano, string? mimeType)
    {
        if (tamano <= 0)
            return (false, "El archivo está vacío.");

        if (tamano > TamanoMaximoBytes)
            return (false, "El archivo excede el tamaño máximo de 10 MB.");

        if (!string.IsNullOrWhiteSpace(mimeType) && !MimesPermitidos.Contains(mimeType))
            return (false, "Solo se permiten archivos PDF, JPG o PNG.");

        var extension = Path.GetExtension(nombre).ToLowerInvariant();
        if (extension != ".pdf" && extension != ".jpg"
            && extension != ".jpeg" && extension != ".png")
        {
            return (false, "Extensión no permitida. Use PDF, JPG o PNG.");
        }

        return (true, "");
    }

    /// <summary>
    /// Guarda el archivo en la BD (bytea) + metadata.
    /// </summary>
    public async Task<int> GuardarAsync(
        Stream contenido,
        string nombreOriginal,
        string mimeType,
        string entidadTipo,
        int entidadId)
    {
        var columnaFk = MapearColumnaFk(entidadTipo);

        byte[] bytes;
        await using (var ms = new MemoryStream())
        {
            await contenido.CopyToAsync(ms);
            bytes = ms.ToArray();
        }

        if (bytes.LongLength > TamanoMaximoBytes)
            throw new InvalidOperationException("El archivo excede el tamaño máximo de 10 MB.");

        var sql = $@"
            INSERT INTO archivos_adjuntos
                ({columnaFk}, nombre_original, ruta_almacen,
                 mime_type, tamano_bytes, contenido)
            VALUES
                (@EntidadId, @NombreOriginal, NULL,
                 @MimeType, @TamanoBytes, @Contenido)
            RETURNING id;";

        using var cn = _factory.CrearConexion();
        return await cn.ExecuteScalarAsync<int>(sql, new
        {
            EntidadId = entidadId,
            NombreOriginal = nombreOriginal,
            MimeType = mimeType,
            TamanoBytes = bytes.LongLength,
            Contenido = bytes
        });
    }

    /// <summary>
    /// Lista los adjuntos de una entidad (solo metadata, nunca el bytea).
    /// </summary>
    public async Task<IEnumerable<ArchivoAdjuntoDTO>> ObtenerAsync(
        string entidadTipo, int entidadId)
    {
        var columnaFk = MapearColumnaFk(entidadTipo);

        var sql = $@"
            SELECT id,
                   @EntidadTipo AS EntidadTipo,
                   {columnaFk} AS EntidadId,
                   nombre_original AS NombreOriginal,
                   COALESCE(ruta_almacen, '') AS RutaAlmacen,
                   mime_type AS MimeType,
                   tamano_bytes AS TamanoBytes,
                   created_at AS CreatedAt
            FROM archivos_adjuntos
            WHERE {columnaFk} = @EntidadId
            ORDER BY created_at DESC;";

        using var cn = _factory.CrearConexion();
        return await cn.QueryAsync<ArchivoAdjuntoDTO>(sql,
            new { EntidadTipo = entidadTipo, EntidadId = entidadId });
    }

    /// <summary>
    /// Elimina un adjunto (BD + archivo físico si venía del modo viejo).
    /// </summary>
    public async Task<bool> EliminarAsync(int id)
    {
        using var cn = _factory.CrearConexion();

        const string sqlGet = @"SELECT ruta_almacen FROM archivos_adjuntos WHERE id = @Id;";
        var rutaRelativa = await cn.ExecuteScalarAsync<string?>(sqlGet, new { Id = id });

        if (!string.IsNullOrEmpty(rutaRelativa))
        {
            var rutaFisica = Path.Combine(_carpetaBase,
                rutaRelativa.Replace("/uploads/", "")
                            .Replace("/", Path.DirectorySeparatorChar.ToString()));

            if (File.Exists(rutaFisica))
            {
                try { File.Delete(rutaFisica); }
                catch { /* ignorar si está en uso */ }
            }
        }

        const string sqlDel = @"DELETE FROM archivos_adjuntos WHERE id = @Id;";
        return await cn.ExecuteAsync(sqlDel, new { Id = id }) > 0;
    }

    /// <summary>
    /// Lee el contenido de un archivo para descargarlo.
    /// Prioriza el bytea de la BD; si no hay, cae al disco (compatibilidad).
    /// </summary>
    public async Task<(byte[] Bytes, string Nombre, string Mime)?> LeerAsync(int id)
    {
        const string sql = @"
            SELECT nombre_original AS Nombre,
                   mime_type       AS Mime,
                   contenido       AS Contenido,
                   ruta_almacen    AS Ruta
            FROM archivos_adjuntos
            WHERE id = @Id;";

        using var cn = _factory.CrearConexion();
        var row = await cn.QueryFirstOrDefaultAsync<AdjuntoRow>(sql, new { Id = id });
        if (row is null) return null;

        if (row.Contenido is not null && row.Contenido.Length > 0)
            return (row.Contenido, row.Nombre, row.Mime ?? "application/octet-stream");

        if (string.IsNullOrEmpty(row.Ruta)) return null;

        var rutaFisica = Path.Combine(_carpetaBase,
            row.Ruta.Replace("/uploads/", "")
                    .Replace("/", Path.DirectorySeparatorChar.ToString()));

        if (!File.Exists(rutaFisica)) return null;

        var bytes = await File.ReadAllBytesAsync(rutaFisica);
        return (bytes, row.Nombre, row.Mime ?? "application/octet-stream");
    }

    private sealed class AdjuntoRow
    {
        public string Nombre { get; set; } = "";
        public string? Mime { get; set; }
        public byte[]? Contenido { get; set; }
        public string? Ruta { get; set; }
    }
}

/// <summary>
/// Fábrica simple de conexiones Npgsql para servicios.
/// </summary>
public class NpgsqlConnectionFactory
{
    private readonly string _cs;
    public NpgsqlConnectionFactory(IConfiguration cfg)
        => _cs = cfg.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("Falta DefaultConnection.");

    public NpgsqlConnection CrearConexion() => new NpgsqlConnection(_cs);
}
