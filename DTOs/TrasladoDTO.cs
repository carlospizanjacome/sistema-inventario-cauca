using System.ComponentModel.DataAnnotations;

namespace Almacen.DTOs
{
    public class TrasladoDTO
    {
        public int Id { get; set; }

        // ✅ Agregado para solucionar el error del Repositorio
        public int? InstitucionId { get; set; }

        [Required(ErrorMessage = "El bien es obligatorio")]
        public int BienId { get; set; }

        public string? BienNombre { get; set; }
        public string? BienCodigo { get; set; }

        [Required(ErrorMessage = "La fecha es obligatoria")]
        public DateTime? FechaTraslado { get; set; }

        // ✅ CAMBIADO: Ubicaciones
        public int? UbicacionOrigenId { get; set; }
        public string? UbicacionOrigenNombre { get; set; }

        [Required(ErrorMessage = "La ubicación destino es obligatoria")]
        public int? UbicacionDestinoId { get; set; }
        public string? UbicacionDestinoNombre { get; set; }

        // ✅ CAMBIADO: Funcionarios (Cuentadantes)
        public int? FuncionarioAnteriorId { get; set; }
        public string? FuncionarioAnteriorNombre { get; set; }

        public int? FuncionarioNuevoId { get; set; }
        public string? FuncionarioNuevoNombre { get; set; }

        // Dependencia (Sede)
        public int? DependenciaId { get; set; }
        public string? DependenciaNombre { get; set; }

        [Required(ErrorMessage = "El motivo es obligatorio")]
        public string Motivo { get; set; } = string.Empty;

        public bool Anulada { get; set; } = false;
        public DateTime? AnuladaFecha { get; set; }
        public string? AnuladaMotivo { get; set; }
    }
}