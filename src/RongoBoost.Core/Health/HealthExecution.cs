namespace RongoBoost.Core.Health;

/// <summary>
/// Desenlace crudo de ejecutar un comando de salud: codigo de salida, si se
/// agoto el tiempo, si falto elevacion y las lineas capturadas.
///
/// Es solo un dato. No se interpreta la salida para decidir exito o fracaso:
/// la logica se apoya en <see cref="ExitCode"/> y, si hace falta, en el
/// detalle de <c>CBS.log</c>/<c>dism.log</c>. Cuando <see cref="RequiresElevation"/>
/// es true no se arranco ningun proceso y <see cref="ExitCode"/> vale -1.
/// </summary>
public sealed record HealthExecution
{
    /// <summary>Id del comando ejecutado (o que se intento ejecutar).</summary>
    public required string CommandId { get; init; }

    /// <summary>Codigo de salida del proceso, o -1 si no llego a ejecutarse.</summary>
    public int ExitCode { get; init; } = -1;

    /// <summary>True si se agoto el tiempo y se termino el arbol de procesos.</summary>
    public bool TimedOut { get; init; }

    /// <summary>True si el proceso no estaba elevado y no se intento el comando.</summary>
    public bool RequiresElevation { get; init; }

    /// <summary>Tiempo que duro la ejecucion completa.</summary>
    public TimeSpan Duration { get; init; }

    /// <summary>Salida y error combinados, en orden de llegada y ya divididos en lineas.</summary>
    public IReadOnlyList<string> Lines { get; init; } = Array.Empty<string>();
}
