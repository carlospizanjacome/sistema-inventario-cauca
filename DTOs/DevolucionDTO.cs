namespace Almacen.DTOs;

public class DevolucionDTO
{
    public int Id { get; set; }
    public int? Numero { get; set; }
    public int? Anio { get; set; }

    public int SalidaId { get; set; }
    public string? NumeroA22 { get; set; }

    public DateTime Fecha { get; set; } = DateTime.Today;
    public string? Ciudad { get; set; }

    public int? FuncionarioId { get; set; }
    public string? FuncionarioNombre { get; set; }
    public string? FuncionarioCedula { get; set; }

    public string? RecibidoPor { get; set; }
    public string? OficinaRecibe { get; set; }
    public string? Observaciones { get; set; }

    public string Estado { get; set; } = "BORRADOR";
    public bool Anulada { get; set; }
    public string? AnuladaMotivo { get; set; }

    public string? Elaboro { get; set; }
    public string? CargoElaboro { get; set; }

    public int InstitucionId { get; set; }

    public List<DevolucionDetalleDTO> Lineas { get; set; } = new();

    public string NumeroCompleto => Numero is int n
        ? $"A23-{n:0000}/{Anio ?? Fecha.Year}"
        : $"Borrador #{Id}";

    public decimal Total => Lineas.Sum(l => l.Cantidad * l.ValorUnitario);
}

