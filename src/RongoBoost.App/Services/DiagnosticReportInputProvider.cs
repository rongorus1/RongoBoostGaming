using System.IO;
using RongoBoost.Core.Diagnostics;
using RongoBoost.Core.Health;
using RongoBoost.Core.Recommendations;
using RongoBoost.Core.Reporting;
using RongoBoost.Core.Services;

namespace RongoBoost.App.Services;

/// <summary>
/// Reúne la entrada del informe diagnóstico con los datos compartidos de la
/// sesión: la captura de diagnóstico y los hechos de recomendaciones que ya
/// usan Inicio, Diagnóstico y Recomendaciones. El historial de limpiezas y los
/// resultados de salud se leen de sus almacenes locales.
///
/// Es solo lectura y tolerante a fallos: si una fuente falla, el informe se
/// genera igual con los datos disponibles y el motivo queda en los avisos.
/// No accede a la red ni escribe archivos.
/// </summary>
public sealed class DiagnosticReportInputProvider
{
    private const int MaxHealthResults = 20;

    private readonly SharedCaptureSession? _capture;
    private readonly ISystemDiagnostics? _fallbackDiagnostics;
    private readonly HistoryStore? _history;
    private readonly HealthResultStore? _health;
    private readonly Func<DateTimeOffset> _clock;

    /// <summary>Crea el proveedor con las fuentes indicadas.</summary>
    public DiagnosticReportInputProvider(
        SharedCaptureSession? capture = null,
        ISystemDiagnostics? fallbackDiagnostics = null,
        HistoryStore? history = null,
        HealthResultStore? health = null,
        Func<DateTimeOffset>? clock = null)
    {
        _capture = capture;
        _fallbackDiagnostics = fallbackDiagnostics;
        _history = history;
        _health = health;
        _clock = clock ?? (() => DateTimeOffset.Now);
    }

    /// <summary>Construye la entrada del informe. Nunca lanza por una fuente caída.</summary>
    public DiagnosticReportInput Build()
    {
        var warnings = new List<string>();
        var diagnostics = ReadDiagnostics(warnings);
        var facts = ReadFacts(diagnostics, warnings);
        var recommendations = ReadRecommendations(facts, warnings);
        var history = ReadHistory(warnings);
        var health = ReadHealthResults(warnings);

        return DiagnosticReportInput.FromLocal(
            facts,
            diagnostics,
            recommendations,
            warnings,
            history,
            health,
            _clock());
    }

    private DiagnosticsSnapshot? ReadDiagnostics(List<string> warnings)
    {
        try
        {
            if (_capture is not null)
            {
                return _capture.GetDiagnostics(refresh: false);
            }

            return _fallbackDiagnostics?.Collect();
        }
        catch (Exception ex)
        {
            warnings.Add("No se pudo recuperar la captura de diagnóstico: " + ex.Message);
            return null;
        }
    }

    private SystemFacts ReadFacts(DiagnosticsSnapshot? diagnostics, List<string> warnings)
    {
        try
        {
            FactsCollection collection;
            if (_capture is not null)
            {
                collection = _capture.GetFacts(refresh: false);
            }
            else
            {
                var source = _fallbackDiagnostics as SharedDiagnosticsCapture;
                var collector = new SystemFactsCollector(diagnostics: source);
                collection = collector.Collect();
            }

            foreach (var unavailable in collection.Unavailable)
            {
                warnings.Add("Sin datos para el hecho «" + unavailable + "».");
            }

            return collection.Facts;
        }
        catch (Exception ex)
        {
            warnings.Add("No se pudieron leer los hechos del equipo: " + ex.Message);
            return new SystemFacts();
        }
    }

    private static IReadOnlyList<Recommendation> ReadRecommendations(
        SystemFacts facts,
        List<string> warnings)
    {
        try
        {
            return RecommendationEngine.Evaluate(facts);
        }
        catch (Exception ex)
        {
            warnings.Add("No se pudieron calcular las recomendaciones: " + ex.Message);
            return Array.Empty<Recommendation>();
        }
    }

    private IReadOnlyList<HistoryEntry> ReadHistory(List<string> warnings)
    {
        try
        {
            return _history?.Load() ?? Array.Empty<HistoryEntry>();
        }
        catch (Exception ex)
        {
            warnings.Add("No se pudo leer el historial de limpiezas: " + ex.Message);
            return Array.Empty<HistoryEntry>();
        }
    }

    private IReadOnlyList<HealthResult> ReadHealthResults(List<string> warnings)
    {
        if (_health is null)
        {
            return Array.Empty<HealthResult>();
        }

        try
        {
            var root = _health.RootDirectory;
            if (!Directory.Exists(root))
            {
                return Array.Empty<HealthResult>();
            }

            var results = new List<HealthResult>();
            var files = Directory
                .EnumerateFiles(root, "*.json", SearchOption.TopDirectoryOnly)
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .Take(MaxHealthResults);

            foreach (var file in files)
            {
                var loaded = _health.TryLoad(file);
                if (loaded is not null)
                {
                    results.Add(loaded);
                }
            }

            return results;
        }
        catch (Exception ex)
        {
            warnings.Add("No se pudieron leer los resultados de salud: " + ex.Message);
            return Array.Empty<HealthResult>();
        }
    }
}
