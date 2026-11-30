namespace RongoBoost.Core.Updates;

/// <summary>
/// Foto del resultado de comprobar actualizaciones. <see cref="Current"/> es
/// siempre la version instalada; el resto de campos depende del estado.
///
/// Cuando hay un fallo de red pero existe una cache reciente, el estado sigue
/// siendo <see cref="UpdateCheckStatus.NetworkError"/> y <see cref="Release"/>
/// lleva la ultima release conocida, para que la interfaz pueda decir "no se
/// pudo comprobar; ultima conocida vX" sin inventar datos.
/// </summary>
public sealed record UpdateCheckResult
{
    /// <summary>Estado de la comprobacion.</summary>
    public UpdateCheckStatus Status { get; init; }

    /// <summary>Version instalada en este equipo.</summary>
    public Version? Current { get; init; }

    /// <summary>Version de la release publicada, si se pudo interpretar.</summary>
    public Version? Latest { get; init; }

    /// <summary>Datos completos de la release, si se conocen.</summary>
    public ReleaseInfo? Release { get; init; }

    /// <summary>Explicacion breve y legible (sin acentos) para logs y soporte.</summary>
    public string Detail { get; init; } = string.Empty;
}
