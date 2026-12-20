using System.Globalization;
using RongoBoost.App.Mvvm;
using RongoBoost.App.Services;
using RongoBoost.Core.Models;
using RongoBoost.Core.Recommendations;

namespace RongoBoost.App.ViewModels;

/// <summary>
/// Página de inicio: resume el equipo real (fabricante, modelo, tipo, GPU y
/// disco libre), el estado "Listo para jugar", el software de trabajo
/// detectado, el tamaño del catálogo y el estado de privilegios.
///
/// Es solo lectura: no analiza rutas, no pide elevación, no usa red y no
/// limpia nada. "Listo para jugar" evalúa la captura compartida de la sesión y
/// enlaza con Diagnóstico, Recomendaciones o Limpiar; "Ir a Limpiar" navega a
/// la página Limpiar, que hace su propio análisis; "Refrescar" vuelve a
/// consultar el entorno y renueva la captura compartida.
/// </summary>
public sealed class InicioViewModel : PageViewModel
{
    private const double BytesPerGb = 1024d * 1024d * 1024d;

    private readonly AppServices _services;
    private readonly Action<string> _navigateTo;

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
    private ReadinessState _readinessState = ReadinessState.NoData;
    private string _readinessStatusText = ReadinessReport.TextFor(ReadinessState.NoData);
    private string _readinessSummary = "Recopilando datos del equipo…";
    private string _readinessUpdatedText = string.Empty;
    private IReadOnlyList<ReadinessRow> _readinessRows = Array.Empty<ReadinessRow>();

    /// <summary>
    /// Crea la página de inicio. <paramref name="navigateTo"/> es la navegación
    /// del shell por título de página: la página no conoce la ventana ni sus
    /// controles y solo enlaza a páginas existentes.
    /// </summary>
    public InicioViewModel(AppServices services, Action<string> navigateTo)
        : base(
            "Inicio",
            "Tu equipo, de un vistazo",
            "Datos reales de este equipo y del catálogo. El análisis se ejecuta " +
            "sin privilegios; el borrado va en un proceso elevado que aplica un " +
            "plan ya aprobado.")
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(navigateTo);

        _services = services;
        _navigateTo = navigateTo;

        GoToCleanCommand = new RelayCommand(() => _navigateTo("Limpiar"));
        RefreshCommand = new AsyncRelayCommand(
            () => ReloadAsync(refreshCapture: true),
            () => !IsLoading);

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

    // -----------------------------------------------------------------
    // Listo para jugar
    // -----------------------------------------------------------------

    /// <summary>Estado global: Correcto, Revisar o Sin datos.</summary>
    public ReadinessState ReadinessState
    {
        get => _readinessState;
        private set => SetProperty(ref _readinessState, value);
    }

    /// <summary>Etiqueta visible del estado global.</summary>
    public string ReadinessStatusText
    {
        get => _readinessStatusText;
        private set => SetProperty(ref _readinessStatusText, value);
    }

    /// <summary>Resumen en una línea, sin puntuación ni promesas de rendimiento.</summary>
    public string ReadinessSummary
    {
        get => _readinessSummary;
        private set => SetProperty(ref _readinessSummary, value);
    }

    /// <summary>Nota de origen y límites de la evaluación.</summary>
    public string ReadinessUpdatedText
    {
        get => _readinessUpdatedText;
        private set => SetProperty(ref _readinessUpdatedText, value);
    }

    /// <summary>Evidencias revisadas, cada una con su acción a una página existente.</summary>
    public IReadOnlyList<ReadinessRow> ReadinessRows
    {
        get => _readinessRows;
        private set => SetProperty(ref _readinessRows, value);
    }

    /// <summary>Navega a la página Limpiar a través del shell.</summary>
    public RelayCommand GoToCleanCommand { get; }

    /// <summary>Vuelve a consultar equipo, GPU, disco y software de trabajo.</summary>
    public AsyncRelayCommand RefreshCommand { get; }

    // -----------------------------------------------------------------
    // Ciclo de vida
    // -----------------------------------------------------------------

    /// <summary>
    /// Carga los datos reales al entrar en la página. Reutiliza la captura
    /// compartida de la sesión si Diagnóstico o Recomendaciones ya la pidieron.
    /// </summary>
    public Task LoadAsync() => ReloadAsync(refreshCapture: false);

    /// <summary>Tecla F5: vuelve a consultar el entorno y renueva la captura.</summary>
    public override Task RefreshAsync() => ReloadAsync(refreshCapture: true);

    private async Task ReloadAsync(bool refreshCapture)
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

        try
        {
            // La captura compartida es de solo lectura: evita repetir pnputil y
            // dotnet en Diagnóstico y Recomendaciones durante la misma sesión.
            var capture = _services.Capture;
            var report = await Task.Run(() =>
                {
                    var facts = capture.GetFacts(refreshCapture);
                    var snapshot = capture.GetDiagnostics(refresh: false);
                    return ReadinessEvaluator.Evaluate(facts, snapshot);
                })
                .ConfigureAwait(true);

            ApplyReadiness(report);
        }
        catch (Exception ex)
        {
            // Sin captura no se asume que el equipo esté listo: Sin datos.
            ApplyReadiness(ReadinessEvaluator.Evaluate(null, null));
            AppendError("No se pudo evaluar si el equipo está listo para jugar: " + ex.Message);
        }
        finally
        {
            IsLoading = false;
        }
    }

    private void ApplyReadiness(ReadinessReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        ReadinessState = report.Status;
        ReadinessStatusText = report.StatusText;
        ReadinessSummary = report.Summary;
        ReadinessRows = report.Checks
            .Select(check => new ReadinessRow(check, _navigateTo))
            .ToArray();
        ReadinessUpdatedText =
            "Datos locales de la captura compartida de esta sesión · sin red, sin UAC y sin cambios.";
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

/// <summary>
/// Fila de evidencia de "Listo para jugar": estado, dato medido y acción a una
/// página existente. El comando solo navega dentro del shell; no ejecuta nada.
/// </summary>
public sealed class ReadinessRow
{
    /// <summary>Proyecta una comprobación de Core en una fila mostrable.</summary>
    public ReadinessRow(ReadinessCheck check, Action<string> navigateTo)
    {
        ArgumentNullException.ThrowIfNull(check);
        ArgumentNullException.ThrowIfNull(navigateTo);

        Title = check.Title;
        ReadinessState = check.Status;
        StatusText = ReadinessReport.TextFor(check.Status);
        Evidence = check.Evidence;
        ActionPage = check.ActionPage;
        HasAction = !string.IsNullOrWhiteSpace(check.ActionPage);
        ActionText = HasAction ? "Ver en " + check.ActionPage : string.Empty;
        ActionCommand = new RelayCommand(
            () =>
            {
                if (!string.IsNullOrWhiteSpace(check.ActionPage))
                {
                    navigateTo(check.ActionPage);
                }
            },
            () => HasAction);
    }

    /// <summary>Título del punto revisado.</summary>
    public string Title { get; }

    /// <summary>Estado del punto: Correcto, Revisar o Sin datos.</summary>
    public ReadinessState ReadinessState { get; }

    /// <summary>Etiqueta visible del estado del punto.</summary>
    public string StatusText { get; }

    /// <summary>Dato medido que respalda el estado.</summary>
    public string Evidence { get; }

    /// <summary>Título de la página existente donde ampliar la información.</summary>
    public string? ActionPage { get; }

    /// <summary>True si hay una página enlazada.</summary>
    public bool HasAction { get; }

    /// <summary>Texto del botón de navegación.</summary>
    public string ActionText { get; }

    /// <summary>Navega a la página indicada sin ejecutar cambios.</summary>
    public RelayCommand ActionCommand { get; }
}
