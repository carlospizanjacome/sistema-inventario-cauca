namespace Almacen.DTOs;

public class CatalogoCgnDTO
{
    public int Id { get; set; }
    public string CodigoCgn { get; set; } = string.Empty;
    public string? Descripcion { get; set; }
    public string? Clase { get; set; }
    public string? Tipo { get; set; }
    public bool Activo { get; set; }
}
