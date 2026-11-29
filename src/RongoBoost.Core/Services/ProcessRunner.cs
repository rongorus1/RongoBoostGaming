using System.Diagnostics;

namespace RongoBoost.Core.Services;

/// <summary>
/// Ejecucion comun de una herramienta de Windows (<c>sc</c>, <c>dism</c>,
/// <c>takeown</c>, <c>icacls</c>) sin shell, con salida redirigida, ventana
/// oculta y tiempo de espera. Nunca lanza: todo fallo se devuelve como dato.
///
/// Es interno a proposito: es un detalle de implementacion de los servicios,
/// no una utilidad publica del producto.
/// </summary>
internal static class ProcessRunner
{
    /// <summary>
    /// Arranca el proceso con los argumentos dados y espera como maximo el
    /// tiempo indicado. Si expira, intenta terminar el arbol de procesos y
    /// devuelve <see cref="ProcessRunResult.TimedOut"/>.
    /// </summary>
    public static ProcessRunResult Run(string fileName, string arguments, TimeSpan timeout)
    {
        var effective = timeout > TimeSpan.Zero ? timeout : TimeSpan.FromSeconds(30);
        var stopwatch = Stopwatch.StartNew();

        try
        {
            var startInfo = new ProcessStartInfo(fileName, arguments)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };

            using var process = new Process { StartInfo = startInfo };
            if (!process.Start())
            {
                stopwatch.Stop();
                return new ProcessRunResult
                {
                    Launched = false,
                    Error = $"No se pudo arrancar {fileName}.",
                    Duration = stopwatch.Elapsed,
                };
            }

            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();

            var milliseconds = (int)Math.Clamp(effective.TotalMilliseconds, 1d, int.MaxValue);
            if (!process.WaitForExit(milliseconds))
            {
                TryKill(process);
                stopwatch.Stop();
                return new ProcessRunResult
                {
                    Launched = true,
                    TimedOut = true,
                    ExitCode = -1,
                    Output = Complete(stdout),
                    Error = Complete(stderr),
                    Duration = stopwatch.Elapsed,
                };
            }

            // Segunda espera sin limite: cierra los flujos redirigidos.
            process.WaitForExit();
            stopwatch.Stop();
            return new ProcessRunResult
            {
                Launched = true,
                ExitCode = process.ExitCode,
                Output = Complete(stdout),
                Error = Complete(stderr),
                Duration = stopwatch.Elapsed,
            };
        }
        catch (Exception ex)
        {
            stopwatch.Stop();
            return new ProcessRunResult
            {
                Launched = false,
                Error = ex.Message,
                Duration = stopwatch.Elapsed,
            };
        }
    }

    private static void TryKill(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
            process.WaitForExit(5000);
        }
        catch (Exception)
        {
            // Si ya termino o no se puede terminar, el resultado sigue siendo
            // "agotado": la operacion no se da por buena.
        }
    }

    private static string Complete(Task<string> task)
    {
        try
        {
            return task.GetAwaiter().GetResult() ?? string.Empty;
        }
        catch (Exception)
        {
            return string.Empty;
        }
    }
}

/// <summary>Resultado crudo de un proceso: salida, error, codigo y duracion.</summary>
internal sealed record ProcessRunResult
{
    public bool Launched { get; init; }

    public bool TimedOut { get; init; }

    public int ExitCode { get; init; } = -1;

    public string Output { get; init; } = string.Empty;

    public string Error { get; init; } = string.Empty;

    public TimeSpan Duration { get; init; }
}
