using System.ComponentModel.DataAnnotations;

namespace Almacen.DTOs;

public class ProveedorDTO
{
    public int Id { get; set; }

    [StringLength(20)] public string? Codigo { get; set; }
    [StringLength(5)] public string? TipoIdentificacion { get; set; } = "NIT";
    [StringLength(30)] public string? Nit { get; set; }
    [StringLength(2)] public string? Dv { get; set; }

    [Required(ErrorMessage = "El nombre es obligatorio")]
    [StringLength(200)]
    public string Nombre { get; set; } = string.Empty;

    public DateTime? FechaConstitucion { get; set; }

    [StringLength(200)] public string? RepresentanteLegal { get; set; }
    [StringLength(200)] public string? Direccion { get; set; }
    [StringLength(30)] public string? Telefono { get; set; }
    [StringLength(120)] public string? Ciudad { get; set; }
    [StringLength(150)] public string? Web { get; set; }

    [StringLength(150)]
    [EmailAddress(ErrorMessage = "Email inválido")]
    public string? Email { get; set; }

    [StringLength(50)] public string? FormaPago { get; set; }
    [StringLength(150)] public string? Banco { get; set; }
    [StringLength(50)] public string? CuentaBancaria { get; set; }
    [StringLength(150)] public string? Contacto { get; set; }

    public bool Activo { get; set; } = true;

    public DateTime? CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
}
