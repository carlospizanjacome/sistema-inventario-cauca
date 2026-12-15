using System.ComponentModel.DataAnnotations;

namespace Almacen.DTOs;

public class UsuarioDTO
{
    public int Id { get; set; }

    [Required(ErrorMessage = "El nombre es obligatorio")]
    [StringLength(150)]
    public string NombreCompleto { get; set; } = string.Empty;

    [Required(ErrorMessage = "El email es obligatorio")]
    [EmailAddress(ErrorMessage = "Email inválido")]
    [StringLength(255)]
    public string Email { get; set; } = string.Empty;

    // Sin MinimumLength: al editar se deja vacío para conservar la actual
    [StringLength(255, ErrorMessage = "La contraseña no puede superar 255 caracteres")]
    public string? Password { get; set; }

    public bool Activo { get; set; } = true;

    [Required(ErrorMessage = "Debe seleccionar un rol")]
    public int? RolId { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Debe seleccionar una entidad")]
    public int InstitucionId { get; set; }

    public bool EsSuperAdmin { get; set; }

    public int? DependenciaId { get; set; }

    // Navegación
    public string? NombreRol { get; set; }
    public string? InstitucionNombre { get; set; }
    public string? DependenciaNombre { get; set; }
}
