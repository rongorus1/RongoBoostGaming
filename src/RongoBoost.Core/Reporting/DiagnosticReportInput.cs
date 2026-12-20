using RongoBoost.Core.Diagnostics;
using RongoBoost.Core.Health;
using RongoBoost.Core.Recommendations;
using RongoBoost.Core.Services;

namespace RongoBoost.Core.Reporting;

/// <summary>
/// Datos que la aplicación entrega al exportador para construir el informe
/// diagnóstico. Es un valor puro: el exportador no consulta el sistema, no
/// escribe archivos ni accede a la red; todo lo que necesita está aquí.
///
/// Los valores por defecto son neutros (vacíos) para que las pruebas sean
/// herméticas. <see cref="FromLocal"/> rellena los datos locales del equipo
/// (versión de la app, nombre de equipo, usuario y perfil) cuando la UI quiera
/// usar los del sistema real.
/// </summary>
public sealed record DiagnosticReportInput
{
    /// <summary>
    /// Versión visible de la aplicación. Si está vacía, se usa la versión del
    /// ensamblado de Core.
    /// </summary>
    public string AppVersion { get; init; } = string.Empty;

    /// <summary>Nombre del equipo del usuario. Vacío si no se conoce.</summary>
    public string MachineName { get; init; } = string.Empty;

    /// <summary>Nombre del usuario de Windows. Vacío si no se conoce.</summary>
    public string UserName { get; init; } = string.Empty;

    /// <summary>
    /// Carpeta de perfil del usuario (p. ej. <c>C:\Users\Nombre</c>). Se usa
    /// como origen de la redacción de rutas personales. Vacío si no se conoce.
    /// </summary>
    public string UserProfilePath { get; init; } = string.Empty;

    /// <summary>Instante de generación del informe.</summary>
    public DateTimeOffset GeneratedAt { get; init; } = DateTimeOffset.Now;

    /// <summary>Hechos del equipo y de Windows, si están disponibles.</summary>
    public SystemFacts? Facts { get; init; }

    /// <summary>Foto del diagnóstico de drivers y redistribuibles, si está disponible.</summary>
    public DiagnosticsSnapshot? Diagnostics { get; init; }

    /// <summary>Recomendaciones calculadas por el motor.</summary>
    public IReadOnlyList<Recommendation> Recommendations { get; init; } = Array.Empty<Recommendation>();

    /// <summary>Avisos adicionales para el informe.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = Array.Empty<string>();

    /// <summary>Historial de limpiezas; solo se incluye si la opción lo pide.</summary>
    public IReadOnlyList<HistoryEntry>? History { get; init; }

    /// <summary>Resultados de salud; solo se incluyen si la opción lo pide.</summary>
    public IReadOnlyList<HealthResult>? Health { get; init; }

    /// <summary>
    /// Construye una entrada con los datos locales del equipo (versión de la
    /// app, nombre de equipo, usuario y perfil). Es una lectura de solo
    /// entorno: no escribe ni consulta la red.
    /// </summary>
    public static DiagnosticReportInput FromLocal(
        SystemFacts? facts = null,
        DiagnosticsSnapshot? diagnostics = null,
        IReadOnlyList<Recommendation>? recommendations = null,
        IReadOnlyList<string>? warnings = null,
        IReadOnlyList<HistoryEntry>? history = null,
        IReadOnlyList<HealthResult>? health = null,
        DateTimeOffset? generatedAt = null)
    {
        return new DiagnosticReportInput
        {
            AppVersion = ReportProductVersion.Current,
            MachineName = Environment.MachineName,
            UserName = Environment.UserName,
            UserProfilePath = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            GeneratedAt = generatedAt ?? DateTimeOffset.Now,
            Facts = facts,
            Diagnostics = diagnostics,
            Recommendations = recommendations ?? Array.Empty<Recommendation>(),
            Warnings = warnings ?? Array.Empty<string>(),
            History = history,
            Health = health,
        };
    }
}
