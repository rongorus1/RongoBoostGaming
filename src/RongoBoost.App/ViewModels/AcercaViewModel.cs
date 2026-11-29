using RongoBoost.App.Services;

namespace RongoBoost.App.ViewModels;

/// <summary>
/// Página "Acerca de": versión, tamaño del catálogo y contrato del modo
/// elevado. Son datos reales del ensamblado y del catálogo; no hay enlaces ni
/// llamadas de red.
/// </summary>
public sealed class AcercaViewModel : PageViewModel
{
    /// <summary>Crea la página con los metadatos del producto.</summary>
    public AcercaViewModel(AppServices services)
        : base(
            "Acerca de",
            "Rongo Gaming Boost",
            "Utilidad local para liberar espacio en equipos de juego. Sin red, " +
            "sin telemetría y sin dependencias externas: solo WPF y la biblioteca " +
            "estándar de .NET.")
    {
        ArgumentNullException.ThrowIfNull(services);

        var version = typeof(AcercaViewModel).Assembly.GetName().Version;
        VersionText = version is null ? "1.0.0" : version.ToString(3);

        CatalogGroupCount = services.Catalog.All.Count;
        HistoryPath = services.History.FilePath;
        LogDirectory = services.LogDirectory;
    }

    /// <summary>Versión de la aplicación, sin prefijo "v".</summary>
    public string VersionText { get; }

    /// <summary>Número de grupos del catálogo en esta build.</summary>
    public int CatalogGroupCount { get; }

    /// <summary>Ruta del historial CSV.</summary>
    public string HistoryPath { get; }

    /// <summary>Carpeta de registros de pasada.</summary>
    public string LogDirectory { get; }
}
