namespace Almacen.Models;

public class Institucion
{
    public int Id { get; set; }
    public string Nombre { get; set; } = string.Empty;
    public string? Nit { get; set; }

    // El código DANE identifica el municipio (Ej: 19001 para Popayán)
    public string? CodigoDane { get; set; }

    public string? Direccion { get; set; }
    public string? Telefono { get; set; }
    public string? Email { get; set; }

    // En Alcaldías, el responsable legal es el Alcalde o quien él delegue
    public string? RepresentanteLegal { get; set; }

    public bool Activo { get; set; } = true;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}