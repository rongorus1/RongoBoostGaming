using RongoBoost.Core.Models;

namespace RongoBoost.Core.Services;

/// <summary>
/// Contrato de control de servicios de Windows. Existe para que el ejecutor
/// pueda recibir un doble en las pruebas y para no acoplar el plan a
/// <c>sc.exe</c>.
/// </summary>
public interface IServiceControl
{
    /// <summary>Para los servicios indicados y devuelve un resultado por servicio.</summary>
    IReadOnlyList<ServiceControlResult> Stop(string[] serviceNames);

    /// <summary>Arranca los servicios indicados y devuelve un resultado por servicio.</summary>
    IReadOnlyList<ServiceControlResult> Start(string[] serviceNames);
}

/// <summary>
/// Para y arranca servicios de Windows invocando <c>sc.exe</c> directamente
/// (sin PowerShell, sin shell y sin paquetes).
///
/// Reglas:
/// - Ventana oculta, sin shell, salida y error redirigidos.
/// - Tiempo de espera por servicio (30 s por defecto). Si expira, se intenta
///   terminar <c>sc.exe</c> y el servicio se informa como fallo.
/// - Nunca lanza: cada servicio termina con su propio
///   <see cref="ServiceControlResult"/>.
/// - Un servicio que ya estaba parado se informa como
///   <see cref="ServiceOperationStatus.NotRunning"/>, no como error.
/// - Un servicio que ya estaba arrancado al arrancarlo se informa como
///   <see cref="ServiceOperationStatus.Ok"/>: el estado buscado ya se cumplia.
/// </summary>
public sealed class ServiceControl : IServiceControl
{
    /// <summary>Tiempo de espera por defecto de cada accion sobre un servicio.</summary>
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(30);

    private const string ToolFileName = "sc.exe";

    // Codigos Win32 que sc.exe devuelve en el flujo de salida y, en su caso,
    // como codigo de salida. Son estables entre idiomas.
    private const int ErrorServiceNotActive = 1062;
    private const int ErrorServiceAlreadyRunning = 1056;

    private readonly TimeSpan _timeout;

    /// <summary>
    /// Crea el control con el tiempo de espera indicado. Un valor no positivo
    /// usa <see cref="DefaultTimeout"/>.
    /// </summary>
    public ServiceControl(TimeSpan? timeout = null)
    {
        _timeout = timeout is { } value && value > TimeSpan.Zero ? value : DefaultTimeout;
    }

    /// <summary>Tiempo de espera efectivo por servicio.</summary>
    public TimeSpan Timeout => _timeout;

    /// <summary>
    /// Argumentos de <c>sc.exe</c> para una accion y un servicio. Es puro y
    /// testeable: no ejecuta nada. La accion se normaliza a minusculas y el
    /// nombre va entre comillas para admitir nombres con espacios.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">La accion no es stop ni start.</exception>
    public static string BuildScArguments(string action, string serviceName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(action);
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceName);

        var normalized = action.Trim().ToLowerInvariant();
        if (normalized is not ("stop" or "start"))
        {
            throw new ArgumentOutOfRangeException(
                nameof(action),
                action,
                "La accion debe ser 'stop' o 'start'.");
        }

        return $"{normalized} \"{serviceName.Trim()}\"";
    }

    /// <inheritdoc />
    public IReadOnlyList<ServiceControlResult> Stop(string[] serviceNames)
    {
        return Run("stop", serviceNames);
    }

    /// <inheritdoc />
    public IReadOnlyList<ServiceControlResult> Start(string[] serviceNames)
    {
        return Run("start", serviceNames);
    }

    private IReadOnlyList<ServiceControlResult> Run(string action, string[] serviceNames)
    {
        if (serviceNames is null || serviceNames.Length == 0)
        {
            return Array.Empty<ServiceControlResult>();
        }

        var results = new List<ServiceControlResult>(serviceNames.Length);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in serviceNames)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                continue;
            }

            var name = raw.Trim();
            if (!seen.Add(name))
            {
                continue;
            }

            results.Add(RunOne(action, name));
        }

        return results;
    }

    private ServiceControlResult RunOne(string action, string serviceName)
    {
        try
        {
            var run = ProcessRunner.Run(
                ToolFileName,
                BuildScArguments(action, serviceName),
                _timeout);

            return Interpret(action, serviceName, run);
        }
        catch (Exception ex)
        {
            // Nunca lanzar: un fallo inesperado tambien es un resultado.
            return new ServiceControlResult
            {
                ServiceName = serviceName,
                Status = ServiceOperationStatus.Failed,
                Message = "error inesperado: " + ex.Message,
            };
        }
    }

    private static ServiceControlResult Interpret(
        string action,
        string serviceName,
        ProcessRunResult run)
    {
        if (!run.Launched)
        {
            return new ServiceControlResult
            {
                ServiceName = serviceName,
                Status = ServiceOperationStatus.Failed,
                Message = "no se pudo ejecutar sc.exe" +
                    (string.IsNullOrWhiteSpace(run.Error) ? string.Empty : ": " + run.Error),
            };
        }

        var combined = run.Output + "\n" + run.Error;

        if (run.TimedOut)
        {
            return new ServiceControlResult
            {
                ServiceName = serviceName,
                Status = ServiceOperationStatus.Failed,
                ExitCode = run.ExitCode,
                Message = $"tiempo de espera agotado ({run.Duration.TotalSeconds:0} s)",
            };
        }

        var reportedFailure = combined.Contains("FAILED", StringComparison.OrdinalIgnoreCase);

        if (action == "stop")
        {
            if (run.ExitCode == ErrorServiceNotActive ||
                combined.Contains(ErrorServiceNotActive.ToString(), StringComparison.Ordinal))
            {
                return new ServiceControlResult
                {
                    ServiceName = serviceName,
                    Status = ServiceOperationStatus.NotRunning,
                    ExitCode = run.ExitCode,
                    Message = "el servicio no estaba en ejecucion",
                };
            }

            if (run.ExitCode == 0 && !reportedFailure)
            {
                return new ServiceControlResult
                {
                    ServiceName = serviceName,
                    Status = ServiceOperationStatus.Ok,
                    ExitCode = 0,
                };
            }
        }
        else
        {
            if (run.ExitCode == 0 && !reportedFailure)
            {
                return new ServiceControlResult
                {
                    ServiceName = serviceName,
                    Status = ServiceOperationStatus.Ok,
                    ExitCode = 0,
                };
            }

            if (run.ExitCode == ErrorServiceAlreadyRunning ||
                combined.Contains(ErrorServiceAlreadyRunning.ToString(), StringComparison.Ordinal))
            {
                return new ServiceControlResult
                {
                    ServiceName = serviceName,
                    Status = ServiceOperationStatus.Ok,
                    ExitCode = run.ExitCode,
                    Message = "el servicio ya estaba en ejecucion",
                };
            }
        }

        return new ServiceControlResult
        {
            ServiceName = serviceName,
            Status = ServiceOperationStatus.Failed,
            ExitCode = run.ExitCode,
            Message = Summarize(combined),
        };
    }

    /// <summary>Ultima linea no vacia de la salida, recortada para el informe.</summary>
    private static string? Summarize(string text)
    {
        var line = text
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .LastOrDefault();

        if (string.IsNullOrWhiteSpace(line))
        {
            return null;
        }

        return line.Length <= 300 ? line : line[..300];
    }
}
