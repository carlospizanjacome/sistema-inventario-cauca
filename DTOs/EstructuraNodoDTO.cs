namespace Almacen.DTOs;

public class EstructuraNodoDTO
{
    public int Id { get; set; }
    public string CodigoGrupo { get; set; } = string.Empty;
    public string CodigoCgn { get; set; } = string.Empty;
    public string Nombre { get; set; } = string.Empty;
    public string? Descripcion { get; set; }
    public int Nivel { get; set; } = 1;
    public bool Estado { get; set; } = true;
    public string? TipoBien { get; set; } = "devolutivo";
    public int Bienes { get; set; }
}
