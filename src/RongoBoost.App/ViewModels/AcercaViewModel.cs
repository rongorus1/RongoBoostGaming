using System.Diagnostics;
using RongoBoost.App.Mvvm;
using RongoBoost.App.Services;
using RongoBoost.Core.Settings;
using RongoBoost.Core.Updates;

namespace RongoBoost.App.ViewModels;

/// <summary>
/// Estado visible del botón "Buscar actualizaciones". Los cuatro desenlaces
/// que la página distingue: sin usar, comprobando, al día/versión nueva y error.
/// </summary>
public enum UpdateCheckState
{
    /// <summary>Todavía no se pidió una comprobación en esta visita.</summary>
    Idle,

    /// <summary>Consulta en curso: el botón queda deshabilitado.</summary>
    Checking,

    /// <summary>La versión instalada es la última publicada.</summary>
    UpToDate,

    /// <summary>Hay una release posterior; se ofrece el enlace.</summary>
    UpdateAvailable,

    /// <summary>No se pudo comprobar (red, límite de peticiones o respuesta ilegible).</summary>
    Failed,
}

/// <summary>
/// Página "Acerca de": versión, tamaño del catálogo, contrato del modo elevado
/// y los ajustes de actualización.
///
/// La única salida de red del producto vive aquí y es explícita: el usuario
/// decide si se comprueba al iniciar y puede pedir una comprobación manual. El
/// interruptor se guarda en cuanto cambia, sin botón "Guardar"; si el disco no
/// deja escribir, el interruptor vuelve a su valor anterior y se avisa.
/// </summary>
public sealed class AcercaViewModel : PageViewModel
{
    private readonly ISettingsStore _settingsStore;
    private readonly UpdateChecker _updateChecker;

    // Copia vigente de los ajustes. Se reemplaza con `with` en cada guardado
    // correcto, de modo que un fallo de disco nunca deja un objeto a medias.
    private AppSettings _settings;

    private bool _checkUpdatesOnStartup;
    private string _noticeText = string.Empty;
    private UpdateCheckState _state;
    private string _updateStatusText = string.Empty;
    private string? _releaseUrl;

    /// <summary>Crea la página con los metadatos del producto y sus ajustes.</summary>
    public AcercaViewModel(AppServices services)
        : base(
            "Acerca de",
            "RongoBoost",
            "Utilidad local para liberar espacio en equipos de juego. Sin telemetría. " +
            "Solo GitHub: comprobar la versión y, si lo pides, descargar la actualización.")
    {
        ArgumentNullException.ThrowIfNull(services);

        _settingsStore = services.Settings;
        _updateChecker = services.UpdateChecker;

        // Load nunca lanza: un archivo ausente o roto da los valores de fábrica.
        _settings = _settingsStore.Load();
        _checkUpdatesOnStartup = _settings.CheckUpdatesOnStartup;

        var version = typeof(AcercaViewModel).Assembly.GetName().Version;
        VersionText = version is null ? "1.0.0" : version.ToString(3);

        CatalogGroupCount = services.Catalog.All.Count;
        HistoryPath = services.History.FilePath;
        LogDirectory = services.LogDirectory;

        CheckForUpdatesCommand = new AsyncRelayCommand(CheckForUpdatesAsync);
        OpenReleaseCommand = new RelayCommand(OpenRelease, () => HasReleaseLink);
    }

    /// <summary>Versión de la aplicación, sin prefijo "v".</summary>
    public string VersionText { get; }

    /// <summary>Número de grupos del catálogo en esta build.</summary>
    public int CatalogGroupCount { get; }

    /// <summary>Ruta del historial CSV.</summary>
    public string HistoryPath { get; }

    /// <summary>Carpeta de registros de pasada.</summary>
    public string LogDirectory { get; }

    // -----------------------------------------------------------------
    // Ajuste: comprobar al iniciar
    // -----------------------------------------------------------------

    /// <summary>
    /// Interruptor "Comprobar actualizaciones al iniciar". Guarda al cambiar:
    /// el binding escribe en el setter y este persiste el ajuste. Si el guardado
    /// falla, no se toca el valor en memoria, se avisa y se notifica el cambio
    /// para que el interruptor vuelva a su posición anterior.
    /// </summary>
    public bool CheckUpdatesOnStartup
    {
        get => _checkUpdatesOnStartup;
        set
        {
            if (_checkUpdatesOnStartup == value)
            {
                return;
            }

            var candidate = UpdateStartupPolicy.WithCheckOnStartup(_settings, value);
            if (!TrySave(candidate))
            {
                NoticeText = "No se pudo guardar el ajuste; se mantiene el valor anterior.";
                // Sin cambiar el campo: el binding relee el valor vigente y el
                // interruptor regresa solo (sin botón de deshacer).
                OnPropertyChanged();
                return;
            }

            _settings = candidate;
            SetProperty(ref _checkUpdatesOnStartup, value);
            NoticeText = string.Empty;
        }
    }

    /// <summary>Aviso discreto de la página; vacío si no hay nada que decir.</summary>
    public string NoticeText
    {
        get => _noticeText;
        private set
        {
            if (SetProperty(ref _noticeText, value))
            {
                OnPropertyChanged(nameof(HasNotice));
            }
        }
    }

    /// <summary>True si hay un aviso que mostrar.</summary>
    public bool HasNotice => !string.IsNullOrWhiteSpace(NoticeText);

    // -----------------------------------------------------------------
    // Comprobación manual
    // -----------------------------------------------------------------

    /// <summary>Pide una comprobación ahora mismo (ignora la versión omitida).</summary>
    public AsyncRelayCommand CheckForUpdatesCommand { get; }

    /// <summary>Abre la página de la release en el navegador del sistema.</summary>
    public RelayCommand OpenReleaseCommand { get; }

    /// <summary>Estado visible del botón de comprobación.</summary>
    public UpdateCheckState State
    {
        get => _state;
        private set
        {
            if (SetProperty(ref _state, value))
            {
                OnPropertyChanged(nameof(IsChecking));
                OnPropertyChanged(nameof(HasStatus));
            }
        }
    }

    /// <summary>True mientras la consulta está en curso.</summary>
    public bool IsChecking => State == UpdateCheckState.Checking;

    /// <summary>True si hay un mensaje de estado que mostrar.</summary>
    public bool HasStatus => State != UpdateCheckState.Idle;

    /// <summary>
    /// Texto del estado: "Comprobando…", "Tienes la última versión",
    /// "Nueva versión vX disponible" o el aviso de error.
    /// </summary>
    public string UpdateStatusText
    {
        get => _updateStatusText;
        private set => SetProperty(ref _updateStatusText, value);
    }

    /// <summary>URL de la release ofrecida; null si no hay ninguna.</summary>
    public string? ReleaseUrl
    {
        get => _releaseUrl;
        private set
        {
            if (SetProperty(ref _releaseUrl, value))
            {
                OnPropertyChanged(nameof(HasReleaseLink));
                RelayCommand.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>True si hay un enlace de release que ofrecer.</summary>
    public bool HasReleaseLink => !string.IsNullOrWhiteSpace(ReleaseUrl);

    private async Task CheckForUpdatesAsync()
    {
        State = UpdateCheckState.Checking;
        UpdateStatusText = "Comprobando…";
        ReleaseUrl = null;

        try
        {
            var result = await _updateChecker
                .CheckAsync(CancellationToken.None)
                .ConfigureAwait(true);
            Apply(result);
        }
        catch (Exception)
        {
            // El comprobador no lanza por fallos de red; si algo inesperado
            // ocurre, la página lo dice y sigue viva.
            State = UpdateCheckState.Failed;
            UpdateStatusText = "No se pudo comprobar. Revisa tu conexión.";
            ReleaseUrl = null;
        }
    }

    private void Apply(UpdateCheckResult result)
    {
        // Se mira el estado directamente y no UpdateStartupPolicy.ShouldShowBanner:
        // aquí el usuario pidió comprobar, así que la versión que omitió en el
        // arranque no debe ocultar el resultado.
        if (result.Status == UpdateCheckStatus.UpdateAvailable)
        {
            var version = UpdateStartupPolicy.VersionLabel(result);
            State = UpdateCheckState.UpdateAvailable;
            UpdateStatusText = string.IsNullOrEmpty(version)
                ? "Nueva versión disponible"
                : $"Nueva versión v{version} disponible";

            var url = result.Release?.ReleaseUrl;
            ReleaseUrl = string.IsNullOrWhiteSpace(url) ? null : url!.Trim();
            return;
        }

        if (result.Status is UpdateCheckStatus.UpToDate or UpdateCheckStatus.NoReleases)
        {
            State = UpdateCheckState.UpToDate;
            UpdateStatusText = "Tienes la última versión";
            ReleaseUrl = null;
            return;
        }

        State = UpdateCheckState.Failed;
        UpdateStatusText = "No se pudo comprobar. Revisa tu conexión.";
        ReleaseUrl = null;
    }

    private void OpenRelease()
    {
        var url = ReleaseUrl;
        if (string.IsNullOrWhiteSpace(url))
        {
            return;
        }

        try
        {
            // UseShellExecute deja que el sistema elija el navegador y evita
            // depender de un ejecutable concreto.
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception)
        {
            NoticeText = "No se pudo abrir la página de la release.";
        }
    }

    // El contrato de ISettingsStore ya es de mejor esfuerzo; el try/catch es la
    // última red para que un fallo del disco no tumbe la página.
    private bool TrySave(AppSettings settings)
    {
        try
        {
            return _settingsStore.Save(settings);
        }
        catch (Exception)
        {
            return false;
        }
    }
}
