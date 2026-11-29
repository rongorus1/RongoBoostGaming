namespace RongoBoost.Core.Models;

/// <summary>
/// Plan de limpieza: el contrato que la app escribe y el ejecutor elevado
/// aplica. Es solo un dato: no contiene rutas, solo identificadores de grupo
/// del catalogo, de modo que un plan manipulado no puede inventar rutas.
///
/// Reglas que aplica <c>PlanValidator</c> (no este tipo):
/// - <see cref="Version"/> debe ser <see cref="CurrentVersion"/>.
/// - <see cref="CreatedUtc"/> no puede estar en el futuro ni tener mas de
///   15 minutos: un plan viejo no se ejecuta.
/// - Los Ids deben existir en el catalogo, sin duplicados, maximo 200 y nunca
///   de un grupo de trabajo; los importantes exigen <see cref="AllowProtected"/>.
/// </summary>
public sealed record CleanPlan
{
    /// <summary>Unica version de plan aceptada por esta build.</summary>
    public const int CurrentVersion = 1;

    /// <summary>Version del formato. Un valor distinto se rechaza entero.</summary>
    public int Version { get; init; } = CurrentVersion;

    /// <summary>Momento UTC en que se creo el plan (antiguedad maxima: 15 min).</summary>
    public DateTime CreatedUtc { get; init; } = DateTime.UtcNow;

    /// <summary>Si el plan solo mide: el ejecutor no borra nada.</summary>
    public bool DryRun { get; init; }

    /// <summary>
    /// Consentimiento explicito para grupos de riesgo Importante. Los grupos
    /// de trabajo (riesgo Work) se rechazan aunque este activo.
    /// </summary>
    public bool AllowProtected { get; init; }

    /// <summary>Ids de grupo del catalogo, en el orden de ejecucion.</summary>
    public string[] GroupIds { get; init; } = Array.Empty<string>();
}
