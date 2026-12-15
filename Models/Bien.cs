namespace Almacen.Models
{
    /// <summary>Artículo del catálogo. No representa stock físico, ni ubicación, ni responsable.</summary>
    public class Bien
    {
        public int Id { get; set; }
        public string Codigo { get; set; } = string.Empty;
        public string Nombre { get; set; } = string.Empty;
        public string? Descripcion { get; set; }
        public int? CategoriaId { get; set; }
        public string TipoBien { get; set; } = "devolutivo";
        public bool Activo { get; set; } = true;

        public int? InstitucionId { get; set; }
        public int? DependenciaId { get; set; }
        public int? VidaUtilId { get; set; }

        public string? UnidadMedida { get; set; }
        public string? CodigoBarras { get; set; }
        public string? Observaciones { get; set; }

        // ── Caché de inventario (la escriben Entradas/Salidas; nunca el formulario) ──
        public int Cantidad { get; set; }
        public decimal StockActual { get; set; }
        public decimal CppActual { get; set; }
        public decimal ValorStock { get; set; }

        // ── Legado contable (Fase B: se elimina) ──
        public decimal ValorAdquisicion { get; set; }
        public DateTime? FechaAdquisicion { get; set; }
        public decimal ValorResidual { get; set; }
        public decimal ValorNeto { get; set; }
        public decimal DepreciacionAcumulada { get; set; }

        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }

        // ── Navegación (JOINs) ──
        public string? CategoriaNombre { get; set; }
        public string? CodigoCgn { get; set; }
        public int? VidaUtilMeses { get; set; }
        public string? DependenciaNombre { get; set; }

        // ══════════════════════════════════════════════════════════════
        // COMPATIBILIDAD TEMPORAL — el artículo ya NO tiene estos datos.
        // Existen solo para que Cuentadantes, Barrido, Kárdex y Préstamos
        // sigan compilando. Siempre quedan en null / 0.
        // Se eliminan cuando esos módulos lean de asignaciones/salidas.
        // ══════════════════════════════════════════════════════════════
        public string? Marca { get; set; }
        public string? Modelo { get; set; }
        public string? Serie { get; set; }
        public string? Ubicacion { get; set; }
        public string? Responsable { get; set; }
        public int? UbicacionId { get; set; }
        public int? FuncionarioId { get; set; }
        public string? EstadoFisico { get; set; }
        public string? UbicacionNombre { get; set; }
        public string? FuncionarioNombre { get; set; }
    }
}
