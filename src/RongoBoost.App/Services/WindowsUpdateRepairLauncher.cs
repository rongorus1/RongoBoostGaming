using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using RongoBoost.Core.Diagnostics;
using RongoBoost.Core.WindowsUpdate;

namespace RongoBoost.App.Services;

/// <summary>
/// Ejecuta el modo <c>--wu-repair</c> sin abrir ventana: valida la petición
/// contra la lista blanca, lanza el ejecutor real (un único paso; nunca el
/// plan entero) y deja el resultado JSON y el registro .log bajo
/// <c>%LOCALAPPDATA%\RongoBoostApp\windows-update</c>.
///
/// La lógica de validación, ejecución y códigos de salida vive en Core
/// (<see cref="WindowsUpdateRepairCli"/>) para poder probarla sin WPF; aquí
/// solo se conectan las dependencias reales del producto.
/// </summary>
public static class WindowsUpdateRepairLauncher
{
    /// <summary>Ejecuta la petición con el ejecutor y almacén reales. Nunca lanza.</summary>
    public static int Run(WindowsUpdateCliRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        try
        {
            var executor = new UpdateRepairExecutor();
            var store = new WindowsUpdateResultStore();
            return WindowsUpdateRepairCli.Run(request, executor, store, CancellationToken.None);
        }
        catch (Exception)
        {
            return WindowsUpdateRepairExitCodes.InternalError;
        }
    }
}

/// <summary>
/// Ejecutor de pasos de Windows Update para la interfaz.
///
/// - DryRun se resuelve en memoria con el ejecutor de Core en modo simulación:
///   devuelve los comandos con la fecha propuesta sin tocar nada ni pedir UAC.
/// - La ejecución real nunca se hace en este proceso: se lanza el propio
///   ejecutable con <c>--wu-repair &lt;id&gt; --result &lt;json&gt; --log &lt;log&gt;</c>
///   y el verbo <c>runas</c>, un único paso por confirmación del usuario.
///   Después se lee el resultado JSON que deja el proceso elevado.
///
/// La elevación solo se pide dentro de <see cref="ExecuteAsync"/> cuando el
/// coordinador ya recibió la confirmación explícita del paso.
/// </summary>
public sealed class WindowsUpdateElevatedExecutor : IUpdateRepairStepExecutor
{
    /// <summary>
    /// Margen máximo de espera del ayudante elevado. DISM y SFC pueden tardar
    /// decenas de minutos; si se agota, se informa sin matar al proceso.
    /// </summary>
    public static readonly TimeSpan DefaultWaitLimit = TimeSpan.FromMinutes(90);

    private const int ErrorCancelled = 1223;

    private readonly WindowsUpdateResultStore _store;
    private readonly string? _executablePath;
    private readonly TimeSpan _waitLimit;
    private readonly IUpdateRepairStepExecutor _dryRunExecutor;

    /// <summary>Crea el ejecutor con almacén, ruta y límite opcionales.</summary>
    public WindowsUpdateElevatedExecutor(
        WindowsUpdateResultStore? store = null,
        string? executablePath = null,
        TimeSpan? waitLimit = null,
        IUpdateRepairStepExecutor? dryRunExecutor = null)
    {
        _store = store ?? new WindowsUpdateResultStore();
        _executablePath = string.IsNullOrWhiteSpace(executablePath) ? null : executablePath;
        _waitLimit = waitLimit is { } limit && limit > TimeSpan.Zero ? limit : DefaultWaitLimit;
        _dryRunExecutor = dryRunExecutor ?? new UpdateRepairExecutor();
    }

    /// <inheritdoc />
    public async Task<UpdateRepairResult> ExecuteAsync(
        UpdateRepairStep step,
        bool dryRun,
        IProgress<string>? progress,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(step);

        if (dryRun)
        {
            // El ejecutor de Core en modo DryRun no llama a ningún colaborador.
            return await _dryRunExecutor
                .ExecuteAsync(step, dryRun: true, progress, ct)
                .ConfigureAwait(false);
        }

        if (!UpdateRepairStepCatalog.TryGetExecutable(step.Id, out var canonical))
        {
            return Failure(step, "El paso no está en la lista blanca ejecutable; no se ejecutó.");
        }

        var displays = canonical.Commands.Select(command => command.Display).ToArray();
        var executable = _executablePath ?? Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(executable) ||
            !HealthHostIdentity.IsAcceptedExecutable(executable))
        {
            return Failure(
                canonical,
                "No se pudo identificar el ejecutable de la aplicación (RongoBoost.exe o " +
                "RongoBoost.App.exe) para pedir la elevación. Abre RongoBoost y reintenta.",
                displays);
        }

        var resultPath = _store.CreateResultPath();
        var logPath = Path.Combine(
            _store.RootDirectory,
            "wu-repair-" + Guid.NewGuid().ToString("N")[..12] + ".log");
        var arguments = BuildArguments(canonical.Id, resultPath, logPath);
        var startInfo = new ProcessStartInfo
        {
            FileName = executable,
            Arguments = arguments,
            UseShellExecute = true,
            Verb = "runas",
        };

        progress?.Report(
            $"Solicitando permisos de administrador (UAC) para «{canonical.Title}»…");

        Process? process;
        try
        {
            process = Process.Start(startInfo);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorCancelled)
        {
            return Failure(
                canonical,
                "Windows no concedió permisos de administrador porque se cerró el aviso de " +
                "UAC. No se ejecutó el paso.",
                displays);
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            return Failure(
                canonical,
                "No se pudo iniciar el ayudante elevado: " + ex.Message,
                displays);
        }

        if (process is null)
        {
            return Failure(
                canonical,
                "Windows no devolvió ningún proceso al pedir la elevación.",
                displays);
        }

        progress?.Report($"Ejecutando «{canonical.Title}» con permisos de administrador…");

        int exitCode;
        using (process)
        {
            // La cancelación de la sesión se atiende entre pasos: un paso ya
            // lanzado no se abandona a medias ni se mata el proceso elevado.
            using var limit = new CancellationTokenSource(_waitLimit);
            try
            {
                await process.WaitForExitAsync(limit.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return Failure(
                    canonical,
                    $"El ayudante elevado no terminó en {_waitLimit.TotalMinutes:0} minutos; " +
                    $"puede seguir ejecutándose. El resultado quedará en {resultPath}.",
                    displays);
            }

            exitCode = ReadExitCode(process);
        }

        UpdateRepairResult? loaded;
        try
        {
            loaded = await Task.Run(() => _store.TryLoad(resultPath)).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            return Failure(
                canonical,
                "No se pudo leer el resultado del ayudante elevado: " + ex.Message,
                displays);
        }

        if (loaded is null)
        {
            return Failure(
                canonical,
                $"El ayudante terminó con código {exitCode} sin un resultado válido. " +
                $"Revisa si el paso llegó a ejecutarse y el registro {logPath}.",
                displays);
        }

        progress?.Report(
            $"Paso «{loaded.Title}»: {loaded.Summary} (registro: {logPath})");
        return loaded;
    }

    private static string BuildArguments(string stepId, string resultPath, string logPath)
    {
        return string.Join(
            " ",
            new[]
            {
                WindowsUpdateCliParser.RepairArgument,
                stepId,
                WindowsUpdateCliParser.ResultArgument,
                Quote(resultPath),
                WindowsUpdateCliParser.LogArgument,
                Quote(logPath),
            });
    }

    private static int ReadExitCode(Process process)
    {
        try
        {
            return process.ExitCode;
        }
        catch (InvalidOperationException)
        {
            return -1;
        }
    }

    private static string Quote(string value)
    {
        return "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
    }

    private static UpdateRepairResult Failure(
        UpdateRepairStep step,
        string message,
        IReadOnlyList<string>? commands = null)
    {
        var moment = DateTimeOffset.UtcNow;
        return new UpdateRepairResult
        {
            StepId = step.Id,
            Title = step.Title,
            Outcome = UpdateRepairOutcome.Failed,
            StartedAtUtc = moment,
            FinishedAtUtc = moment,
            Commands = commands ?? Array.Empty<string>(),
            Messages = new[] { message },
            Summary = message,
            Error = message,
        };
    }
}
