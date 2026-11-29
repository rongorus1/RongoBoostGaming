using System.Diagnostics;

namespace RongoBoost.Core.Services;

/// <summary>
/// Desenlace de lanzar el ejecutor elevado. <see cref="Arguments"/> se
/// devuelve siempre para trazabilidad, incluso si el usuario cancela el UAC.
/// </summary>
public sealed record ElevationLaunchResult(
    string Arguments,
    bool Started,
    int? ProcessId = null,
    string? FailureReason = null);

/// <summary>
/// Lanza el ejecutor elevado que aplica un plan ya validado, con el verbo
/// <c>runas</c> de Windows. Es el unico punto del producto que pide UAC.
///
/// Contrato de linea de comandos (fijo, sin rutas sueltas):
/// <code>&lt;exe&gt; --execute-plan "&lt;plan&gt;" --result "&lt;result&gt;"</code>
///
/// No espera a que el ejecutor termine: el llamador decide si espera, lee el
/// archivo de resultado o solo muestra el aviso. Si el usuario cancela el UAC,
/// <see cref="Launch"/> devuelve <c>Started=false</c> con el motivo, sin lanzar.
/// </summary>
public sealed class ElevationLauncher
{
    /// <summary>Argumento que precede a la ruta del plan.</summary>
    public const string PlanArgument = "--execute-plan";

    /// <summary>Argumento que precede a la ruta del informe.</summary>
    public const string ResultArgument = "--result";

    private readonly string? _executablePath;

    /// <summary>
    /// Crea el lanzador. Sin ruta usa el ejecutable del proceso actual
    /// (<see cref="Environment.ProcessPath"/>), que en la app es su propio exe.
    /// </summary>
    public ElevationLauncher(string? executablePath = null)
    {
        _executablePath = string.IsNullOrWhiteSpace(executablePath) ? null : executablePath;
    }

    /// <summary>Ejecutable que se elevara; null si no se pudo determinar.</summary>
    public string? ExecutablePath => _executablePath ?? Environment.ProcessPath;

    /// <summary>
    /// Construye la linea de argumentos con comillas correctas para rutas con
    /// espacios (y comillas internas duplicadas). No incluye el ejecutable.
    /// </summary>
    public static string BuildArguments(string planPath, string resultPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(planPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(resultPath);

        return string.Join(
            " ",
            new[]
            {
                PlanArgument,
                Quote(planPath),
                ResultArgument,
                Quote(resultPath),
            });
    }

    /// <summary>
    /// Pide elevacion para aplicar el plan y deja el informe en
    /// <paramref name="resultPath"/>. No espera al proceso.
    /// </summary>
    public ElevationLaunchResult Launch(string planPath, string resultPath)
    {
        var arguments = BuildArguments(planPath, resultPath);
        var executable = ExecutablePath;

        if (string.IsNullOrWhiteSpace(executable))
        {
            return new ElevationLaunchResult(
                arguments,
                Started: false,
                FailureReason: "No se pudo determinar el ejecutable de la aplicacion.");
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
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            // 1223 = ERROR_CANCELLED: el usuario cerro el UAC. No es un fallo
            // del producto; se informa y no se hace nada.
            return new ElevationLaunchResult(
                arguments,
                Started: false,
                FailureReason: ex.Message);
        }
    }

    /// <summary>Entrecomilla una ruta y duplica las comillas internas.</summary>
    private static string Quote(string value)
    {
        return "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
    }
}
