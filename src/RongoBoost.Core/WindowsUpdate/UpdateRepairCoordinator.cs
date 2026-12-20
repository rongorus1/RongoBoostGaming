namespace RongoBoost.Core.WindowsUpdate;

/// <summary>Motivo por el que se detuvo la sesión de reparación.</summary>
public enum UpdateRepairStopReason
{
    /// <summary>Se recorrieron todos los pasos ejecutables del plan.</summary>
    Completed,

    /// <summary>El patrón crónico desapareció en la reevaluación: se detuvo.</summary>
    PatternGone,

    /// <summary>El usuario no confirmó el siguiente paso.</summary>
    ConfirmationDeclined,

    /// <summary>Un paso no terminó correctamente: se detuvo para no escalar a ciegas.</summary>
    StepFailed,

    /// <summary>Cancelación del llamador.</summary>
    Cancelled,
}

/// <summary>Opciones de una sesión de reparación por pasos.</summary>
public sealed record UpdateRepairSessionOptions
{
    /// <summary>Si true, solo muestra comandos sin efectos ni confirmación.</summary>
    public bool DryRun { get; init; }

    /// <summary>
    /// Confirmación del usuario por paso. Sin ella (null) no se ejecuta nada:
    /// ningún paso se lanza sin confirmación explícita.
    /// </summary>
    public Func<UpdateRepairStep, bool>? Confirm { get; init; }

    /// <summary>Tope de pasos ejecutables en una sesión (por defecto 20).</summary>
    public int MaxSteps { get; init; } = 20;

    /// <summary>Progreso opcional (líneas de DISM/SFC o mensajes de renombrado).</summary>
    public IProgress<string>? Progress { get; init; }
}

/// <summary>Desenlace de una sesión de reparación por pasos.</summary>
public sealed record UpdateRepairSessionResult
{
    /// <summary>Resultados de los pasos ejecutados (o simulados), en orden.</summary>
    public IReadOnlyList<UpdateRepairResult> Executed { get; init; } =
        Array.Empty<UpdateRepairResult>();

    /// <summary>Id de pasos informativos o no ejecutables que se omitieron.</summary>
    public IReadOnlyList<string> SkippedStepIds { get; init; } = Array.Empty<string>();

    /// <summary>Motivo de parada.</summary>
    public UpdateRepairStopReason StopReason { get; init; }

    /// <summary>Último diagnóstico reevaluado, si hubo reevaluación.</summary>
    public WindowsUpdateDiagnosisReport? LastDiagnosis { get; init; }

    /// <summary>Resumen en una frase.</summary>
    public string Summary { get; init; } = string.Empty;
}

/// <summary>
/// Conduce un plan paso a paso re-evaluando el diagnóstico antes de cada
/// paso. Si el patrón crónico desaparece, se detiene; si el usuario no
/// confirma, no ejecuta; si un paso falla, no escala. La UI puede usar esta
/// misma sesión para pedir confirmación (y UAC) en cada paso.
/// </summary>
public sealed class UpdateRepairCoordinator
{
    private readonly IUpdateRepairStepExecutor _executor;
    private readonly Func<WindowsUpdateDiagnosisReport> _diagnose;

    /// <summary>Crea el coordinador con el ejecutor y el diagnóstico inyectados.</summary>
    public UpdateRepairCoordinator(
        IUpdateRepairStepExecutor executor,
        Func<WindowsUpdateDiagnosisReport> diagnose)
    {
        _executor = executor ?? throw new ArgumentNullException(nameof(executor));
        _diagnose = diagnose ?? throw new ArgumentNullException(nameof(diagnose));
    }

    /// <summary>Ejecuta la sesión sobre el plan indicado.</summary>
    public async Task<UpdateRepairSessionResult> RunAsync(
        UpdateRepairPlan plan,
        UpdateRepairSessionOptions? options = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(plan);
        options ??= new UpdateRepairSessionOptions();

        var skipped = plan.Steps
            .Where(step => step.InformationalOnly ||
                step.Kind == UpdateRepairStepKind.Guide ||
                !UpdateRepairStepCatalog.IsExecutable(step.Id))
            .Select(step => step.Id)
            .ToList();

        var executable = plan.Steps
            .Where(step => !step.InformationalOnly &&
                step.Kind != UpdateRepairStepKind.Guide &&
                UpdateRepairStepCatalog.IsExecutable(step.Id))
            .ToList();

        var limit = Math.Max(0, options.MaxSteps);
        if (executable.Count > limit)
        {
            skipped.AddRange(executable.Skip(limit).Select(step => step.Id));
            executable = executable.Take(limit).ToList();
        }

        var executed = new List<UpdateRepairResult>();
        WindowsUpdateDiagnosisReport? lastDiagnosis = null;
        var stopReason = UpdateRepairStopReason.Completed;
        var summary = string.Empty;

        if (executable.Count == 0)
        {
            return new UpdateRepairSessionResult
            {
                Executed = executed,
                SkippedStepIds = skipped,
                StopReason = UpdateRepairStopReason.Completed,
                Summary = "El plan no tiene pasos ejecutables.",
            };
        }

        try
        {
            if (options.DryRun)
            {
                foreach (var step in executable)
                {
                    ct.ThrowIfCancellationRequested();
                    var result = await _executor
                        .ExecuteAsync(step, dryRun: true, options.Progress, ct)
                        .ConfigureAwait(false);
                    executed.Add(result);
                }

                return new UpdateRepairSessionResult
                {
                    Executed = executed,
                    SkippedStepIds = skipped,
                    StopReason = UpdateRepairStopReason.Completed,
                    Summary = $"Simulación: {executed.Count} paso(s) mostrados sin efectos.",
                };
            }

            foreach (var step in executable)
            {
                ct.ThrowIfCancellationRequested();

                var diagnosis = _diagnose();
                lastDiagnosis = diagnosis;

                var expectedPattern = plan.Pattern == UpdateFailurePattern.Isolated
                    ? UpdateFailurePattern.Isolated
                    : UpdateFailurePattern.Chronic;
                if (diagnosis is null || diagnosis.Pattern != expectedPattern)
                {
                    stopReason = UpdateRepairStopReason.PatternGone;
                    var expectedLabel = expectedPattern == UpdateFailurePattern.Isolated
                        ? "puntual"
                        : "crónico";
                    summary = diagnosis is null
                        ? $"Sin diagnóstico antes de {step.Id}: se detiene por precaución."
                        : $"El patrón {expectedLabel} ya no está presente ({diagnosis.Pattern}); " +
                          $"se detiene antes de {step.Id}.";
                    break;
                }

                if (options.Confirm is null || !options.Confirm(step))
                {
                    stopReason = UpdateRepairStopReason.ConfirmationDeclined;
                    summary = $"El usuario no confirmó el paso {step.Id}; no se ejecutó.";
                    break;
                }

                var result = await _executor
                    .ExecuteAsync(step, dryRun: false, options.Progress, ct)
                    .ConfigureAwait(false);
                executed.Add(result);

                if (result.Outcome != UpdateRepairOutcome.Succeeded)
                {
                    stopReason = UpdateRepairStopReason.StepFailed;
                    summary = $"El paso {step.Id} terminó como {result.Outcome}; no se escala.";
                    break;
                }
            }

            if (stopReason == UpdateRepairStopReason.Completed && summary.Length == 0)
            {
                summary = $"Completados {executed.Count} paso(s) del plan.";
            }
        }
        catch (OperationCanceledException)
        {
            stopReason = UpdateRepairStopReason.Cancelled;
            summary = "Ejecución cancelada.";
        }

        return new UpdateRepairSessionResult
        {
            Executed = executed,
            SkippedStepIds = skipped,
            StopReason = stopReason,
            LastDiagnosis = lastDiagnosis,
            Summary = summary,
        };
    }
}
