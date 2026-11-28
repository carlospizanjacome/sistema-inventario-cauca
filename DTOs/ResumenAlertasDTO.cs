namespace Almacen.DTOs;

public class ResumenAlertasDTO
{
    public int TotalStock { get; set; }
    public int TotalPrestamos { get; set; }
    public int TotalSinResponsable { get; set; }
    public int TotalSinUbicacion { get; set; }
    public int Criticas { get; set; }
    public int Altas { get; set; }
    public int Medias { get; set; }
}