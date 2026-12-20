using System.Diagnostics;
using RongoBoost.Core.Health;
using RongoBoost.Core.Services;

namespace RongoBoost.Core.WindowsUpdate;

/// <summary>
/// Ejecuta un paso de reparación de la lista blanca. Es la costura que usa el
/// coordinador (UI) y el CLI elevado, y la que sustituyen las pruebas para no
/// lanzar comandos reales.
/// </summary>
public interface IUpdateRepairStepExecutor
{
    /// <summary>Ejecuta (o simula si dryRun) el paso indicado.</summary>
    Task<UpdateRepairResult> ExecuteAsync(
        UpdateRepairStep step,
        bool dryRun,
        IProgress<string>? progress,
        CancellationToken ct);
}

/// <summary>
/// Ejecutor real de los pasos de reparación. No conoce comandos libres: los
/// comandos de DISM/SFC salen de <see cref="HealthCommandCatalog"/> y se
/// lanzan con <see cref="IHealthCommandRunner"/>; el renombrado con respaldo
/// usa <see cref="UpdateCacheManager"/>; los servicios, <see cref="IServiceControl"/>.
///
/// Reglas:
/// - DryRun devuelve los comandos con la fecha propuesta y no llama a ningún
///   colaborador: cero efectos.
/// - Sin elevación, un paso que requiere administrador devuelve
///   RequiresElevation sin tocar nada.
/// - Los pasos informativos (guías) no se ejecutan nunca.
/// </summary>
public sealed class UpdateRepairExecutor : IUpdateRepairStepExecutor
{
    private readonly IHealthCommandRunner _healthRunner;
    private readonly IServiceControl _serviceControl;
    private readonly IUpdateFileSystem _fileSystem;
    private readonly WindowsUpdateLocations _locations;
    private readonly Func<bool> _isElevated;
    private readonly Func<DateTimeOffset> _clock;
    private readonly Func<long?> _freeSpaceProbe;

    /// <summary>Crea el ejecutor; sin dependencias usa las reales del producto.</summary>
    public UpdateRepairExecutor(
        IHealthCommandRunner? healthRunner = null,
        IServiceControl? serviceControl = null,
        IUpdateFileSystem? fileSystem = null,
        WindowsUpdateLocations? locations = null,
        Func<bool>? isElevated = null,
        Func<DateTimeOffset>? clock = null,
        Func<long?>? systemDriveFreeBytes = null)
    {
        _healthRunner = healthRunner ?? new ProcessHealthCommandRunner();
        _serviceControl = serviceControl ?? new ServiceControl();
        _fileSystem = fileSystem ?? new PhysicalUpdateFileSystem();
        _locations = locations ?? WindowsUpdateLocations.Default;
        _isElevated = isElevated ?? AdminCheck.IsElevated;
        _clock = clock ?? (() => DateTimeOffset.Now);
        _freeSpaceProbe = systemDriveFreeBytes ?? DefaultFreeSpace;
    }

    /// <summary>Rutas sobre las que trabaja el ejecutor.</summary>
    public WindowsUpdateLocations Locations => _locations;

    /// <summary>Ejecuta por id de la lista blanca; uno desconocido es error de uso.</summary>
    public async Task<UpdateRepairResult> ExecuteAsync(
        string stepId,
        bool dryRun,
        IProgress<string>? progress,
        CancellationToken ct)
    {
        if (!UpdateRepairStepCatalog.TryGetExecutable(stepId, out var step, _locations))
        {
            throw new ArgumentException(
                $"Paso de reparación desconocido o no ejecutable: {stepId}",
                nameof(stepId));
        }

        return await ExecuteAsync(step, dryRun, progress, ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<UpdateRepairResult> ExecuteAsync(
        UpdateRepairStep step,
        bool dryRun,
        IProgress<string>? progress,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(step);

        var started = _clock();
        var stopwatch = Stopwatch.StartNew();

        if (!UpdateRepairStepCatalog.TryGetExecutable(step.Id, out var canonical, _locations))
        {
            var reason = step.InformationalOnly || step.Kind == UpdateRepairStepKind.Guide
                ? "El paso es solo una guía informativa: la app no lo ejecuta."
                : "El paso no está en la lista blanca ejecutable; no se ejecuta.";
            return Failed(step, started, stopwatch, reason);
        }

        var displays = canonical.Commands
            .Select(command => command.Display)
            .ToArray();

        if (dryRun)
        {
            var stamp = UpdateCacheManager.FormatStamp(started);
            var planned = displays
                .Select(display => display.Replace("<fecha>", stamp, StringComparison.Ordinal))
                .ToArray();
            var finished = _clock();
            return new UpdateRepairResult
            {
                StepId = canonical.Id,
                Title = canonical.Title,
                Outcome = UpdateRepairOutcome.DryRun,
                DryRun = true,
                StartedAtUtc = started,
                FinishedAtUtc = finished,
                DurationMilliseconds = stopwatch.ElapsedMilliseconds,
                Commands = planned,
                Summary = $"Simulación: {planned.Length} comando(s) mostrados; no se ejecutó nada.",
                Messages = new[] { "DryRun activo: no se tocaron servicios, carpetas ni archivos." },
            };
        }

        ct.ThrowIfCancellationRequested();

        if (canonical.RequiresAdmin && !_isElevated())
        {
            var finished = _clock();
            var message =
                $"'{canonical.Title}' necesita privilegios de administrador. " +
                "Abre RongoBoostApp como administrador o acepta el aviso de UAC.";
            return new UpdateRepairResult
            {
                StepId = canonical.Id,
                Title = canonical.Title,
                Outcome = UpdateRepairOutcome.RequiresElevation,
                RequiresElevation = true,
                StartedAtUtc = started,
                FinishedAtUtc = finished,
                DurationMilliseconds = stopwatch.ElapsedMilliseconds,
                Commands = displays,
                Messages = new[] { message },
                Summary = "Requiere administrador: no se ejecutó nada.",
                Error = message,
            };
        }

        switch (canonical.Kind)
        {
            case UpdateRepairStepKind.CheckDiskSpace:
                return ExecuteCheckSpace(canonical, started, stopwatch, displays);

            case UpdateRepairStepKind.ResetUpdateCache:
                return ExecuteReset(canonical, started, stopwatch, displays, progress, ct);

            case UpdateRepairStepKind.RestoreCacheBackup:
                return ExecuteRestore(canonical, started, stopwatch, displays, progress, ct);

            case UpdateRepairStepKind.HealthCommand:
                return await ExecuteHealth(canonical, started, stopwatch, displays, progress, ct)
                    .ConfigureAwait(false);

            default:
                return Failed(canonical, started, stopwatch, "Paso informativo: la app no lo ejecuta.");
        }
    }

    private UpdateRepairResult ExecuteCheckSpace(
        UpdateRepairStep step,
        DateTimeOffset started,
        Stopwatch stopwatch,
        IReadOnlyList<string> displays)
    {
        long? free;
        try
        {
            free = _freeSpaceProbe();
        }
        catch (Exception ex)
        {
            return Failed(step, started, stopwatch, "No se pudo leer el espacio libre: " + ex.Message, displays);
        }

        if (free is not long bytes)
        {
            return Failed(step, started, stopwatch, "Sin datos: no se pudo leer el espacio libre.", displays);
        }

        var enough = bytes >= UpdatePrerequisitesEvaluator.RecommendedFreeBytes;
        var summary = enough
            ? $"Espacio libre: {UpdatePrerequisitesEvaluator.FormatBytes(bytes)}."
            : $"Espacio libre insuficiente: {UpdatePrerequisitesEvaluator.FormatBytes(bytes)} " +
              $"(recomendado {UpdatePrerequisitesEvaluator.FormatBytes(UpdatePrerequisitesEvaluator.RecommendedFreeBytes)}).";

        return new UpdateRepairResult
        {
            StepId = step.Id,
            Title = step.Title,
            Outcome = enough ? UpdateRepairOutcome.Succeeded : UpdateRepairOutcome.Failed,
            StartedAtUtc = started,
            FinishedAtUtc = _clock(),
            DurationMilliseconds = stopwatch.ElapsedMilliseconds,
            Commands = displays,
            Messages = new[] { summary },
            Summary = summary,
            Error = enough ? null : summary,
        };
    }

    private UpdateRepairResult ExecuteReset(
        UpdateRepairStep step,
        DateTimeOffset started,
        Stopwatch stopwatch,
        IReadOnlyList<string> displays,
        IProgress<string>? progress,
        CancellationToken ct)
    {
        try
        {
            var manager = new UpdateCacheManager(_fileSystem, _serviceControl, _locations);
            var operation = manager.ResetCache(started, progress, ct);
            var finished = _clock();
            var summary = operation.Succeeded
                ? "Caché renombrada con respaldo .old-<fecha> y servicios reiniciados."
                : "El reinicio de la caché no se completó; revisa los mensajes.";
            return new UpdateRepairResult
            {
                StepId = step.Id,
                Title = step.Title,
                Outcome = operation.Succeeded ? UpdateRepairOutcome.Succeeded : UpdateRepairOutcome.Failed,
                StartedAtUtc = started,
                FinishedAtUtc = finished,
                DurationMilliseconds = stopwatch.ElapsedMilliseconds,
                Commands = displays,
                Messages = operation.Messages,
                Backups = operation.Renames,
                ServiceActions = operation.ServiceActions,
                Summary = summary,
                Error = operation.Succeeded
                    ? null
                    : operation.Renames.FirstOrDefault(item => !item.Succeeded)?.Error ?? summary,
            };
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return Failed(step, started, stopwatch, "Fallo inesperado al reiniciar la caché: " + ex.Message, displays);
        }
    }

    private UpdateRepairResult ExecuteRestore(
        UpdateRepairStep step,
        DateTimeOffset started,
        Stopwatch stopwatch,
        IReadOnlyList<string> displays,
        IProgress<string>? progress,
        CancellationToken ct)
    {
        try
        {
            var manager = new UpdateCacheManager(_fileSystem, _serviceControl, _locations);
            var operation = manager.RestoreLatestBackup(started, progress, ct);
            var finished = _clock();

            if (operation.NothingToRestore)
            {
                return new UpdateRepairResult
                {
                    StepId = step.Id,
                    Title = step.Title,
                    Outcome = UpdateRepairOutcome.NothingToRestore,
                    StartedAtUtc = started,
                    FinishedAtUtc = finished,
                    DurationMilliseconds = stopwatch.ElapsedMilliseconds,
                    Commands = displays,
                    Messages = operation.Messages,
                    Summary = "No hay respaldos .old-<fecha> que restaurar.",
                };
            }

            var summary = operation.Succeeded
                ? "Respaldo restaurado y servicios reiniciados."
                : "La restauración del respaldo no se completó; revisa los mensajes.";
            return new UpdateRepairResult
            {
                StepId = step.Id,
                Title = step.Title,
                Outcome = operation.Succeeded ? UpdateRepairOutcome.Succeeded : UpdateRepairOutcome.Failed,
                StartedAtUtc = started,
                FinishedAtUtc = finished,
                DurationMilliseconds = stopwatch.ElapsedMilliseconds,
                Commands = displays,
                Messages = operation.Messages,
                Backups = operation.Renames,
                ServiceActions = operation.ServiceActions,
                Summary = summary,
                Error = operation.Succeeded
                    ? null
                    : operation.Renames.FirstOrDefault(item => !item.Succeeded)?.Error ?? summary,
            };
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return Failed(step, started, stopwatch, "Fallo inesperado al restaurar el respaldo: " + ex.Message, displays);
        }
    }

    private async Task<UpdateRepairResult> ExecuteHealth(
        UpdateRepairStep step,
        DateTimeOffset started,
        Stopwatch stopwatch,
        IReadOnlyList<string> displays,
        IProgress<string>? progress,
        CancellationToken ct)
    {
        var healthId = step.HealthCommandId;
        if (string.IsNullOrWhiteSpace(healthId) ||
            !HealthCommandCatalog.TryGet(healthId, out var command))
        {
            return Failed(step, started, stopwatch, "El paso no tiene un comando de Salud válido.", displays);
        }

        var execution = await _healthRunner
            .RunAsync(command.Id, progress, ct)
            .ConfigureAwait(false);

        var finished = _clock();
        var health = HealthResult.FromExecution(command, execution, finished);

        UpdateRepairOutcome outcome;
        var summary = string.Empty;
        if (execution.RequiresElevation)
        {
            outcome = UpdateRepairOutcome.RequiresElevation;
            summary = $"'{command.Title}' requiere administrador; no se ejecutó.";
        }
        else if (execution.TimedOut)
        {
            outcome = UpdateRepairOutcome.Failed;
            summary = $"'{command.Title}' agotó el tiempo de espera.";
        }
        else if (execution.ExitCode != 0)
        {
            outcome = UpdateRepairOutcome.Failed;
            summary = $"'{command.Title}' terminó con código {execution.ExitCode}; el detalle está en {command.LogHint}.";
        }
        else
        {
            outcome = UpdateRepairOutcome.Succeeded;
            summary = $"'{command.Title}' terminó con código 0.";
        }

        return new UpdateRepairResult
        {
            StepId = step.Id,
            Title = step.Title,
            Outcome = outcome,
            RequiresElevation = outcome == UpdateRepairOutcome.RequiresElevation,
            StartedAtUtc = started,
            FinishedAtUtc = finished,
            DurationMilliseconds = stopwatch.ElapsedMilliseconds,
            Commands = displays,
            Messages = new[] { summary },
            Health = health,
            Summary = summary,
            Error = outcome == UpdateRepairOutcome.Succeeded ? null : summary,
        };
    }

    private UpdateRepairResult Failed(
        UpdateRepairStep step,
        DateTimeOffset started,
        Stopwatch stopwatch,
        string error,
        IReadOnlyList<string>? commands = null)
    {
        return new UpdateRepairResult
        {
            StepId = step.Id,
            Title = step.Title,
            Outcome = UpdateRepairOutcome.Failed,
            StartedAtUtc = started,
            FinishedAtUtc = _clock(),
            DurationMilliseconds = stopwatch.ElapsedMilliseconds,
            Commands = commands ?? Array.Empty<string>(),
            Messages = new[] { error },
            Summary = error,
            Error = error,
        };
    }

    private long? DefaultFreeSpace()
    {
        try
        {
            var root = Path.GetPathRoot(_locations.WindowsDirectory) ??
                Path.GetPathRoot(Environment.SystemDirectory);
            if (string.IsNullOrWhiteSpace(root))
            {
                return null;
            }

            var drive = new DriveInfo(root);
            return drive.IsReady ? drive.AvailableFreeSpace : null;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
