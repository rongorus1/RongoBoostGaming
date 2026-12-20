using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using RongoBoost.App.Mvvm;
using RongoBoost.App.Services;
using RongoBoost.Core.WindowsUpdate;

namespace RongoBoost.App.ViewModels;

/// <summary>
/// ViewModel de la ventana «Plan de reparación de Windows Update».
///
/// Muestra la escalera completa con comandos, precondiciones, riesgos y
/// verificación. DryRun se ejecuta en memoria y no tiene efectos. La
/// reparación real usa el coordinador de Core: reevalúa antes de cada paso,
/// exige confirmación explícita por paso (el diálogo lo conecta la vista) y
/// solo entonces lanza el ejecutable elevado con UAC.
/// </summary>
public sealed class WindowsUpdatePlanViewModel : ObservableObject
{
    private readonly WindowsUpdateDiagnosisReport _diagnosis;
    private readonly UpdateRepairPlan _plan;
    private readonly Func<WindowsUpdateDiagnosisReport> _diagnose;
    private readonly IUpdateRepairStepExecutor _executor;

    private bool _isBusy;
    private bool _cancelRequested;
    private string? _errorText;
    private string _statusText =
        "Nada se ejecuta hasta que lo confirmes paso a paso. Revisa el plan, simúlalo o inicia la reparación.";
    private string _dryRunText = string.Empty;
    private bool _hasDryRun;
    private string _lastReevaluationText = string.Empty;
    private string _stopReasonText = string.Empty;
    private string _progressText = string.Empty;
    private CancellationTokenSource? _sessionCts;
    private string? _lastDeclinedStepId;
    private string? _currentStepId;

    /// <summary>Crea el plan a partir del análisis ya hecho (solo lectura).</summary>
    public WindowsUpdatePlanViewModel(
        WindowsUpdateAnalysisResult analysis,
        Func<WindowsUpdateDiagnosisReport>? diagnose = null,
        IUpdateRepairStepExecutor? executor = null)
    {
        ArgumentNullException.ThrowIfNull(analysis);

        _diagnosis = analysis.Diagnosis;
        _plan = analysis.Plan;
        _diagnose = diagnose ?? (() => analysis.Diagnosis);
        _executor = executor ?? new WindowsUpdateElevatedExecutor();

        foreach (var step in _plan.FullLadder)
        {
            Steps.Add(new WindowsUpdateStepItem(
                step,
                string.Equals(step.Id, _plan.RecommendedStepId, StringComparison.OrdinalIgnoreCase)));
        }

        foreach (var prerequisite in _plan.Prerequisites)
        {
            Prerequisites.Add(new WindowsUpdatePrerequisiteItem(prerequisite));
        }

        foreach (var item in _diagnosis.Evidence)
        {
            EvidenceLines.Add("• " + item.Source + ": " + item.Text);
        }

        foreach (var note in _diagnosis.Notes)
        {
            DiagnosisNotes.Add(note);
        }

        foreach (var note in _plan.Notes)
        {
            PlanNotes.Add(note);
        }

        DryRunCommand = new AsyncRelayCommand(DryRunAsync, () => !IsBusy && HasExecutableSteps);
        StartRepairCommand = new AsyncRelayCommand(StartRepairAsync, () => !IsBusy && HasExecutableSteps);
        CancelCommand = new RelayCommand(RequestCancel, () => IsBusy && !CancelRequested);
    }

    // -----------------------------------------------------------------
    // Diagnóstico y plan (solo lectura)
    // -----------------------------------------------------------------

    /// <summary>Semáforo del diagnóstico.</summary>
    public UpdateTrafficLight TrafficLight => _diagnosis.TrafficLight;

    /// <summary>Etiqueta del semáforo.</summary>
    public string SemaphoreText => TrafficLight switch
    {
        UpdateTrafficLight.Ok => "Correcto",
        UpdateTrafficLight.Warning => "Fallo puntual",
        UpdateTrafficLight.Critical => "Fallo crónico",
        _ => "Sin datos",
    };

    /// <summary>Resumen del diagnóstico que originó el plan.</summary>
    public string DiagnosisSummary => string.IsNullOrWhiteSpace(_diagnosis.Summary)
        ? "Sin datos"
        : _diagnosis.Summary;

    /// <summary>Causa probable en una frase.</summary>
    public string CauseText => string.IsNullOrWhiteSpace(_diagnosis.CauseDescription)
        ? "Sin datos"
        : _diagnosis.CauseDescription;

    /// <summary>Código de error repetido, o «Sin datos»/«Ninguno».</summary>
    public string RepeatedErrorText => _diagnosis.RepeatedErrorText ??
        (_diagnosis.Pattern == UpdateFailurePattern.NoFailures ? "Ninguno" : "Sin datos");

    /// <summary>KBs afectadas por los fallos.</summary>
    public string AffectedKbsText => _diagnosis.AffectedKbs.Count == 0
        ? "Sin datos"
        : string.Join(", ", _diagnosis.AffectedKbs);

    /// <summary>Última actualización instalada correctamente, si hay dato.</summary>
    public string LastInstalledText
    {
        get
        {
            if (string.IsNullOrWhiteSpace(_diagnosis.LastInstalledUpdate))
            {
                return "Sin datos";
            }

            if (_diagnosis.LastInstalledAtUtc is DateTimeOffset installed)
            {
                return _diagnosis.LastInstalledUpdate.Trim() + " · " +
                    installed.ToLocalTime().ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);
            }

            return _diagnosis.LastInstalledUpdate.Trim();
        }
    }

    /// <summary>Build actual del sistema, si se leyó.</summary>
    public string CurrentBuildText => string.IsNullOrWhiteSpace(_diagnosis.CurrentBuild)
        ? "Sin datos"
        : _diagnosis.CurrentBuild!;

    /// <summary>Resumen del plan en una frase.</summary>
    public string PlanSummary => string.IsNullOrWhiteSpace(_plan.Summary)
        ? "Sin pasos propuestos."
        : _plan.Summary;

    /// <summary>Evidencias locales que respaldan la causa.</summary>
    public ObservableCollection<string> EvidenceLines { get; } = new();

    /// <summary>Notas del diagnóstico (degradación parcial, límites...).</summary>
    public ObservableCollection<string> DiagnosisNotes { get; } = new();

    /// <summary>Notas y advertencias del plan.</summary>
    public ObservableCollection<string> PlanNotes { get; } = new();

    /// <summary>True si hay evidencias locales que mostrar.</summary>
    public bool HasEvidenceLines => EvidenceLines.Count > 0;

    /// <summary>True si el diagnóstico dejó notas.</summary>
    public bool HasDiagnosisNotes => DiagnosisNotes.Count > 0;

    /// <summary>True si el plan dejó notas.</summary>
    public bool HasPlanNotes => PlanNotes.Count > 0;

    /// <summary>Prerrequisitos evaluados en el diagnóstico.</summary>
    public ObservableCollection<WindowsUpdatePrerequisiteItem> Prerequisites { get; } = new();

    /// <summary>Pasos de la escalera completa (incluye guías informativas).</summary>
    public ObservableCollection<WindowsUpdateStepItem> Steps { get; } = new();

    /// <summary>True si hay al menos un paso ejecutable en la lista blanca.</summary>
    public bool HasExecutableSteps => Steps.Any(step => step.IsExecutable);

    /// <summary>Resumen de pasos ejecutables e informativos.</summary>
    public string StepsSummaryText
    {
        get
        {
            var executable = Steps.Count(step => step.IsExecutable);
            var guides = Steps.Count - executable;
            return executable + (executable == 1 ? " paso ejecutable" : " pasos ejecutables") +
                " · " + guides + (guides == 1 ? " guía informativa" : " guías informativas");
        }
    }

    // -----------------------------------------------------------------
    // Estado de la ventana
    // -----------------------------------------------------------------

    /// <summary>True mientras se simula o se ejecuta un paso.</summary>
    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
            {
                OnPropertyChanged(nameof(CanCancel));
                OnPropertyChanged(nameof(CanEdit));
                RelayCommand.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>True si la ventana puede cerrarse (sin trabajo en curso).</summary>
    public bool CanEdit => !IsBusy;

    /// <summary>True si se pidió cancelar la sesión en curso.</summary>
    public bool CancelRequested
    {
        get => _cancelRequested;
        private set
        {
            if (SetProperty(ref _cancelRequested, value))
            {
                OnPropertyChanged(nameof(CanCancel));
                RelayCommand.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>True si el botón Cancelar está disponible.</summary>
    public bool CanCancel => IsBusy && !CancelRequested;

    /// <summary>Último error no bloqueante.</summary>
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

    /// <summary>Estado legible de la sesión.</summary>
    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    /// <summary>Motivo de parada de la última sesión.</summary>
    public string StopReasonText
    {
        get => _stopReasonText;
        private set
        {
            if (SetProperty(ref _stopReasonText, value))
            {
                OnPropertyChanged(nameof(HasStopReason));
            }
        }
    }

    /// <summary>True si hay motivo de parada que mostrar.</summary>
    public bool HasStopReason => !string.IsNullOrWhiteSpace(StopReasonText);

    /// <summary>Resultado textual de la última simulación DryRun.</summary>
    public string DryRunText
    {
        get => _dryRunText;
        private set => SetProperty(ref _dryRunText, value);
    }

    /// <summary>True si ya se mostró una simulación.</summary>
    public bool HasDryRun
    {
        get => _hasDryRun;
        private set => SetProperty(ref _hasDryRun, value);
    }

    /// <summary>Último diagnóstico reevaluado entre pasos, si lo hubo.</summary>
    public string LastReevaluationText
    {
        get => _lastReevaluationText;
        private set
        {
            if (SetProperty(ref _lastReevaluationText, value))
            {
                OnPropertyChanged(nameof(HasLastReevaluation));
            }
        }
    }

    /// <summary>True si hubo reevaluación tras algún paso.</summary>
    public bool HasLastReevaluation => !string.IsNullOrWhiteSpace(LastReevaluationText);

    /// <summary>Líneas de progreso de la sesión en curso.</summary>
    public ObservableCollection<string> ProgressLines { get; } = new();

    /// <summary>True si hay líneas de progreso.</summary>
    public bool HasProgress => ProgressLines.Count > 0;

    /// <summary>
    /// Confirmación explícita de un paso. La conecta la vista con un diálogo
    /// modal; si es null o devuelve false, el paso no se ejecuta.
    /// </summary>
    public Func<UpdateRepairStep, bool>? ConfirmStep { get; set; }

    /// <summary>Simula el plan en memoria (DryRun, sin efectos ni UAC).</summary>
    public AsyncRelayCommand DryRunCommand { get; }

    /// <summary>Inicia la reparación paso a paso con confirmación por paso.</summary>
    public AsyncRelayCommand StartRepairCommand { get; }

    /// <summary>Solicita detener la sesión entre pasos.</summary>
    public RelayCommand CancelCommand { get; }

    // -----------------------------------------------------------------
    // DryRun
    // -----------------------------------------------------------------

    private async Task DryRunAsync()
    {
        if (IsBusy || !HasExecutableSteps)
        {
            return;
        }

        ErrorText = null;
        StopReasonText = string.Empty;
        LastReevaluationText = string.Empty;
        DryRunText = string.Empty;
        HasDryRun = false;
        ProgressLines.Clear();
        OnPropertyChanged(nameof(HasProgress));
        ResetExecutionStatuses();

        var cts = new CancellationTokenSource();
        _sessionCts = cts;
        IsBusy = true;
        CancelRequested = false;
        StatusText = "Simulando el plan (DryRun): mostrando comandos sin ejecutar nada…";

        try
        {
            var progress = new Progress<string>(AppendProgressLine);
            var coordinator = new UpdateRepairCoordinator(_executor, _diagnose);
            var plan = _plan;
            var result = await Task.Run(
                () => coordinator.RunAsync(
                    plan,
                    new UpdateRepairSessionOptions { DryRun = true, Progress = progress },
                    cts.Token),
                CancellationToken.None).ConfigureAwait(true);

            ApplyDryRunResult(result);
        }
        catch (Exception ex)
        {
            ErrorText = "No se pudo completar la simulación: " + ex.Message;
            StatusText = "Simulación no disponible.";
        }
        finally
        {
            _sessionCts = null;
            cts.Dispose();
            IsBusy = false;
            CancelRequested = false;
        }
    }

    private void ApplyDryRunResult(UpdateRepairSessionResult result)
    {
        var builder = new StringBuilder();
        foreach (var executed in result.Executed)
        {
            var item = FindStep(executed.StepId);
            item?.SetStatus("Simulado (sin efectos)");
            builder.AppendLine("▶ " + (item?.Title ?? executed.Title));
            foreach (var command in executed.Commands)
            {
                builder.AppendLine("   " + command);
            }

            if (!string.IsNullOrWhiteSpace(executed.Summary))
            {
                builder.AppendLine("   " + executed.Summary);
            }

            builder.AppendLine();
        }

        if (result.Executed.Count == 0)
        {
            builder.AppendLine(result.Summary);
        }

        if (result.StopReason == UpdateRepairStopReason.Cancelled)
        {
            MarkPending("No ejecutado");
        }

        DryRunText = builder.ToString().TrimEnd();
        HasDryRun = true;
        StopReasonText = StopLabel(result.StopReason);
        StatusText = string.IsNullOrWhiteSpace(result.Summary)
            ? "Simulación completada sin efectos."
            : result.Summary;
    }

    // -----------------------------------------------------------------
    // Reparación real paso a paso
    // -----------------------------------------------------------------

    private async Task StartRepairAsync()
    {
        if (IsBusy || !HasExecutableSteps)
        {
            return;
        }

        if (ConfirmStep is null)
        {
            ErrorText =
                "No hay un diálogo de confirmación disponible; no se ejecutó ningún paso.";
            StatusText = "Sin ejecución.";
            return;
        }

        ErrorText = null;
        StopReasonText = string.Empty;
        LastReevaluationText = string.Empty;
        ProgressLines.Clear();
        OnPropertyChanged(nameof(HasProgress));
        ResetExecutionStatuses();
        _lastDeclinedStepId = null;

        var cts = new CancellationTokenSource();
        _sessionCts = cts;
        IsBusy = true;
        CancelRequested = false;
        StatusText = "Preparando la reparación paso a paso…";

        try
        {
            var progress = new Progress<string>(AppendProgressLine);
            var coordinator = new UpdateRepairCoordinator(_executor, _diagnose);
            var plan = _plan;
            var result = await Task.Run(
                () => coordinator.RunAsync(
                    plan,
                    new UpdateRepairSessionOptions
                    {
                        DryRun = false,
                        Confirm = ConfirmSafely,
                        Progress = progress,
                    },
                    cts.Token),
                CancellationToken.None).ConfigureAwait(true);

            ApplyRepairResult(result);
        }
        catch (Exception ex)
        {
            ErrorText = "No se pudo completar la reparación: " + ex.Message;
            StatusText = "La sesión se detuvo por un error.";
        }
        finally
        {
            _sessionCts = null;
            cts.Dispose();
            IsBusy = false;
            CancelRequested = false;
        }
    }

    private bool ConfirmSafely(UpdateRepairStep step)
    {
        if (_sessionCts?.IsCancellationRequested == true || ConfirmStep is null)
        {
            return false;
        }

        _currentStepId = step.Id;
        UiDispatcher.Invoke(() =>
        {
            FindStep(step.Id)?.SetStatus("Esperando confirmación…");
            StatusText = "Paso pendiente de tu confirmación: «" + step.Title + "».";
        });

        // El coordinador corre en un hilo de fondo, pero el diálogo modal de
        // confirmación pertenece a la interfaz: se muestra siempre en el hilo
        // de UI y se espera de forma síncrona a que el usuario decida.
        var confirmed = false;
        try
        {
            UiDispatcher.Invoke(() => confirmed = ConfirmStep(step));
        }
        catch (Exception)
        {
            // Un fallo del diálogo nunca debe convertirse en una ejecución.
            confirmed = false;
        }

        if (confirmed && _sessionCts?.IsCancellationRequested == true)
        {
            confirmed = false;
        }

        UiDispatcher.Invoke(() =>
        {
            var item = FindStep(step.Id);
            if (confirmed)
            {
                item?.SetStatus("Ejecutando con UAC…");
                StatusText = "Ejecutando «" + step.Title + "» con permisos de administrador…";
            }
            else
            {
                item?.SetStatus("No ejecutado");
                StatusText = _sessionCts?.IsCancellationRequested == true
                    ? "Sesión cancelada antes de ejecutar «" + step.Title + "»."
                    : "No confirmaste «" + step.Title + "»: no se ejecutó.";
                _lastDeclinedStepId = step.Id;
            }
        });

        return confirmed;
    }

    private void ApplyRepairResult(UpdateRepairSessionResult result)
    {
        foreach (var executed in result.Executed)
        {
            var item = FindStep(executed.StepId);
            if (item is null)
            {
                continue;
            }

            item.SetStatus(OutcomeLabel(executed));
            var detail = string.IsNullOrWhiteSpace(executed.Error)
                ? executed.Summary
                : executed.Error;
            item.SetResultText(detail);
        }

        if (result.StopReason == UpdateRepairStopReason.ConfirmationDeclined &&
            _lastDeclinedStepId is not null)
        {
            FindStep(_lastDeclinedStepId)?.SetStatus("No ejecutado");
        }

        if (result.StopReason == UpdateRepairStopReason.PatternGone)
        {
            MarkPending("Omitido: patrón resuelto");
        }
        else if (result.StopReason is UpdateRepairStopReason.StepFailed
                 or UpdateRepairStopReason.Cancelled
                 or UpdateRepairStopReason.ConfirmationDeclined)
        {
            MarkPending("No ejecutado");
        }

        if (result.LastDiagnosis is not null)
        {
            LastReevaluationText = "Reevaluación: " + result.LastDiagnosis.Summary;
        }

        StopReasonText = StopLabel(result.StopReason);
        StatusText = string.IsNullOrWhiteSpace(result.Summary)
            ? StopReasonText
            : result.Summary;
        if (result.StopReason is UpdateRepairStopReason.ConfirmationDeclined
            or UpdateRepairStopReason.Cancelled
            or UpdateRepairStopReason.PatternGone
            or UpdateRepairStopReason.StepFailed)
        {
            StatusText += " El plan sigue disponible como recomendación.";
        }
    }

    private void RequestCancel()
    {
        if (!IsBusy || _sessionCts is null || CancelRequested)
        {
            return;
        }

        _sessionCts.Cancel();
        CancelRequested = true;
        StatusText =
            "Cancelación solicitada: la sesión se detendrá al terminar el paso en curso (si lo hay).";
    }

    private void AppendProgressLine(string line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return;
        }

        if (!UiDispatcher.IsOnUiThread)
        {
            UiDispatcher.Invoke(() => AppendProgressLine(line));
            return;
        }

        ProgressLines.Add(line);
        OnPropertyChanged(nameof(HasProgress));
    }

    private void ResetExecutionStatuses()
    {
        foreach (var step in Steps)
        {
            step.Reset();
        }
    }

    private void MarkPending(string status)
    {
        foreach (var step in Steps)
        {
            if (step.IsExecutable && step.StatusText == "Pendiente")
            {
                step.SetStatus(status);
            }
        }
    }

    private WindowsUpdateStepItem? FindStep(string id)
    {
        return Steps.FirstOrDefault(
            step => string.Equals(step.Id, id, StringComparison.OrdinalIgnoreCase));
    }

    private static string OutcomeLabel(UpdateRepairResult result)
    {
        return result.Outcome switch
        {
            UpdateRepairOutcome.Succeeded => "Completado",
            UpdateRepairOutcome.DryRun => "Simulado (sin efectos)",
            UpdateRepairOutcome.RequiresElevation => "Requiere administrador",
            UpdateRepairOutcome.NothingToRestore => "Sin respaldos que restaurar",
            UpdateRepairOutcome.Failed => result.RequiresElevation ? "Requiere administrador" : "Falló",
            _ => result.Outcome.ToString(),
        };
    }

    private static string StopLabel(UpdateRepairStopReason reason)
    {
        return reason switch
        {
            UpdateRepairStopReason.Completed => "Sesión completada.",
            UpdateRepairStopReason.PatternGone =>
                "El patrón de fallo ya no está presente: no se ejecutan más pasos.",
            UpdateRepairStopReason.ConfirmationDeclined => "Paso no confirmado: no se ejecutó.",
            UpdateRepairStopReason.StepFailed =>
                "Un paso no terminó correctamente: no se escala a más pasos.",
            UpdateRepairStopReason.Cancelled => "Sesión cancelada.",
            _ => string.Empty,
        };
    }
}

/// <summary>Un paso del plan ya preparado para la interfaz.</summary>
public sealed class WindowsUpdateStepItem : ObservableObject
{
    private string _statusText;
    private string _resultText = string.Empty;

    /// <summary>Proyecta el paso de Core en una fila mostrable.</summary>
    public WindowsUpdateStepItem(UpdateRepairStep step, bool isRecommended)
    {
        ArgumentNullException.ThrowIfNull(step);

        Step = step;
        IsRecommended = isRecommended;
        IsExecutable = !step.InformationalOnly &&
            step.Kind != UpdateRepairStepKind.Guide &&
            UpdateRepairStepCatalog.IsExecutable(step.Id);
        Commands = step.Commands.Select(command => command.Display).ToArray();
        _statusText = IsExecutable ? "Pendiente" : "Solo guía";
    }

    /// <summary>Paso original de Core.</summary>
    public UpdateRepairStep Step { get; }

    /// <summary>Id estable del paso.</summary>
    public string Id => Step.Id;

    /// <summary>Título visible.</summary>
    public string Title => Step.Title;

    /// <summary>Qué hace y cuánto puede tardar.</summary>
    public string Description => Step.Description;

    /// <summary>Precondición para ejecutarlo.</summary>
    public string Precondition => string.IsNullOrWhiteSpace(Step.Precondition)
        ? "Sin precondición indicada."
        : Step.Precondition;

    /// <summary>Qué toca exactamente.</summary>
    public string Touches => Step.Touches;

    /// <summary>Cómo verificar que sirvió.</summary>
    public string Verification => Step.Verification;

    /// <summary>Nivel de la escalera.</summary>
    public string LevelText => Step.Level switch
    {
        UpdateRepairLevel.Safe => "Nivel 1 · Seguro",
        UpdateRepairLevel.Repair => "Nivel 2 · Reparador",
        UpdateRepairLevel.Advanced => "Nivel 3 · Avanzado",
        UpdateRepairLevel.LastResort => "Nivel 4 · Último recurso",
        _ => Step.Level.ToString(),
    };

    /// <summary>Riesgo visible.</summary>
    public string RiskText => Step.Risk switch
    {
        UpdateRepairRisk.Safe => "Seguro y reversible",
        UpdateRepairRisk.Medium => "Medio, sin pérdida de datos",
        UpdateRepairRisk.Important => "Importante, explicado antes",
        UpdateRepairRisk.Informational => "Solo informativo",
        _ => Step.Risk.ToString(),
    };

    /// <summary>Riesgo en una palabra para el badge.</summary>
    public string RiskShortText => Step.Risk switch
    {
        UpdateRepairRisk.Safe => "Seguro",
        UpdateRepairRisk.Medium => "Medio",
        UpdateRepairRisk.Important => "Importante",
        _ => "Informativo",
    };

    /// <summary>Enum de riesgo, para los triggers de la vista.</summary>
    public UpdateRepairRisk Risk => Step.Risk;

    /// <summary>True si es el paso recomendado para empezar.</summary>
    public bool IsRecommended { get; }

    /// <summary>True si se puede ejecutar desde la app (lista blanca).</summary>
    public bool IsExecutable { get; }

    /// <summary>True si es solo una guía que el usuario aplica a mano.</summary>
    public bool IsInformationalOnly => !IsExecutable;

    /// <summary>True si necesita administrador.</summary>
    public bool RequiresAdmin => Step.RequiresAdmin;

    /// <summary>Texto de si requiere administrador.</summary>
    public string RequiresAdminText => Step.RequiresAdmin ? "Sí (UAC al confirmar)" : "No";

    /// <summary>Duración orientativa, ya formateada.</summary>
    public string EstimatedText
    {
        get
        {
            var estimate = Step.Estimated;
            if (estimate <= TimeSpan.Zero)
            {
                return "Sin estimación";
            }

            if (estimate.TotalMinutes >= 1)
            {
                return "~" + estimate.TotalMinutes.ToString("0.#", CultureInfo.CurrentCulture) + " min";
            }

            return "~" + Math.Max(1, (int)Math.Ceiling(estimate.TotalSeconds)) + " s";
        }
    }

    /// <summary>Comandos exactos o acciones visibles.</summary>
    public IReadOnlyList<string> Commands { get; }

    /// <summary>True si hay comandos que mostrar.</summary>
    public bool HasCommands => Commands.Count > 0;

    /// <summary>Estado de la fila.</summary>
    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    /// <summary>Resumen o error del último resultado del paso.</summary>
    public string ResultText
    {
        get => _resultText;
        private set
        {
            if (SetProperty(ref _resultText, value))
            {
                OnPropertyChanged(nameof(HasResultText));
            }
        }
    }

    /// <summary>True si hay resultado que mostrar.</summary>
    public bool HasResultText => !string.IsNullOrWhiteSpace(ResultText);

    internal void SetStatus(string status)
    {
        UiDispatcher.Invoke(() => StatusText = status);
    }

    internal void SetResultText(string text)
    {
        UiDispatcher.Invoke(() => ResultText = text ?? string.Empty);
    }

    internal void Reset()
    {
        UiDispatcher.Invoke(() =>
        {
            StatusText = IsExecutable ? "Pendiente" : "Solo guía";
            ResultText = string.Empty;
        });
    }
}

/// <summary>Un prerrequisito evaluado, listo para mostrar.</summary>
public sealed class WindowsUpdatePrerequisiteItem
{
    /// <summary>Proyecta el prerrequisito de Core.</summary>
    public WindowsUpdatePrerequisiteItem(UpdatePrerequisiteItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        Title = item.Title;
        Detail = item.Detail;
        Status = item.Status;
    }

    /// <summary>Título legible.</summary>
    public string Title { get; }

    /// <summary>Detalle honesto, incluido «sin datos».</summary>
    public string Detail { get; }

    /// <summary>Estado de Core, para los triggers de la vista.</summary>
    public UpdatePrerequisiteStatus Status { get; }

    /// <summary>Etiqueta corta del estado.</summary>
    public string StatusText => Status switch
    {
        UpdatePrerequisiteStatus.Ok => "Cumple",
        UpdatePrerequisiteStatus.Warning => "Con reservas",
        UpdatePrerequisiteStatus.Missing => "Falta",
        _ => "Sin datos",
    };
}
