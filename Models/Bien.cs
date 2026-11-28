namespace Almacen.Models
{
    public class Bien
    {
        public int Id { get; set; }
        public string Codigo { get; set; } = string.Empty;
        public string Nombre { get; set; } = string.Empty;
        public string? Descripcion { get; set; }
        public int? CategoriaId { get; set; }
        public string TipoBien { get; set; } = "devolutivo";
        public string? Marca { get; set; }
        public string? Modelo { get; set; }
        public string? Serie { get; set; }
        public decimal ValorAdquisicion { get; set; }
        public DateTime? FechaAdquisicion { get; set; }
        public string EstadoFisico { get; set; } = "bueno";

        public string? Ubicacion { get; set; } // Texto libre legacy
        public string? Responsable { get; set; } // Texto libre legacy

        public bool Activo { get; set; } = true;
        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }
        public int? InstitucionId { get; set; }

        // ⬇️ Soporte multi-dependencia
        public int? DependenciaId { get; set; }

        // ✅ CAMBIADO: De AulaId a UbicacionId
        public int? UbicacionId { get; set; }

        public int? FuncionarioId { get; set; }
        public int? VidaUtilId { get; set; }
        public string? CodigoQr { get; set; }
        public decimal ValorResidual { get; set; }
        public int Cantidad { get; set; } = 1;
        public decimal DepreciacionAcumulada { get; set; }
        public decimal ValorNeto { get; set; }

        public string? UnidadMedida { get; set; }
        public string? CodigoBarras { get; set; }
        public string? Observaciones { get; set; }


        // ── Navegación (read-only, vienen de los JOINs) ──
        public string? CategoriaNombre { get; set; }
        public string? CodigoCgn { get; set; }
        public int? VidaUtilMeses { get; set; }

        // ✅ CAMBIADO: De AulaNombre a UbicacionNombre
        public string? UbicacionNombre { get; set; }

        public string? DependenciaNombre { get; set; }
        public string? FuncionarioNombre { get; set; }
    }
}