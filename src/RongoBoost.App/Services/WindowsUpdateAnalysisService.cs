using RongoBoost.Core.WindowsUpdate;

namespace RongoBoost.App.Services;

/// <summary>Resultado completo de un análisis de solo lectura de Windows Update.</summary>
public sealed record WindowsUpdateAnalysisResult(
    WindowsUpdateSnapshot Snapshot,
    WindowsUpdateDiagnosisReport Diagnosis,
    UpdateRepairPlan Plan,
    bool CacheBackupAvailable,
    DateTimeOffset AnalyzedAt);

/// <summary>
/// Análisis de solo lectura de Windows Update para la página Diagnóstico y el
/// plan de reparación: reúne la instantánea con Core, la clasifica y construye
/// el plan acotado con <see cref="UpdateRepairPlanner"/>.
///
/// No escribe archivos, no lanza comandos de reparación, no pide elevación y
/// no toca servicios ni el registro. La única lectura de disco adicional es
/// comprobar si existe algún respaldo <c>.old-&lt;fecha&gt;</c> para que el
/// plan pueda ofrecer la restauración como paso confirmable.
/// </summary>
public sealed class WindowsUpdateAnalysisService
{
    private readonly WindowsUpdateSnapshotCollector _collector;
    private readonly Func<DateTimeOffset> _clock;

    /// <summary>Crea el servicio con el colector y el reloj indicados.</summary>
    public WindowsUpdateAnalysisService(
        WindowsUpdateSnapshotCollector? collector = null,
        Func<DateTimeOffset>? clock = null)
    {
        _collector = collector ?? new WindowsUpdateSnapshotCollector();
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    /// <summary>Analiza el historial y los prerrequisitos, y construye el plan.</summary>
    public WindowsUpdateAnalysisResult Analyze()
    {
        var snapshot = _collector.Collect();
        var now = _clock();
        var diagnosis = WindowsUpdateDiagnosis.Analyze(snapshot, now);
        var backupAvailable = HasCacheBackup();
        var plan = UpdateRepairPlanner.CreatePlan(diagnosis, backupAvailable);
        return new WindowsUpdateAnalysisResult(snapshot, diagnosis, plan, backupAvailable, now);
    }

    /// <summary>
    /// Reevalúa el diagnóstico con una instantánea nueva. La usa el
    /// coordinador entre pasos para detenerse si el patrón desaparece.
    /// </summary>
    public WindowsUpdateDiagnosisReport Diagnose()
    {
        var snapshot = _collector.Collect();
        return WindowsUpdateDiagnosis.Analyze(snapshot, _clock());
    }

    private static bool HasCacheBackup()
    {
        try
        {
            return new UpdateCacheManager().FindBackups().Count > 0;
        }
        catch (Exception)
        {
            // Sin permiso o sin carpeta: no se ofrece restauración inventada.
            return false;
        }
    }
}
