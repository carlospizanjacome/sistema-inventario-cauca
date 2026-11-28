using Almacen.Models;

namespace Almacen.Services
{
    public class UsuarioSesionService
    {
        // ❌ ELIMINADO: Ya no existe el rol "Rector" en la Alcaldía.

        public UsuarioSesion? UsuarioActual { get; private set; }

        private HashSet<string> _permisos = new(StringComparer.OrdinalIgnoreCase);

        // ✅ CAMBIADO: Filtro global de Dependencia (antes Sede)
        private int? _dependenciaFiltroGlobalId;
        private string? _dependenciaFiltroGlobalNombre;

        public bool EstaAutenticado => UsuarioActual != null;

        public IReadOnlySet<string> ObtenerTodosLosPermisos() => _permisos;

        public void IniciarSesion(UsuarioSesion usuario, IEnumerable<string> permisos)
        {
            UsuarioActual = usuario;
            _permisos = new HashSet<string>(permisos, StringComparer.OrdinalIgnoreCase);

            // Al iniciar sesión, reseteamos el filtro global
            _dependenciaFiltroGlobalId = null;
            _dependenciaFiltroGlobalNombre = null;
        }

        public bool TienePermiso(string codigoPermiso)
            => _permisos.Contains(codigoPermiso);

        public void CerrarSesion()
        {
            UsuarioActual = null;
            _permisos.Clear();
            _dependenciaFiltroGlobalId = null;
            _dependenciaFiltroGlobalNombre = null;
        }

        public bool EsSuperAdmin => UsuarioActual?.EsSuperAdmin ?? false;

        public int InstitucionId => UsuarioActual?.InstitucionId ?? 0;

        public string? InstitucionNombre => UsuarioActual?.InstitucionNombre;

        // ═══ Lógica del filtro global de Dependencia ═══

        // La dependencia real asignada al usuario en la BD
        public int? UsuarioDependenciaId => UsuarioActual?.DependenciaId;

        // La dependencia efectiva a filtrar (si el SuperAdmin seleccionó una en el combo, o la del usuario)
        public int? DependenciaId => _dependenciaFiltroGlobalId ?? UsuarioActual?.DependenciaId;
        public string? DependenciaNombre => _dependenciaFiltroGlobalId.HasValue ? _dependenciaFiltroGlobalNombre : UsuarioActual?.DependenciaNombre;

        // ¿Tiene permiso para usar el combo y ver "Todas las dependencias"?
        // Solo el SuperAdmin o un usuario sin dependencia asignada (global) pueden ver todas.
        public bool PuedeVerTodasLasDependencias => EsSuperAdmin || UsuarioActual?.DependenciaId == null;

        // Regla que usan los repositorios: Si el SuperAdmin selecciona una dependencia específica, 
        // esta será 'false' y los repos filtrarán automáticamente por el DependenciaId de arriba.
        public bool VeTodasLasDependencias => PuedeVerTodasLasDependencias && _dependenciaFiltroGlobalId == null;

        // Método para cambiar la dependencia desde el MainLayout
        public void CambiarDependenciaFiltro(int? dependenciaId, string? dependenciaNombre)
        {
            _dependenciaFiltroGlobalId = dependenciaId;
            _dependenciaFiltroGlobalNombre = dependenciaNombre;
        }
        // ══════════════════════════════════════════════════════
    }
}