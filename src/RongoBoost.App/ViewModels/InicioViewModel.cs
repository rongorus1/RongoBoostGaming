using System.Globalization;
using RongoBoost.App.Mvvm;
using RongoBoost.App.Services;
using RongoBoost.Core.Models;

namespace RongoBoost.App.ViewModels;

/// <summary>
/// Página de inicio: resume el equipo real (fabricante, modelo, tipo, GPU y
/// disco libre), el software de trabajo detectado, el tamaño del catálogo y el
/// estado de privilegios.
///
/// Es solo lectura: no analiza rutas, no pide elevación y no limpia nada. El
/// botón "Ir a Limpiar" navega a la página Limpiar, que hace su propio
/// análisis; "Actualizar" vuelve a consultar el entorno.
/// </summary>
public sealed class InicioViewModel : PageViewModel
{
    private const double BytesPerGb = 1024d * 1024d * 1024d;

    private readonly AppServices _services;
    private readonly Action _navigateToClean;

    private bool _isLoading;
    private string? _errorText;
    private string _deviceNameText = "Detectando equipo…";
    private string _deviceTypeText = "Consultando tipo…";
    private string _gpuText = "Consultando GPU…";
    private double _freeSpaceGB;
    private string _freeSpaceText = "Midiendo disco…";
    private string _workSoftwareText = "Buscando software de trabajo…";
    private string _privilegeText = string.Empty;
    private string _privilegeNotice = string.Empty;
    private string _lastUpdatedText = string.Empty;

    /// <summary>
    /// Crea la página de inicio. <paramref name="navigateToClean"/> es la
    /// navegación del shell: la página no conoce la ventana ni sus controles.
    /// </summary>
    public InicioViewModel(AppServices services, Action navigateToClean)
        : base(
            "Inicio",
            "Tu equipo, de un vistazo",
            "Datos reales de este equipo y del catálogo. El análisis se ejecuta " +
            "sin privilegios; el borrado va en un proceso elevado que aplica un " +
            "plan ya aprobado.")
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(navigateToClean);

        _services = services;
        _navigateToClean = navigateToClean;

        GoToCleanCommand = new RelayCommand(() => _navigateToClean());
        RefreshCommand = new AsyncRelayCommand(ReloadAsync, () => !IsLoading);

        RefreshPrivileges();

        var catalog = services.Catalog;
        var safe = catalog.ByRisk(RiskLevel.Safe).Count;
        var medium = catalog.ByRisk(RiskLevel.Medium).Count;
        var important = catalog.ByRisk(RiskLevel.Important).Count;
        var work = catalog.ByRisk(RiskLevel.Work).Count;

        CatalogTotalText = $"{catalog.All.Count} grupos";
        SafeCountText = $"{safe} Seguro";
        MediumCountText = $"{medium} Medio";
        ImportantCountText = $"{important} Importante";
        WorkCountText = $"{work} Trabajo";
        CatalogSummaryText =
            $"{catalog.All.Count} grupos: {safe} Seguro, {medium} Medio, " +
            $"{important} Importante y {work} Trabajo.";
    }

    // -----------------------------------------------------------------
    // Equipo
    // -----------------------------------------------------------------

    /// <summary>Fabricante y modelo del equipo.</summary>
    public string DeviceNameText
    {
        get => _deviceNameText;
        private set => SetProperty(ref _deviceNameText, value);
    }

    /// <summary>Tipo de chasis: portátil, sobremesa, tableta o equipo.</summary>
    public string DeviceTypeText
    {
        get => _deviceTypeText;
        private set => SetProperty(ref _deviceTypeText, value);
    }

    /// <summary>Adaptador gráfico principal.</summary>
    public string GpuText
    {
        get => _gpuText;
        private set => SetProperty(ref _gpuText, value);
    }

    /// <summary>Espacio libre del disco del sistema, en GB (0 si no hay dato).</summary>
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

    /// <summary>Texto del disco libre ("128,4 GB libres en C:").</summary>
    public string FreeSpaceText
    {
        get => _freeSpaceText;
        private set => SetProperty(ref _freeSpaceText, value);
    }

    /// <summary>Software de trabajo detectado, con nombres legibles.</summary>
    public string WorkSoftwareText
    {
        get => _workSoftwareText;
        private set => SetProperty(ref _workSoftwareText, value);
    }

    // -----------------------------------------------------------------
    // Catálogo
    // -----------------------------------------------------------------

    /// <summary>Número total de grupos del catálogo ("44 grupos").</summary>
    public string CatalogTotalText { get; }

    /// <summary>Grupos de riesgo Seguro ("13 Seguro").</summary>
    public string SafeCountText { get; }

    /// <summary>Grupos de riesgo Medio ("18 Medio").</summary>
    public string MediumCountText { get; }

    /// <summary>Grupos de riesgo Importante ("3 Importante").</summary>
    public string ImportantCountText { get; }

    /// <summary>Grupos de riesgo Trabajo ("10 Trabajo").</summary>
    public string WorkCountText { get; }

    /// <summary>Resumen completo del catálogo en una línea.</summary>
    public string CatalogSummaryText { get; }

    // -----------------------------------------------------------------
    // Privilegios y estado
    // -----------------------------------------------------------------

    /// <summary>Estado del proceso: "Administrador" o "Sin privilegios".</summary>
    public string PrivilegeText
    {
        get => _privilegeText;
        private set => SetProperty(ref _privilegeText, value);
    }

    /// <summary>Aviso de lo que ocurrirá al limpiar según los privilegios.</summary>
    public string PrivilegeNotice
    {
        get => _privilegeNotice;
        private set => SetProperty(ref _privilegeNotice, value);
    }

    /// <summary>True si la app ya corre elevada (la limpieza no pedirá UAC).</summary>
    public bool IsElevated => _services.IsElevated;

    /// <summary>Hora de la última consulta correcta del entorno.</summary>
    public string LastUpdatedText
    {
        get => _lastUpdatedText;
        private set => SetProperty(ref _lastUpdatedText, value);
    }

    /// <summary>True mientras se consulta el entorno.</summary>
    public bool IsLoading
    {
        get => _isLoading;
        private set => SetProperty(ref _isLoading, value);
    }

    /// <summary>Último error no bloqueante de la página.</summary>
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

    /// <summary>Navega a la página Limpiar a través del shell.</summary>
    public RelayCommand GoToCleanCommand { get; }

    /// <summary>Vuelve a consultar equipo, GPU, disco y software de trabajo.</summary>
    public AsyncRelayCommand RefreshCommand { get; }

    // -----------------------------------------------------------------
    // Ciclo de vida
    // -----------------------------------------------------------------

    /// <summary>
    /// Carga los datos reales al entrar en la página. Se repite en cada
    /// entrada: es una consulta corta y de solo lectura.
    /// </summary>
    public Task LoadAsync() => ReloadAsync();

    /// <summary>Tecla F5: vuelve a consultar el entorno.</summary>
    public override Task RefreshAsync() => ReloadAsync();

    private async Task ReloadAsync()
    {
        if (IsLoading)
        {
            return;
        }

        IsLoading = true;
        ErrorText = null;
        RefreshPrivileges();

        try
        {
            var probe = _services.EnvironmentProbe;
            var snapshot = await Task.Run(() => probe.Probe()).ConfigureAwait(true);

            ApplyDevice(snapshot.Device);
            LastUpdatedText = "Actualizado a las " +
                DateTime.Now.ToString("HH:mm:ss", CultureInfo.CurrentCulture);
        }
        catch (Exception ex)
        {
            // La sonda nunca debería lanzar; si lo hace, la página sigue.
            AppendError("No se pudo leer el equipo: " + ex.Message);
        }

        try
        {
            var detector = _services.SoftwareDetector;
            var detected = await Task.Run(() => detector.Detect()).ConfigureAwait(true);

            WorkSoftwareText = detected.Count == 0
                ? "Sin software de trabajo detectado"
                : string.Join(", ", detected.Select(LabelForSoftware));
        }
        catch (Exception ex)
        {
            // La detección es informativa: su fallo no bloquea la página.
            WorkSoftwareText = "Detección de software no disponible";
            AppendError("No se pudo detectar software de trabajo: " + ex.Message);
        }
        finally
        {
            IsLoading = false;
        }
    }

    private void ApplyDevice(DeviceInfo device)
    {
        DeviceNameText = DeviceDescription.FormatName(device);
        DeviceTypeText = DeviceDescription.FormatChassis(device);
        GpuText = DeviceDescription.FormatGpu(device);

        FreeSpaceGB = device.SystemDriveFreeBytes <= 0
            ? 0
            : Math.Round(device.SystemDriveFreeBytes / BytesPerGb, 1);

        FreeSpaceText = device.SystemDriveFreeBytes <= 0
            ? "espacio libre sin dato"
            : $"{FreeSpaceGB:0.#} GB libres" + FormatDrive(device.SystemDrive);
    }

    private void RefreshPrivileges()
    {
        var elevated = _services.IsElevated;

        PrivilegeText = elevated ? "Administrador" : "Sin privilegios";
        PrivilegeNotice = elevated
            ? "La limpieza real se aplicará en este mismo proceso, que ya está elevado."
            : "Al limpiar, Windows pedirá permisos de administrador (UAC). " +
              "Nada se borra hasta que apruebes el plan.";

        OnPropertyChanged(nameof(IsElevated));
    }

    private void AppendError(string message)
    {
        ErrorText = string.IsNullOrWhiteSpace(ErrorText)
            ? message
            : ErrorText + " " + message;
    }

    private static string FormatDrive(string? systemDrive)
    {
        if (string.IsNullOrWhiteSpace(systemDrive))
        {
            return string.Empty;
        }

        return " en " + systemDrive.TrimEnd('\\');
    }

    /// <summary>Nombre legible de los Ids de <c>WorkSoftwareDetector</c>.</summary>
    private static string LabelForSoftware(string id)
    {
        return id.ToLowerInvariant() switch
        {
            "vscode" => "VS Code",
            "visualstudio" => "Visual Studio",
            "jetbrains" => "JetBrains",
            "adobe" => "Adobe",
            "resolve" => "DaVinci Resolve",
            "capcut" => "CapCut",
            "python" => "Python",
            "node" => "Node.js",
            "ollama" => "Ollama",
            "docker" => "Docker",
            "dev" => "Cachés de desarrollo",
            "office" => "Microsoft Office",
            _ => id.Replace('_', ' '),
        };
    }
}
