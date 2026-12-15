namespace Almacen.DTOs;

public class SalidaDTO
{
    public int Id { get; set; }

    public int? NumeroSalida { get; set; }
    public int? Anio { get; set; }

    public DateTime Fecha { get; set; } = DateTime.Today;
    public string TipoSalida { get; set; } = "CONSUMO";
    public string Estado { get; set; } = "BORRADOR";

    public int InstitucionId { get; set; }
    public int DependenciaId { get; set; }
    public string? DependenciaNombre { get; set; }

    public int? OficinaId { get; set; }
    public string? Oficina { get; set; }
    public string? CentroCostos { get; set; }

    public int? SolicitudId { get; set; }
    public string? NumeroSolicitud { get; set; }

    public int? FuncionarioRecibeId { get; set; }
    public string? FuncionarioRecibeNombre { get; set; }
    public string? FuncionarioRecibeCedula { get; set; }
    public string? FuncionarioCodigo { get; set; }
    public string? FuncionarioGrado { get; set; }

    public string? Solicitante { get; set; }
    public string? EntregaNombre { get; set; }
    public string? EntregaCargo { get; set; }
    public string? Ciudad { get; set; }
    public string? Elaboro { get; set; }
    public string? CargoElaboro { get; set; }
    public string? Copia { get; set; }

    public string? Motivo { get; set; }
    public string? Observaciones { get; set; }
    public decimal Total { get; set; }

    public bool Anulada { get; set; }
    public string? AnuladaMotivo { get; set; }
    public DateTime? FechaAprobacion { get; set; }

    public int TotalLineas { get; set; }
    public List<SalidaDetalleDTO> Lineas { get; set; } = new();

    public int NumeroInterno => Id;

    public string NumeroOficial => NumeroSalida is int n
        ? TipoSalida switch
        {
            "DEVOLUTIVO" => $"A22-{n:0000}/{Anio ?? Fecha.Year}",
            "CONSUMO" => $"SC-{n:0000}/{Anio ?? Fecha.Year}",
            _ => $"{n:0000}/{Anio ?? Fecha.Year}"
        }
        : $"Borrador #{Id}";

    public string NumeroCompleto => NumeroOficial;
    public string NumeroA22Completo => NumeroOficial;
    public bool TienePendientes { get; set; }
    public bool EsUltimo { get; set; }


    public bool EsDevolutivo => string.Equals(TipoSalida, "DEVOLUTIVO", StringComparison.OrdinalIgnoreCase);
    public bool EsConsumo => string.Equals(TipoSalida, "CONSUMO", StringComparison.OrdinalIgnoreCase);
}
