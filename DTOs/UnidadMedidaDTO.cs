namespace Almacen.DTOs;

public class UnidadMedidaDTO
{
    public int Id { get; set; }
    public string Nombre { get; set; } = string.Empty;
    public bool Activo { get; set; } = true;
    public int Orden { get; set; }
}
