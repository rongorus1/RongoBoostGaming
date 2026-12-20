using System.Text;

namespace RongoBoost.Core.WindowsUpdate;

/// <summary>Códigos de salida del modo <c>--wu-repair</c>.</summary>
public static class WindowsUpdateRepairExitCodes
{
    /// <summary>Paso completado (o simulación mostrada) y resultado escrito.</summary>
    public const int Success = 0;

    /// <summary>El paso falló o no había respaldo que restaurar; hay resultado.</summary>
    public const int StepFailed = 1;

    /// <summary>Petición, id o ruta no válidos; no se ejecutó nada.</summary>
    public const int InvalidRequest = 2;

    /// <summary>Fallo inesperado al ejecutar o al escribir el resultado.</summary>
    public const int InternalError = 3;

    /// <summary>El paso necesita administrador y el proceso no está elevado (resultado escrito).</summary>
    public const int ElevationRequired = 4;
}

/// <summary>
/// Ejecuta una petición <c>--wu-repair</c> con un ejecutor y almacén
/// inyectables: valida rutas en el proceso (aunque el parser ya lo hizo),
/// borra un resultado viejo, lanza un único paso de la lista blanca, guarda
/// el resultado JSON y deja registro .log si se pidió. Nunca lanza.
/// </summary>
public static class WindowsUpdateRepairCli
{
    /// <summary>Ejecuta la petición y devuelve el código de salida.</summary>
    public static int Run(
        WindowsUpdateCliRequest request,
        IUpdateRepairStepExecutor executor,
        WindowsUpdateResultStore store,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(executor);
        ArgumentNullException.ThrowIfNull(store);

        if (!UpdateRepairStepCatalog.TryGetExecutable(request.StepId, out var step))
        {
            return WindowsUpdateRepairExitCodes.InvalidRequest;
        }

        if (!store.TryResolveResultPath(request.ResultPath, out var resolvedResult))
        {
            return WindowsUpdateRepairExitCodes.InvalidRequest;
        }

        string? logPath = null;
        if (!string.IsNullOrWhiteSpace(request.LogPath) &&
            !store.TryResolveLogPath(request.LogPath, out logPath))
        {
            return WindowsUpdateRepairExitCodes.InvalidRequest;
        }

        // Rechazar reparse antes de cualquier efecto: borrar, crear la raiz,
        // abrir el log o ejecutar. La validacion se repite en cada frontera.
        if (!IsPathChainSafe(store, resolvedResult, logPath) ||
            !store.TryPrepareRootDirectory() ||
            !IsPathChainSafe(store, resolvedResult, logPath))
        {
            return WindowsUpdateRepairExitCodes.InvalidRequest;
        }

        try
        {
            if (!store.TryResolveResultPath(resolvedResult, out _))
            {
                return WindowsUpdateRepairExitCodes.InvalidRequest;
            }

            if (File.Exists(resolvedResult))
            {
                File.Delete(resolvedResult);
            }
        }
        catch (Exception)
        {
            return WindowsUpdateRepairExitCodes.InvalidRequest;
        }

        StreamWriter? log = null;
        try
        {
            IProgress<string>? progress = null;
            if (logPath is not null)
            {
                if (!store.TryResolveLogPath(logPath, out var validatedLog))
                {
                    return WindowsUpdateRepairExitCodes.InvalidRequest;
                }

                log = OpenLog(store, validatedLog);
                progress = new LogProgress(log);
                log.WriteLine(
                    $"=== RongoBoost: reparación de Windows Update ({step.Id}, " +
                    $"dryRun={request.DryRun}) ===");
            }

            if (!IsPathChainSafe(store, resolvedResult, logPath))
            {
                return WindowsUpdateRepairExitCodes.InvalidRequest;
            }

            UpdateRepairResult result;
            try
            {
                result = executor
                    .ExecuteAsync(step, request.DryRun, progress, ct)
                    .GetAwaiter()
                    .GetResult();
            }
            catch (OperationCanceledException)
            {
                var moment = DateTimeOffset.UtcNow;
                result = new UpdateRepairResult
                {
                    StepId = step.Id,
                    Title = step.Title,
                    Outcome = UpdateRepairOutcome.Failed,
                    DryRun = request.DryRun,
                    StartedAtUtc = moment,
                    FinishedAtUtc = moment,
                    Summary = "Ejecución cancelada.",
                    Error = "Ejecución cancelada.",
                    Messages = new[] { "Ejecución cancelada por el usuario." },
                };
            }

            store.Save(result, resolvedResult);

            if (log is not null)
            {
                foreach (var command in result.Commands)
                {
                    log.WriteLine($"[comando] {command}");
                }

                foreach (var message in result.Messages)
                {
                    log.WriteLine($"[mensaje] {message}");
                }

                log.WriteLine(
                    $"[fin] resultado={result.Outcome} duracion={result.DurationMilliseconds}ms " +
                    $"resumen={result.Summary}");
            }

            return MapExitCode(result);
        }
        catch (Exception)
        {
            return WindowsUpdateRepairExitCodes.InternalError;
        }
        finally
        {
            log?.Dispose();
        }
    }

    private static int MapExitCode(UpdateRepairResult result)
    {
        return result.Outcome switch
        {
            UpdateRepairOutcome.Succeeded => WindowsUpdateRepairExitCodes.Success,
            UpdateRepairOutcome.DryRun => WindowsUpdateRepairExitCodes.Success,
            UpdateRepairOutcome.RequiresElevation => WindowsUpdateRepairExitCodes.ElevationRequired,
            _ => WindowsUpdateRepairExitCodes.StepFailed,
        };
    }

    private static bool IsPathChainSafe(
        WindowsUpdateResultStore store,
        string resultPath,
        string? logPath)
    {
        return store.TryResolveResultPath(resultPath, out _) &&
            (logPath is null || store.TryResolveLogPath(logPath, out _));
    }

    private static StreamWriter OpenLog(WindowsUpdateResultStore store, string path)
    {
        if (!store.TryResolveLogPath(path, out var resolved))
        {
            throw new WindowsUpdateResultException(
                "La ruta del registro cruza un punto de reanálisis y no se abre.");
        }

        var directory = Path.GetDirectoryName(resolved);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        if (!store.TryResolveLogPath(resolved, out var validated))
        {
            throw new WindowsUpdateResultException(
                "La ruta del registro cruzó un punto de reanálisis y no se abre.");
        }

        var stream = new FileStream(validated, FileMode.Append, FileAccess.Write, FileShare.Read);
        try
        {
            if (!store.TryResolveLogPath(validated, out _))
            {
                throw new WindowsUpdateResultException(
                    "La ruta del registro cruzó un punto de reanálisis al abrirla.");
            }

            return new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false))
            {
                AutoFlush = true,
            };
        }
        catch (Exception)
        {
            stream.Dispose();
            throw;
        }
    }

    private sealed class LogProgress : IProgress<string>
    {
        private readonly object _gate = new();
        private readonly StreamWriter _writer;

        public LogProgress(StreamWriter writer)
        {
            _writer = writer;
        }

        public void Report(string value)
        {
            lock (_gate)
            {
                try
                {
                    _writer.WriteLine(value);
                }
                catch (Exception ex) when (ex is IOException or ObjectDisposedException)
                {
                    // El registro es auxiliar: si falla, el paso continúa.
                }
            }
        }
    }
}
