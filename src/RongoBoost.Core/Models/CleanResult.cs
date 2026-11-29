namespace RongoBoost.Core.Models;

/// <summary>
/// Desenlace de la limpieza de un grupo.
/// </summary>
public enum CleanStatus
{
    /// <summary>Se limpio y se libero espacio.</summary>
    Ok,

    /// <summary>No se ejecuto (desactivado, sin coincidencias o fuera de fase).</summary>
    Skipped,

    /// <summary>Un archivo estaba en uso y no se pudo borrar.</summary>
    InUse,

    /// <summary>La guarda de rutas lo impidio.</summary>
    Protected,

    /// <summary>Simulacion: se midio pero no se borro nada.</summary>
    Simulated,

    /// <summary>Error inesperado durante la operacion.</summary>
    Error,
}

/// <summary>
/// Resultado de limpiar un grupo. Status arranca en Skipped para que un
/// resultado construido a medias nunca se interprete como exito.
/// </summary>
public sealed record CleanResult
{
    /// <summary>Identificador del grupo limpiado.</summary>
    public required string GroupId { get; init; }

    /// <summary>
    /// Bytes liberados por el grupo. En una ejecucion real es la suma de los
    /// archivos que se borraron; en simulacion, la suma de los candidatos que
    /// se habrian borrado (0 si no habia ninguno).
    /// </summary>
    public long FreedBytes { get; init; }

    /// <summary>Desenlace de la operacion.</summary>
    public CleanStatus Status { get; init; } = CleanStatus.Skipped;

    /// <summary>Detalle para el informe, si hace falta.</summary>
    public string? Message { get; init; }

    /// <summary>
    /// Elementos borrados (archivos y carpetas). En simulacion cuenta los
    /// candidatos que se habrian borrado.
    /// </summary>
    public int DeletedCount { get; init; }

    /// <summary>
    /// Elementos que no se pudieron borrar (en uso, acceso denegado o carpeta
    /// que quedo con contenido omitido).
    /// </summary>
    public int FailedCount { get; init; }

    /// <summary>
    /// Elementos descartados por la guarda de rutas o por ser puntos de
    /// reanalisis. Nunca cuentan como liberados.
    /// </summary>
    public int SkippedCount { get; init; }
}
