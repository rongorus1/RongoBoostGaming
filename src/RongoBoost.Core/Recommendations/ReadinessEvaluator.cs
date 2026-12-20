using System.Globalization;
using RongoBoost.Core.Diagnostics;

namespace RongoBoost.Core.Recommendations;

/// <summary>
/// Estado resumido de "Listo para jugar". No es una puntuacion: solo resume si
/// los datos locales capturados tienen senales que revisar, estan bien o no
/// alcanzan para confirmarlo.
/// </summary>
public enum ReadinessState
{
    /// <summary>Todos los datos revisados estan dentro de lo esperado.</summary>
    Ready,

    /// <summary>Hay al menos una senal concreta que conviene revisar.</summary>
    Review,

    /// <summary>Faltan datos para confirmar el estado; nunca se asume correcto.</summary>
    NoData,
}

/// <summary>
/// Un punto revisado para "Listo para jugar": titulo, estado, evidencia medida
/// y pagina existente donde se puede ampliar la informacion.
/// </summary>
public sealed record ReadinessCheck(
    string Id,
    string Title,
    ReadinessState Status,
    string Evidence,
    string? ActionPage = null);

/// <summary>
/// Resultado de evaluar la preparacion del equipo. Los textos evitan promesas
/// de rendimiento y no contienen puntuaciones.
/// </summary>
public sealed record ReadinessReport(
    ReadinessState Status,
    string StatusText,
    string Summary,
    IReadOnlyList<ReadinessCheck> Checks)
{
    /// <summary>Etiqueta visible de un estado: Correcto, Revisar o Sin datos.</summary>
    public static string TextFor(ReadinessState state) => state switch
    {
        ReadinessState.Ready => "Correcto",
        ReadinessState.Review => "Revisar",
        _ => "Sin datos",
    };
}

/// <summary>
/// Evalua "Listo para jugar" sobre la captura compartida de la sesion. Es
/// logica pura: no consulta red, no lanza procesos, no pide UAC, no modifica
/// nada y no inventa datos que no esten en los hechos o en el diagnostico.
///
/// Un dato ausente o no disponible produce <see cref="ReadinessState.NoData"/>,
/// nunca <see cref="ReadinessState.Ready"/>.
/// </summary>
public static class ReadinessEvaluator
{
    /// <summary>
    /// Umbral de antiguedad para la revision del driver de GPU en "Listo para
    /// jugar": 1095 dias (3 anos), el mismo que
    /// <see cref="DriverReviewPolicy.MaxDriverAgeDays"/>. No es el umbral de
    /// sugerencia de frescura del motor de recomendaciones (365 dias): son
    /// criterios separados y documentados; este resumen usa el de revision.
    /// </summary>
    public const int GpuDriverReviewMaxAgeDays = DriverReviewPolicy.MaxDriverAgeDays;

    /// <summary>Porcentaje libre minimo del disco del sistema.</summary>
    public const double MinimumFreeSpacePercent = 10d;

    /// <summary>Titulo de la pagina existente de diagnostico.</summary>
    public const string DiagnosticsPage = "Diagnóstico";

    /// <summary>Titulo de la pagina existente de recomendaciones.</summary>
    public const string RecommendationsPage = "Recomendaciones";

    /// <summary>Titulo de la pagina existente de limpieza.</summary>
    public const string CleanupPage = "Limpiar";

    private const double BytesPerGigabyte = 1024d * 1024d * 1024d;

    /// <summary>
    /// Evalua los hechos y el diagnostico capturados. Cualquiera de los dos
    /// puede ser null: en ese caso los puntos que dependen de el quedan como
    /// <see cref="ReadinessState.NoData"/>.
    /// </summary>
    public static ReadinessReport Evaluate(
        FactsCollection? collection,
        DiagnosticsSnapshot? snapshot)
    {
        var facts = collection?.Facts;
        var unavailable = collection?.Unavailable ?? Array.Empty<string>();

        var checks = new List<ReadinessCheck>(6)
        {
            EvaluateProblemDevices(snapshot),
            EvaluateDriverReviews(snapshot),
            EvaluateRuntimes(facts, unavailable),
            EvaluateDiskSpace(facts, unavailable),
            EvaluatePendingReboot(facts, unavailable),
            EvaluateGpuDriverAge(facts, unavailable),
        };

        var reviewCount = checks.Count(check => check.Status == ReadinessState.Review);
        var noDataCount = checks.Count(check => check.Status == ReadinessState.NoData);
        var status = reviewCount > 0
            ? ReadinessState.Review
            : noDataCount > 0
                ? ReadinessState.NoData
                : ReadinessState.Ready;

        var summary = status switch
        {
            ReadinessState.Ready =>
                "No hay señales que revisar en los datos locales capturados.",
            ReadinessState.Review => reviewCount == 1
                ? "Hay 1 punto que conviene revisar antes de jugar."
                : $"Hay {reviewCount} puntos que conviene revisar antes de jugar.",
            _ =>
                "Faltan datos para confirmar que el equipo esté listo; no se asume que todo esté bien.",
        };

        return new ReadinessReport(status, ReadinessReport.TextFor(status), summary, checks);
    }

    private static ReadinessCheck EvaluateProblemDevices(DiagnosticsSnapshot? snapshot)
    {
        const string id = "problem_devices";
        const string title = "Dispositivos con problema";

        if (snapshot is null || !snapshot.ProblemDevicesAvailable)
        {
            return new ReadinessCheck(
                id,
                title,
                ReadinessState.NoData,
                "No se pudo consultar pnputil; no se asume que todos los dispositivos estén bien.",
                DiagnosticsPage);
        }

        if (snapshot.ProblemDeviceCount > 0)
        {
            var count = snapshot.ProblemDeviceCount;
            return new ReadinessCheck(
                id,
                title,
                ReadinessState.Review,
                count == 1
                    ? "Windows marca 1 dispositivo con problema."
                    : $"Windows marca {count} dispositivos con problema.",
                DiagnosticsPage);
        }

        return new ReadinessCheck(
            id,
            title,
            ReadinessState.Ready,
            "Windows no informa de dispositivos con problema.",
            DiagnosticsPage);
    }

    private static ReadinessCheck EvaluateDriverReviews(DiagnosticsSnapshot? snapshot)
    {
        const string id = "driver_reviews";
        const string title = "Controladores a revisar";

        if (snapshot is null || snapshot.TotalDriverCount <= 0)
        {
            return new ReadinessCheck(
                id,
                title,
                ReadinessState.NoData,
                "No se pudo leer el inventario de controladores.",
                DiagnosticsPage);
        }

        if (snapshot.Reviews.Count > 0)
        {
            var count = snapshot.Reviews.Count;
            return new ReadinessCheck(
                id,
                title,
                ReadinessState.Review,
                count == 1
                    ? "1 controlador tiene señales para revisar (problema, driver genérico o fecha antigua)."
                    : $"{count} controladores tienen señales para revisar (problema, driver genérico o fecha antigua).",
                DiagnosticsPage);
        }

        return new ReadinessCheck(
            id,
            title,
            ReadinessState.Ready,
            "Sin señales de revisión en el inventario de controladores.",
            DiagnosticsPage);
    }

    private static ReadinessCheck EvaluateRuntimes(
        SystemFacts? facts,
        IReadOnlyList<string> unavailable)
    {
        const string id = "runtimes";
        const string title = "Redistribuibles";

        if (facts is null || unavailable.Contains(FactNames.MissingRuntimes, StringComparer.Ordinal))
        {
            return new ReadinessCheck(
                id,
                title,
                ReadinessState.NoData,
                "No se pudieron comprobar los redistribuibles instalados.",
                RecommendationsPage);
        }

        var missing = facts.MissingRuntimes;
        if (missing is { Count: > 0 })
        {
            var names = string.Join(", ", missing.Select(RuntimeLabel));
            return new ReadinessCheck(
                id,
                title,
                ReadinessState.Review,
                missing.Count == 1
                    ? $"Falta 1 redistribuible: {names}."
                    : $"Faltan {missing.Count} redistribuibles: {names}.",
                RecommendationsPage);
        }

        return new ReadinessCheck(
            id,
            title,
            ReadinessState.Ready,
            "Los redistribuibles principales están presentes.",
            RecommendationsPage);
    }

    private static ReadinessCheck EvaluateDiskSpace(
        SystemFacts? facts,
        IReadOnlyList<string> unavailable)
    {
        const string id = "disk_space";
        const string title = "Espacio en el disco del sistema";

        if (facts is null ||
            unavailable.Contains(FactNames.SystemDrive, StringComparer.Ordinal) ||
            facts.SystemDriveTotalBytes <= 0)
        {
            return new ReadinessCheck(
                id,
                title,
                ReadinessState.NoData,
                "No se pudo medir el espacio libre del disco del sistema.",
                CleanupPage);
        }

        var free = FormatGigabytes(facts.SystemDriveFreeBytes);
        var total = FormatGigabytes(facts.SystemDriveTotalBytes);

        if (facts.FreeSpacePercent < MinimumFreeSpacePercent)
        {
            return new ReadinessCheck(
                id,
                title,
                ReadinessState.Review,
                $"Disco del sistema con {free} libres de {total}; conviene liberar espacio.",
                CleanupPage);
        }

        return new ReadinessCheck(
            id,
            title,
            ReadinessState.Ready,
            $"Disco del sistema con {free} libres de {total}.",
            CleanupPage);
    }

    private static ReadinessCheck EvaluatePendingReboot(
        SystemFacts? facts,
        IReadOnlyList<string> unavailable)
    {
        const string id = "pending_reboot";
        const string title = "Reinicio pendiente";

        if (facts is null || unavailable.Contains(FactNames.PendingReboot, StringComparer.Ordinal))
        {
            return new ReadinessCheck(
                id,
                title,
                ReadinessState.NoData,
                "No se pudo comprobar si hay un reinicio pendiente de Windows.",
                RecommendationsPage);
        }

        if (facts.PendingReboot)
        {
            return new ReadinessCheck(
                id,
                title,
                ReadinessState.Review,
                "Windows tiene cambios pendientes de aplicar; reinicia antes de jugar.",
                RecommendationsPage);
        }

        return new ReadinessCheck(
            id,
            title,
            ReadinessState.Ready,
            "No hay ningún reinicio pendiente.",
            RecommendationsPage);
    }

    private static ReadinessCheck EvaluateGpuDriverAge(
        SystemFacts? facts,
        IReadOnlyList<string> unavailable)
    {
        const string id = "gpu_driver_age";
        const string title = "Revisión del driver de GPU";

        if (facts is null || unavailable.Contains(FactNames.GpuDriver, StringComparer.Ordinal))
        {
            return new ReadinessCheck(
                id,
                title,
                ReadinessState.NoData,
                "No se pudo leer la fecha del driver de la GPU.",
                RecommendationsPage);
        }

        var vendor = string.IsNullOrWhiteSpace(facts.GpuVendor) ? "la GPU" : facts.GpuVendor.Trim();
        var days = Math.Max(0, facts.GpuDriverAgeDays);

        if (days > GpuDriverReviewMaxAgeDays)
        {
            return new ReadinessCheck(
                id,
                title,
                ReadinessState.Review,
                $"Driver de {vendor} con {days} días desde su fecha (más de 3 años); " +
                "es una señal para revisar, no una prueba de que exista una versión nueva.",
                RecommendationsPage);
        }

        return new ReadinessCheck(
            id,
            title,
            ReadinessState.Ready,
            $"Driver de {vendor} con {days} días desde su fecha.",
            RecommendationsPage);
    }

    private static string RuntimeLabel(string id) => id.ToLowerInvariant() switch
    {
        "vcpp_x86" => "Visual C++ x86",
        "vcpp_x64" => "Visual C++ x64",
        "directx_legacy" => "DirectX heredado",
        "dotnet_desktop_8" => ".NET Desktop 8",
        _ => id.Replace('_', ' '),
    };

    private static string FormatGigabytes(long bytes)
    {
        var gigabytes = bytes / BytesPerGigabyte;
        return gigabytes.ToString("0.#", CultureInfo.InvariantCulture) + " GB";
    }
}
