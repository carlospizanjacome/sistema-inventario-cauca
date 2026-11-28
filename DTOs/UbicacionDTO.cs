namespace Almacen.DTOs;

public class UbicacionDTO
{
    public int Id { get; set; }
    public int DependenciaId { get; set; } // Antes era BloqueId
    public string Nombre { get; set; } = string.Empty;
    public string Tipo { get; set; } = "Oficina";
    public int? Capacidad { get; set; }
    public bool Activo { get; set; } = true;

    // ✅ NUEVO: responsable (funcionario). El nombre y datos se resuelven en pantalla.
    public int? ResponsableId { get; set; }

    // ✅ Se mantienen para no romper el repositorio; ya no se editan en pantalla.
    public decimal? Latitud { get; set; }
    public decimal? Longitud { get; set; }

    // Propiedades de navegación para mostrar en pantalla
    public string? DependenciaNombre { get; set; }
    public string? InstitucionNombre { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}
