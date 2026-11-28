namespace Almacen.DTOs;

/// <summary>Elemento genérico para combos: país, departamento, ciudad.</summary>
public class ItemCatalogoDTO
{
    public int Id { get; set; }
    public string Nombre { get; set; } = string.Empty;
    public string? Codigo { get; set; }
    public int? PadreId { get; set; }
}
