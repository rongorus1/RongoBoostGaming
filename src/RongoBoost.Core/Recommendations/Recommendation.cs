namespace RongoBoost.Core.Recommendations;

/// <summary>
/// Cuanto puede ayudar una recomendacion. El orden del enum es el orden de
/// presentacion: <see cref="High"/> primero.
/// </summary>
public enum RecommendationImpact
{
    /// <summary>Conviene atenderlo antes de jugar.</summary>
    High,

    /// <summary>Mejora el entorno de forma apreciable.</summary>
    Medium,

    /// <summary>Ajuste fino u opcional.</summary>
    Low,

    /// <summary>Solo informativo.</summary>
    Info,
}

/// <summary>Riesgo de aplicar la recomendacion.</summary>
public enum RecommendationRisk
{
    /// <summary>Sin cambios o solo lectura.</summary>
    None,

    /// <summary>Cambio acotado y facil de deshacer.</summary>
    Low,

    /// <summary>Cambio con efecto secundario posible.</summary>
    Medium,

    /// <summary>Cambio delicado; conviene leer el motivo.</summary>
    High,
}

/// <summary>Como se lleva a cabo la recomendacion. El motor solo describe la accion.</summary>
public enum RecommendationActionKind
{
    /// <summary>Abrir una pagina de Configuracion de Windows.</summary>
    OpenSettings,

    /// <summary>Abrir una pagina web oficial.</summary>
    OpenLink,

    /// <summary>Ejecutar una limpieza de archivos ya disponible en el producto.</summary>
    RunCleanup,

    /// <summary>Solo mostrar la informacion.</summary>
    Inform,
}

/// <summary>
/// Recomendacion calculada a partir de los hechos del equipo. Es un valor
/// inmutable: el motor no aplica nada, la interfaz decide que hacer.
/// </summary>
/// <param name="Id">Identificador estable de la regla que la genero.</param>
/// <param name="Title">Titulo corto para mostrar.</param>
/// <param name="Why">Motivo, sin promesas de rendimiento ni cifras inventadas.</param>
/// <param name="Evidence">Dato medido que respalda la recomendacion.</param>
/// <param name="Impact">Prioridad de atencion.</param>
/// <param name="Risk">Riesgo de aplicarla.</param>
/// <param name="IsReversible">Se puede deshacer con facilidad.</param>
/// <param name="SourceUrl">Fuente oficial que respalda la regla.</param>
/// <param name="ActionKind">Tipo de accion propuesta.</param>
/// <param name="ActionTarget">Destino de la accion (URI, enlace o limpieza).</param>
public sealed record Recommendation(
    string Id,
    string Title,
    string Why,
    string Evidence,
    RecommendationImpact Impact,
    RecommendationRisk Risk,
    bool IsReversible,
    string SourceUrl,
    RecommendationActionKind ActionKind,
    string ActionTarget);
