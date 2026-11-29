namespace RongoBoost.Core.Models;

/// <summary>
/// Un elemento concreto encontrado por el analisis (archivo o carpeta)
/// con su tamano y fecha de ultima escritura en UTC.
/// </summary>
public sealed record ScanEntry
{
    /// <summary>Ruta absoluta del elemento.</summary>
    public required string Path { get; init; }

    /// <summary>Tamano en bytes (0 si no se pudo medir).</summary>
    public long SizeBytes { get; init; }

    /// <summary>Ultima escritura en UTC (DateTime.MinValue si no se pudo leer).</summary>
    public DateTime LastWriteUtc { get; init; }
}
