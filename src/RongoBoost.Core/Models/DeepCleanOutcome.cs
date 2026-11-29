namespace RongoBoost.Core.Models;

/// <summary>
/// Resumen de la fase profunda de una pasada real: servicios parados y
/// arrancados, propiedad tomada y resultado de DISM. Es solo un dato; no se
/// rellena en DryRun, donde no se ejecuta nada de esto.
/// </summary>
public sealed record DeepCleanOutcome
{
    /// <summary>Servicios que se intentaron parar antes de limpiar.</summary>
    public IReadOnlyList<ServiceControlResult> ServicesStopped { get; init; } =
        Array.Empty<ServiceControlResult>();

    /// <summary>Servicios que se intentaron arrancar despues de limpiar.</summary>
    public IReadOnlyList<ServiceControlResult> ServicesStarted { get; init; } =
        Array.Empty<ServiceControlResult>();

    /// <summary>Operaciones de propiedad/permisos ejecutadas, en orden.</summary>
    public IReadOnlyList<TakeOwnershipResult> Ownership { get; init; } =
        Array.Empty<TakeOwnershipResult>();

    /// <summary>Resultado de DISM; null si no se pidio o no habia que ejecutarlo.</summary>
    public DismResult? Dism { get; init; }

    /// <summary>True si no se hizo nada (ni servicios, ni propiedad, ni DISM).</summary>
    public bool IsEmpty =>
        ServicesStopped.Count == 0 &&
        ServicesStarted.Count == 0 &&
        Ownership.Count == 0 &&
        Dism is null;
}
