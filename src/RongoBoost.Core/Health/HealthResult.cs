namespace RongoBoost.Core.Health;

/// <summary>
/// Informe final de un comando de salud, listo para guardarse en JSON. Es el
/// unico dato que cruza del proceso elevado a la aplicacion.
///
/// No guarda credenciales ni contenido externo: solo el id, el codigo de
/// salida, las banderas y las lineas que imprimio la herramienta.
/// </summary>
public sealed record HealthResult
{
    /// <summary>Id del comando del catalogo.</summary>
    public required string CommandId { get; init; }

    /// <summary>Titulo legible del comando en el momento de ejecutarlo.</summary>
    public string Title { get; init; } = string.Empty;

    /// <summary>Pista de log del comando.</summary>
    public string LogHint { get; init; } = string.Empty;

    /// <summary>Codigo de salida del proceso, o -1 si no llego a ejecutarse.</summary>
    public int ExitCode { get; init; } = -1;

    /// <summary>True si se agoto el tiempo y se termino el proceso.</summary>
    public bool TimedOut { get; init; }

    /// <summary>True si falto elevacion y no se intento el comando.</summary>
    public bool RequiresElevation { get; init; }

    /// <summary>Duracion en milisegundos (el JSON no usa TimeSpan).</summary>
    public long DurationMilliseconds { get; init; }

    /// <summary>Momento UTC en que termino la ejecucion.</summary>
    public DateTimeOffset FinishedAtUtc { get; init; } = DateTimeOffset.UtcNow;

    /// <summary>Salida y error capturados, en orden de llegada.</summary>
    public IReadOnlyList<string> Lines { get; init; } = Array.Empty<string>();

    /// <summary>
    /// Construye el informe a partir del comando y de su ejecucion. Las lineas
    /// se copian para que el informe no dependa de una lista mutable.
    /// </summary>
    public static HealthResult FromExecution(
        HealthCommand command,
        HealthExecution execution,
        DateTimeOffset? finishedAtUtc = null)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(execution);

        return new HealthResult
        {
            CommandId = command.Id,
            Title = command.Title,
            LogHint = command.LogHint,
            ExitCode = execution.ExitCode,
            TimedOut = execution.TimedOut,
            RequiresElevation = execution.RequiresElevation,
            DurationMilliseconds = (long)execution.Duration.TotalMilliseconds,
            FinishedAtUtc = finishedAtUtc ?? DateTimeOffset.UtcNow,
            Lines = execution.Lines.Count == 0
                ? Array.Empty<string>()
                : new List<string>(execution.Lines),
        };
    }
}
