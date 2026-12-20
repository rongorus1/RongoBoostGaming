namespace RongoBoost.Core.Reporting;

/// <summary>
/// Opciones del informe diagnóstico. Por defecto el informe es conservador con
/// la privacidad: oculta nombre del equipo, nombre de usuario y rutas
/// personales, e incluye las secciones básicas. El historial y los resultados
/// de salud son opcionales y solo se añaden si se piden expresamente.
/// </summary>
public sealed record DiagnosticReportOptions
{
    /// <summary>Valores por defecto (privacidad activada, sin historial ni salud).</summary>
    public static DiagnosticReportOptions Default { get; } = new();

    /// <summary>
    /// Incluye el nombre del equipo en la cabecera y no lo redacta en el texto.
    /// Si es false (por defecto), se oculta y sus apariciones se sustituyen
    /// por <see cref="DiagnosticReportRedactor.MachinePlaceholder"/>.
    /// </summary>
    public bool IncludeMachineName { get; init; }

    /// <summary>
    /// Incluye el nombre de usuario en la cabecera y no lo redacta en el texto.
    /// Si es false (por defecto), se oculta y sus apariciones se sustituyen
    /// por <see cref="DiagnosticReportRedactor.UserPlaceholder"/>.
    /// </summary>
    public bool IncludeUserName { get; init; }

    /// <summary>
    /// Conserva las rutas personales (perfil de usuario y carpetas de
    /// usuarios). Si es false (por defecto), se sustituyen por
    /// <see cref="DiagnosticReportRedactor.PathPlaceholder"/>.
    /// </summary>
    public bool IncludePersonalPaths { get; init; }

    /// <summary>Incluye la sección de sistema (Windows, versión, RAM, disco...).</summary>
    public bool IncludeSystemInfo { get; init; } = true;

    /// <summary>Incluye la sección de hardware identificado.</summary>
    public bool IncludeHardware { get; init; } = true;

    /// <summary>
    /// Incluye el diagnóstico de drivers: resumen, controladores por
    /// componente y dispositivos a revisar.
    /// </summary>
    public bool IncludeDrivers { get; init; } = true;

    /// <summary>Incluye la sección de redistribuibles (runtimes).</summary>
    public bool IncludeRuntimes { get; init; } = true;

    /// <summary>Incluye las recomendaciones del motor.</summary>
    public bool IncludeRecommendations { get; init; } = true;

    /// <summary>Incluye los avisos (motivos de degradación y notas del diagnóstico).</summary>
    public bool IncludeWarnings { get; init; } = true;

    /// <summary>
    /// Incluye el historial de limpiezas. Es opcional y está desactivado por
    /// defecto.
    /// </summary>
    public bool IncludeHistory { get; init; }

    /// <summary>
    /// Incluye los resultados de los comandos de salud. Es opcional y está
    /// desactivado por defecto.
    /// </summary>
    public bool IncludeHealth { get; init; }
}
