using System;
using System.Collections.Generic;
using System.Linq;

namespace Almacen.DTOs;

public class SolicitudDTO
{
    public int Id { get; set; }
    public int? Numero { get; set; }
    public int Anio { get; set; }
    public DateTime? FechaSolicitud { get; set; }

    public int? DependenciaId { get; set; }
    public string? DependenciaNombre { get; set; }

    public int? FuncionarioId { get; set; }
    public string? FuncionarioCedula { get; set; }
    public string? FuncionarioNombre { get; set; }
    public string? Cargo { get; set; }

    public int? UsuarioId { get; set; }
    public string? Observaciones { get; set; }
    public string Estado { get; set; } = "borrador";

    public DateTime? FechaAprobacion { get; set; }
    public int? UsuarioAprobacionId { get; set; }
    public string? ObservacionesAprobacion { get; set; }

    public DateTime CreatedAt { get; set; }

    public int TotalLineas { get; set; }
    public decimal TotalUnidades { get; set; }
    public decimal TotalValor { get; set; }

    public int? OficinaId { get; set; }
    public string OficinaNombre { get; set; } = "";




    public List<SolicitudDetalleDTO> Lineas { get; set; } = new();

    public string NumeroCompleto => Numero.HasValue ? $"{Numero.Value:D4}/{Anio}" : "—";
    public bool EsEditable => Estado is "borrador" or "enviada";
    public bool EsAprobable => Estado is "borrador" or "enviada";
    public decimal TotalCalculado => Lineas?.Sum(l => l.Cantidad * l.ValorUnitario) ?? 0m;
}
