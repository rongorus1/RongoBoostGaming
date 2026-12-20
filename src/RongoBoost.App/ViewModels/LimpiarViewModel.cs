using System.Collections.ObjectModel;
using System.ComponentModel;
using RongoBoost.App.Mvvm;
using RongoBoost.App.Services;
using RongoBoost.Core.Models;
using RongoBoost.Core.Services;
using RongoBoost.Core.Settings;

namespace RongoBoost.App.ViewModels;

/// <summary>
/// Página Limpiar: mide el catálogo, deja elegir grupos, muestra el detalle de
/// cada uno, permite una simulación y ejecuta la limpieza real.
///
/// Reparto de responsabilidades:
/// - El análisis y el plan salen de Core (<see cref="InventoryScanner"/>,
///   <see cref="CleanPlan"/>, <see cref="PlanValidator"/>); aquí no se decide
///   qué se borra ni se construyen rutas.
/// - Sin privilegios, la limpieza se delega en el ejecutor elevado del propio
///   ejecutable (<c>--execute-plan</c>): se escribe un plan temporal, se lanza
///   con UAC y se espera el informe JSON.
/// - Si la app ya está elevada, se ejecuta <see cref="PlanExecutor"/> en el
///   mismo proceso, sin segundo binario ni UAC.
/// - El historial lo añade siempre la interfaz: el CLI elevado no puede medir
///   el espacio libre de después.
///
/// Todas las operaciones largas van en segundo plano; la interfaz solo ve
/// estado (<see cref="IsBusy"/>, <see cref="ProgressText"/>).
/// </summary>
public sealed class LimpiarViewModel : PageViewModel, IBusyPage
{
    private const double BytesPerGb = 1024d * 1024d * 1024d;

    private readonly AppServices _services;
    private readonly PlanRunner _runner;
    private readonly CleaningProfileStore _profileStore;
    private readonly ObservableCollection<GroupRowViewModel> _groups = new();
    private readonly ObservableCollection<ScanEntry> _selectedDetail = new();
    private readonly ObservableCollection<ResultRowViewModel> _results = new();
    private readonly ObservableCollection<CleaningProfileOptionViewModel> _profiles = new();

    private CleaningProfileOptionViewModel? _selectedProfile;
    private string _customProfileName = string.Empty;
    private string _profileMessage = string.Empty;
    private bool _profileMessageIsError;
    private GroupRowViewModel? _selectedGroup;
    private bool _isBusy;
    private bool _isCleaning;
    private bool _isDryRun = true;
    private bool _isWaiting;
    private bool _hasLoaded;
    private bool _hasResult;
    private string _progressText = string.Empty;
    private string? _errorText;
    private double _freeSpaceGB;
    private string _deviceText = "Detectando equipo…";
    private string _workSoftwareText = "Buscando software de trabajo…";
    private int _selectedCount;
    private double _totalSelectedGB;
    private string _lastResultText = string.Empty;
    private string _selectedDetailHeader = "Detalle del grupo";

    /// <summary>
    /// Crea la página de limpieza con los servicios de la app. El almacén de
    /// perfiles es opcional: sin él se usa el archivo local del usuario; las
    /// pruebas pueden inyectar uno temporal.
    /// </summary>
    public LimpiarViewModel(AppServices services, CleaningProfileStore? profileStore = null)
        : base(
            "Limpiar",
            "Análisis, revisión y limpieza",
            "Elige un perfil o grupos por riesgo, revisa sus tamaños y ejecuta una simulación " +
            "antes de confirmar. La limpieza real va en un proceso elevado que " +
            "revalida cada ruta antes de borrar.")
    {
        ArgumentNullException.ThrowIfNull(services);
        _services = services;
        _runner = new PlanRunner(services);
        _profileStore = profileStore ?? new CleaningProfileStore();

        ScanCommand = new AsyncRelayCommand(ScanAsync, () => CanScan);
        CleanCommand = new AsyncRelayCommand(CleanAsync, () => CanClean);
        SelectRecommendedCommand = new RelayCommand(SelectRecommended, () => CanSelect);
        SelectAllCommand = new RelayCommand(SelectAll, () => CanSelect);
        SelectNoneCommand = new RelayCommand(SelectNone, () => CanSelect);
        CancelWaitCommand = new RelayCommand(CancelWait);
        SaveProfileCommand = new RelayCommand(SaveCustomProfile, () => CanEditProfiles);
        UpdateProfileCommand = new RelayCommand(UpdateCustomProfile, () => CanUpdateProfile);
        DeleteProfileCommand = new RelayCommand(DeleteCustomProfile, () => CanDeleteProfile);

        LoadProfiles();
        RefreshFreeSpace();
    }

    // -----------------------------------------------------------------
    // Estado general
    // -----------------------------------------------------------------

    /// <summary>True mientras hay un análisis o una limpieza en curso.</summary>
    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (!SetProperty(ref _isBusy, value))
            {
                return;
            }

            OnPropertyChanged(nameof(CanScan));
            OnPropertyChanged(nameof(CanSelect));
            OnPropertyChanged(nameof(CanClean));
            OnPropertyChanged(nameof(CanEditProfiles));
            OnPropertyChanged(nameof(CanUpdateProfile));
            OnPropertyChanged(nameof(CanDeleteProfile));
        }
    }

    /// <summary>True solo mientras se aplica un plan (no durante el análisis).</summary>
    public bool IsCleaning
    {
        get => _isCleaning;
        private set
        {
            if (SetProperty(ref _isCleaning, value))
            {
                OnPropertyChanged(nameof(CanClean));
            }
        }
    }

    /// <summary>Texto de la última fase: análisis, espera del UAC, limpieza…</summary>
    public string ProgressText
    {
        get => _progressText;
        private set
        {
            if (SetProperty(ref _progressText, value))
            {
                OnPropertyChanged(nameof(HasProgress));
            }
        }
    }

    /// <summary>True si hay un texto de progreso que mostrar.</summary>
    public bool HasProgress => !string.IsNullOrWhiteSpace(ProgressText);

    /// <summary>Último error de la página, en lenguaje para el usuario.</summary>
    public string? ErrorText
    {
        get => _errorText;
        private set
        {
            if (SetProperty(ref _errorText, value))
            {
                OnPropertyChanged(nameof(HasError));
            }
        }
    }

    /// <summary>True si hay un error que mostrar.</summary>
    public bool HasError => !string.IsNullOrWhiteSpace(ErrorText);

    /// <summary>Espacio libre del disco del sistema, en GB.</summary>
    public double FreeSpaceGB
    {
        get => _freeSpaceGB;
        private set
        {
            if (SetProperty(ref _freeSpaceGB, value))
            {
                OnPropertyChanged(nameof(FreeSpaceText));
            }
        }
    }

    /// <summary>Texto del espacio libre ("128,4 GB libres").</summary>
    public string FreeSpaceText => FreeSpaceGB > 0
        ? $"{FreeSpaceGB:0.#} GB libres"
        : "espacio libre sin dato";

    /// <summary>Equipo detectado (chasis y modelo).</summary>
    public string DeviceText
    {
        get => _deviceText;
        private set => SetProperty(ref _deviceText, value);
    }

    /// <summary>Software de trabajo detectado en este equipo.</summary>
    public string WorkSoftwareText
    {
        get => _workSoftwareText;
        private set => SetProperty(ref _workSoftwareText, value);
    }

    /// <summary>True mientras se espera el informe del proceso elevado.</summary>
    public bool IsWaiting
    {
        get => _isWaiting;
        private set => SetProperty(ref _isWaiting, value);
    }

    // -----------------------------------------------------------------
    // Grupos y selección
    // -----------------------------------------------------------------

    /// <summary>Filas de la tabla, en el orden del catálogo.</summary>
    public ObservableCollection<GroupRowViewModel> Groups => _groups;

    /// <summary>Fila seleccionada en la tabla; define el detalle mostrado.</summary>
    public GroupRowViewModel? SelectedGroup
    {
        get => _selectedGroup;
        set
        {
            if (SetProperty(ref _selectedGroup, value))
            {
                LoadDetail(value);
            }
        }
    }

    /// <summary>Primeros elementos del grupo seleccionado (solo lectura).</summary>
    public ObservableCollection<ScanEntry> SelectedDetail => _selectedDetail;

    /// <summary>Título del panel de detalle.</summary>
    public string SelectedDetailHeader
    {
        get => _selectedDetailHeader;
        private set => SetProperty(ref _selectedDetailHeader, value);
    }

    /// <summary>Número de grupos marcados por el usuario.</summary>
    public int SelectedCount
    {
        get => _selectedCount;
        private set
        {
            if (!SetProperty(ref _selectedCount, value))
            {
                return;
            }

            OnPropertyChanged(nameof(SelectionSummary));
            OnPropertyChanged(nameof(CanClean));
        }
    }

    /// <summary>Suma de los grupos marcados, en GB.</summary>
    public double TotalSelectedGB
    {
        get => _totalSelectedGB;
        private set
        {
            if (SetProperty(ref _totalSelectedGB, value))
            {
                OnPropertyChanged(nameof(TotalSelectedText));
            }
        }
    }

    /// <summary>Texto del total seleccionado ("1,42 GB").</summary>
    public string TotalSelectedText => $"{TotalSelectedGB:0.##} GB";

    /// <summary>Resumen de la selección para la cabecera.</summary>
    public string SelectionSummary => SelectedCount == 0
        ? "Ningún grupo seleccionado"
        : $"{SelectedCount} grupos seleccionados";

    /// <summary>True si se puede lanzar un análisis.</summary>
    public bool CanScan => !IsBusy;

    /// <summary>True si la tabla tiene filas y no hay trabajo en curso.</summary>
    public bool CanSelect => !IsBusy && _groups.Count > 0;

    /// <summary>True si hay algo seleccionado y no hay trabajo en curso.</summary>
    public bool CanClean => !IsBusy && !IsCleaning && SelectedCount > 0;

    // -----------------------------------------------------------------
    // Simulación y ejecución
    // -----------------------------------------------------------------

    /// <summary>True si el plan solo mide y no borra nada.</summary>
    public bool IsDryRun
    {
        get => _isDryRun;
        set
        {
            if (!SetProperty(ref _isDryRun, value))
            {
                return;
            }

            OnPropertyChanged(nameof(DryRunWarning));
            OnPropertyChanged(nameof(CleanButtonText));
        }
    }

    /// <summary>Aviso del modo elegido, junto al interruptor.</summary>
    public string DryRunWarning => IsDryRun
        ? "Simulación: se medirá lo que se borraría, sin tocar el disco."
        : "Modo real: se borrarán los grupos marcados. Cada ruta se revalida antes de borrar.";

    /// <summary>Texto del botón de ejecución según el modo.</summary>
    public string CleanButtonText => IsDryRun ? "Simular" : "Limpiar";

    /// <summary>Resumen de la última limpieza o simulación.</summary>
    public string LastResultText
    {
        get => _lastResultText;
        private set => SetProperty(ref _lastResultText, value);
    }

    /// <summary>True si hay un resultado que mostrar en el panel.</summary>
    public bool HasResult
    {
        get => _hasResult;
        private set => SetProperty(ref _hasResult, value);
    }

    /// <summary>Desenlace por grupo de la última pasada.</summary>
    public ObservableCollection<ResultRowViewModel> Results => _results;

    /// <summary>Analiza el catálogo (botón "Analizar").</summary>
    public AsyncRelayCommand ScanCommand { get; }

    /// <summary>Aplica (o simula) la selección actual.</summary>
    public AsyncRelayCommand CleanCommand { get; }

    /// <summary>Marca solo los grupos que vienen activos por defecto.</summary>
    public RelayCommand SelectRecommendedCommand { get; }

    /// <summary>Marca todos los grupos seleccionables (nunca los protegidos).</summary>
    public RelayCommand SelectAllCommand { get; }

    /// <summary>Desmarca todo.</summary>
    public RelayCommand SelectNoneCommand { get; }

    /// <summary>Deja de esperar el informe del proceso elevado.</summary>
    public RelayCommand CancelWaitCommand { get; }

    // -----------------------------------------------------------------
    // Perfiles de limpieza
    // -----------------------------------------------------------------

    /// <summary>
    /// Perfiles integrados (Esencial, Gaming, Streaming, Personalizado) y
    /// personalizados guardados por el usuario, en el orden del selector.
    /// </summary>
    public ObservableCollection<CleaningProfileOptionViewModel> Profiles => _profiles;

    /// <summary>
    /// Perfil elegido en el selector. Cambiarlo solo marca o desmarca filas
    /// existentes: nunca analiza, no limpia y no ejecuta nada.
    /// </summary>
    public CleaningProfileOptionViewModel? SelectedProfile
    {
        get => _selectedProfile;
        set
        {
            if (value is null)
            {
                // El ComboBox puede publicar null mientras se reconstruye la
                // lista: se conserva la selección vigente y se reafirma.
                if (_selectedProfile is not null)
                {
                    OnPropertyChanged();
                }

                return;
            }

            if (!SetProperty(ref _selectedProfile, value))
            {
                return;
            }

            OnPropertyChanged(nameof(SelectedProfileDescription));
            OnPropertyChanged(nameof(CanUpdateProfile));
            OnPropertyChanged(nameof(CanDeleteProfile));

            if (value.IsCustom)
            {
                CustomProfileName = value.Name;
            }

            if (IsBusy)
            {
                // Al terminar el análisis, ApplyScan vuelve a aplicar el
                // perfil elegido; nunca se interrumpe la operación en curso.
                SetProfileMessage(
                    "El perfil se aplicará cuando termine la operación en curso.",
                    isError: false);
                return;
            }

            ApplySelectedProfile();
        }
    }

    /// <summary>Descripción del perfil seleccionado.</summary>
    public string SelectedProfileDescription => _selectedProfile?.Description ?? string.Empty;

    /// <summary>Nombre escrito para guardar o actualizar un perfil personalizado.</summary>
    public string CustomProfileName
    {
        get => _customProfileName;
        set => SetProperty(ref _customProfileName, value ?? string.Empty);
    }

    /// <summary>Último aviso o error de la sección de perfiles.</summary>
    public string ProfileMessage => _profileMessage;

    /// <summary>True si hay un aviso de perfiles que mostrar.</summary>
    public bool HasProfileMessage => !string.IsNullOrWhiteSpace(ProfileMessage);

    /// <summary>True si el aviso de perfiles es un error de validación o guardado.</summary>
    public bool ProfileMessageIsError => _profileMessageIsError;

    /// <summary>True si se pueden tocar perfiles (no hay análisis ni limpieza en curso).</summary>
    public bool CanEditProfiles => !IsBusy;

    /// <summary>True si hay un perfil personalizado seleccionado que actualizar.</summary>
    public bool CanUpdateProfile => !IsBusy && _selectedProfile?.IsCustom == true;

    /// <summary>True si hay un perfil personalizado seleccionado que eliminar.</summary>
    public bool CanDeleteProfile => !IsBusy && _selectedProfile?.IsCustom == true;

    /// <summary>Guarda la selección actual como un perfil personalizado nuevo.</summary>
    public RelayCommand SaveProfileCommand { get; }

    /// <summary>Actualiza el perfil personalizado seleccionado con la selección actual.</summary>
    public RelayCommand UpdateProfileCommand { get; }

    /// <summary>Elimina el perfil personalizado seleccionado.</summary>
    public RelayCommand DeleteProfileCommand { get; }

    // -----------------------------------------------------------------
    // Ciclo de vida
    // -----------------------------------------------------------------

    /// <summary>
    /// Primera entrada en la página: mide el equipo y lanza el análisis una
    /// sola vez. Las visitas posteriores conservan lo medido hasta que el
    /// usuario pulse "Analizar".
    /// </summary>
    public async Task LoadAsync()
    {
        if (_hasLoaded)
        {
            return;
        }

        _hasLoaded = true;
        await RefreshEnvironmentAsync().ConfigureAwait(true);
        await ScanAsync().ConfigureAwait(true);
    }

    private async Task RefreshEnvironmentAsync()
    {
        try
        {
            var probe = _services.EnvironmentProbe;
            var snapshot = await Task.Run(() => probe.Probe()).ConfigureAwait(true);
            DeviceText = DeviceDescription.Format(snapshot.Device);
        }
        catch (Exception)
        {
            // La sonda nunca debería lanzar; si lo hace, la página sigue.
            DeviceText = "Equipo no identificado";
        }

        try
        {
            var detector = _services.SoftwareDetector;
            var detected = await Task.Run(() => detector.Detect()).ConfigureAwait(true);
            WorkSoftwareText = detected.Count == 0
                ? "Sin software de trabajo detectado"
                : "Software de trabajo detectado: " + string.Join(", ", detected);
        }
        catch (Exception)
        {
            // La detección es informativa: su fallo no bloquea la limpieza.
            WorkSoftwareText = string.Empty;
        }
    }

    // -----------------------------------------------------------------
    // Análisis
    // -----------------------------------------------------------------

    /// <summary>
    /// Mide todos los grupos del catálogo en segundo plano y reconstruye la
    /// tabla. Los grupos que no aplican al equipo se piden igualmente para que
    /// el usuario vea los protegidos y entienda por qué no se pueden marcar.
    /// </summary>
    private async Task ScanAsync()
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        ErrorText = null;
        ProgressText = "Midiendo los grupos del catálogo…";

        try
        {
            var options = new ScanOptions
            {
                TopEntries = 20,
                IncludeUndetectedGroups = true,
            };

            var scanner = _services.Scanner;
            var result = await Task.Run(() => scanner.ScanAll(options)).ConfigureAwait(true);

            ApplyScan(result);
            RefreshFreeSpace();
            ProgressText = $"Análisis completado: {result.Groups.Count} grupos · " +
                           SizeFormatter.Format(result.TotalSizeBytes);
        }
        catch (Exception ex)
        {
            ErrorText = "No se pudo completar el análisis: " + ex.Message;
            ProgressText = string.Empty;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void ApplyScan(ScanResult result)
    {
        foreach (var row in _groups)
        {
            row.PropertyChanged -= OnRowPropertyChanged;
        }

        SelectedGroup = null;
        _groups.Clear();

        foreach (var scan in result.Groups)
        {
            var definition = _services.Catalog.GetById(scan.GroupId);
            if (definition is null)
            {
                continue;
            }

            var row = new GroupRowViewModel(definition, scan);
            row.PropertyChanged += OnRowPropertyChanged;
            _groups.Add(row);
        }

        OnPropertyChanged(nameof(CanSelect));
        RecomputeSelection();

        // Un análisis nuevo reconstruye las filas con su estado por defecto.
        // Si había un perfil de Ids fijos elegido, se vuelve a aplicar para
        // que la tabla y el selector sigan contando la misma historia. El
        // perfil Personalizado conserva la selección por defecto.
        if (_selectedProfile is not null && !_selectedProfile.IsPersonalizado)
        {
            ApplyProfileToRows(_selectedProfile.Profile);
        }
    }

    private void OnRowPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(GroupRowViewModel.IsSelected))
        {
            RecomputeSelection();
        }
    }

    private void RecomputeSelection()
    {
        long bytes = 0;
        var count = 0;

        foreach (var row in _groups)
        {
            if (!row.IsSelectable || !row.IsSelected)
            {
                continue;
            }

            bytes += row.SizeBytes;
            count++;
        }

        SelectedCount = count;
        TotalSelectedGB = Math.Round(bytes / BytesPerGb, 2);
    }

    private void SelectRecommended()
    {
        foreach (var row in _groups)
        {
            row.IsSelected = row.IsSelectable && row.DefaultState == GroupDefaultState.On;
        }

        RecomputeSelection();
    }

    private void SelectAll()
    {
        foreach (var row in _groups)
        {
            row.IsSelected = row.IsSelectable;
        }

        RecomputeSelection();
    }

    private void SelectNone()
    {
        foreach (var row in _groups)
        {
            row.IsSelected = false;
        }

        RecomputeSelection();
    }

    // -----------------------------------------------------------------
    // Perfiles: carga, aplicación y gestión de personalizados
    // -----------------------------------------------------------------

    private void LoadProfiles()
    {
        _profiles.Clear();

        foreach (var builtIn in CleaningProfilePresets.All)
        {
            _profiles.Add(new CleaningProfileOptionViewModel(builtIn));
        }

        // Load nunca lanza: archivo ausente, roto o con versión desconocida
        // devuelve una lista vacía y los integrados siguen disponibles.
        foreach (var custom in _profileStore.Load())
        {
            _profiles.Add(new CleaningProfileOptionViewModel(custom));
        }

        _selectedProfile = _profiles.FirstOrDefault();
        OnPropertyChanged(nameof(SelectedProfile));
        OnPropertyChanged(nameof(SelectedProfileDescription));
        OnPropertyChanged(nameof(CanUpdateProfile));
        OnPropertyChanged(nameof(CanDeleteProfile));
        SetProfileMessage(
            "Elige un perfil para marcar sus grupos. Elegir un perfil solo cambia la selección: " +
            "después revisa la tabla, simula y, si todo cuadra, limpia.",
            isError: false);
    }

    private void ApplySelectedProfile()
    {
        var option = _selectedProfile;
        if (option is null)
        {
            return;
        }

        if (option.IsPersonalizado)
        {
            SetProfileMessage(
                "Perfil Personalizado: se conserva la selección actual. Elige uno de tus perfiles " +
                "guardados o escribe un nombre y pulsa «Guardar perfil».",
                isError: false);
            return;
        }

        if (_groups.Count == 0)
        {
            SetProfileMessage(
                "No hay grupos analizados todavía: pulsa «Analizar» para aplicar el perfil.",
                isError: false);
            return;
        }

        ApplyProfileToRows(option.Profile);
    }

    /// <summary>
    /// Traduce el perfil a marcas en las filas existentes. Solo cambia
    /// <see cref="GroupRowViewModel.IsSelected"/> de filas seleccionables y
    /// recalcula el resumen: no analiza, no limpia ni toca el disco.
    /// </summary>
    private void ApplyProfileToRows(CleaningProfile profile)
    {
        var application = CleaningProfileResolver.Resolve(_services.Catalog, profile.GroupIds);
        var selectedIds = new HashSet<string>(application.SelectedIds, StringComparer.OrdinalIgnoreCase);

        foreach (var row in _groups)
        {
            row.IsSelected = row.IsSelectable && selectedIds.Contains(row.Id);
        }

        RecomputeSelection();

        var message =
            $"Perfil «{profile.Name}» aplicado: {SelectedCount} grupos marcados. " +
            "Revisa la tabla y después simula o limpia; elegir un perfil no ejecuta nada.";
        if (application.HasWarning)
        {
            message += " " + application.Warning;
        }

        SetProfileMessage(message, isError: false);
    }

    private void SaveCustomProfile()
    {
        var name = CleaningProfileRules.NormalizeName(CustomProfileName);
        var existing = _profiles
            .Where(option => option.IsCustom)
            .Select(option => option.Profile)
            .ToList();
        var selection = CurrentSelectedIds();

        var error = CleaningProfileRules.ValidateNew(name, selection, existing);
        if (error is not null)
        {
            SetProfileMessage(error, isError: true);
            return;
        }

        var profile = new CleaningProfile
        {
            Id = "custom-" + Guid.NewGuid().ToString("N"),
            Name = name,
            Description = CleaningProfileRules.DefaultCustomDescription,
            GroupIds = CleaningProfileRules.SanitizeGroupIds(selection),
            IsBuiltIn = false,
        };

        var updated = existing.Append(profile).ToList();
        if (!_profileStore.Save(updated))
        {
            SetProfileMessage(
                "No se pudo guardar el perfil en disco. Revisa los permisos de la carpeta de datos.",
                isError: true);
            return;
        }

        var option = new CleaningProfileOptionViewModel(profile);
        _profiles.Add(option);
        _selectedProfile = option;
        OnPropertyChanged(nameof(SelectedProfile));
        OnPropertyChanged(nameof(SelectedProfileDescription));
        OnPropertyChanged(nameof(CanUpdateProfile));
        OnPropertyChanged(nameof(CanDeleteProfile));
        SetProfileMessage(
            $"Perfil «{profile.Name}» guardado con {profile.GroupIds.Count} grupos.",
            isError: false);
    }

    private void UpdateCustomProfile()
    {
        var option = _selectedProfile;
        if (option is null || !option.IsCustom)
        {
            return;
        }

        var existing = _profiles
            .Where(item => item.IsCustom)
            .Select(item => item.Profile)
            .ToList();
        var name = CleaningProfileRules.NormalizeName(CustomProfileName);
        var selection = CurrentSelectedIds();

        var error = CleaningProfileRules.ValidateUpdate(option.Id, name, selection, existing);
        if (error is not null)
        {
            SetProfileMessage(error, isError: true);
            return;
        }

        var updatedProfile = option.Profile with
        {
            Name = name,
            GroupIds = CleaningProfileRules.SanitizeGroupIds(selection),
        };

        var updatedList = existing
            .Select(profile => string.Equals(profile.Id, option.Id, StringComparison.OrdinalIgnoreCase)
                ? updatedProfile
                : profile)
            .ToList();
        if (!_profileStore.Save(updatedList))
        {
            SetProfileMessage(
                "No se pudo actualizar el perfil en disco. Revisa los permisos de la carpeta de datos.",
                isError: true);
            return;
        }

        var updatedOption = new CleaningProfileOptionViewModel(updatedProfile);
        var index = _profiles.IndexOf(option);
        if (index >= 0)
        {
            _profiles[index] = updatedOption;
        }

        _selectedProfile = updatedOption;
        CustomProfileName = updatedProfile.Name;
        OnPropertyChanged(nameof(SelectedProfile));
        OnPropertyChanged(nameof(SelectedProfileDescription));
        OnPropertyChanged(nameof(CanUpdateProfile));
        OnPropertyChanged(nameof(CanDeleteProfile));
        SetProfileMessage(
            $"Perfil «{updatedProfile.Name}» actualizado con {updatedProfile.GroupIds.Count} grupos.",
            isError: false);
    }

    private void DeleteCustomProfile()
    {
        var option = _selectedProfile;
        if (option is null || !option.IsCustom)
        {
            return;
        }

        var remaining = _profiles
            .Where(item => item.IsCustom && !ReferenceEquals(item, option))
            .Select(item => item.Profile)
            .ToList();
        if (!_profileStore.Save(remaining))
        {
            SetProfileMessage(
                "No se pudo eliminar el perfil en disco. Revisa los permisos de la carpeta de datos.",
                isError: true);
            return;
        }

        _profiles.Remove(option);
        _selectedProfile = _profiles.FirstOrDefault(item => item.IsPersonalizado);
        CustomProfileName = string.Empty;
        OnPropertyChanged(nameof(SelectedProfile));
        OnPropertyChanged(nameof(SelectedProfileDescription));
        OnPropertyChanged(nameof(CanUpdateProfile));
        OnPropertyChanged(nameof(CanDeleteProfile));
        SetProfileMessage(
            $"Perfil «{option.Name}» eliminado. La selección actual no cambia.",
            isError: false);
    }

    private IReadOnlyList<string> CurrentSelectedIds()
    {
        return _groups
            .Where(row => row.IsSelectable && row.IsSelected)
            .Select(row => row.Id)
            .ToArray();
    }

    private void SetProfileMessage(string? text, bool isError)
    {
        if (_profileMessageIsError != isError)
        {
            _profileMessageIsError = isError;
            OnPropertyChanged(nameof(ProfileMessageIsError));
        }

        var value = text ?? string.Empty;
        if (SetProperty(ref _profileMessage, value, nameof(ProfileMessage)))
        {
            OnPropertyChanged(nameof(HasProfileMessage));
        }
    }

    private void LoadDetail(GroupRowViewModel? row)
    {
        _selectedDetail.Clear();

        if (row is null)
        {
            SelectedDetailHeader = "Detalle del grupo";
            return;
        }

        foreach (var entry in row.Entries.Take(20))
        {
            _selectedDetail.Add(entry);
        }

        SelectedDetailHeader = row.Entries.Count == 0
            ? $"{row.Name} · sin elementos medidos"
            : $"{row.Name} · {SizeFormatter.Format(row.SizeBytes)} en {row.FileCount} archivos";
    }

    // -----------------------------------------------------------------
    // Limpieza
    // -----------------------------------------------------------------

    private async Task CleanAsync()
    {
        if (!CanClean)
        {
            return;
        }

        var ids = _groups
            .Where(row => row.IsSelected && row.IsSelectable)
            .Select(row => row.Id)
            .ToArray();

        if (ids.Length == 0)
        {
            return;
        }

        var needsRescan = false;

        IsBusy = true;
        IsCleaning = true;
        ErrorText = null;
        ProgressText = "Preparando el plan…";
        LastResultText = string.Empty;
        _results.Clear();
        HasResult = false;

        try
        {
            var plan = new CleanPlan
            {
                CreatedUtc = DateTime.UtcNow,
                DryRun = IsDryRun,
                AllowProtected = false,
                GroupIds = ids,
            };

            var validation = new PlanValidator(_services.Catalog).Validate(plan);
            if (!validation.IsValid)
            {
                ErrorText = string.Join(" ", validation.Issues.Select(issue => issue.Message));
                return;
            }

            // La ejecución (elevada o en proceso), la espera del informe, el
            // registro de la pasada y la fila del historial viven en PlanRunner.
            IsWaiting = !_services.IsElevated;
            var result = await _runner.RunAsync(
                plan,
                validation.Groups,
                deepClean: null,
                progress: text => ProgressText = text).ConfigureAwait(true);

            var report = result.Report;
            if (result.Status != PlanRunStatus.Completed || report is null)
            {
                ErrorText = result.Error ?? "La limpieza no devolvió ningún informe.";
                return;
            }

            ShowResult(plan, report, result.FreeBeforeGb, result.FreeAfterGb);
            RefreshFreeSpace();
            needsRescan = !plan.DryRun;
            ProgressText = string.Empty;
        }
        catch (Exception ex)
        {
            // Frontera de la interfaz: cualquier fallo se muestra y la página
            // sigue utilizable. Nunca se deja escapar a un comando asíncrono.
            ErrorText = "La limpieza no se pudo completar: " + ex.Message;
        }
        finally
        {
            IsWaiting = false;
            IsCleaning = false;
            IsBusy = false;
        }

        if (needsRescan)
        {
            // El disco cambió: se vuelve a medir para que la tabla no mienta.
            await ScanAsync().ConfigureAwait(true);
        }
    }

    private void CancelWait() => _runner.CancelWait();

    private void ShowResult(CleanPlan plan, CleanReport report, double freeBeforeGB, double freeAfterGB)
    {
        foreach (var result in report.Results)
        {
            var name = _services.Catalog.GetById(result.GroupId)?.Name ?? result.GroupId;
            _results.Add(new ResultRowViewModel(
                name,
                StatusLabel(result.Status),
                SizeFormatter.Format(result.FreedBytes),
                Describe(result)));
        }

        HasResult = _results.Count > 0;

        var mode = plan.DryRun ? "Simulación" : "Limpieza";
        var verb = plan.DryRun ? "se liberarían" : "liberados";
        LastResultText =
            $"{mode}: {report.Results.Count} grupos, " +
            $"{SizeFormatter.Format(report.TotalFreedBytes)} {verb} · " +
            $"libre {freeBeforeGB:0.#} → {freeAfterGB:0.#} GB";
    }

    private static string StatusLabel(CleanStatus status)
    {
        return status switch
        {
            CleanStatus.Ok => "OK",
            CleanStatus.Simulated => "Simulado",
            CleanStatus.Protected => "Protegido",
            CleanStatus.InUse => "En uso",
            CleanStatus.Skipped => "Omitido",
            CleanStatus.Error => "Error",
            _ => status.ToString(),
        };
    }

    private static string Describe(CleanResult result)
    {
        if (!string.IsNullOrWhiteSpace(result.Message))
        {
            return result.Message!;
        }

        var parts = new List<string>(3);
        if (result.DeletedCount > 0)
        {
            parts.Add($"{result.DeletedCount} borrados");
        }

        if (result.FailedCount > 0)
        {
            parts.Add($"{result.FailedCount} fallidos");
        }

        if (result.SkippedCount > 0)
        {
            parts.Add($"{result.SkippedCount} omitidos");
        }

        return parts.Count == 0 ? "Sin cambios" : string.Join(" · ", parts);
    }

    private void RefreshFreeSpace()
    {
        FreeSpaceGB = PlanRunner.MeasureFreeGb();
    }
}
