namespace Almacen.Models;

public class Ubicacion
{
    public int Id { get; set; }

    // ✅ Dependencia en lugar de Bloque
    public int DependenciaId { get; set; }

    public string Nombre { get; set; } = string.Empty;

    // ✅ Tipo por defecto "Oficina"
    public string? Tipo { get; set; } = "Oficina";

    public int? Capacidad { get; set; }
    public bool Activo { get; set; } = true;

    // ✅ NUEVO: responsable de la oficina/bodega (funcionario)
    public int? ResponsableId { get; set; }

    // Latitud/Longitud se conservan en el modelo para no romper el repositorio.
    public decimal? Latitud { get; set; }
    public decimal? Longitud { get; set; }

    public DateTime CreatedAt { get; set; }

    // ── Navegación ──
    public string? DependenciaNombre { get; set; }
    public string? InstitucionNombre { get; set; }
}
