using System.Net.Http;
using System.Runtime.CompilerServices;
using RongoBoost.Core.Catalog;
using RongoBoost.Core.Diagnostics;
using RongoBoost.Core.Services;
using RongoBoost.Core.Settings;
using RongoBoost.Core.Updates;

namespace RongoBoost.App.Services;

/// <summary>
/// Servicios que usa la interfaz, sin contenedor de dependencias: se crean una
/// vez en el arranque y se pasan por constructor a los ViewModels.
///
/// Todo es inyectable para que una prueba pueda sustituir el catálogo, el
/// escáner o la comprobación de privilegios sin tocar el equipo real. Si no se
/// inyecta nada, se usan los del producto.
/// </summary>
public sealed class AppServices
{
    /// <summary>
    /// Crea el conjunto de servicios. Mantiene coherentes catálogo y escáner:
    /// si se inyecta un catálogo y no un escáner, el escáner se construye sobre
    /// ese catálogo.
    /// </summary>
    public AppServices(
        CleaningCatalog? catalog = null,
        InventoryScanner? scanner = null,
        Cleaner? cleaner = null,
        HistoryStore? history = null,
        string? logDirectory = null,
        IEnvironmentProbe? environmentProbe = null,
        ElevationLauncher? launcher = null,
        Func<bool>? isElevated = null,
        WorkSoftwareDetector? softwareDetector = null,
        ISettingsStore? settings = null,
        UpdateChecker? updateChecker = null,
        ISystemDiagnostics? diagnostics = null)
    {
        Catalog = catalog ?? CleaningCatalog.Default;
        EnvironmentProbe = environmentProbe ?? new EnvironmentProbe();
        Scanner = scanner ?? new InventoryScanner(Catalog, environmentProbe: EnvironmentProbe);
        Cleaner = cleaner ?? new Cleaner();
        History = history ?? new HistoryStore();
        LogDirectory = string.IsNullOrWhiteSpace(logDirectory)
            ? RunLog.DefaultDirectory
            : logDirectory!;
        Launcher = launcher ?? new ElevationLauncher();
        ElevatedCheck = isElevated ?? AdminCheck.IsElevated;
        SoftwareDetector = softwareDetector ?? new WorkSoftwareDetector();
        Settings = settings ?? new SettingsStore();
        UpdateChecker = updateChecker ?? CreateUpdateChecker();
        Capture = new SharedCaptureSession(diagnostics);
        SessionRegistry.AddOrUpdate(Capture.Diagnostics, this);
    }

    /// <summary>Catálogo de grupos de limpieza del producto.</summary>
    public CleaningCatalog Catalog { get; }

    /// <summary>Escáner de inventario (solo mide; nunca borra).</summary>
    public InventoryScanner Scanner { get; }

    /// <summary>Limpiador de Core, usado por el ejecutor y por los análisis en seco.</summary>
    public Cleaner Cleaner { get; }

    /// <summary>Historial CSV de limpiezas.</summary>
    public HistoryStore History { get; }

    /// <summary>Carpeta donde <see cref="RunLog"/> escribe los registros de pasada.</summary>
    public string LogDirectory { get; }

    /// <summary>Sonda de entorno (equipo, GPU, disco, apps abiertas).</summary>
    public IEnvironmentProbe EnvironmentProbe { get; }

    /// <summary>Detección de software de trabajo (solo informativa para la UI).</summary>
    public WorkSoftwareDetector SoftwareDetector { get; }

    /// <summary>Lanzador del ejecutor elevado con verbo <c>runas</c>.</summary>
    public ElevationLauncher Launcher { get; }

    /// <summary>Consulta de privilegios inyectable; por defecto, <see cref="AdminCheck"/>.</summary>
    public Func<bool> ElevatedCheck { get; }

    /// <summary>
    /// Ajustes persistidos del usuario (<c>%LOCALAPPDATA%\RongoBoostApp\settings.json</c>).
    /// Se comparte entre el shell y Acerca de: ambos guardan cambios sobre una
    /// lectura fresca, así que el último valor escrito es el que queda.
    /// </summary>
    public ISettingsStore Settings { get; }

    /// <summary>
    /// Comprobador de actualizaciones ya ligado a la versión del producto. Se
    /// inyecta para que una prueba pueda sustituirlo por un feed falso.
    /// </summary>
    public UpdateChecker UpdateChecker { get; }

    /// <summary>
    /// Captura compartida de la sesión: la reutilizan Inicio (Listo para
    /// jugar), Diagnóstico y Recomendaciones para no repetir pnputil ni dotnet
    /// al cambiar de página.
    /// </summary>
    public SharedCaptureSession Capture { get; }

    /// <summary>True si el proceso actual está elevado.</summary>
    public bool IsElevated => ElevatedCheck();

    // El shell construye Diagnóstico con la captura compartida (no con
    // AppServices). Este registro débil permite a la página recuperar el
    // conjunto de servicios de la sesión a partir de esa misma captura, sin
    // cambiar el contrato del constructor. ConditionalWeakTable es seguro para
    // subprocesos y no retiene viva la captura (ni, por tanto, la sesión)
    // cuando el shell o la página dejan de usarla.
    private static readonly ConditionalWeakTable<ISystemDiagnostics, AppServices> SessionRegistry = new();

    /// <summary>
    /// Devuelve los servicios de la sesión a los que pertenece la captura de
    /// diagnóstico indicada, o null si no hay ninguno registrado.
    /// </summary>
    public static AppServices? TryResolveForDiagnostics(ISystemDiagnostics? diagnostics)
    {
        if (diagnostics is null)
        {
            return null;
        }

        return SessionRegistry.TryGetValue(diagnostics, out var services) ? services : null;
    }

    // Un solo HttpClient para toda la sesión: la comprobación de versiones es
    // la única salida de red y reutilizar el cliente evita abrir sockets nuevos
    // en cada consulta. No se libera: vive lo que vive el proceso.
    private static HttpClient CreateRequests() => new()
    {
        Timeout = GitHubReleaseFeed.DefaultTimeout,
    };

    private static UpdateChecker CreateUpdateChecker()
    {
        var current = typeof(AppServices).Assembly.GetName().Version ?? new Version(1, 0, 0);
        return new UpdateChecker(new GitHubReleaseFeed(SharedRequests), current);
    }

    private static readonly HttpClient SharedRequests = CreateRequests();
}
