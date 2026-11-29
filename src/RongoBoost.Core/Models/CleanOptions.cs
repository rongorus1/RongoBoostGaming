namespace RongoBoost.Core.Models;

/// <summary>
/// Parametros de una pasada de limpieza. Los valores por defecto son los mas
/// conservadores: ejecucion real, sin permiso para grupos protegidos.
/// </summary>
public sealed record CleanOptions
{
    /// <summary>
    /// Si la pasada solo mide: enumera, suma tamanos y devuelve
    /// <see cref="CleanStatus.Simulated"/> sin tocar el disco.
    /// </summary>
    public bool DryRun { get; init; }

    /// <summary>
    /// Permite ejecutar grupos de riesgo Importante (pensado para
    /// windows_old y dism en la fase avanzada). Los grupos de trabajo siguen
    /// vetados siempre.
    /// </summary>
    public bool AllowProtected { get; init; }

    /// <summary>Reloj de referencia para las reglas de antiguedad.</summary>
    public DateTime NowUtc { get; init; } = DateTime.UtcNow;

    /// <summary>
    /// Maximo de elementos a procesar por grupo. 0 (por defecto) significa sin
    /// limite: es un tope de seguridad opcional, no un recorte de informe.
    /// </summary>
    public int TopEntries { get; init; }

    /// <summary>TopEntries saneado: 0 o negativo equivale a sin limite.</summary>
    public int EffectiveTopEntries => TopEntries <= 0 ? int.MaxValue : TopEntries;
}
