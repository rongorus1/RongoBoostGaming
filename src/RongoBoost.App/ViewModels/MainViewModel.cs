using RongoBoost.App.Mvvm;
using RongoBoost.App.Services;

namespace RongoBoost.App.ViewModels;

/// <summary>
/// ViewModel del shell: mantiene la navegación lateral, la página visible, el
/// estado de privilegios de la cabecera y el refresco de la página actual (F5).
///
/// No decide limpiezas: solo compone páginas. La elevación y el plan viven en
/// las páginas y en Core.
/// </summary>
public sealed class MainViewModel : ObservableObject
{
    private readonly AppServices _services;
    private NavigationItem? _selectedNavigationItem;
    private object? _currentViewModel;
    private bool _isElevated;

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
                new InicioViewModel(services, () => NavigateTo("Limpiar"))),
            new NavigationItem("Limpiar", "\uE74D", new LimpiarViewModel(services)),
            new NavigationItem("Avanzado", "\uE713", new AvanzadoViewModel(services)),
            new NavigationItem("Historial", "\uE81C", new HistorialViewModel(services)),
            new NavigationItem("Acerca de", "\uE946", new AcercaViewModel(services)),
        };

        RefreshPageCommand = new AsyncRelayCommand(RefreshCurrentPageAsync);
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

    private static string ResolveVersion()
    {
        var version = typeof(MainViewModel).Assembly.GetName().Version;
        return version is null ? "1.0.0" : version.ToString(3);
    }
}
