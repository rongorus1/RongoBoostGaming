namespace RongoBoost.Core.Models;

/// <summary>
/// Resultado de un analisis completo: un resultado por grupo incluido y los
/// totales derivados. No contiene rutas a borrar ni decisiones.
/// </summary>
public sealed record ScanResult
{
    /// <summary>
    /// Resultados por grupo, en el orden del catalogo. Los grupos omitidos
    /// por deteccion o condicion solo aparecen si
    /// <see cref="ScanOptions.IncludeUndetectedGroups"/> esta activo.
    /// </summary>
    public IReadOnlyList<GroupScanResult> Groups { get; init; } = Array.Empty<GroupScanResult>();

    /// <summary>Suma de los tamanos medidos de todos los grupos incluidos.</summary>
    public long TotalSizeBytes => Groups.Sum(group => group.SizeBytes);

    /// <summary>Suma de los archivos contados en todos los grupos incluidos.</summary>
    public int TotalFileCount => Groups.Sum(group => group.FileCount);
}
