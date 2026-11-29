using System.Collections.ObjectModel;
using System.IO;
using RongoBoost.App.Mvvm;
using RongoBoost.App.Services;
using RongoBoost.Core.Models;
using RongoBoost.Core.Services;

namespace RongoBoost.App.ViewModels;

/// <summary>
/// Página Avanzado: limpieza profunda opt-in de Windows.old y del almacén de
/// componentes de Windows (DISM), siempre con confirmación explícita.
///
/// Reparto de responsabilidades:
/// - Los dos únicos grupos que esta página puede pedir son
///   <c>windows_old</c> y <c>dism</c>; ambos son Importante en el catálogo.
///   Nunca se ofrece un grupo de Trabajo y el plan se valida con
///   <see cref="PlanValidator"/> antes de ejecutarse.
/// - El plan viaja con <see cref="CleanPlan.AllowProtected"/> activo y la fase
///   profunda se pide con <see cref="DeepCleanOptions"/> (DISM, takeown de
///   Windows.old y 30 minutos de límite).
/// - La ejecución, la elevación por UAC, la espera del informe y el registro
///   viven en <see cref="PlanRunner"/>; aquí solo se compone el plan y se
///   muestra el desenlace.
/// - La simulación es el modo por defecto: mide sin tocar el disco.
///
/// El shell inyecta los servicios con
/// <c>new AvanzadoViewModel(services)</c>: la página comparte el catálogo, el
/// lanzador y el historial del resto de la app, sin crear instancias propias.
/// </summary>
public sealed class AvanzadoViewModel : PageViewModel, IBusyPage
{
    private const string WindowsOldGroupId = "windows_old";
    private const string DismGroupId = "dism";
    private const string ConfirmationWord = "BORRAR";

    private static readonly TimeSpan DeepOperationTimeout = TimeSpan.FromMinutes(30);

    private readonly AppServices _services;
    private readonly PlanRunner _runner;
    private readonly ObservableCollection<ResultRowViewModel> _results = new();

    private bool _isWindowsOldSelected;
    private bool _isDismSelected;
    private bool _isTakeOwnershipSelected;
    private bool _isDryRun = true;
    private string _confirmationText = string.Empty;
    private bool _isBusy;
    private bool _isCleaning;
    private bool _isWaiting;
    private string _progressText = string.Empty;
    private string? _errorText;
    private bool _hasResult;
    private string _resultSummary = string.Empty;
    private bool _windowsOldExists;
    private string _windowsOldStatusText = "Comprobando Windows.old…";
    private double _freeSpaceGB;
    private bool _hasLoaded;

    /// <summary>
    /// Crea la página con los servicios del producto. El shell los inyecta
    /// para que catálogo, lanzador e historial sean los mismos que usa el
    /// resto de la app.
    /// </summary>
    public AvanzadoViewModel(AppServices services)
        : base(
            "Avanzado",
            "Limpieza profunda, solo si lo confirmas",
            "Windows.old y los componentes viejos de Windows no se tocan por " +
            "accidente. Elige la operación, revisa el aviso y confirma " +
            "explícitamente. Por defecto todo se simula.")
    {
        ArgumentNullException.ThrowIfNull(services);
        _services = services;
        _runner = new PlanRunner(services);

        RunCommand = new AsyncRelayCommand(RunAsync, () => CanRun);
        CancelWaitCommand = new RelayCommand(() => _runner.CancelWait(), () => IsWaiting);

        // Estado barato de entrada: espacio libre y presencia de Windows.old.
        FreeSpaceGB = PlanRunner.MeasureFreeGb();
        SetWindowsOldPresence(WindowsOldExistsOnDisk());
    }

    // -----------------------------------------------------------------
    // Estado general
    // -----------------------------------------------------------------

    /// <summary>True mientras hay una limpieza profunda en curso.</summary>
    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (!SetProperty(ref _isBusy, value))
            {
                return;
            }

            OnPropertyChanged(nameof(CanRun));
            OnPropertyChanged(nameof(CanSelectWindowsOld));
            OnPropertyChanged(nameof(CanSelectDism));
            OnPropertyChanged(nameof(CanSelectTakeOwnership));
        }
    }

    /// <summary>True solo mientras se aplica (o simula) el plan profundo.</summary>
    public bool IsCleaning
    {
        get => _isCleaning;
        private set
        {
            if (SetProperty(ref _isCleaning, value))
            {
                OnPropertyChanged(nameof(CanRun));
            }
        }
    }

    /// <summary>True mientras se espera el informe del proceso elevado.</summary>
    public bool IsWaiting
    {
        get => _isWaiting;
        private set => SetProperty(ref _isWaiting, value);
    }

    /// <summary>Texto de la fase actual: preparación, UAC, limpieza…</summary>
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

    /// <summary>True si hay un progreso que mostrar.</summary>
    public bool HasProgress => !string.IsNullOrWhiteSpace(ProgressText);

    /// <summary>Último error, en lenguaje para el usuario.</summary>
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

    /// <summary>True si el disco del sistema contiene una carpeta Windows.old.</summary>
    public bool WindowsOldExists
    {
        get => _windowsOldExists;
        private set
        {
            if (!SetProperty(ref _windowsOldExists, value))
            {
                return;
            }

            OnPropertyChanged(nameof(CanSelectWindowsOld));
            OnPropertyChanged(nameof(CanSelectTakeOwnership));
            OnPropertyChanged(nameof(CanRun));
        }
    }

    /// <summary>Explicación del estado de Windows.old en este equipo.</summary>
    public string WindowsOldStatusText
    {
        get => _windowsOldStatusText;
        private set => SetProperty(ref _windowsOldStatusText, value);
    }

    /// <summary>Aviso sobre cómo se ejecutará según los privilegios actuales.</summary>
    public string ElevationText => _services.IsElevated
        ? "La app ya está elevada: la limpieza profunda se ejecutará en este mismo proceso, sin UAC."
        : "La app arranca sin privilegios. Al ejecutar se pedirá consentimiento de administrador (UAC); si lo cancelas, no se borra nada.";

    // -----------------------------------------------------------------
    // Selección de operaciones
    // -----------------------------------------------------------------

    /// <summary>True si se limpiará el contenido de Windows.old.</summary>
    public bool IsWindowsOldSelected
    {
        get => _isWindowsOldSelected;
        set
        {
            var effective = value && WindowsOldExists;
            if (!SetProperty(ref _isWindowsOldSelected, effective))
            {
                return;
            }

            if (!effective)
            {
                // Tomar propiedad no tiene sentido sin Windows.old.
                IsTakeOwnershipSelected = false;
            }

            OnPropertyChanged(nameof(CanSelectTakeOwnership));
            OnPropertyChanged(nameof(CanRun));
        }
    }

    /// <summary>True si se ejecutará la limpieza de componentes de DISM.</summary>
    public bool IsDismSelected
    {
        get => _isDismSelected;
        set
        {
            if (SetProperty(ref _isDismSelected, value))
            {
                OnPropertyChanged(nameof(CanRun));
            }
        }
    }

    /// <summary>
    /// True si se tomará propiedad de Windows.old antes de borrarlo. Solo se
    /// puede activar con Windows.old seleccionado.
    /// </summary>
    public bool IsTakeOwnershipSelected
    {
        get => _isTakeOwnershipSelected;
        set
        {
            var effective = value && WindowsOldExists && IsWindowsOldSelected;
            if (SetProperty(ref _isTakeOwnershipSelected, effective))
            {
                OnPropertyChanged(nameof(CanSelectTakeOwnership));
            }
        }
    }

    /// <summary>True si se puede marcar Windows.old (existe y no hay trabajo en curso).</summary>
    public bool CanSelectWindowsOld => !IsBusy && WindowsOldExists;

    /// <summary>True si se puede marcar DISM.</summary>
    public bool CanSelectDism => !IsBusy;

    /// <summary>True si se puede marcar "tomar propiedad".</summary>
    public bool CanSelectTakeOwnership => !IsBusy && WindowsOldExists && IsWindowsOldSelected;

    // -----------------------------------------------------------------
    // Modo, confirmación y ejecución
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
            OnPropertyChanged(nameof(RunButtonText));
            OnPropertyChanged(nameof(IsConfirmationRequired));
            OnPropertyChanged(nameof(CanRun));
        }
    }

    /// <summary>True si el modo real exige la palabra de confirmación.</summary>
    public bool IsConfirmationRequired => !IsDryRun;

    /// <summary>
    /// Texto que el usuario escribe para autorizar el modo real. Debe ser
    /// exactamente "BORRAR" (comparación ordinal, sin recortar).
    /// </summary>
    public string ConfirmationText
    {
        get => _confirmationText;
        set
        {
            if (!SetProperty(ref _confirmationText, value ?? string.Empty))
            {
                return;
            }

            OnPropertyChanged(nameof(IsConfirmationEmpty));
            OnPropertyChanged(nameof(CanRun));
        }
    }

    /// <summary>True si la caja de confirmación está vacía (para el marcador).</summary>
    public bool IsConfirmationEmpty => string.IsNullOrEmpty(ConfirmationText);

    /// <summary>Aviso del modo elegido.</summary>
    public string DryRunWarning => IsDryRun
        ? "Simulación: se medirá lo que se borraría, sin tocar el disco."
        : "Modo real: se borrará el contenido de Windows.old y/o se ejecutará DISM. Cada ruta se revalida antes de borrar.";

    /// <summary>Texto del botón principal según el modo.</summary>
    public string RunButtonText => IsDryRun ? "Simular" : "Limpiar profundo";

    /// <summary>
    /// True si hay una operación seleccionada y, en modo real, la confirmación
    /// escrita es exactamente "BORRAR".
    /// </summary>
    public bool CanRun => !IsBusy
        && !IsCleaning
        && HasSelection
        && (IsDryRun || ConfirmationAccepted);

    private bool HasSelection =>
        (IsWindowsOldSelected && WindowsOldExists) || IsDismSelected;

    private bool ConfirmationAccepted =>
        string.Equals(ConfirmationText, ConfirmationWord, StringComparison.Ordinal);

    /// <summary>Ejecuta (o simula) las operaciones marcadas.</summary>
    public AsyncRelayCommand RunCommand { get; }

    /// <summary>Deja de esperar el informe del proceso elevado.</summary>
    public RelayCommand CancelWaitCommand { get; }

    /// <summary>True si hay un resultado que mostrar.</summary>
    public bool HasResult
    {
        get => _hasResult;
        private set => SetProperty(ref _hasResult, value);
    }

    /// <summary>Resumen de la última pasada profunda.</summary>
    public string ResultSummary
    {
        get => _resultSummary;
        private set => SetProperty(ref _resultSummary, value);
    }

    /// <summary>Desenlace por grupo y de la fase profunda (DISM, propiedad).</summary>
    public ObservableCollection<ResultRowViewModel> Results => _results;

    // -----------------------------------------------------------------
    // Ciclo de vida
    // -----------------------------------------------------------------

    /// <summary>
    /// Primera entrada en la página: sondea espacio libre y presencia de
    /// Windows.old. Las visitas posteriores no repiten el sondeo salvo F5.
    /// </summary>
    public async Task LoadAsync()
    {
        if (_hasLoaded)
        {
            return;
        }

        _hasLoaded = true;
        await RefreshStatusAsync().ConfigureAwait(true);
    }

    /// <summary>F5: vuelve a sondear el estado sin tocar la selección.</summary>
    public override Task RefreshAsync() => RefreshStatusAsync();

    private async Task RefreshStatusAsync()
    {
        try
        {
            var freeSpace = await Task.Run(PlanRunner.MeasureFreeGb).ConfigureAwait(true);
            var windowsOldExists = await Task.Run(WindowsOldExistsOnDisk).ConfigureAwait(true);

            FreeSpaceGB = freeSpace;
            SetWindowsOldPresence(windowsOldExists);
            OnPropertyChanged(nameof(ElevationText));
            OnPropertyChanged(nameof(CanRun));
        }
        catch (Exception ex)
        {
            // El sondeo es informativo; su fallo no inhabilita la página.
            ErrorText = "No se pudo consultar el estado del equipo: " + ex.Message;
        }
    }

    // -----------------------------------------------------------------
    // Ejecución
    // -----------------------------------------------------------------

    private async Task RunAsync()
    {
        if (!CanRun)
        {
            return;
        }

        var ids = new List<string>(2);
        if (IsWindowsOldSelected && WindowsOldExists)
        {
            ids.Add(WindowsOldGroupId);
        }

        if (IsDismSelected)
        {
            ids.Add(DismGroupId);
        }

        if (ids.Count == 0)
        {
            ErrorText = "Selecciona al menos una operación profunda.";
            return;
        }

        // Guarda explícita: solo los dos grupos Importante de esta página.
        foreach (var id in ids)
        {
            var group = _services.Catalog.GetById(id);
            if (group is null || group.Risk != RiskLevel.Important)
            {
                // Trabajo, Seguro y Medio nunca pasan por esta página.
                ErrorText = "La operación seleccionada no es una limpieza profunda permitida.";
                return;
            }
        }

        IsBusy = true;
        IsCleaning = true;
        ErrorText = null;
        ProgressText = "Preparando el plan profundo…";
        _results.Clear();
        HasResult = false;
        ResultSummary = string.Empty;

        try
        {
            var plan = new CleanPlan
            {
                CreatedUtc = DateTime.UtcNow,
                DryRun = IsDryRun,
                AllowProtected = true,
                GroupIds = ids.ToArray(),
            };

            var validation = new PlanValidator(_services.Catalog).Validate(plan);
            if (!validation.IsValid)
            {
                ErrorText = string.Join(" ", validation.Issues.Select(issue => issue.Message));
                return;
            }

            var deepClean = new DeepCleanOptions
            {
                RunDism = IsDismSelected,
                TakeOwnershipForWindowsOld = IsTakeOwnershipSelected,
                Timeout = DeepOperationTimeout,
            };

            // Sin privilegios, PlanRunner pide UAC y espera el informe; ya
            // elevada, ejecuta PlanExecutor en este proceso. La simulación
            // viaja en el plan y el ejecutor no toca disco ni ejecuta DISM.
            IsWaiting = !_services.IsElevated;
            var result = await _runner.RunAsync(
                plan,
                validation.Groups,
                deepClean,
                text => ProgressText = text).ConfigureAwait(true);

            if (result.Status != PlanRunStatus.Completed || result.Report is null)
            {
                ErrorText = DescribeFailure(result);
                return;
            }

            ShowResult(plan, result.Report, result.FreeBeforeGb, result.FreeAfterGb);
            ProgressText = string.Empty;

            // El disco pudo cambiar: se vuelve a sondear espacio y Windows.old.
            await RefreshStatusAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            // Frontera de la interfaz: ningún fallo se escapa al comando.
            ErrorText = "La limpieza profunda no se pudo completar: " + ex.Message;
        }
        finally
        {
            IsWaiting = false;
            IsCleaning = false;
            IsBusy = false;

            // La confirmación no se reutiliza: cada pasada real se reescribe.
            ConfirmationText = string.Empty;
        }
    }

    private static string DescribeFailure(PlanRunResult result)
    {
        if (result.Status == PlanRunStatus.LaunchFailed)
        {
            // Caso típico: el usuario cancela el UAC. PlanRunner ya explica
            // que no se borró nada; se conserva su mensaje íntegro.
            return string.IsNullOrWhiteSpace(result.Error)
                ? "El permiso de administrador (UAC) se canceló o se denegó. No se borró nada."
                : result.Error!;
        }

        return result.Error ?? "La limpieza profunda no devolvió ningún informe.";
    }

    private void ShowResult(
        CleanPlan plan,
        CleanReport report,
        double freeBeforeGB,
        double freeAfterGB)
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

        AddDeepCleanRows(report.DeepClean);

        HasResult = _results.Count > 0;

        var mode = plan.DryRun ? "Simulación" : "Limpieza profunda";
        var verb = plan.DryRun ? "se liberarían" : "liberados";
        var deep = report.DeepClean is null
            ? string.Empty
            : $" · profundo: {DescribeDeepClean(report.DeepClean)}";

        ResultSummary =
            $"{mode}: {report.Results.Count} grupos, " +
            $"{SizeFormatter.Format(report.TotalFreedBytes)} {verb} · " +
            $"libre {freeBeforeGB:0.#} → {freeAfterGB:0.#} GB{deep}";
    }

    private void AddDeepCleanRows(DeepCleanOutcome? deep)
    {
        if (deep is null)
        {
            return;
        }

        foreach (var ownership in deep.Ownership)
        {
            _results.Add(new ResultRowViewModel(
                "Propiedad de Windows.old",
                ownership.Succeeded ? "OK" : "Error",
                "—",
                ownership.Succeeded
                    ? "takeown + icacls completados sobre " + ownership.Path
                    : (ownership.Message ?? "no se pudo preparar " + ownership.Path)));
        }

        if (deep.Dism is { } dism)
        {
            _results.Add(new ResultRowViewModel(
                "DISM (componentes de Windows)",
                dism.Succeeded ? "OK" : "Error",
                "—",
                DescribeDism(dism)));
        }
    }

    private static string DescribeDeepClean(DeepCleanOutcome deep)
    {
        var parts = new List<string>(3);
        if (deep.Ownership.Count > 0)
        {
            var ok = deep.Ownership.Count(item => item.Succeeded);
            parts.Add($"propiedad {ok}/{deep.Ownership.Count}");
        }

        if (deep.Dism is { } dism)
        {
            parts.Add(dism.Succeeded ? "DISM OK" : "DISM con error");
        }

        if (deep.ServicesStopped.Count > 0)
        {
            parts.Add($"{deep.ServicesStopped.Count} servicios parados");
        }

        return parts.Count == 0 ? "sin operaciones" : string.Join(" · ", parts);
    }

    private static string DescribeDism(DismResult dism)
    {
        if (dism.TimedOut)
        {
            return "DISM agotó el tiempo de espera. Puede seguir terminando en segundo plano.";
        }

        if (!dism.Started)
        {
            return dism.Message ?? "no se pudo ejecutar dism.exe";
        }

        var duration = $"{dism.Duration.TotalMinutes:0.#} min";
        return string.IsNullOrWhiteSpace(dism.Message)
            ? $"Exit {dism.ExitCode} · {duration}"
            : $"Exit {dism.ExitCode} · {duration} · {dism.Message}";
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

    // -----------------------------------------------------------------
    // Windows.old
    // -----------------------------------------------------------------

    private string? WindowsOldPath =>
        _services.Catalog.GetById(WindowsOldGroupId)?.Entries.FirstOrDefault()?.Path;

    private bool WindowsOldExistsOnDisk()
    {
        var path = WindowsOldPath;
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        try
        {
            return Directory.Exists(path);
        }
        catch (Exception)
        {
            // Una ruta inaccesible se trata como ausente: el grupo se deshabilita.
            return false;
        }
    }

    private void SetWindowsOldPresence(bool exists)
    {
        WindowsOldExists = exists;

        if (!exists)
        {
            IsWindowsOldSelected = false;
            IsTakeOwnershipSelected = false;
        }

        var path = WindowsOldPath;
        WindowsOldStatusText = path is null
            ? "No se pudo resolver la ruta de Windows.old en el catálogo."
            : exists
                ? $"Windows.old está en {path}. Vaciarlo elimina la opción de volver a la versión anterior de Windows."
                : $"No se encontró Windows.old en {path}: ese grupo queda deshabilitado en este equipo.";
    }
}
