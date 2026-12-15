namespace Almacen.DTOs;

public class DevolutivoDTO
{
    public string Tipo { get; set; } = "A22";
    public int DocId { get; set; }
    public int SalidaId { get; set; }
    public int? DevolucionId { get; set; }
    public int? Numero { get; set; }
    public int? Anio { get; set; }
    public DateTime Fecha { get; set; }
    public string? Funcionario { get; set; }
    public string? Ubicacion { get; set; }
    public int Items { get; set; }
    public decimal Total { get; set; }
    public string? Estado { get; set; }
    public bool Anulada { get; set; }
    public bool TienePendientes { get; set; }
    public bool EsUltimo { get; set; }

    public string NumeroTexto => Numero is int n && n > 0
        ? $"{Tipo}-{n:0000}/{Anio}"
        : $"Borrador #{DocId}";
}
