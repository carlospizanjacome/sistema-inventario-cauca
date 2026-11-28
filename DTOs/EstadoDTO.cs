public class EstadoDTO
{
    public string Codigo { get; set; } = string.Empty;
    public string Nombre { get; set; } = string.Empty;
    public string Clase { get; set; } = "badge-neutral";
    public string? ValorSolicitud { get; set; }
    public bool EsInicial { get; set; }
    public bool EsAnulacion { get; set; }
}
