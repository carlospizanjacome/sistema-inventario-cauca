using System.Globalization;
using Almacen.Components;
using Almacen.Interfaces;
using Almacen.Models;
using Almacen.Repositories;
using Almacen.Services;

// ═══ CULTURA GLOBAL: $12.000 · 12.345,67 · 1.234 ═══
var culturaCO = (CultureInfo)CultureInfo.GetCultureInfo("es-CO").Clone();
culturaCO.NumberFormat.CurrencyPositivePattern = 0;
culturaCO.NumberFormat.CurrencyNegativePattern = 1;
CultureInfo.DefaultThreadCurrentCulture = culturaCO;
CultureInfo.DefaultThreadCurrentUICulture = culturaCO;

var builder = WebApplication.CreateBuilder(args);

QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;
QuestPDF.Settings.UseSystemFonts = false;

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents()
    .AddCircuitOptions(options => options.DetailedErrors = true);

builder.Services.Configure<Microsoft.AspNetCore.SignalR.HubOptions>(options =>
{
    options.MaximumReceiveMessageSize = 50 * 1024 * 1024; // 50 MB
});

// ═══ CONFIGURACIÓN DE COOKIES (Para que funcione en HTTP sin HTTPS) ═══
builder.Services.Configure<CookiePolicyOptions>(options =>
{
    options.MinimumSameSitePolicy = SameSiteMode.Lax;
    options.Secure = CookieSecurePolicy.SameAsRequest; // Permite HTTP y HTTPS
});

// ═══ SEGURIDAD / SESIÓN ═══
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<UsuarioSesionService>();
builder.Services.AddScoped<SeguridadService>();
builder.Services.AddScoped<PermisoService>();

// ═══ REPOSITORIOS ═══
builder.Services.AddScoped<IUsuarioRepository, UsuarioRepository>();
builder.Services.AddScoped<IRolRepository, RolRepository>();
builder.Services.AddScoped<IPermisoRepository, PermisoRepository>();
builder.Services.AddScoped<IRolPermisoRepository, RolPermisoRepository>();
builder.Services.AddScoped<ICategoriaRepository, CategoriaRepository>();
builder.Services.AddScoped<IBienRepository, BienRepository>();
builder.Services.AddScoped<IDashboardRepository, DashboardRepository>();
builder.Services.AddScoped<IInstitucionRepository, InstitucionRepository>();
builder.Services.AddScoped<IDependenciaRepository, DependenciaRepository>();

// ❌ ELIMINADO: builder.Services.AddScoped<IBloqueRepository, BloqueRepository>();
// ✅ REEMPLAZADO: Ahora usamos Ubicaciones
builder.Services.AddScoped<IUbicacionRepository, UbicacionRepository>();

builder.Services.AddScoped<IFuncionarioRepository, FuncionarioRepository>();
builder.Services.AddScoped<IEntradaRepository, EntradaRepository>();
builder.Services.AddScoped<IProveedorRepository, ProveedorRepository>();
builder.Services.AddScoped<ISalidaRepository, SalidaRepository>();
builder.Services.AddScoped<ITrasladoRepository, TrasladoRepository>();
builder.Services.AddScoped<IDepreciacionRepository, DepreciacionRepository>();
builder.Services.AddScoped<DepreciacionService>();
builder.Services.AddScoped<IVidaUtilRepository, VidaUtilRepository>();
builder.Services.AddScoped<IKardexRepository, KardexRepository>();
builder.Services.AddScoped<IReporteRepository, ReporteRepository>();
builder.Services.AddScoped<ITomaFisicaRepository, TomaFisicaRepository>();
builder.Services.AddScoped<IExpedienteRepository, ExpedienteRepository>();
builder.Services.AddScoped<IPrestamoRepository, PrestamoRepository>();
builder.Services.AddScoped<IMantenimientoRepository, MantenimientoRepository>();
builder.Services.AddScoped<IGarantiaRepository, GarantiaRepository>();
builder.Services.AddScoped<IReporteNormativoRepository, ReporteNormativoRepository>();
builder.Services.AddScoped<IImportacionRepository, ImportacionRepository>();
builder.Services.AddScoped<IConciliacionRepository, ConciliacionRepository>();
builder.Services.AddScoped<IAuditoriaRepository, AuditoriaRepository>();
builder.Services.AddScoped<ITipoRepository, TipoRepository>();
builder.Services.AddScoped<IOficinaRepository, OficinaRepository>();
builder.Services.AddScoped<ISaldoInicialRepository, SaldoInicialRepository>();
builder.Services.AddScoped<SaldoInicialImportService>();

builder.Services.AddScoped<ConsecutivoRepository>();

builder.Services.AddScoped<IDevolucionRepository, DevolucionRepository>();
builder.Services.AddScoped<IReasignacionRepository, ReasignacionRepository>();


builder.Services.AddScoped<IEstructuraArticuloRepository, EstructuraArticuloRepository>();
builder.Services.AddScoped<IUnidadMedidaRepository, UnidadMedidaRepository>();

builder.Services.AddScoped<ISolicitudRepository, SolicitudRepository>();

builder.Services.AddScoped<IEstadoRepository, EstadoRepository>();


builder.Services.AddScoped<ISaldoInicialRepository, SaldoInicialRepository>();
builder.Services.AddScoped<SaldoInicialImportService>();

// ═══ SERVICIOS DE APOYO ═══
builder.Services.AddScoped<EntradaImportExcelService>();




builder.Services.AddScoped<ExcelImportService>();
builder.Services.AddScoped<AuditoriaService>();
builder.Services.AddScoped<PlantillaNormativaService>();
builder.Services.AddScoped<QrService>();

builder.Services.AddScoped<SolicitudPdfService>();
builder.Services.AddScoped<SalidaPdfService>();
builder.Services.AddScoped<EntradaPdfService>();
builder.Services.AddScoped<SalidaA22PdfService>();


builder.Services.AddScoped<DevolucionA23PdfService>();


builder.Services.AddScoped<EntradaImportExcelService>();

builder.Services.AddScoped<ArchivoService>();
builder.Services.AddScoped<ActaPdfService>();
builder.Services.AddScoped<ExcelExportService>();
builder.Services.AddScoped<SolicitudExcelService>();

builder.Services.AddScoped<KardexPdfService>();
builder.Services.AddScoped<KardexExcelService>();


builder.Services.AddScoped<ConfirmService>();
builder.Services.AddScoped<ToastService>();


// ═══ MÓDULOS IA ═══
builder.Services.AddScoped<AlertasIAService>();
builder.Services.AddScoped<AsistenteIAService>();
builder.Services.AddScoped<CienciaDatosService>();

// ═══ HTTP / CONEXIÓN BD ═══
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<NpgsqlConnectionFactory>();

// ═══ DAPPER ═══
Dapper.DefaultTypeMap.MatchNamesWithUnderscores = true;

var app = builder.Build();

// ═══ PIPELINE ═══
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // app.UseHsts(); // ❌ DESACTIVADO: Evita que el servidor HTTP bloquee la conexión
}

// app.UseHttpsRedirection(); // ❌ DESACTIVADO: Evita que redirija a HTTPS si no tienes certificado
app.UseCookiePolicy();
app.UseStaticFiles();
app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();