using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Windows.Data;
using RongoBoost.App.Mvvm;
using RongoBoost.App.Services;
using RongoBoost.Core.Diagnostics;
using RongoBoost.Core.Health;
using RongoBoost.Core.Reporting;
using RongoBoost.Core.Services;
using RongoBoost.Core.WindowsUpdate;

namespace RongoBoost.App.ViewModels;

/// <summary>
/// Pagina de diagnostico: resume la GPU, el inventario de drivers y los
/// redistribuibles que suelen pedir los juegos.
///
/// Es solo lectura. No instala, no descarga y no escribe en el registro ni en
/// disco: el boton de descarga solo abre la pagina oficial en el navegador y la
/// decision queda en manos del usuario. La captura se hace en segundo plano
/// para no bloquear la interfaz.
/// </summary>
public sealed class DriversViewModel : PageViewModel
{
    /// <summary>
    /// Dias a partir de los cuales un driver se marca como antiguo: 1095, es
    /// decir, 3 anos. Comparte la constante con
    /// <see cref="DriverReviewPolicy.MaxDriverAgeDays"/> y el motor de
    /// recomendaciones: la fecha es una senal para revisar, nunca una prueba de
    /// que exista una version nueva.
    /// </summary>
    public const int StaleDriverDays = DriverReviewPolicy.MaxDriverAgeDays;

    private const string MissingValue = "—";
    private const string UnknownValue = "Desconocido";

    private readonly ISystemDiagnostics _diagnostics;
    private readonly AppServices? _services;
    private readonly SharedCaptureSession? _capture;
    private readonly WindowsUpdateAnalysisService _updateAnalysis;
    private readonly DiagnosticReportExporter _reportExporter;
    private readonly ObservableCollection<DriverRow> _drivers = new();
    private readonly ListCollectionView _driversView;

    private bool _isLoading;
    private string? _errorText;
    private string _filterText = string.Empty;
    private string _gpuText = "Sin analizar";
    private string _gpuDriverText = MissingValue;
    private string _driverCountText = "Sin analizar";
    private string _problemText = "Sin analizar";
    private string _problemDetailText = string.Empty;
    private bool _problemDevicesAvailable;
    private int _problemCount;
    private string _capturedAtText = string.Empty;
    private string _notesText = string.Empty;
    private string _reviewCountText = "Sin analizar";
    private bool _hasSnapshot;

    private bool _isAnalyzingUpdates;
    private bool _hasUpdateAnalysis;
    private string? _updateErrorText;
    private UpdateTrafficLight _updateLight = UpdateTrafficLight.Unknown;
    private string _updateBadgeText = "Sin analizar";
    private string _updateSummaryText =
        "Sin analizar. Pulsa «Analizar» para revisar Windows Update (solo lectura).";
    private string _updateLastInstalledText = "Sin datos";
    private string _updateErrorValueText = "Sin datos";
    private string _updateCauseText = "Sin datos";
    private string _updateNotesText = "Sin datos";
    private string _updateEvidenceText = string.Empty;
    private string _updateAnalyzedAtText = string.Empty;
    private WindowsUpdateAnalysisResult? _updateAnalysisResult;

    /// <summary>
    /// Crea la pagina. Si no se inyecta un servicio de diagnostico se usa el
    /// real del equipo (<see cref="SystemDiagnostics"/>), igual que el resto de
    /// la aplicacion.
    /// </summary>
    /// <param name="diagnostics">
    /// Fuente del diagnostico; las pruebas pueden sustituirla por datos fijos.
    /// </param>
    /// <param name="capture">
    /// Captura compartida de la sesion (diagnostico y hechos). Si no se aporta,
    /// se recupera la de <see cref="AppServices"/> cuando el diagnostico
    /// recibido es el de la sesion.
    /// </param>
    /// <param name="updateAnalysis">
    /// Analisis de solo lectura de Windows Update; inyectable para pruebas.
    /// </param>
    /// <param name="reportExporter">
    /// Exportador del informe diagnostico; inyectable para pruebas.
    /// </param>
    /// <param name="services">
    /// Servicios de la sesion; normalmente se resuelven a partir de la captura.
    /// </param>
    public DriversViewModel(
        ISystemDiagnostics? diagnostics = null,
        SharedCaptureSession? capture = null,
        WindowsUpdateAnalysisService? updateAnalysis = null,
        DiagnosticReportExporter? reportExporter = null,
        AppServices? services = null)
        : base(
            "Diagnóstico",
            "Drivers, actualizaciones de Windows y redistribuibles, sin tocar nada",
            "Inventario de solo lectura de los drivers instalados, estado de " +
            "Windows Update y redistribuibles que suelen pedir los juegos. Rongo " +
            "no instala ni descarga nada por su cuenta: analizar, ver el plan, " +
            "simularlo o exportar el informe no modifica el equipo; solo la " +
            "reparación confirmada paso a paso pide UAC.")
    {
        ISystemDiagnostics resolvedDiagnostics = diagnostics
            ?? (ISystemDiagnostics?)capture?.Diagnostics
            ?? new SystemDiagnostics();
        _diagnostics = resolvedDiagnostics;
        _services = services ?? AppServices.TryResolveForDiagnostics(resolvedDiagnostics);
        _capture = capture ?? _services?.Capture;
        _updateAnalysis = updateAnalysis ?? new WindowsUpdateAnalysisService();
        _reportExporter = reportExporter ?? new DiagnosticReportExporter();

        _driversView = (ListCollectionView)CollectionViewSource.GetDefaultView(_drivers);
        _driversView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(DriverRow.Class)));
        _driversView.SortDescriptions.Add(
            new SortDescription(nameof(DriverRow.Class), ListSortDirection.Ascending));
        _driversView.SortDescriptions.Add(
            new SortDescription(nameof(DriverRow.Name), ListSortDirection.Ascending));
        _driversView.Filter = MatchesFilter;

        AnalyzeCommand = new AsyncRelayCommand(() => ReloadAsync(refresh: true), () => !IsLoading);
        OpenCatalogCommand = new RelayCommand(() => OpenDownload(CatalogUrl));
        AnalyzeUpdatesCommand = new AsyncRelayCommand(AnalyzeWindowsUpdateAsync, () => !IsAnalyzingUpdates);
        OpenRepairPlanCommand = new AsyncRelayCommand(
            OpenRepairPlanAsync,
            () => _updateAnalysisResult is not null && !IsAnalyzingUpdates);
        ExportReportCommand = new RelayCommand(OpenReport, () => HasSnapshot);
        Runtimes = new ObservableCollection<RuntimeRow>();
    }

    // -----------------------------------------------------------------
    // Resumen
    // -----------------------------------------------------------------

    /// <summary>Nombre del adaptador grafico principal, o "No disponible".</summary>
    public string GpuText
    {
        get => _gpuText;
        private set => SetProperty(ref _gpuText, value);
    }

    /// <summary>Version y fecha del driver de la GPU, con "—" cuando faltan.</summary>
    public string GpuDriverText
    {
        get => _gpuDriverText;
        private set => SetProperty(ref _gpuDriverText, value);
    }

    /// <summary>Numero de drivers inventariados, sin contar dispositivos con problema.</summary>
    public string DriverCountText
    {
        get => _driverCountText;
        private set => SetProperty(ref _driverCountText, value);
    }

    /// <summary>Estado de los dispositivos con problema.</summary>
    public string ProblemText
    {
        get => _problemText;
        private set => SetProperty(ref _problemText, value);
    }

    /// <summary>Explicacion corta del estado de los dispositivos con problema.</summary>
    public string ProblemDetailText
    {
        get => _problemDetailText;
        private set => SetProperty(ref _problemDetailText, value);
    }

    /// <summary>True si Windows no pudo enumerar los dispositivos con problema.</summary>
    public bool ProblemsUnavailable
    {
        get => !_problemDevicesAvailable && _hasSnapshot;
    }

    /// <summary>True si hay al menos un dispositivo con problema detectado.</summary>
    public bool HasProblemDevices => _problemCount > 0;

    /// <summary>Etiqueta corta del estado de los dispositivos con problema.</summary>
    public string ProblemBadgeText
    {
        get
        {
            if (!_hasSnapshot)
            {
                return "Sin analizar";
            }

            if (!_problemDevicesAvailable)
            {
                return "No disponible";
            }

            return _problemCount > 0 ? "Revisar" : "Al día";
        }
    }

    /// <summary>Instante de la captura, en formato local.</summary>
    public string CapturedAtText
    {
        get => _capturedAtText;
        private set => SetProperty(ref _capturedAtText, value);
    }

    /// <summary>Motivos de degradacion que devolvio el diagnostico, si los hay.</summary>
    public string NotesText
    {
        get => _notesText;
        private set
        {
            if (SetProperty(ref _notesText, value))
            {
                OnPropertyChanged(nameof(HasNotes));
            }
        }
    }

    /// <summary>True si la captura dejo avisos que conviene mostrar.</summary>
    public bool HasNotes => !string.IsNullOrWhiteSpace(NotesText);

    // -----------------------------------------------------------------
    // Windows Update (solo lectura)
    // -----------------------------------------------------------------

    /// <summary>True mientras se analiza el historial de Windows Update.</summary>
    public bool IsAnalyzingUpdates
    {
        get => _isAnalyzingUpdates;
        private set
        {
            if (!SetProperty(ref _isAnalyzingUpdates, value))
            {
                return;
            }

            RelayCommand.RaiseCanExecuteChanged();
        }
    }

    /// <summary>True si ya se aplico al menos un analisis de Windows Update.</summary>
    public bool HasUpdateAnalysis => _hasUpdateAnalysis;

    /// <summary>Ultimo fallo no bloqueante del analisis de Windows Update.</summary>
    public string? UpdateErrorText
    {
        get => _updateErrorText;
        private set
        {
            if (SetProperty(ref _updateErrorText, value))
            {
                OnPropertyChanged(nameof(HasUpdateError));
            }
        }
    }

    /// <summary>True si el analisis de Windows Update dejo un error que mostrar.</summary>
    public bool HasUpdateError => !string.IsNullOrWhiteSpace(UpdateErrorText);

    /// <summary>Semaforo del diagnostico de Windows Update.</summary>
    public UpdateTrafficLight UpdateLight
    {
        get => _updateLight;
        private set => SetProperty(ref _updateLight, value);
    }

    /// <summary>Etiqueta corta del semaforo de Windows Update.</summary>
    public string UpdateBadgeText
    {
        get => _updateBadgeText;
        private set => SetProperty(ref _updateBadgeText, value);
    }

    /// <summary>Resumen legible del diagnostico de Windows Update.</summary>
    public string UpdateSummaryText
    {
        get => _updateSummaryText;
        private set => SetProperty(ref _updateSummaryText, value);
    }

    /// <summary>Ultima actualizacion instalada correctamente, con su fecha.</summary>
    public string UpdateLastInstalledText
    {
        get => _updateLastInstalledText;
        private set => SetProperty(ref _updateLastInstalledText, value);
    }

    /// <summary>Codigo de error repetido, "Ninguno" o "Sin datos".</summary>
    public string UpdateErrorValueText
    {
        get => _updateErrorValueText;
        private set => SetProperty(ref _updateErrorValueText, value);
    }

    /// <summary>Causa probable del fallo de Windows Update.</summary>
    public string UpdateCauseText
    {
        get => _updateCauseText;
        private set => SetProperty(ref _updateCauseText, value);
    }

    /// <summary>Notas de degradacion parcial o limites del diagnostico.</summary>
    public string UpdateNotesText
    {
        get => _updateNotesText;
        private set
        {
            if (SetProperty(ref _updateNotesText, value))
            {
                OnPropertyChanged(nameof(HasUpdateNotes));
            }
        }
    }

    /// <summary>True si hay notas del diagnostico de Windows Update.</summary>
    public bool HasUpdateNotes => !string.IsNullOrWhiteSpace(UpdateNotesText);

    /// <summary>Evidencias locales que respaldan la causa, una por linea.</summary>
    public string UpdateEvidenceText
    {
        get => _updateEvidenceText;
        private set
        {
            if (SetProperty(ref _updateEvidenceText, value))
            {
                OnPropertyChanged(nameof(HasUpdateEvidence));
            }
        }
    }

    /// <summary>True si hay evidencias locales que mostrar.</summary>
    public bool HasUpdateEvidence => !string.IsNullOrWhiteSpace(UpdateEvidenceText);

    /// <summary>Instante del ultimo analisis de Windows Update, en formato local.</summary>
    public string UpdateAnalyzedAtText
    {
        get => _updateAnalyzedAtText;
        private set => SetProperty(ref _updateAnalyzedAtText, value);
    }

    /// <summary>Analiza en segundo plano el historial de Windows Update (solo lectura).</summary>
    public AsyncRelayCommand AnalyzeUpdatesCommand { get; }

    /// <summary>Abre el plan de reparacion en una ventana aparte; no ejecuta nada.</summary>
    public AsyncRelayCommand OpenRepairPlanCommand { get; }

    /// <summary>Abre el informe diagnostico en una ventana aparte sin escribir archivos.</summary>
    public RelayCommand ExportReportCommand { get; }

    /// <summary>
    /// Muestra la ventana del plan de reparacion. La conecta la vista; sin ella
    /// no se abre nada y el comando informa del error.
    /// </summary>
    public Action<WindowsUpdatePlanViewModel>? ShowRepairPlan { get; set; }

    /// <summary>
    /// Muestra la ventana del informe diagnostico. La conecta la vista; sin
    /// ella no se abre nada y el comando informa del error.
    /// </summary>
    public Action<DiagnosticReportViewModel>? ShowReport { get; set; }

    // -----------------------------------------------------------------
    // Drivers
    // -----------------------------------------------------------------

    /// <summary>Vista agrupada por clase y ordenada por nombre.</summary>
    public ICollectionView DriversView => _driversView;

    /// <summary>Texto del filtro por nombre, clase, proveedor o version.</summary>
    public string FilterText
    {
        get => _filterText;
        set
        {
            if (!SetProperty(ref _filterText, value ?? string.Empty))
            {
                return;
            }

            _driversView.Refresh();
            OnPropertyChanged(nameof(IsFilterEmpty));
            OnPropertyChanged(nameof(ShowEmptyDrivers));
            OnPropertyChanged(nameof(EmptyDriversText));
            OnPropertyChanged(nameof(FilterSummaryText));
        }
    }

    /// <summary>True si la caja de filtro esta vacia (para el marcador de posicion).</summary>
    public bool IsFilterEmpty => FilterText.Trim().Length == 0;

    /// <summary>True si no hay filas que mostrar (inventario vacio o filtro sin coincidencias).</summary>
    public bool ShowEmptyDrivers => _hasSnapshot && _driversView.Count == 0;

    /// <summary>Texto del estado vacio de la lista de drivers.</summary>
    public string EmptyDriversText => _drivers.Count == 0
        ? "No se pudo leer el inventario de drivers. Revisa los avisos del resumen."
        : "Ningún driver coincide con el filtro.";

    /// <summary>Resumen de filas visibles frente al total, si hay filtro activo.</summary>
    public string FilterSummaryText
    {
        get
        {
            if (_drivers.Count == 0 || IsFilterEmpty)
            {
                return string.Empty;
            }

            return $"Mostrando {_driversView.Count} de {DriverCount(_drivers.Count)}.";
        }
    }

    // -----------------------------------------------------------------
    // Equipo y controladores a revisar
    // -----------------------------------------------------------------

    /// <summary>
    /// Una fila por componente (CPU y chipset, placa y GPU) con el dato local
    /// identificado y su fuente oficial de soporte.
    /// </summary>
    public ObservableCollection<HardwareRow> HardwareRows { get; } = new();

    /// <summary>
    /// Controladores que Windows ya senala (problema, driver generico o fecha
    /// antigua), en el orden de Core. No es una lista de versiones nuevas.
    /// </summary>
    public ObservableCollection<ReviewRow> ReviewRows { get; } = new();

    /// <summary>Resumen de los controladores a revisar, listo para el badge.</summary>
    public string ReviewCountText
    {
        get => _reviewCountText;
        private set => SetProperty(ref _reviewCountText, value);
    }

    /// <summary>True si hay al menos un controlador con senales de revision.</summary>
    public bool HasReviews => ReviewRows.Count > 0;

    /// <summary>True si ya hay captura y no aparecio ningun controlador a revisar.</summary>
    public bool ShowEmptyReviews => _hasSnapshot && !HasReviews;

    // -----------------------------------------------------------------
    // Redistribuibles
    // -----------------------------------------------------------------

    /// <summary>Una fila por redistribuible revisado, en el orden estable de Core.</summary>
    public ObservableCollection<RuntimeRow> Runtimes { get; }

    /// <summary>True si el diagnostico devolvio redistribuibles que listar.</summary>
    public bool HasRuntimes => Runtimes.Count > 0;

    // -----------------------------------------------------------------
    // Estado
    // -----------------------------------------------------------------

    /// <summary>True mientras se recoge la captura en segundo plano.</summary>
    public bool IsLoading
    {
        get => _isLoading;
        private set
        {
            if (SetProperty(ref _isLoading, value))
            {
                RelayCommand.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>True cuando ya se aplico al menos una captura.</summary>
    public bool HasSnapshot => _hasSnapshot;

    /// <summary>Ultimo fallo no bloqueante de la pagina.</summary>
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

    /// <summary>Vuelve a recoger la captura del equipo.</summary>
    public AsyncRelayCommand AnalyzeCommand { get; }

    /// <summary>
    /// Catalogo oficial de Microsoft Update, donde se buscan drivers a mano.
    /// No tiene API publica: solo se abre la web.
    /// </summary>
    public const string CatalogUrl = "https://www.catalog.update.microsoft.com/Home.aspx";

    /// <summary>Abre el catalogo de Windows Update en el navegador.</summary>
    public RelayCommand OpenCatalogCommand { get; }

    // -----------------------------------------------------------------
    // Ciclo de vida
    // -----------------------------------------------------------------

    /// <summary>
    /// Carga la captura al entrar en la pagina. Reutiliza la captura compartida
    /// de la sesion si Inicio o Recomendaciones ya la pidieron. El analisis de
    /// Windows Update se lanza en paralelo y no bloquea la carga del
    /// diagnostico de drivers.
    /// </summary>
    public Task LoadAsync()
    {
        _ = AnalyzeWindowsUpdateAsync();
        return ReloadAsync(refresh: false);
    }

    /// <summary>Tecla F5: repite el diagnostico completo.</summary>
    public override Task RefreshAsync()
    {
        _ = AnalyzeWindowsUpdateAsync();
        return ReloadAsync(refresh: true);
    }

    private async Task AnalyzeWindowsUpdateAsync()
    {
        if (IsAnalyzingUpdates)
        {
            return;
        }

        IsAnalyzingUpdates = true;
        UpdateErrorText = null;

        try
        {
            // La lectura de eventos, CBS y espacio en disco es lenta y de solo
            // lectura: se ejecuta en un hilo de fondo y no toca nada.
            var result = await Task.Run(_updateAnalysis.Analyze).ConfigureAwait(true);
            ApplyUpdateAnalysis(result);
        }
        catch (Exception ex)
        {
            // El contrato de Core degrada por fuente, pero la tarjeta nunca
            // debe tumbar la pagina por un fallo inesperado.
            UpdateErrorText = "No se pudo analizar Windows Update: " + ex.Message;
        }
        finally
        {
            IsAnalyzingUpdates = false;
            RelayCommand.RaiseCanExecuteChanged();
        }
    }

    private void ApplyUpdateAnalysis(WindowsUpdateAnalysisResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        var diagnosis = result.Diagnosis;
        _updateAnalysisResult = result;
        _hasUpdateAnalysis = true;

        UpdateLight = diagnosis.TrafficLight;
        UpdateBadgeText = diagnosis.TrafficLight switch
        {
            UpdateTrafficLight.Ok => "Al día",
            UpdateTrafficLight.Warning => "Fallo puntual",
            UpdateTrafficLight.Critical => "Fallo crónico",
            _ => "Sin datos",
        };
        UpdateSummaryText = string.IsNullOrWhiteSpace(diagnosis.Summary)
            ? "Sin datos: no se pudo leer el historial de Windows Update."
            : diagnosis.Summary;
        UpdateLastInstalledText = FormatLastInstalled(diagnosis);
        UpdateErrorValueText = diagnosis.RepeatedErrorText ??
            (diagnosis.Pattern == UpdateFailurePattern.NoFailures ? "Ninguno" : "Sin datos");
        UpdateCauseText = string.IsNullOrWhiteSpace(diagnosis.CauseDescription)
            ? "Sin datos"
            : diagnosis.CauseDescription;
        UpdateNotesText = diagnosis.Notes.Count == 0
            ? string.Empty
            : string.Join(" ", diagnosis.Notes);
        UpdateEvidenceText = diagnosis.Evidence.Count == 0
            ? string.Empty
            : string.Join(
                Environment.NewLine,
                diagnosis.Evidence.Select(item => "• " + item.Source + ": " + item.Text));
        UpdateAnalyzedAtText = result.AnalyzedAt
            .ToLocalTime()
            .ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture);

        OnPropertyChanged(nameof(HasUpdateAnalysis));
        RelayCommand.RaiseCanExecuteChanged();
    }

    private static string FormatLastInstalled(WindowsUpdateDiagnosisReport diagnosis)
    {
        if (string.IsNullOrWhiteSpace(diagnosis.LastInstalledUpdate))
        {
            return "Sin datos";
        }

        var title = diagnosis.LastInstalledUpdate.Trim();
        if (diagnosis.LastInstalledAtUtc is DateTimeOffset installed)
        {
            title += " · " + installed
                .ToLocalTime()
                .ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);
        }

        return title;
    }

    private Task OpenRepairPlanAsync()
    {
        var analysis = _updateAnalysisResult;
        if (analysis is null)
        {
            return Task.CompletedTask;
        }

        var show = ShowRepairPlan;
        if (show is null)
        {
            AppendError("No se pudo abrir la ventana del plan de reparación.");
            return Task.CompletedTask;
        }

        try
        {
            // La reevaluación entre pasos usa el servicio real de solo lectura;
            // el plan inicial se conserva como referencia para la escalera.
            var planViewModel = new WindowsUpdatePlanViewModel(
                analysis,
                diagnose: () => _updateAnalysis.Diagnose());
            show(planViewModel);
        }
        catch (Exception ex)
        {
            AppendError("No se pudo abrir el plan de reparación: " + ex.Message);
        }

        return Task.CompletedTask;
    }

    private void OpenReport()
    {
        if (!HasSnapshot)
        {
            return;
        }

        var show = ShowReport;
        if (show is null)
        {
            AppendError("No se pudo abrir la ventana del informe diagnóstico.");
            return;
        }

        try
        {
            var provider = new DiagnosticReportInputProvider(
                capture: _capture,
                fallbackDiagnostics: _diagnostics,
                history: _services?.History ?? new HistoryStore(),
                health: new HealthResultStore());
            var reportViewModel = new DiagnosticReportViewModel(provider.Build, _reportExporter);
            show(reportViewModel);
        }
        catch (Exception ex)
        {
            AppendError("No se pudo abrir el informe diagnóstico: " + ex.Message);
        }
    }

    private async Task ReloadAsync(bool refresh)
    {
        if (IsLoading)
        {
            return;
        }

        IsLoading = true;
        ErrorText = null;

        try
        {
            // Collect() es de solo lectura y lento (pnputil, dotnet, registro):
            // se ejecuta en un hilo de fondo y el resultado se aplica en la UI.
            // Con la captura compartida, un refresco explicito la renueva una
            // sola vez para las tres paginas.
            var snapshot = await Task.Run(() => CaptureSnapshot(refresh)).ConfigureAwait(true);
            ApplySnapshot(snapshot);
        }
        catch (Exception ex)
        {
            // El contrato no lanza, pero la interfaz nunca debe caerse por una
            // fuente inesperada.
            AppendError("No se pudo completar el diagnóstico: " + ex.Message);
        }
        finally
        {
            IsLoading = false;
        }
    }

    private DiagnosticsSnapshot CaptureSnapshot(bool refresh)
    {
        if (_diagnostics is SharedDiagnosticsCapture shared)
        {
            return shared.GetSnapshot(refresh);
        }

        return _diagnostics.Collect();
    }

    private void ApplySnapshot(DiagnosticsSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        // El resumen usa el conteo completo que expone Core: el tope de 12
        // filas por clase puede dejar un dispositivo con problema fuera de la
        // lista mostrada, y aun asi debe contarse.
        var problemCount = snapshot.ProblemDeviceCount;
        var driverCount = snapshot.TotalDriverCount;

        _problemCount = problemCount;
        _problemDevicesAvailable = snapshot.ProblemDevicesAvailable;

        var gpu = snapshot.Drivers.FirstOrDefault(driver =>
            !driver.IsProblem &&
            driver.Class.Equals("Display", StringComparison.OrdinalIgnoreCase));

        // La GPU sale del hardware identificado (DXGI/SMBIOS) y solo cae al
        // driver Display cuando ese dato no se pudo leer.
        var gpuName = snapshot.Hardware.GpuName;
        GpuText = !string.IsNullOrWhiteSpace(gpuName) &&
                  !gpuName.Trim().Equals(UnknownValue, StringComparison.OrdinalIgnoreCase)
            ? gpuName.Trim()
            : gpu is null || string.IsNullOrWhiteSpace(gpu.Name)
                ? "No disponible"
                : gpu.Name.Trim();
        GpuDriverText = gpu is null ? MissingValue : FormatVersionAndDate(gpu);
        DriverCountText = driverCount == 1
            ? "1 driver inventariado"
            : driverCount + " drivers inventariados";

        ApplyProblemState(problemCount, snapshot.ProblemDevicesAvailable);

        CapturedAtText = snapshot.CapturedAt
            .ToLocalTime()
            .ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture);

        NotesText = snapshot.Notes.Count == 0
            ? string.Empty
            : "Avisos del diagnóstico: " + string.Join(" ", snapshot.Notes);

        _drivers.Clear();
        foreach (var driver in snapshot.Drivers)
        {
            _drivers.Add(new DriverRow(driver, snapshot.CapturedAt));
        }

        HardwareRows.Clear();
        foreach (var advice in snapshot.Advice)
        {
            HardwareRows.Add(new HardwareRow(advice, OpenDownload));
        }

        ReviewRows.Clear();
        foreach (var review in snapshot.Reviews)
        {
            ReviewRows.Add(new ReviewRow(review, OpenDownload));
        }

        ReviewCountText = ReviewRows.Count switch
        {
            0 => "Sin señales de revisión",
            1 => "1 controlador a revisar",
            var count => count + " controladores a revisar",
        };

        Runtimes.Clear();
        foreach (var runtime in snapshot.Runtimes)
        {
            Runtimes.Add(new RuntimeRow(runtime, OpenDownload));
        }

        _hasSnapshot = true;
        OnPropertyChanged(nameof(HasSnapshot));
        RelayCommand.RaiseCanExecuteChanged();
        OnPropertyChanged(nameof(ProblemsUnavailable));
        OnPropertyChanged(nameof(HasProblemDevices));
        OnPropertyChanged(nameof(ProblemBadgeText));
        OnPropertyChanged(nameof(HasRuntimes));
        OnPropertyChanged(nameof(HasReviews));
        OnPropertyChanged(nameof(ShowEmptyReviews));
        OnPropertyChanged(nameof(ShowEmptyDrivers));
        OnPropertyChanged(nameof(EmptyDriversText));
        OnPropertyChanged(nameof(FilterSummaryText));
    }

    private void ApplyProblemState(int problemCount, bool available)
    {
        if (!available)
        {
            ProblemText = "No disponible";
            ProblemDetailText =
                "pnputil no pudo enumerar los dispositivos con problema; " +
                "no se asume que todos estén bien.";
            return;
        }

        if (problemCount == 0)
        {
            ProblemText = "Sin dispositivos con problema";
            ProblemDetailText = "Windows no informó de ningún dispositivo con problema.";
            return;
        }

        ProblemText = problemCount == 1
            ? "1 dispositivo con problema"
            : problemCount + " dispositivos con problema";
        ProblemDetailText = "Aparecen marcados en su clase, más abajo.";
    }

    private bool MatchesFilter(object item)
    {
        if (item is not DriverRow row)
        {
            return false;
        }

        var filter = FilterText.Trim();
        if (filter.Length == 0)
        {
            return true;
        }

        return row.Name.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
               row.Class.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
               row.Provider.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
               row.VersionText.Contains(filter, StringComparison.OrdinalIgnoreCase);
    }

    private void OpenDownload(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return;
        }

        try
        {
            // UseShellExecute deja que Windows elija el navegador del usuario.
            // La aplicacion no descarga ni ejecuta el instalador.
            Process.Start(new ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true,
            });
        }
        catch (Exception ex)
        {
            AppendError("No se pudo abrir el navegador: " + ex.Message);
        }
    }

    private void AppendError(string message)
    {
        ErrorText = string.IsNullOrWhiteSpace(ErrorText)
            ? message
            : ErrorText + " " + message;
    }

    private static string FormatVersionAndDate(DriverInfo driver)
    {
        var version = string.IsNullOrWhiteSpace(driver.Version)
            ? MissingValue
            : driver.Version.Trim();
        var date = driver.Date?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) ?? MissingValue;

        if (version == MissingValue && date == MissingValue)
        {
            return MissingValue;
        }

        return version + " · " + date;
    }

    private static string DriverCount(int count) => count == 1 ? "1 driver" : count + " drivers";
}

/// <summary>
/// Fila del inventario de drivers. Copia los datos de <see cref="DriverInfo"/> y
/// calcula si la fecha supera <see cref="DriversViewModel.StaleDriverDays"/>
/// dias, para que la vista pueda marcarla sin logica propia.
/// </summary>
public sealed class DriverRow
{
    private const string MissingValue = "—";

    /// <summary>Proyecta un <see cref="DriverInfo"/> en una fila mostrable.</summary>
    /// <param name="info">Datos originales del diagnostico.</param>
    /// <param name="capturedAt">Instante de la captura, referencia de antiguedad.</param>
    public DriverRow(DriverInfo info, DateTimeOffset capturedAt)
    {
        ArgumentNullException.ThrowIfNull(info);

        Class = string.IsNullOrWhiteSpace(info.Class) ? "Sin clase" : info.Class.Trim();
        Name = string.IsNullOrWhiteSpace(info.Name) ? MissingValue : info.Name.Trim();
        Provider = string.IsNullOrWhiteSpace(info.Provider) ? MissingValue : info.Provider.Trim();
        VersionText = string.IsNullOrWhiteSpace(info.Version) ? MissingValue : info.Version.Trim();
        Date = info.Date;
        IsProblem = info.IsProblem;
        ProblemCode = info.ProblemCode;
        // La fecha de un driver inbox de Microsoft (p. ej. 2006) es metadata
        // del INF, no la edad real del paquete: no se marca como "Antiguo".
        IsOld = info.Date is DateTimeOffset date &&
                (capturedAt - date).TotalDays > DriversViewModel.StaleDriverDays &&
                !string.IsNullOrWhiteSpace(info.Provider) &&
                !info.Provider.Contains("Microsoft", StringComparison.OrdinalIgnoreCase);
        Importance = info.Importance;
        UpdateLabel = string.IsNullOrWhiteSpace(info.UpdateLabel) ? "Actualizar" : info.UpdateLabel;
        UpdateUrl = info.UpdateUrl;
        IsTruncated = info.IsTruncated;
        HiddenCount = info.HiddenCount;
        OpenUpdateCommand = new RelayCommand(OpenUpdate);
    }

    /// <summary>Clase del driver o del dispositivo; agrupa la lista.</summary>
    public string Class { get; }

    /// <summary>Nombre legible del driver o del dispositivo.</summary>
    public string Name { get; }

    /// <summary>Proveedor declarado, o "—" si no se leyo.</summary>
    public string Provider { get; }

    /// <summary>Version declarada, o "—" si no se leyo.</summary>
    public string VersionText { get; }

    /// <summary>Fecha del driver; null si no se pudo interpretar.</summary>
    public DateTimeOffset? Date { get; }

    /// <summary>True si la fila describe un dispositivo con problema.</summary>
    public bool IsProblem { get; }

    /// <summary>Codigo de problema de Windows, si existe.</summary>
    public int? ProblemCode { get; }

    /// <summary>True si la fecha del driver supera los 1095 dias (3 anos).</summary>
    public bool IsOld { get; }

    /// <summary>Importancia del dispositivo, decidida por clase.</summary>
    public DriverImportance Importance { get; }

    /// <summary>Etiqueta corta de la importancia para la fila.</summary>
    public string ImportanceText => Importance switch
    {
        DriverImportance.Critical => "Crítico",
        DriverImportance.High => "Importante",
        DriverImportance.Medium => "Medio",
        _ => "Bajo",
    };

    /// <summary>Texto del boton de actualizacion ("Web del fabricante" o "Windows Update").</summary>
    public string UpdateLabel { get; }

    /// <summary>Destino de la actualizacion: pagina oficial o ms-settings de Windows Update.</summary>
    public string UpdateUrl { get; }

    /// <summary>True si hay un destino de actualizacion que ofrecer.</summary>
    public bool HasUpdate => !string.IsNullOrWhiteSpace(UpdateUrl);

    /// <summary>True si la clase de esta fila se recorto por el tope.</summary>
    public bool IsTruncated { get; }

    /// <summary>Filas de la misma clase que no se muestran.</summary>
    public int HiddenCount { get; }

    /// <summary>Aviso de recorte, vacio si la clase no se recorto.</summary>
    public string HiddenText => IsTruncated && HiddenCount > 0
        ? $"+{HiddenCount} más en esta clase"
        : string.Empty;

    /// <summary>Abre la pagina oficial del fabricante o Windows Update. No descarga nada.</summary>
    public RelayCommand OpenUpdateCommand { get; }

    private void OpenUpdate()
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(UpdateUrl))
            {
                Process.Start(new ProcessStartInfo(UpdateUrl) { UseShellExecute = true });
            }
        }
        catch (Exception)
        {
            // Sin navegador o sin permisos: la fila sigue siendo informativa.
        }
    }

    /// <summary>Fecha en formato local, o "—".</summary>
    public string DateText =>
        Date?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) ?? MissingValue;

    /// <summary>Proveedor con etiqueta ("Fabricante: ...").</summary>
    public string ProviderText => "Fabricante: " + Provider;

    /// <summary>Etiqueta del aviso de problema, con su codigo si se conoce.</summary>
    public string ProblemLabel => ProblemCode is int code ? "Problema " + code : "Problema";
}

/// <summary>
/// Fila de un redistribuible. El estado y la version salen tal cual del
/// diagnostico; el comando solo abre el enlace oficial, nunca descarga.
/// </summary>
public sealed class RuntimeRow
{
    private const string MissingValue = "—";

    /// <summary>Proyecta un <see cref="RuntimeInfo"/> en una fila mostrable.</summary>
    /// <param name="info">Datos originales del diagnostico.</param>
    /// <param name="openUrl">Accion que abre el enlace en el navegador.</param>
    public RuntimeRow(RuntimeInfo info, Action<string> openUrl)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(openUrl);

        Name = string.IsNullOrWhiteSpace(info.Name)
            ? "Redistribuible sin nombre"
            : info.Name.Trim();
        IsInstalled = info.Detected;
        StatusText = info.Detected ? "Instalado" : "Faltante";
        VersionText = string.IsNullOrWhiteSpace(info.Version) ? MissingValue : info.Version.Trim();
        WhyText = info.Why;
        IsOutdated = info.IsOutdated;
        DownloadCommand = new RelayCommand(
            () => openUrl(info.DownloadUrl),
            () => !string.IsNullOrWhiteSpace(info.DownloadUrl));
    }

    /// <summary>Nombre para mostrar.</summary>
    public string Name { get; }

    /// <summary>True si el redistribuible esta presente en el equipo.</summary>
    public bool IsInstalled { get; }

    /// <summary>Estado en una palabra: "Instalado" o "Faltante".</summary>
    public string StatusText { get; }

    /// <summary>Version detectada, o "—" si Windows no la declara.</summary>
    public string VersionText { get; }

    /// <summary>Motivo en lenguaje llano y que se ha visto.</summary>
    public string WhyText { get; }

    /// <summary>True si VC++ esta instalado pero es anterior a 14.30.</summary>
    public bool IsOutdated { get; }

    /// <summary>Abre el enlace oficial de descarga en el navegador.</summary>
    public RelayCommand DownloadCommand { get; }
}

/// <summary>
/// Fila de "Equipo y fuentes oficiales": el componente identificado, que
/// cubre la revision y el enlace oficial de soporte. Copia los datos de
/// <see cref="HardwareAdvice"/>; el comando solo abre la web, nunca descarga.
/// </summary>
public sealed class HardwareRow
{
    private const string MissingValue = "—";

    /// <summary>Proyecta un <see cref="HardwareAdvice"/> en una fila mostrable.</summary>
    /// <param name="advice">Consejo original de Core.</param>
    /// <param name="openSource">Accion que abre el enlace en el navegador.</param>
    public HardwareRow(HardwareAdvice advice, Action<string> openSource)
    {
        ArgumentNullException.ThrowIfNull(advice);
        ArgumentNullException.ThrowIfNull(openSource);

        Component = string.IsNullOrWhiteSpace(advice.Component)
            ? "Componente"
            : advice.Component.Trim();
        Value = string.IsNullOrWhiteSpace(advice.Value)
            ? "No identificado"
            : advice.Value.Trim();
        Detail = advice.Detail?.Trim() ?? string.Empty;
        SourceLabel = string.IsNullOrWhiteSpace(advice.SourceLabel)
            ? "Web oficial"
            : advice.SourceLabel.Trim();
        SourceUrl = advice.SourceUrl;
        OpenSourceCommand = new RelayCommand(
            () => openSource(SourceUrl),
            () => HasSource);
    }

    /// <summary>Componente ("CPU y chipset", "Placa", "GPU").</summary>
    public string Component { get; }

    /// <summary>Dato identificado, o "No identificado".</summary>
    public string Value { get; }

    /// <summary>Que cubre la revision, con las cifras disponibles.</summary>
    public string Detail { get; }

    /// <summary>Etiqueta del boton de fuente ("Web del fabricante" o similar).</summary>
    public string SourceLabel { get; }

    /// <summary>Enlace oficial tal cual lo entrega Core.</summary>
    public string SourceUrl { get; }

    /// <summary>True si hay un enlace que abrir.</summary>
    public bool HasSource => !string.IsNullOrWhiteSpace(SourceUrl);

    /// <summary>Abre la web oficial en el navegador. No descarga ni instala nada.</summary>
    public RelayCommand OpenSourceCommand { get; }
}

/// <summary>
/// Fila de "Controladores a revisar": nombre, clase, proveedor, version/fecha,
/// motivo concreto y severidad. Copia los datos de <see cref="DriverReview"/> y
/// reutiliza el enlace oficial de la fila del inventario.
/// </summary>
public sealed class ReviewRow
{
    private const string MissingValue = "—";

    /// <summary>Proyecta un <see cref="DriverReview"/> en una fila mostrable.</summary>
    /// <param name="review">Revision original de Core.</param>
    /// <param name="openSource">Accion que abre el enlace en el navegador.</param>
    public ReviewRow(DriverReview review, Action<string> openSource)
    {
        ArgumentNullException.ThrowIfNull(review);
        ArgumentNullException.ThrowIfNull(openSource);

        var driver = review.Driver;

        Name = string.IsNullOrWhiteSpace(driver.Name) ? MissingValue : driver.Name.Trim();
        Class = string.IsNullOrWhiteSpace(driver.Class) ? "Sin clase" : driver.Class.Trim();
        ProviderText = string.IsNullOrWhiteSpace(driver.Provider) ? MissingValue : driver.Provider.Trim();
        VersionDateText = FormatVersionAndDate(driver);
        Reason = review.Reason?.Trim() ?? string.Empty;
        Severity = review.Severity;
        SourceLabel = string.IsNullOrWhiteSpace(driver.UpdateLabel) ? "Actualizar" : driver.UpdateLabel.Trim();
        SourceUrl = driver.UpdateUrl;
        OpenSourceCommand = new RelayCommand(
            () => openSource(SourceUrl),
            () => HasSource);
    }

    /// <summary>Nombre del dispositivo.</summary>
    public string Name { get; }

    /// <summary>Clase del dispositivo ("Display", "Net", "MEDIA"...).</summary>
    public string Class { get; }

    /// <summary>Proveedor declarado, o "—" si no se leyo.</summary>
    public string ProviderText { get; }

    /// <summary>Version y fecha en formato "{version} · dd/MM/yyyy", o "—".</summary>
    public string VersionDateText { get; }

    /// <summary>Motivos de la revision, ya combinados por Core.</summary>
    public string Reason { get; }

    /// <summary>Severidad maxima de las senales encontradas.</summary>
    public DriverReviewSeverity Severity { get; }

    /// <summary>Etiqueta corta de la severidad para el badge.</summary>
    public string SeverityText => Severity switch
    {
        DriverReviewSeverity.Critical => "Crítico",
        DriverReviewSeverity.High => "Importante",
        DriverReviewSeverity.Medium => "Medio",
        _ => "Medio",
    };

    /// <summary>Etiqueta del boton de fuente ("Web del fabricante" o "Buscar en Windows Update").</summary>
    public string SourceLabel { get; }

    /// <summary>Enlace oficial tal cual lo entrega Core.</summary>
    public string SourceUrl { get; }

    /// <summary>True si hay un enlace que abrir.</summary>
    public bool HasSource => !string.IsNullOrWhiteSpace(SourceUrl);

    /// <summary>Abre la web oficial o Windows Update. No descarga ni instala nada.</summary>
    public RelayCommand OpenSourceCommand { get; }

    private static string FormatVersionAndDate(DriverInfo driver)
    {
        var version = string.IsNullOrWhiteSpace(driver.Version)
            ? MissingValue
            : driver.Version.Trim();
        var date = driver.Date?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) ?? MissingValue;

        if (version == MissingValue && date == MissingValue)
        {
            return MissingValue;
        }

        return version + " · " + date;
    }
}
