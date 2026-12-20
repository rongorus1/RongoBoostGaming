using System.Globalization;
using System.IO;
using System.Windows;
using RongoBoost.App.Mvvm;
using RongoBoost.App.Services;
using RongoBoost.Core.Settings;
using RongoBoost.Core.Updates;

namespace RongoBoost.App.ViewModels;

/// <summary>
/// ViewModel del shell: mantiene la navegación lateral, la página visible, el
/// estado de privilegios de la cabecera, el refresco de la página actual (F5) y
/// el aviso de versión nueva.
///
/// No decide limpiezas: solo compone páginas. La elevación y el plan viven en
/// las páginas y en Core. La comprobación de versión es opcional, asíncrona y
/// nunca bloquea el arranque: si falla, el banner simplemente no aparece.
/// </summary>
public sealed class MainViewModel : ObservableObject
{
    /// <summary>
    /// Tiempo máximo de la comprobación al arrancar. Es menor que el del modo
    /// sin ventana (10 s) porque aquí alguien está esperando a usar la app: a
    /// los 6 s el aviso se descarta en silencio.
    /// </summary>
    private static readonly TimeSpan UpdateCheckTimeout = TimeSpan.FromSeconds(6);

    /// <summary>Longitud máxima de las notas de la release en el banner.</summary>
    private const int UpdateDetailMaxLength = 140;

    /// <summary>Cultura de las fechas del banner ("29 de noviembre de 2026").</summary>
    private static readonly CultureInfo SpanishCulture = CultureInfo.GetCultureInfo("es-ES");

    private readonly AppServices _services;
    private NavigationItem? _selectedNavigationItem;
    private object? _currentViewModel;
    private bool _isElevated;
    private bool _isUpdateBannerVisible;
    private string _updateBannerTitle = string.Empty;
    private string _updateBannerDetail = string.Empty;
    private bool _isUpdating;
    private string _updateProgressText = string.Empty;

    // Última comprobación que produjo banner. "Ahora no" necesita la versión
    // exacta para guardarla como omitida sin volver a consultar la red.
    private UpdateCheckResult? _pendingUpdate;

    /// <summary>
    /// Crea el shell con los servicios de la app. Los privilegios se consultan
    /// al arrancar y se vuelven a consultar al navegar y con F5.
    /// </summary>
    public MainViewModel(AppServices services)
    {
        ArgumentNullException.ThrowIfNull(services);

        _services = services;
        _isElevated = services.IsElevated;
        VersionText = "v" + ResolveVersion();

        NavigationItems = new[]
        {
            new NavigationItem(
                "Inicio",
                "\uE80F",
                new InicioViewModel(services, NavigateTo)),
            new NavigationItem("Limpiar", "\uE74D", new LimpiarViewModel(services)),
            new NavigationItem("Salud", "\uE930", new HealthViewModel()),
            new NavigationItem("Diagnóstico", "\uE9D9", new DriversViewModel(services.Capture.Diagnostics)),
            new NavigationItem(
                "Recomendaciones",
                "\uE82F",
                new RecommendationsViewModel(navigateTo: NavigateTo, capture: services.Capture)),
            new NavigationItem("Avanzado", "\uE713", new AvanzadoViewModel(services)),
            new NavigationItem("Historial", "\uE81C", new HistorialViewModel(services)),
            new NavigationItem("Ajustes", "\uE115", new SettingsViewModel()),
            new NavigationItem("Acerca de", "\uE946", new AcercaViewModel(services)),
        };

        RefreshPageCommand = new AsyncRelayCommand(RefreshCurrentPageAsync);
        SkipUpdateCommand = new RelayCommand(SkipUpdate);
        DisableUpdateChecksCommand = new RelayCommand(DisableUpdateChecks);
        UpdateCommand = new AsyncRelayCommand(SelfUpdateAsync, () => !IsUpdating);
        SelectedNavigationItem = NavigationItems[0];
    }

    /// <summary>Versión visible, con prefijo "v".</summary>
    public string VersionText { get; }

    /// <summary>True si el proceso actual tiene privilegios de administrador.</summary>
    public bool IsElevated
    {
        get => _isElevated;
        private set
        {
            if (SetProperty(ref _isElevated, value))
            {
                OnPropertyChanged(nameof(PrivilegeText));
            }
        }
    }

    /// <summary>Texto del indicador de privilegios de la cabecera.</summary>
    public string PrivilegeText => IsElevated ? "Administrador" : "Sin privilegios";

    /// <summary>Entradas de la barra lateral, en el orden de presentación.</summary>
    public IReadOnlyList<NavigationItem> NavigationItems { get; }

    /// <summary>
    /// Entrada seleccionada en la barra lateral. Al cambiar, actualiza la
    /// página visible, los títulos de la cabecera y los privilegios.
    /// </summary>
    public NavigationItem? SelectedNavigationItem
    {
        get => _selectedNavigationItem;
        set
        {
            if (!SetProperty(ref _selectedNavigationItem, value))
            {
                return;
            }

            CurrentViewModel = value?.ViewModel;
            RefreshPrivileges();
            OnPropertyChanged(nameof(PageTitle));
            OnPropertyChanged(nameof(PageSubtitle));
        }
    }

    /// <summary>ViewModel de la página visible; lo pinta el ContentControl.</summary>
    public object? CurrentViewModel
    {
        get => _currentViewModel;
        private set
        {
            if (SetProperty(ref _currentViewModel, value))
            {
                OnPropertyChanged(nameof(CanRefreshCurrentPage));
            }
        }
    }

    /// <summary>Título de la página visible, para la cabecera.</summary>
    public string PageTitle => SelectedNavigationItem?.ViewModel.Title ?? string.Empty;

    /// <summary>Subtítulo de la página visible, para la cabecera.</summary>
    public string PageSubtitle => SelectedNavigationItem?.ViewModel.Subtitle ?? string.Empty;

    /// <summary>True si la página actual puede refrescarse con F5.</summary>
    public bool CanRefreshCurrentPage => CurrentViewModel is PageViewModel;

    /// <summary>F5: vuelve a pedir los datos de la página actual.</summary>
    public AsyncRelayCommand RefreshPageCommand { get; }

    /// <summary>
    /// True solo cuando hay una versión nueva publicada que el usuario no
    /// omitió y no desactivó. El banner del shell se ata a esta propiedad.
    /// </summary>
    public bool IsUpdateBannerVisible
    {
        get => _isUpdateBannerVisible;
        private set => SetProperty(ref _isUpdateBannerVisible, value);
    }

    /// <summary>Título del banner: "Hay una versión nueva: vX.Y.Z".</summary>
    public string UpdateBannerTitle
    {
        get => _updateBannerTitle;
        private set => SetProperty(ref _updateBannerTitle, value);
    }

    /// <summary>
    /// Texto secundario del banner: la fecha de publicación si la release la
    /// trae, o sus notas recortadas a <see cref="UpdateDetailMaxLength"/>.
    /// </summary>
    public string UpdateBannerDetail
    {
        get => _updateBannerDetail;
        private set => SetProperty(ref _updateBannerDetail, value);
    }

    /// <summary>"Ahora no": guarda la versión omitida y oculta el banner.</summary>
    public RelayCommand SkipUpdateCommand { get; }

    /// <summary>"Desactivar": deja de comprobar versiones al arrancar.</summary>
    public RelayCommand DisableUpdateChecksCommand { get; }

    /// <summary>True mientras se descarga o se prepara la actualización.</summary>
    public bool IsUpdating
    {
        get => _isUpdating;
        private set
        {
            if (SetProperty(ref _isUpdating, value))
            {
                System.Windows.Input.CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    /// <summary>Texto de progreso: "Descargando… 42 %" o "Reiniciando…".</summary>
    public string UpdateProgressText
    {
        get => _updateProgressText;
        private set => SetProperty(ref _updateProgressText, value);
    }

    /// <summary>"Actualizar": descarga el ZIP de la release, verifica su SHA-256 y reinicia.</summary>
    public AsyncRelayCommand UpdateCommand { get; }

    /// <summary>
    /// Refresca los privilegios y delega en la página actual. Si la página está
    /// ocupada con una operación larga, no se interrumpe.
    /// </summary>
    public async Task RefreshCurrentPageAsync()
    {
        if (CurrentViewModel is IBusyPage busy && busy.IsBusy)
        {
            return;
        }

        RefreshPrivileges();

        if (CurrentViewModel is PageViewModel page)
        {
            await page.RefreshAsync();
        }
    }

    /// <summary>
    /// Comprobación de versión del arranque. No lanza nunca: si el usuario la
    /// desactivó no hace nada, y si la red, el formato o el tiempo agotado
    /// fallan, el resultado se descarta sin diálogo ni mensaje visible.
    ///
    /// El banner solo se muestra cuando <see cref="UpdateStartupPolicy"/> lo
    /// autoriza (versión nueva conocida y no omitida). Todo el trabajo de red
    /// queda acotado por un <see cref="CancellationTokenSource"/> de 6 s y el
    /// hilo de interfaz no se bloquea en ningún momento.
    /// </summary>
    public async Task CheckForUpdatesOnStartupAsync()
    {
        try
        {
            var settings = _services.Settings.Load();
            if (!UpdateStartupPolicy.ShouldCheck(settings))
            {
                return;
            }

            using var cancellation = new CancellationTokenSource(UpdateCheckTimeout);
            var result = await _services.UpdateChecker.CheckAsync(cancellation.Token);

            if (!UpdateStartupPolicy.ShouldShowBanner(result, settings))
            {
                return;
            }

            _pendingUpdate = result;
            UpdateBannerTitle = UpdateStartupPolicy.BannerText(result);
            UpdateBannerDetail = BuildBannerDetail(result.Release);
            IsUpdateBannerVisible = true;
        }
        catch (Exception)
        {
            // Frontera de la interfaz: la comprobación de versión es opcional.
            // Un fallo aquí no debe afectar al arranque ni mostrar nada.
        }
    }

    /// <summary>
    /// Descarga el paquete de esta variante desde la release de GitHub,
    /// comprueba su SHA-256, lo descomprime, sustituye el ejecutable en marcha
    /// y arranca el nuevo. Antes de descargar reconsulta la release sin cache:
    /// el aviso puede mostrarse mientras los assets aún se están subiendo, y el
    /// primer clic debe funcionar. Si algo falla, se queda el mensaje en el
    /// banner y la app sigue funcionando.
    /// </summary>
    private async Task SelfUpdateAsync()
    {
        if (IsUpdating)
        {
            return;
        }

        var currentExe = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(currentExe))
        {
            UpdateBannerDetail = "No se pudo localizar el ejecutable para actualizarlo.";
            return;
        }

        IsUpdating = true;
        UpdateProgressText = "Comprobando la release…";
        try
        {
            UpdateCheckResult? fresh = null;
            try
            {
                using var cancellation = new CancellationTokenSource(UpdateCheckTimeout);
                fresh = await _services.UpdateChecker.CheckFreshAsync(cancellation.Token);
            }
            catch (OperationCanceledException)
            {
                // Se sigue con la release conocida: la descarga dirá si hay red.
            }
            catch (Exception)
            {
                // Igual: un fallo de la comprobación no debe impedir el intento.
            }

            if (fresh is { Status: UpdateCheckStatus.UpToDate })
            {
                // El aviso era viejo: ya estamos en la última versión.
                HideUpdateBanner();
                return;
            }

            if (fresh?.Release is not null)
            {
                _pendingUpdate = fresh;
                var title = UpdateStartupPolicy.BannerText(fresh);
                if (!string.IsNullOrEmpty(title))
                {
                    UpdateBannerTitle = title;
                }

                UpdateBannerDetail = BuildBannerDetail(fresh.Release);
            }

            var release = fresh?.Release ?? _pendingUpdate?.Release;
            if (release is null)
            {
                UpdateProgressText = string.Empty;
                UpdateBannerDetail = "No se pudo consultar la release. Comprueba la conexión e inténtalo de nuevo.";
                return;
            }

            var plan = SelfUpdateService.CreatePlan(release, currentExe);
            if (plan is null)
            {
                UpdateProgressText = string.Empty;
                UpdateBannerDetail = "La release todavía no publica el paquete de tu variante. Prueba de nuevo en unos minutos.";
                return;
            }

            UpdateProgressText = "Descargando…";

            var staging = SelfUpdateService.DefaultStagingRoot;
            var progress = new Progress<double>(
                value => UpdateProgressText = $"Descargando… {value:0} %");

            var download = await SelfUpdateService.DownloadAsync(
                plan,
                staging,
                progress,
                CancellationToken.None);

            if (!download.Ready || download.ExePath is null)
            {
                UpdateProgressText = string.Empty;
                UpdateBannerDetail = download.Detail;
                return;
            }

            UpdateProgressText = "Reiniciando…";
            if (SelfUpdateService.ApplyAndRestart(download.ExePath, download.AssetsDirectory, currentExe))
            {
                Application.Current.Shutdown();
                return;
            }

            UpdateProgressText = string.Empty;
            UpdateBannerDetail = "No se pudo reemplazar el ejecutable. Descarga la release a mano.";
        }
        catch (Exception)
        {
            UpdateProgressText = string.Empty;
            UpdateBannerDetail = "No se pudo actualizar. Inténtalo de nuevo o descarga la release a mano.";
        }
        finally
        {
            IsUpdating = false;
        }
    }

    private void NavigateTo(string title)
    {
        var target = NavigationItems.FirstOrDefault(
            item => string.Equals(item.Title, title, StringComparison.Ordinal));

        if (target is not null)
        {
            SelectedNavigationItem = target;
        }
    }

    private void RefreshPrivileges()
    {
        IsElevated = _services.IsElevated;
    }

    private void SkipUpdate()
    {
        var result = _pendingUpdate;
        HideUpdateBanner();

        if (result is null)
        {
            return;
        }

        TrySave(settings => UpdateStartupPolicy.SkipVersion(settings, result));
    }

    private void DisableUpdateChecks()
    {
        HideUpdateBanner();
        TrySave(UpdateStartupPolicy.DisableChecks);
    }

    // Guarda sobre una lectura fresca para no pisar cambios hechos en "Acerca
    // de" u otra ventana. Un fallo de disco no debe romper la interfaz.
    private void TrySave(Func<AppSettings, AppSettings> change)
    {
        try
        {
            var current = _services.Settings.Load();
            _services.Settings.Save(change(current));
        }
        catch (Exception)
        {
            // Mejor esfuerzo: el aviso ya se ocultó para esta sesión.
        }
    }

    private void HideUpdateBanner()
    {
        _pendingUpdate = null;
        IsUpdateBannerVisible = false;
    }

    private static string BuildBannerDetail(ReleaseInfo? release)
    {
        if (release is null)
        {
            return string.Empty;
        }

        if (release.PublishedAt is DateTimeOffset published)
        {
            return "Publicada el " +
                published.ToLocalTime().ToString("d 'de' MMMM 'de' yyyy", SpanishCulture);
        }

        var notes = CollapseWhitespace(release.Notes);
        if (notes.Length == 0)
        {
            return string.Empty;
        }

        return notes.Length <= UpdateDetailMaxLength
            ? notes
            : notes[..(UpdateDetailMaxLength - 1)].TrimEnd() + "…";
    }

    // Las notas de GitHub son Markdown con saltos de línea: el banner muestra
    // una sola línea de texto corrido.
    private static string CollapseWhitespace(string? text)
    {
        return string.Join(
            ' ',
            (text ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    private static string ResolveVersion()
    {
        var version = typeof(MainViewModel).Assembly.GetName().Version;
        return version is null ? "1.0.0" : version.ToString(3);
    }
}
