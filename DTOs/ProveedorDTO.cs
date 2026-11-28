using System.ComponentModel.DataAnnotations;

namespace Almacen.DTOs;

public class ProveedorDTO
{
    public int Id { get; set; }

    [StringLength(20)] public string? Codigo { get; set; }
    [StringLength(5)] public string? TipoIdentificacion { get; set; } = "NIT";
    [StringLength(30)] public string? Nit { get; set; }
    [StringLength(150)] public string? Cargo { get; set; }
    [StringLength(2)] public string? Dv { get; set; }
    [StringLength(10)] public string? TipoPersona { get; set; } = "Juridica";

    [StringLength(80)] public string? Apellido1 { get; set; }
    [StringLength(80)] public string? Apellido2 { get; set; }
    [StringLength(80)] public string? Nombre1 { get; set; }
    [StringLength(80)] public string? Nombre2 { get; set; }
    [StringLength(200)] public string? Nombres { get; set; }

    [Required(ErrorMessage = "El nombre es obligatorio")]
    [StringLength(200)]
    public string Nombre { get; set; } = string.Empty;

    public int? PaisId { get; set; }
    public int? DepartamentoId { get; set; }
    public int? CiudadId { get; set; }
    public string? PaisNombre { get; set; }
    public string? DepartamentoNombre { get; set; }
    public string? CiudadNombre { get; set; }

    [StringLength(200)] public string? Direccion { get; set; }
    [StringLength(100)] public string? Aeropuerto { get; set; }

    [StringLength(150)] public string? Contacto { get; set; }
    [StringLength(30)] public string? Telefono { get; set; }
    [StringLength(30)] public string? Fax { get; set; }
    [StringLength(30)] public string? Celular { get; set; }
    [StringLength(150)][EmailAddress(ErrorMessage = "Email inválido")] public string? Email { get; set; }
    [StringLength(150)] public string? Web { get; set; }
    [StringLength(200)] public string? ActividadEconomica { get; set; }

    public int? DependenciaId { get; set; }
    public string? DependenciaNombre { get; set; }

    [StringLength(20)] public string? TipoTercero { get; set; } = "Proveedor";

    public bool ResponsableIva { get; set; }
    public bool AutorretenedorRenta { get; set; }
    public bool AutorretenedorIca { get; set; }
    public bool AutorretenedorIva { get; set; }
    public bool GranContribuyente { get; set; }
    public bool RetieneIca { get; set; }
    [StringLength(30)] public string? NumeroAutorretenedor { get; set; }
    [StringLength(50)] public string? TipoVinculo { get; set; }
    [StringLength(50)] public string? TipoRegimen { get; set; }
    [StringLength(50)] public string? CodigoContraloria { get; set; }
    [StringLength(100)] public string? ClasificacionProveedor { get; set; }

    public string? Observaciones { get; set; }
    public bool Activo { get; set; } = true;


}
