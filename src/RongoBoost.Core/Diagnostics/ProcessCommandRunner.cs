using System.Diagnostics;
using System.Text;

namespace RongoBoost.Core.Diagnostics;

/// <summary>
/// Ejecutor real: arranca el programa sin shell, con ventana oculta, salida
/// redirigida en UTF-8 (<c>pnputil</c> declara utf-8 en su XML) y tiempo de
/// espera. Nunca lanza: los fallos se devuelven como dato.
/// </summary>
internal sealed class ProcessCommandRunner : ICommandRunner
{
    public CommandResult Run(string fileName, string arguments, TimeSpan timeout)
    {
        var effective = timeout > TimeSpan.Zero ? timeout : TimeSpan.FromSeconds(20);
        try
        {
            var startInfo = new ProcessStartInfo(fileName, arguments)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };

            using var process = new Process { StartInfo = startInfo };
            if (!process.Start())
            {
                return new CommandResult
                {
                    Started = false,
                    Error = $"No se pudo arrancar {fileName}.",
                };
            }

            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();

            var milliseconds = (int)Math.Clamp(effective.TotalMilliseconds, 1d, int.MaxValue);
            if (!process.WaitForExit(milliseconds))
            {
                TryKill(process);
                return new CommandResult
                {
                    Started = true,
                    TimedOut = true,
                    Output = Complete(stdout),
                    Error = Complete(stderr),
                };
            }

            // Segunda espera sin limite: cierra los flujos redirigidos.
            process.WaitForExit();
            return new CommandResult
            {
                Started = true,
                ExitCode = process.ExitCode,
                Output = Complete(stdout),
                Error = Complete(stderr),
            };
        }
        catch (Exception ex)
        {
            return new CommandResult
            {
                Started = false,
                Error = ex.Message,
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
            // Si ya termino, el resultado sigue siendo "agotado".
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
