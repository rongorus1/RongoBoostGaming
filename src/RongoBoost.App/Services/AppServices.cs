using RongoBoost.Core.Catalog;
using RongoBoost.Core.Services;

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
        WorkSoftwareDetector? softwareDetector = null)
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

    /// <summary>True si el proceso actual está elevado.</summary>
    public bool IsElevated => ElevatedCheck();
}
