
namespace Almacen.DTOs;

/// <summary>Solicitud aprobada pendiente de entrega (grid de origen).</summary>
public class SolicitudPendienteEntregaDTO
{
    public int Id { get; set; }
    public int Numero { get; set; }
    public int Anio { get; set; }
    public DateTime FechaSolicitud { get; set; }

    public int DependenciaId { get; set; }
    public string? DependenciaNombre { get; set; }

    public int FuncionarioId { get; set; }


    public string? FuncionarioCedula { get; set; }
    public string? FuncionarioNombre { get; set; }
    public string? Cargo { get; set; }

    public int? OficinaId { get; set; }
    public string? OficinaNombre { get; set; }
    public string? Observaciones { get; set; }

    public int TotalLineas { get; set; }
    public decimal TotalUnidades { get; set; }

    public string NumeroCompleto => $"{Numero:D4}/{Anio}";
}
