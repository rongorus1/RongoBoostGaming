namespace RongoBoost.Core.Models;

/// <summary>
/// Parametros del analisis de inventario. Los valores por defecto son los
/// del producto; los tests inyectan el reloj y el numero de ejemplos.
/// </summary>
public sealed record ScanOptions
{
    /// <summary>
    /// Maximo de elementos de ejemplo por grupo. 0 desactiva los ejemplos;
    /// el total y el numero de archivos se calculan igual.
    /// </summary>
    public int TopEntries { get; init; } = 20;

    /// <summary>
    /// Si los grupos omitidos por deteccion o condicion de entorno aparecen
    /// en <c>ScanResult.Groups</c> con su <c>SkippedReason</c>. Por defecto
    /// se omiten: en este equipo no aplican. Con true la interfaz puede
    /// mostrarlos deshabilitados y explicar por que.
    /// </summary>
    public bool IncludeUndetectedGroups { get; init; }

    /// <summary>
    /// Reloj inyectable para las reglas de antiguedad. Null = UTC actual.
    /// </summary>
    public DateTime? NowUtc { get; init; }

    /// <summary>TopEntries saneado: nunca negativo.</summary>
    public int EffectiveTopEntries => TopEntries < 0 ? 0 : TopEntries;
}
