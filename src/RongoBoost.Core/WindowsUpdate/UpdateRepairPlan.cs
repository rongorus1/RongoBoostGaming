using System.Text.Json.Serialization;

namespace RongoBoost.Core.WindowsUpdate;

/// <summary>Nivel de la escalera de reparacion (1 seguro ... 4 ultimo recurso).</summary>
public enum UpdateRepairLevel
{
    /// <summary>Nivel 1: seguro y reversible (espacio, caché, servicios).</summary>
    Safe = 1,

    /// <summary>Nivel 2: reparador (DISM Check/Scan/RestoreHealth y SFC).</summary>
    Repair = 2,

    /// <summary>Nivel 3: avanzado (StartComponentCleanup y guía RevertPendingActions).</summary>
    Advanced = 3,

    /// <summary>Nivel 4: solo informativo (actualización in-place con ISO oficial).</summary>
    LastResort = 4,
}

/// <summary>Riesgo visible de un paso.</summary>
public enum UpdateRepairRisk
{
    /// <summary>Seguro y reversible.</summary>
    Safe,

    /// <summary>Medio, sin pérdida de datos.</summary>
    Medium,

    /// <summary>Importante, explicado antes.</summary>
    Important,

    /// <summary>Solo informativo.</summary>
    Informational,
}

/// <summary>Naturaleza de un paso.</summary>
public enum UpdateRepairStepKind
{
    /// <summary>Comprobar espacio libre (solo lectura).</summary>
    CheckDiskSpace,

    /// <summary>Renombrar SoftwareDistribution y catroot2 con respaldo .old-fecha.</summary>
    ResetUpdateCache,

    /// <summary>Restaurar el respaldo .old-fecha más reciente.</summary>
    RestoreCacheBackup,

    /// <summary>Comando documentado del catálogo de Salud (DISM/SFC).</summary>
    HealthCommand,

    /// <summary>Guía informativa: la app no ejecuta nada.</summary>
    Guide,
}

/// <summary>Un comando o acción exacta que muestra el plan o el DryRun.</summary>
public sealed record UpdateRepairCommand
{
    /// <summary>Ejecutable si la app lo lanza; null para acciones/guías.</summary>
    public string? Executable { get; init; }

    /// <summary>Argumentos exactos si los hay.</summary>
    public string Arguments { get; init; } = string.Empty;

    /// <summary>Línea legible para la interfaz y el DryRun.</summary>
    public string Display { get; init; } = string.Empty;

    /// <summary>False en guías o pasos que solo explica la app.</summary>
    public bool ExecutedByApp { get; init; } = true;
}

/// <summary>Un paso del plan de reparación.</summary>
public sealed record UpdateRepairStep
{
    /// <summary>Id estable; los ejecutables forman la lista blanca del CLI.</summary>
    public required string Id { get; init; }

    /// <summary>Nivel de la escalera.</summary>
    public required UpdateRepairLevel Level { get; init; }

    /// <summary>Título corto.</summary>
    public required string Title { get; init; }

    /// <summary>Qué hace y cuánto puede tardar.</summary>
    public string Description { get; init; } = string.Empty;

    /// <summary>Precondición para ejecutarlo.</summary>
    public string Precondition { get; init; } = string.Empty;

    /// <summary>Qué toca exactamente.</summary>
    public string Touches { get; init; } = string.Empty;

    /// <summary>Cómo verificar que sirvió.</summary>
    public string Verification { get; init; } = string.Empty;

    /// <summary>Riesgo visible.</summary>
    public UpdateRepairRisk Risk { get; init; } = UpdateRepairRisk.Safe;

    /// <summary>Necesita administrador.</summary>
    public bool RequiresAdmin { get; init; }

    /// <summary>True si solo es una guía: nunca se ejecuta desde el CLI.</summary>
    public bool InformationalOnly { get; init; }

    /// <summary>Duración orientativa.</summary>
    public TimeSpan Estimated { get; init; }

    /// <summary>Naturaleza del paso.</summary>
    public UpdateRepairStepKind Kind { get; init; }

    /// <summary>Id del comando de Salud reutilizado, si aplica.</summary>
    public string? HealthCommandId { get; init; }

    /// <summary>Comandos exactos o acciones visibles en DryRun.</summary>
    public IReadOnlyList<UpdateRepairCommand> Commands { get; init; } =
        Array.Empty<UpdateRepairCommand>();
}

/// <summary>Plan de reparación completo: escalera acotada según la causa.</summary>
public sealed record UpdateRepairPlan
{
    /// <summary>Patrón de fallo del diagnóstico que originó el plan.</summary>
    public UpdateFailurePattern Pattern { get; init; }

    /// <summary>Código de error principal.</summary>
    public uint? ErrorCode { get; init; }

    /// <summary>Causa probable.</summary>
    public UpdateFailureCause Cause { get; init; }

    /// <summary>Traducción de la causa.</summary>
    public string CauseDescription { get; init; } = string.Empty;

    /// <summary>Resumen en una frase.</summary>
    public string Summary { get; init; } = string.Empty;

    /// <summary>Primer paso recomendado (el de menor nivel incluido).</summary>
    public string? RecommendedStepId { get; init; }

    /// <summary>Nivel recomendado para empezar.</summary>
    public UpdateRepairLevel? RecommendedStartLevel { get; init; }

    /// <summary>Pasos accionables/informativos de niveles 1 a 3, en orden.</summary>
    public IReadOnlyList<UpdateRepairStep> Steps { get; init; } = Array.Empty<UpdateRepairStep>();

    /// <summary>Guía de nivel 4 (solo informativa), o null si no aplica.</summary>
    public UpdateRepairStep? LastResortGuide { get; init; }

    /// <summary>Prerrequisitos evaluados en el diagnóstico.</summary>
    public IReadOnlyList<UpdatePrerequisiteItem> Prerequisites { get; init; } =
        Array.Empty<UpdatePrerequisiteItem>();

    /// <summary>Notas y advertencias del plan.</summary>
    public IReadOnlyList<string> Notes { get; init; } = Array.Empty<string>();

    /// <summary>Escalera completa incluyendo la guía de nivel 4 al final.</summary>
    [JsonIgnore]
    public IReadOnlyList<UpdateRepairStep> FullLadder =>
        LastResortGuide is null ? Steps : Steps.Append(LastResortGuide).ToArray();
}
