using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;
using RongoBoost.App.Cli;
using RongoBoost.Core.Models;
using RongoBoost.Core.Safety;
using RongoBoost.Core.Services;

namespace RongoBoost.App.Services;

/// <summary>Desenlace de aplicar un plan desde la interfaz.</summary>
public enum PlanRunStatus
{
    /// <summary>El plan se ejecutó (real o simulado) y hay informe.</summary>
    Completed,

    /// <summary>El UAC se canceló o el ejecutable no se pudo lanzar.</summary>
    LaunchFailed,

    /// <summary>El usuario dejó de esperar el informe elevado.</summary>
    Cancelled,

    /// <summary>El proceso elevado no dejó informe dentro del plazo.</summary>
    TimedOut,

    /// <summary>Fallo inesperado durante la ejecución o la lectura del informe.</summary>
    Failed,
}

/// <summary>
/// Resultado de una pasada lanzada desde la interfaz. Incluye el informe, el
/// espacio libre medido antes y después, y un mensaje listo para mostrar.
/// </summary>
public sealed record PlanRunResult
{
    /// <summary>Cómo terminó la pasada.</summary>
    public required PlanRunStatus Status { get; init; }

    /// <summary>Informe del ejecutor; null si no se llegó a completar.</summary>
    public CleanReport? Report { get; init; }

    /// <summary>Espacio libre antes, en GB.</summary>
    public double FreeBeforeGb { get; init; }

    /// <summary>Espacio libre después, en GB (igual que antes si no se midió).</summary>
    public double FreeAfterGb { get; init; }

    /// <summary>Mensaje para el usuario; null solo si todo fue bien.</summary>
    public string? Error { get; init; }

    /// <summary>True solo si hay informe que mostrar.</summary>
    public bool IsSuccess => Status == PlanRunStatus.Completed && Report is not null;
}

/// <summary>
/// Aplica un plan validado desde la interfaz, compartido por Limpiar y
/// Avanzado. Encapsula las dos rutas posibles:
///
/// - Sin privilegios: escribe el plan en una carpeta temporal, lanza el propio
///   ejecutable con UAC mediante <see cref="ElevationLauncher"/>, espera el
///   informe JSON (sondeo de 1 s, límite derivado de
///   <see cref="DeepCleanOptions.Timeout"/> más un margen, cancelable) y lo lee.
/// - Ya elevada: ejecuta <see cref="PlanExecutor"/> en este proceso.
///
/// En ambos casos mide el espacio libre antes y después, escribe el registro
/// de la pasada y añade la fila del historial. Nunca lanza: devuelve un
/// <see cref="PlanRunResult"/> con el desenlace.
///
/// Nota sobre la fase profunda: el contrato base de
/// <see cref="ElevationLauncher.Launch"/> solo lleva plan e informe. Cuando el
/// plan pide DISM o takeown, este servicio antepone esos modificadores
/// (<c>--deep-dism</c>, <c>--takeown</c>) al mismo ejecutable, que ya los
/// interpreta en <see cref="CliParser"/>; no se modifica Core.
/// </summary>
public sealed class PlanRunner
{
    private const double BytesPerGb = 1024d * 1024d * 1024d;

    /// <summary>
    /// Piso del tiempo de espera del informe elevado. DISM puede tardar sus
    /// 30 minutos completos (<see cref="DeepCleanOptions.Timeout"/> por
    /// defecto) y, además, el proceso debe borrar el contenido de
    /// Windows.old, medir el disco y escribir el informe. Con 45 minutos la
    /// espera nunca rinde antes que la propia limpieza profunda.
    /// </summary>
    private static readonly TimeSpan MinimumResultTimeout = TimeSpan.FromMinutes(45);

    /// <summary>
    /// Margen añadido a <see cref="DeepCleanOptions.Timeout"/> para cubrir el
    /// cierre del proceso elevado: borrado previo, medición de disco y
    /// escritura del informe. Solo desplaza el límite si la fase profunda se
    /// configura con un tiempo mayor que el habitual.
    /// </summary>
    private static readonly TimeSpan ResultTimeoutMargin = TimeSpan.FromMinutes(10);

    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(1);

    private readonly AppServices _services;

    private CancellationTokenSource? _waitCancellation;

    /// <summary>Crea el ejecutor con los servicios de la app.</summary>
    public PlanRunner(AppServices services)
    {
        ArgumentNullException.ThrowIfNull(services);
        _services = services;
    }

    /// <summary>True mientras se espera el informe del proceso elevado.</summary>
    public bool IsWaiting { get; private set; }

    /// <summary>Deja de esperar el informe elevado. No cancela la limpieza en sí.</summary>
    public void CancelWait()
    {
        try
        {
            _waitCancellation?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // La espera ya había terminado; no hay nada que cancelar.
        }
    }

    /// <summary>
    /// Aplica el plan y devuelve el desenlace. <paramref name="deepClean"/>
    /// solo se usa en modo real y cuando el plan lo permite; en simulación se
    /// ignora, igual que en <see cref="PlanExecutor"/>.
    /// </summary>
    public async Task<PlanRunResult> RunAsync(
        CleanPlan plan,
        IReadOnlyList<GroupDefinition> groups,
        DeepCleanOptions? deepClean,
        Action<string>? progress)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(groups);

        var freeBeforeGb = MeasureFreeGb();
        try
        {
            CleanReport report;
            double freeAfterGb;

            if (_services.IsElevated)
            {
                progress?.Invoke(plan.DryRun ? "Simulando la limpieza…" : "Limpiando…");

                var executor = new PlanExecutor(_services.Cleaner);
                report = await Task.Run(() => executor.Execute(
                    plan,
                    groups,
                    options: null,
                    resultPath: null,
                    logDirectory: null,
                    historyPath: null,
                    freeBeforeGb: freeBeforeGb,
                    freeAfterGb: 0,
                    deepClean: deepClean)).ConfigureAwait(true);

                freeAfterGb = MeasureFreeGb();
                WritePassLog(plan, report, freeBeforeGb, freeAfterGb);
            }
            else
            {
                var workspace = CreateWorkspace();
                try
                {
                    var planPath = Path.Combine(workspace, "plan.json");
                    var resultPath = Path.Combine(workspace, "result.json");

                    PlanSerializer.Save(plan, planPath);

                    progress?.Invoke("Solicitando permiso de administrador…");
                    var launch = Launch(planPath, resultPath, deepClean);
                    if (!launch.Started)
                    {
                        var reason = string.IsNullOrWhiteSpace(launch.FailureReason)
                            ? "permiso denegado"
                            : launch.FailureReason;

                        return new PlanRunResult
                        {
                            Status = PlanRunStatus.LaunchFailed,
                            FreeBeforeGb = freeBeforeGb,
                            FreeAfterGb = freeBeforeGb,
                            Error = "No se inició el proceso elevado: " + reason + ". No se borró nada.",
                        };
                    }

                    progress?.Invoke("Esperando al proceso elevado…");
                    var resultTimeout = ResolveResultTimeout(deepClean);
                    var outcome = await WaitForResultAsync(resultPath, resultTimeout).ConfigureAwait(true);
                    if (outcome != WaitOutcome.Completed)
                    {
                        return new PlanRunResult
                        {
                            Status = outcome == WaitOutcome.TimedOut
                                ? PlanRunStatus.TimedOut
                                : PlanRunStatus.Cancelled,
                            FreeBeforeGb = freeBeforeGb,
                            FreeAfterGb = freeBeforeGb,
                            Error = outcome == WaitOutcome.TimedOut
                                ? "El proceso elevado no devolvió el informe en " +
                                  resultTimeout.TotalMinutes.ToString("0", CultureInfo.InvariantCulture) +
                                  " minutos. Revisa si el UAC quedó pendiente y consulta el registro; " +
                                  "si DISM seguía en marcha, puede terminar en segundo plano y todavía no hay resultado."
                                : "Se dejó de esperar el informe. Si la limpieza seguía en marcha, " +
                                  "puede terminar en segundo plano: consúltalo en el historial o en el registro.",
                        };
                    }

                    freeAfterGb = MeasureFreeGb();
                    report = ReadReport(resultPath);
                }
                finally
                {
                    CleanupWorkspace(workspace);
                }
            }

            AppendHistory(plan, report, freeBeforeGb, freeAfterGb);

            return new PlanRunResult
            {
                Status = PlanRunStatus.Completed,
                Report = report,
                FreeBeforeGb = freeBeforeGb,
                FreeAfterGb = freeAfterGb,
            };
        }
        catch (Exception ex)
        {
            // Frontera de la interfaz: cualquier fallo se devuelve como dato.
            return new PlanRunResult
            {
                Status = PlanRunStatus.Failed,
                FreeBeforeGb = freeBeforeGb,
                FreeAfterGb = freeBeforeGb,
                Error = "La operación no se pudo completar: " + ex.Message,
            };
        }
    }

    /// <summary>Espacio libre del disco del sistema, en GB; 0 si no se puede leer.</summary>
    public static double MeasureFreeGb()
    {
        try
        {
            var root = Path.GetPathRoot(Environment.SystemDirectory);
            if (string.IsNullOrWhiteSpace(root))
            {
                return 0;
            }

            var drive = new DriveInfo(root);
            return drive.IsReady
                ? Math.Round(drive.AvailableFreeSpace / BytesPerGb, 2)
                : 0;
        }
        catch (Exception)
        {
            // DriveInfo puede lanzar con discos desconectados; es informativo.
            return 0;
        }
    }

    /// <summary>
    /// Lanza el ejecutable elevado. Sin fase profunda se usa el lanzador de
    /// Core tal cual; con ella se añaden los modificadores que el CLI ya
    /// admite, porque el contrato base del lanzador no los transporta.
    /// </summary>
    private ElevationLaunchResult Launch(
        string planPath,
        string resultPath,
        DeepCleanOptions? deepClean)
    {
        var runDism = deepClean?.RunDism == true;
        var takeOwnership = deepClean?.TakeOwnershipForWindowsOld == true;

        if (!runDism && !takeOwnership)
        {
            return _services.Launcher.Launch(planPath, resultPath);
        }

        var arguments = ElevationLauncher.BuildArguments(planPath, resultPath)
            + (runDism ? " " + CliParser.DeepDismArgument : string.Empty)
            + (takeOwnership ? " " + CliParser.TakeOwnershipArgument : string.Empty);

        var executable = _services.Launcher.ExecutablePath;
        if (string.IsNullOrWhiteSpace(executable))
        {
            return new ElevationLaunchResult(
                arguments,
                Started: false,
                FailureReason: "No se pudo determinar el ejecutable de la aplicación.");
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = executable,
            Arguments = arguments,
            UseShellExecute = true,
            Verb = "runas",
        };

        try
        {
            using var process = Process.Start(startInfo);
            return new ElevationLaunchResult(arguments, Started: true, ProcessId: process?.Id);
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            return new ElevationLaunchResult(arguments, Started: false, FailureReason: ex.Message);
        }
    }

    /// <summary>
    /// Calcula cuánto esperar el informe elevado: el límite configurado para
    /// la fase profunda más <see cref="ResultTimeoutMargin"/>, con
    /// <see cref="MinimumResultTimeout"/> como piso. Sin fase profunda se usa
    /// el piso: un borrado grande también puede tardar.
    /// </summary>
    private static TimeSpan ResolveResultTimeout(DeepCleanOptions? deepClean)
    {
        if (deepClean is null)
        {
            return MinimumResultTimeout;
        }

        var derived = deepClean.Timeout + ResultTimeoutMargin;
        return derived > MinimumResultTimeout ? derived : MinimumResultTimeout;
    }

    /// <summary>
    /// Espera a que el ejecutor elevado deje el informe. No bloquea la
    /// interfaz: sondea con <see cref="Task.Delay"/> y solo se interrumpe si el
    /// usuario pulsa "Cancelar espera" (<see cref="CancelWait"/>); el límite de
    /// tiempo no mata ni cancela el proceso elevado, que sigue trabajando.
    /// </summary>
    private async Task<WaitOutcome> WaitForResultAsync(string resultPath, TimeSpan timeout)
    {
        using var cancellation = new CancellationTokenSource();
        _waitCancellation = cancellation;
        IsWaiting = true;

        var clock = Stopwatch.StartNew();
        try
        {
            while (clock.Elapsed < timeout)
            {
                if (File.Exists(resultPath))
                {
                    return WaitOutcome.Completed;
                }

                await Task.Delay(PollInterval, cancellation.Token).ConfigureAwait(true);
            }

            return File.Exists(resultPath) ? WaitOutcome.Completed : WaitOutcome.TimedOut;
        }
        catch (OperationCanceledException)
        {
            return WaitOutcome.Cancelled;
        }
        finally
        {
            _waitCancellation = null;
            IsWaiting = false;
        }
    }

    private static string CreateWorkspace()
    {
        var directory = Path.Combine(
            PlanWorkspacePaths.DefaultRoot,
            PlanWorkspacePaths.WorkspacePrefix + Guid.NewGuid().ToString("N"));

        Directory.CreateDirectory(directory);
        return directory;
    }

    private static void CleanupWorkspace(string? directory)
    {
        if (string.IsNullOrWhiteSpace(directory))
        {
            return;
        }

        try
        {
            Directory.Delete(directory!, recursive: true);
        }
        catch (Exception)
        {
            // Un proceso elevado lento puede seguir escribiendo: se deja que
            // el sistema limpie la carpeta temporal.
        }
    }

    private static CleanReport ReadReport(string resultPath)
    {
        string json;
        try
        {
            json = File.ReadAllText(resultPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException(
                "No se pudo leer el informe del proceso elevado: " + ex.Message,
                ex);
        }

        try
        {
            return JsonSerializer.Deserialize<CleanReport>(json)
                ?? throw new InvalidOperationException("El informe del proceso elevado está vacío.");
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException(
                "El informe del proceso elevado no es válido: " + ex.Message,
                ex);
        }
    }

    private void AppendHistory(CleanPlan plan, CleanReport report, double freeBeforeGb, double freeAfterGb)
    {
        try
        {
            _services.History.Append(new HistoryEntry
            {
                Timestamp = DateTime.Now,
                DryRun = plan.DryRun,
                FreeBeforeGb = Math.Round(freeBeforeGb, 3),
                FreeAfterGb = Math.Round(freeAfterGb, 3),
                FreedGb = Math.Round(report.TotalFreedBytes / BytesPerGb, 3),
                Groups = report.Results.Count,
            });
        }
        catch (Exception)
        {
            // El historial es informativo: si el CSV no se puede escribir, la
            // limpieza sigue siendo válida.
        }
    }

    /// <summary>
    /// Registro de la pasada cuando la ejecución ocurre en este mismo proceso.
    /// En el camino elevado por CLI el registro lo escribe <see cref="PlanExecutor"/>.
    /// </summary>
    private void WritePassLog(CleanPlan plan, CleanReport report, double freeBeforeGb, double freeAfterGb)
    {
        using var log = new RunLog(_services.LogDirectory);
        log.WriteLine("== RongoBoost: ejecucion de plan (interfaz) ==");
        log.WriteLine(
            "Plan",
            FormattableString.Invariant(
                $"version={plan.Version} dryRun={plan.DryRun} allowProtected={plan.AllowProtected} ids={plan.GroupIds.Length}"));
        log.WriteLine(
            "Disco",
            FormattableString.Invariant(
                $"libreAntesGB={freeBeforeGb:0.###} libreDespuesGB={freeAfterGb:0.###}"));
        log.WriteLine(
            "Totales",
            FormattableString.Invariant(
                $"grupos={report.Results.Count} ok={report.OkCount} protegidos={report.ProtectedCount} omitidos={report.SkippedCount} liberadoBytes={report.TotalFreedBytes}"));

        if (report.DeepClean is { } deep)
        {
            log.WriteLine(
                "Profundo",
                FormattableString.Invariant(
                    $"parados={deep.ServicesStopped.Count} iniciados={deep.ServicesStarted.Count} propiedad={deep.Ownership.Count} dism={(deep.Dism is null ? "no" : deep.Dism.Succeeded ? "ok" : "fallo")}"));
        }

        foreach (var result in report.Results)
        {
            log.WriteLine(
                $"[{result.Status}] {result.GroupId}",
                FormattableString.Invariant(
                    $"freed={result.FreedBytes} deleted={result.DeletedCount} failed={result.FailedCount} skipped={result.SkippedCount}"));
        }

        log.WriteLine("Fin de la ejecucion");
    }

    private enum WaitOutcome
    {
        Completed,
        TimedOut,
        Cancelled,
    }
}
