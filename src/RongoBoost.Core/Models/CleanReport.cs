namespace RongoBoost.Core.Models;

/// <summary>
/// Informe de una pasada de limpieza: un resultado por grupo evaluado, los
/// totales agregados y el tiempo empleado. Es solo un dato: no sabe borrar.
/// </summary>
public sealed record CleanReport
{
    /// <summary>Resultado de cada grupo, en el orden en que se evaluaron.</summary>
    public IReadOnlyList<CleanResult> Results { get; init; } = Array.Empty<CleanResult>();

    /// <summary>Tiempo total de la pasada.</summary>
    public TimeSpan Duration { get; init; }

    /// <summary>True si la pasada fue una simulacion (no se toco el disco).</summary>
    public bool DryRun { get; init; }

    /// <summary>
    /// Resumen de la fase profunda (servicios, propiedad de Windows.old y
    /// DISM). Null si no se pidio nada o si la pasada fue una simulacion,
    /// donde no se ejecuta ninguna de esas operaciones.
    /// </summary>
    public DeepCleanOutcome? DeepClean { get; init; }

    /// <summary>Suma de bytes liberados (o de candidatos, en simulacion).</summary>
    public long TotalFreedBytes
    {
        get
        {
            long total = 0;
            foreach (var result in Results)
            {
                total += result.FreedBytes;
            }

            return total;
        }
    }

    /// <summary>Suma de elementos borrados (o de candidatos, en simulacion).</summary>
    public int TotalDeletedCount
    {
        get
        {
            var total = 0;
            foreach (var result in Results)
            {
                total += result.DeletedCount;
            }

            return total;
        }
    }

    /// <summary>Suma de elementos que no se pudieron borrar.</summary>
    public int TotalFailedCount
    {
        get
        {
            var total = 0;
            foreach (var result in Results)
            {
                total += result.FailedCount;
            }

            return total;
        }
    }

    /// <summary>Suma de elementos descartados por la guarda de rutas.</summary>
    public int TotalSkippedCount
    {
        get
        {
            var total = 0;
            foreach (var result in Results)
            {
                total += result.SkippedCount;
            }

            return total;
        }
    }

    /// <summary>Grupos que terminaron en <see cref="CleanStatus.Ok"/>.</summary>
    public int OkCount => Count(CleanStatus.Ok);

    /// <summary>Grupos que terminaron en <see cref="CleanStatus.Protected"/>.</summary>
    public int ProtectedCount => Count(CleanStatus.Protected);

    /// <summary>Grupos que no se ejecutaron.</summary>
    public int SkippedCount => Count(CleanStatus.Skipped);

    private int Count(CleanStatus status)
    {
        var total = 0;
        foreach (var result in Results)
        {
            if (result.Status == status)
            {
                total++;
            }
        }

        return total;
    }
}
