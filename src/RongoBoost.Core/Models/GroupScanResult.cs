namespace RongoBoost.Core.Models;

/// <summary>
/// Resultado del analisis de un grupo: totales siempre, ejemplos solo
/// si el llamador los pidio.
/// </summary>
public sealed record GroupScanResult
{
    /// <summary>Identificador del grupo medido.</summary>
    public required string GroupId { get; init; }

    /// <summary>Espacio total detectado en bytes.</summary>
    public long SizeBytes { get; init; }

    /// <summary>Numero de archivos contados.</summary>
    public int FileCount { get; init; }

    /// <summary>
    /// Primeros N elementos (solo los que se muestran al usuario).
    /// Null si no se capturaron ejemplos.
    /// </summary>
    public IReadOnlyList<ScanEntry>? Entries { get; init; }

    /// <summary>Motivo por el que no se pudo medir, o null si se midio.</summary>
    public string? SkippedReason { get; init; }

    /// <summary>
    /// El proceso que el grupo pide cerrar esta abierto. Es solo un aviso:
    /// no bloquea el analisis. Se calcula desde
    /// <see cref="GroupDefinition.RequiresProcess"/>.
    /// </summary>
    public bool ProcessRunning { get; init; }
}
