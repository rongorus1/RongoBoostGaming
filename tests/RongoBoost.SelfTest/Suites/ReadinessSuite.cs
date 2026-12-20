using RongoBoost.Core.Diagnostics;
using RongoBoost.Core.Models;
using RongoBoost.Core.Recommendations;

namespace RongoBoost.SelfTest;

/// <summary>
/// Pruebas de "Listo para jugar" y de la captura compartida por sesión.
///
/// Son herméticas: el evaluador es puro y la sesión se ejercita con dobles de
/// diagnóstico, sonda, registro, carpetas de inicio y temporales. No se lanza
/// pnputil, dotnet, SFC ni UAC, y no se consulta el equipo real.
/// </summary>
[SelfTestSuite]
public static class ReadinessSuite
{
    private const long Gib = 1024L * 1024L * 1024L;

    private static readonly DateTimeOffset FixedNow =
        new(2026, 12, 16, 10, 0, 0, TimeSpan.FromHours(1));

    private static readonly string[] AllowedActionPages =
    {
        ReadinessEvaluator.DiagnosticsPage,
        ReadinessEvaluator.RecommendationsPage,
        ReadinessEvaluator.CleanupPage,
    };

    /// <inheritdoc />
    public static void Run(Action<string, bool, string?> check)
    {
        ArgumentNullException.ThrowIfNull(check);

        EvaluateStates(check);
        EvaluateUnknowns(check);
        CheckCoherentThresholds(check);
        CheckSharedCapture(check);
        CheckSharedCaptureConcurrency(check);
    }

    // -----------------------------------------------------------------
    // Evaluador: estados Correcto / Revisar / Sin datos
    // -----------------------------------------------------------------

    private static void EvaluateStates(Action<string, bool, string?> check)
    {
        var healthy = ReadinessEvaluator.Evaluate(HealthyCollection(), HealthySnapshot());
        var healthyIds = healthy.Checks.Select(item => item.Id).ToArray();

        check(
            "readiness: un equipo sano queda Correcto con sus seis evidencias",
            healthy.Status == ReadinessState.Ready &&
            healthy.StatusText == "Correcto" &&
            healthy.Checks.Count == 6 &&
            healthy.Checks.All(item => item.Status == ReadinessState.Ready) &&
            healthyIds.SequenceEqual(new[]
            {
                "problem_devices",
                "driver_reviews",
                "runtimes",
                "disk_space",
                "pending_reboot",
                "gpu_driver_age",
            }),
            string.Join(",", healthyIds));

        check(
            "readiness: cada evidencia tiene texto y acción a una página existente",
            healthy.Checks.All(item =>
                !string.IsNullOrWhiteSpace(item.Title) &&
                !string.IsNullOrWhiteSpace(item.Evidence) &&
                item.ActionPage is not null &&
                AllowedActionPages.Contains(item.ActionPage, StringComparer.Ordinal)),
            string.Join(" | ", healthy.Checks.Select(item => $"{item.Id}->{item.ActionPage}")));

        check(
            "readiness: los textos no usan puntuación ni prometen FPS",
            !ContainsForbiddenText(healthy),
            healthy.Summary);

        var problem = ReadinessEvaluator.Evaluate(
            HealthyCollection(),
            HealthySnapshot() with { ProblemDeviceCount = 2 });
        var problemCheck = Find(problem, "problem_devices");
        check(
            "readiness: un dispositivo con problema pasa a Revisar con acción a Diagnóstico",
            problem.Status == ReadinessState.Review &&
            problem.StatusText == "Revisar" &&
            problemCheck is { Status: ReadinessState.Review } &&
            problemCheck.ActionPage == ReadinessEvaluator.DiagnosticsPage &&
            problemCheck.Evidence.Contains("2 dispositivos", StringComparison.Ordinal),
            $"{problem.StatusText} | {problemCheck?.Evidence}");

        var reviews = ReadinessEvaluator.Evaluate(
            HealthyCollection(),
            HealthySnapshot() with
            {
                Reviews = new[]
                {
                    new DriverReview
                    {
                        Driver = new DriverInfo { Class = "Display", Name = "GPU generica" },
                        Severity = DriverReviewSeverity.Critical,
                        Reason = "Driver genérico.",
                    },
                },
            });
        var reviewCheck = Find(reviews, "driver_reviews");
        check(
            "readiness: controladores a revisar pasan a Revisar con acción a Diagnóstico",
            reviews.Status == ReadinessState.Review &&
            reviewCheck is { Status: ReadinessState.Review } &&
            reviewCheck.ActionPage == ReadinessEvaluator.DiagnosticsPage &&
            reviewCheck.Evidence.Contains("1 controlador", StringComparison.Ordinal),
            reviewCheck?.Evidence);

        var missingRuntime = ReadinessEvaluator.Evaluate(
            new FactsCollection(
                HealthyFacts() with { MissingRuntimes = new[] { "vcpp_x64", "directx_legacy" } },
                Array.Empty<string>()),
            HealthySnapshot());
        var runtimeCheck = Find(missingRuntime, "runtimes");
        check(
            "readiness: redistribuibles faltantes pasan a Revisar con acción a Recomendaciones",
            missingRuntime.Status == ReadinessState.Review &&
            runtimeCheck is { Status: ReadinessState.Review } &&
            runtimeCheck.ActionPage == ReadinessEvaluator.RecommendationsPage &&
            runtimeCheck.Evidence.Contains("Visual C++ x64", StringComparison.Ordinal) &&
            runtimeCheck.Evidence.Contains("DirectX heredado", StringComparison.Ordinal),
            runtimeCheck?.Evidence);

        var lowDisk = ReadinessEvaluator.Evaluate(
            new FactsCollection(
                HealthyFacts() with
                {
                    SystemDriveFreeBytes = 20 * Gib,
                    SystemDriveTotalBytes = 500 * Gib,
                },
                Array.Empty<string>()),
            HealthySnapshot());
        var diskCheck = Find(lowDisk, "disk_space");
        check(
            "readiness: poco espacio libre pasa a Revisar con acción a Limpiar",
            lowDisk.Status == ReadinessState.Review &&
            diskCheck is { Status: ReadinessState.Review } &&
            diskCheck.ActionPage == ReadinessEvaluator.CleanupPage,
            diskCheck?.Evidence);

        var boundaryDisk = ReadinessEvaluator.Evaluate(
            new FactsCollection(
                HealthyFacts() with
                {
                    SystemDriveFreeBytes = 50 * Gib,
                    SystemDriveTotalBytes = 500 * Gib,
                },
                Array.Empty<string>()),
            HealthySnapshot());
        check(
            "readiness: exactamente el 10 por ciento libre se queda en Correcto",
            boundaryDisk.Status == ReadinessState.Ready &&
            Find(boundaryDisk, "disk_space")?.Status == ReadinessState.Ready,
            Find(boundaryDisk, "disk_space")?.Evidence);

        var reboot = ReadinessEvaluator.Evaluate(
            new FactsCollection(HealthyFacts() with { PendingReboot = true }, Array.Empty<string>()),
            HealthySnapshot());
        var rebootCheck = Find(reboot, "pending_reboot");
        check(
            "readiness: reinicio pendiente pasa a Revisar",
            reboot.Status == ReadinessState.Review &&
            rebootCheck is { Status: ReadinessState.Review } &&
            rebootCheck.ActionPage == ReadinessEvaluator.RecommendationsPage,
            rebootCheck?.Evidence);

        var oldDriver = ReadinessEvaluator.Evaluate(
            new FactsCollection(
                HealthyFacts() with { GpuDriverAgeDays = DriverReviewPolicy.MaxDriverAgeDays + 1 },
                Array.Empty<string>()),
            HealthySnapshot());
        var oldDriverCheck = Find(oldDriver, "gpu_driver_age");
        check(
            "readiness: driver de GPU con mas de 3 anos pasa a Revisar y habla de revisar",
            oldDriver.Status == ReadinessState.Review &&
            oldDriverCheck is { Status: ReadinessState.Review } &&
            oldDriverCheck.Evidence.Contains("3 años", StringComparison.Ordinal) &&
            oldDriverCheck.Evidence.Contains("señal para revisar", StringComparison.Ordinal),
            oldDriverCheck?.Evidence);
    }

    // -----------------------------------------------------------------
    // Desconocido nunca es Correcto
    // -----------------------------------------------------------------

    private static void EvaluateUnknowns(Action<string, bool, string?> check)
    {
        var nothing = ReadinessEvaluator.Evaluate(null, null);
        check(
            "readiness: sin captura ni hechos el estado es Sin datos y no Correcto",
            nothing.Status == ReadinessState.NoData &&
            nothing.StatusText == "Sin datos" &&
            nothing.Checks.Count > 0 &&
            nothing.Checks.All(item => item.Status == ReadinessState.NoData),
            $"{nothing.StatusText} | {string.Join(",", nothing.Checks.Select(item => item.Status))}");

        var noProblems = ReadinessEvaluator.Evaluate(
            HealthyCollection(),
            HealthySnapshot() with { ProblemDevicesAvailable = false });
        check(
            "readiness: pnputil no disponible deja Sin datos y nunca admite Correcto",
            noProblems.Status == ReadinessState.NoData &&
            noProblems.StatusText == "Sin datos" &&
            Find(noProblems, "problem_devices") is { Status: ReadinessState.NoData },
            Find(noProblems, "problem_devices")?.Evidence);

        var noInventory = ReadinessEvaluator.Evaluate(
            HealthyCollection(),
            HealthySnapshot() with { TotalDriverCount = 0 });
        check(
            "readiness: inventario de controladores vacio deja Sin datos",
            noInventory.Status == ReadinessState.NoData &&
            Find(noInventory, "driver_reviews") is { Status: ReadinessState.NoData },
            Find(noInventory, "driver_reviews")?.Evidence);

        var noDisk = ReadinessEvaluator.Evaluate(
            new FactsCollection(
                HealthyFacts() with { SystemDriveFreeBytes = 0, SystemDriveTotalBytes = 0 },
                new[] { FactNames.SystemDrive }),
            HealthySnapshot());
        check(
            "readiness: disco sin medir deja Sin datos",
            noDisk.Status == ReadinessState.NoData &&
            Find(noDisk, "disk_space") is { Status: ReadinessState.NoData },
            Find(noDisk, "disk_space")?.Evidence);

        var noRuntimes = ReadinessEvaluator.Evaluate(
            new FactsCollection(
                HealthyFacts() with { MissingRuntimes = Array.Empty<string>() },
                new[] { FactNames.MissingRuntimes }),
            HealthySnapshot());
        check(
            "readiness: redistribuibles no comprobados dejan Sin datos",
            noRuntimes.Status == ReadinessState.NoData &&
            Find(noRuntimes, "runtimes") is { Status: ReadinessState.NoData },
            Find(noRuntimes, "runtimes")?.Evidence);

        var noReboot = ReadinessEvaluator.Evaluate(
            new FactsCollection(HealthyFacts(), new[] { FactNames.PendingReboot }),
            HealthySnapshot());
        check(
            "readiness: reinicio pendiente no comprobado deja Sin datos",
            noReboot.Status == ReadinessState.NoData &&
            Find(noReboot, "pending_reboot") is { Status: ReadinessState.NoData },
            Find(noReboot, "pending_reboot")?.Evidence);

        var noGpu = ReadinessEvaluator.Evaluate(
            new FactsCollection(
                HealthyFacts() with { GpuDriverAgeDays = 0 },
                new[] { FactNames.GpuDriver }),
            HealthySnapshot());
        check(
            "readiness: fecha del driver de GPU desconocida deja Sin datos",
            noGpu.Status == ReadinessState.NoData &&
            Find(noGpu, "gpu_driver_age") is { Status: ReadinessState.NoData },
            Find(noGpu, "gpu_driver_age")?.Evidence);

        var mixedNulls = ReadinessEvaluator.Evaluate(null, HealthySnapshot());
        var mixedReview = ReadinessEvaluator.Evaluate(
            new FactsCollection(
                HealthyFacts() with { PendingReboot = true },
                new[] { FactNames.SystemDrive }),
            HealthySnapshot() with { TotalDriverCount = 0 });
        check(
            "readiness: con datos parciales Sin datos prevalece sobre Correcto y Revisar sobre Sin datos",
            mixedNulls.Status == ReadinessState.NoData &&
            mixedReview.Status == ReadinessState.Review &&
            mixedReview.Checks.Any(item => item.Status == ReadinessState.NoData),
            $"{mixedNulls.StatusText} | {mixedReview.StatusText}");
    }

    // -----------------------------------------------------------------
    // Antigüedad: revisión (1095 días) separada de la sugerencia de frescura (365 días)
    // -----------------------------------------------------------------

    private static void CheckCoherentThresholds(Action<string, bool, string?> check)
    {
        check(
            "readiness: la revision usa 1095 dias y la recomendacion de frescura 365 (criterios separados)",
            ReadinessEvaluator.GpuDriverReviewMaxAgeDays == 1095 &&
            ReadinessEvaluator.GpuDriverReviewMaxAgeDays == DriverReviewPolicy.MaxDriverAgeDays &&
            RecommendationEngine.GpuDriverRecommendationAgeDays == 365 &&
            RecommendationEngine.GpuDriverRecommendationAgeDays != ReadinessEvaluator.GpuDriverReviewMaxAgeDays,
            $"readiness={ReadinessEvaluator.GpuDriverReviewMaxAgeDays} " +
            $"review={DriverReviewPolicy.MaxDriverAgeDays} " +
            $"engine={RecommendationEngine.GpuDriverRecommendationAgeDays}");

        var atBoundary = ReadinessEvaluator.Evaluate(
            new FactsCollection(
                HealthyFacts() with { GpuDriverAgeDays = 1095 },
                Array.Empty<string>()),
            HealthySnapshot());
        var overBoundary = ReadinessEvaluator.Evaluate(
            new FactsCollection(
                HealthyFacts() with { GpuDriverAgeDays = 1096 },
                Array.Empty<string>()),
            HealthySnapshot());

        check(
            "readiness: 1095 dias siguen en Correcto y 1096 pasan a Revisar",
            Find(atBoundary, "gpu_driver_age")?.Status == ReadinessState.Ready &&
            Find(overBoundary, "gpu_driver_age")?.Status == ReadinessState.Review,
            $"{Find(atBoundary, "gpu_driver_age")?.Status} | {Find(overBoundary, "gpu_driver_age")?.Status}");

        // A los 500 dias la sugerencia de frescura ya avisa, pero la revision
        // conservadora de 3 anos (y "Listo para jugar") sigue Correcta.
        var midAgeFacts = HealthyFacts() with { GpuDriverAgeDays = 500 };
        var midAgeReport = ReadinessEvaluator.Evaluate(
            new FactsCollection(midAgeFacts, Array.Empty<string>()),
            HealthySnapshot());
        var midAgeRecommendation = RecommendationEngine.Evaluate(midAgeFacts)
            .Any(item => item.Id == "gpu_driver_old");
        check(
            "readiness: a los 500 dias Recomendaciones avisa pero la revision de 3 anos sigue Correcta",
            midAgeRecommendation &&
            Find(midAgeReport, "gpu_driver_age")?.Status == ReadinessState.Ready,
            Find(midAgeReport, "gpu_driver_age")?.Evidence);
    }

    // -----------------------------------------------------------------
    // Captura compartida por sesión
    // -----------------------------------------------------------------

    private static void CheckSharedCapture(Action<string, bool, string?> check)
    {
        var source = new FakeDiagnostics { Snapshot = HealthySnapshot() };
        var shared = new SharedDiagnosticsCapture(source);

        var first = shared.GetSnapshot();
        var second = shared.Collect();
        var third = shared.GetSnapshot(refresh: false);

        check(
            "capture: tres peticiones seguidas ejecutan una sola captura real",
            source.CollectCount == 1 &&
            shared.CollectionCount == 1 &&
            ReferenceEquals(first, second) &&
            ReferenceEquals(second, third),
            $"source={source.CollectCount} shared={shared.CollectionCount}");

        source.Snapshot = HealthySnapshot() with
        {
            Notes = new[] { "captura renovada" },
            CapturedAt = FixedNow.AddMinutes(5),
        };
        var refreshed = shared.GetSnapshot(refresh: true);
        check(
            "capture: el refresco explicito renueva una sola vez la captura",
            source.CollectCount == 2 &&
            shared.CollectionCount == 2 &&
            refreshed.Notes.Contains("captura renovada", StringComparer.Ordinal) &&
            shared.GetSnapshot().Notes.Contains("captura renovada", StringComparer.Ordinal),
            $"source={source.CollectCount} shared={shared.CollectionCount}");

        shared.Invalidate();
        var afterInvalidate = shared.GetSnapshot();
        check(
            "capture: invalidar obliga a medir de nuevo en la siguiente peticion",
            source.CollectCount == 3 &&
            shared.CollectionCount == 3 &&
            afterInvalidate.CapturedAt == FixedNow.AddMinutes(5),
            $"source={source.CollectCount} shared={shared.CollectionCount}");

        // Sesión completa: Inicio/Recomendaciones piden hechos y Diagnóstico
        // pide el snapshot; todo sale de la misma captura sin duplicar pnputil
        // ni dotnet (simulados por la fuente fake).
        var sessionSource = new FakeDiagnostics { Snapshot = HealthySnapshot() };
        var session = new SharedCaptureSession(
            sessionSource,
            diagnostics => new SystemFactsCollector(
                probe: new FixedProbe(),
                diagnostics: diagnostics,
                registry: new FixedRegistry(),
                startupFolders: new EmptyStartupReader(),
                tempScanner: new FixedTempScanner(),
                clock: () => FixedNow,
                totalRamBytes: () => 16 * Gib));

        var factsFirst = session.GetFacts();
        var factsSecond = session.GetFacts();
        var snapshotFromFacts = session.GetDiagnostics();
        var snapshotFromDrivers = session.Diagnostics.Collect();
        var factsThird = session.GetFacts();

        check(
            "capture: Inicio, Diagnostico y Recomendaciones comparten hechos y snapshot sin repetir captura",
            sessionSource.CollectCount == 1 &&
            session.Diagnostics.CollectionCount == 1 &&
            session.Facts.CollectionCount == 1 &&
            ReferenceEquals(factsFirst, factsSecond) &&
            ReferenceEquals(factsFirst, factsThird) &&
            ReferenceEquals(snapshotFromFacts, snapshotFromDrivers) &&
            factsFirst.Facts.OsBuild == 22631 &&
            factsFirst.Unavailable.Count == 0,
            $"source={sessionSource.CollectCount} facts={session.Facts.CollectionCount} " +
            $"unavailable={string.Join(",", factsFirst.Unavailable)}");

        sessionSource.Snapshot = HealthySnapshot() with { CapturedAt = FixedNow.AddMinutes(2) };
        var refreshedFacts = session.GetFacts(refresh: true);
        var snapshotAfterRefresh = session.GetDiagnostics();
        check(
            "capture: un refresco de sesion renueva diagnostico y hechos una sola vez",
            sessionSource.CollectCount == 2 &&
            session.Diagnostics.CollectionCount == 2 &&
            session.Facts.CollectionCount == 2 &&
            !ReferenceEquals(refreshedFacts, factsFirst) &&
            !ReferenceEquals(snapshotAfterRefresh, snapshotFromDrivers) &&
            snapshotAfterRefresh.CapturedAt == FixedNow.AddMinutes(2),
            $"source={sessionSource.CollectCount} facts={session.Facts.CollectionCount}");

        // Un refresco directo del diagnóstico invalida los hechos derivados sin
        // duplicar la captura: al pedir hechos se reutiliza el snapshot nuevo.
        sessionSource.Snapshot = HealthySnapshot() with { Notes = new[] { "desde diagnostico" } };
        session.Diagnostics.GetSnapshot(refresh: true);
        var factsAfterDiagnosticsRefresh = session.GetFacts();
        check(
            "capture: refrescar Diagnostico invalida hechos pero reutiliza el snapshot nuevo",
            sessionSource.CollectCount == 3 &&
            session.Diagnostics.CollectionCount == 3 &&
            session.Facts.CollectionCount == 3,
            $"source={sessionSource.CollectCount} diag={session.Diagnostics.CollectionCount} facts={session.Facts.CollectionCount}");

        var snapshotAfterDiagnosticsRefresh = session.GetDiagnostics();
        var report = ReadinessEvaluator.Evaluate(factsAfterDiagnosticsRefresh, snapshotAfterDiagnosticsRefresh);
        check(
            "readiness: se puede evaluar con la captura compartida de la sesion",
            report.Checks.Count == 6 && report.Status is ReadinessState.Ready or ReadinessState.Review,
            report.StatusText);
    }

    // -----------------------------------------------------------------
    // Captura compartida: refresco concurrente durante la recoleccion
    // -----------------------------------------------------------------

    private static void CheckSharedCaptureConcurrency(Action<string, bool, string?> check)
    {
        var source = new FakeDiagnostics
        {
            Snapshot = HealthySnapshot() with
            {
                Drivers = new[]
                {
                    new DriverInfo
                    {
                        Class = "Display",
                        Name = "GPU v1",
                        Provider = "NVIDIA",
                        Version = "1.0.0.0",
                        Date = FixedNow.AddDays(-30),
                    },
                },
            },
        };

        var entered = new ManualResetEventSlim(false);
        var proceed = new ManualResetEventSlim(false);
        var session = new SharedCaptureSession(
            source,
            diagnostics => new SystemFactsCollector(
                probe: new FixedProbe(),
                diagnostics: diagnostics,
                registry: new FixedRegistry(),
                startupFolders: new EmptyStartupReader(),
                tempScanner: new BlockingTempScanner(entered, proceed),
                clock: () => FixedNow,
                totalRamBytes: () => 16 * Gib));

        FactsCollection? first = null;
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                first = session.GetFacts();
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        })
        {
            IsBackground = true,
        };

        thread.Start();
        var enteredOk = entered.Wait(TimeSpan.FromSeconds(10));
        var refreshed = 0;
        try
        {
            if (enteredOk)
            {
                // Mientras el hilo A recolecta hechos con la captura v1, otro
                // hilo renueva el diagnostico a v2.
                source.Snapshot = HealthySnapshot() with
                {
                    Drivers = new[]
                    {
                        new DriverInfo
                        {
                            Class = "Display",
                            Name = "GPU v2",
                            Provider = "AMD",
                            Version = "2.0.0.0",
                            Date = FixedNow.AddDays(-10),
                        },
                    },
                };
                session.Diagnostics.GetSnapshot(refresh: true);
                refreshed = session.Diagnostics.Version;
            }
        }
        finally
        {
            proceed.Set();
        }

        var joined = thread.Join(TimeSpan.FromSeconds(10));
        FactsCollection? afterRace = null;
        FactsCollection? second = null;
        if (joined && failure is null)
        {
            afterRace = session.GetFacts();
            second = session.GetFacts();
        }

        check(
            "capture: un refresco concurrente durante la recoleccion no marca hechos viejos como actuales",
            enteredOk &&
            joined &&
            failure is null &&
            refreshed == 2 &&
            first is not null &&
            first.Facts.GpuVendor == "NVIDIA" &&
            afterRace is not null &&
            afterRace.Facts.GpuVendor == "AMD" &&
            second is not null &&
            ReferenceEquals(afterRace, second) &&
            source.CollectCount == 2 &&
            session.Diagnostics.CollectionCount == 2 &&
            session.Facts.CollectionCount == 2,
            $"entered={enteredOk} joined={joined} refreshed={refreshed} " +
            $"first={first?.Facts.GpuVendor} after={afterRace?.Facts.GpuVendor} " +
            $"source={source.CollectCount} diag={session.Diagnostics.CollectionCount} " +
            $"facts={session.Facts.CollectionCount} " +
            $"error={failure?.GetType().Name}:{failure?.Message}");
    }

    // -----------------------------------------------------------------
    // Utilidades
    // -----------------------------------------------------------------

    private static SystemFacts HealthyFacts() => new()
    {
        TotalRamBytes = 16 * Gib,
        SystemDriveFreeBytes = 200 * Gib,
        SystemDriveTotalBytes = 500 * Gib,
        OperatingSystem = "Windows 11 Pro",
        OsBuild = 22631,
        PendingReboot = false,
        GameModeEnabled = true,
        HagsEnabled = true,
        GpuSupportsHags = true,
        PageFileAutomatic = true,
        StartupAppCount = 3,
        VisualEffectsBestAppearance = false,
        GpuVendor = "NVIDIA",
        GpuDriverAgeDays = 30,
        MissingRuntimes = Array.Empty<string>(),
        TempFilesBytes = 128L * 1024 * 1024,
        WindowsUpdatePending = false,
    };

    private static FactsCollection HealthyCollection() =>
        new(HealthyFacts(), Array.Empty<string>());

    private static DiagnosticsSnapshot HealthySnapshot() => new()
    {
        Drivers = new[]
        {
            new DriverInfo
            {
                Class = "Display",
                Name = "NVIDIA GeForce RTX de prueba",
                Provider = "NVIDIA",
                Version = "32.0.0.0",
                Date = FixedNow.AddDays(-30),
            },
        },
        Runtimes = new[]
        {
            new RuntimeInfo { Id = RuntimeIds.VcRuntimeX64, Name = "VC++ x64", Detected = true },
            new RuntimeInfo { Id = RuntimeIds.VcRuntimeX86, Name = "VC++ x86", Detected = true },
            new RuntimeInfo { Id = RuntimeIds.DirectXLegacy, Name = "DirectX heredado", Detected = true },
            new RuntimeInfo { Id = RuntimeIds.DotnetDesktop8, Name = ".NET Desktop 8", Detected = true },
            new RuntimeInfo { Id = RuntimeIds.MediaFeaturePack, Name = "Media Feature Pack", Detected = true },
        },
        Reviews = Array.Empty<DriverReview>(),
        ProblemDeviceCount = 0,
        TotalDriverCount = 1,
        ProblemDevicesAvailable = true,
        CapturedAt = FixedNow,
        Notes = Array.Empty<string>(),
    };

    private static ReadinessCheck? Find(ReadinessReport report, string id) =>
        report.Checks.FirstOrDefault(item => item.Id == id);

    private static bool ContainsForbiddenText(ReadinessReport report)
    {
        var forbidden = new[] { "FPS", "%", "score", "puntuaci", "boost" };
        var texts = new List<string> { report.StatusText, report.Summary };
        foreach (var check in report.Checks)
        {
            texts.Add(check.Title);
            texts.Add(check.Evidence);
            if (check.ActionPage is not null)
            {
                texts.Add(check.ActionPage);
            }
        }

        return texts.Any(text =>
            forbidden.Any(word => text.Contains(word, StringComparison.OrdinalIgnoreCase)));
    }

    // -----------------------------------------------------------------
    // Dobles de prueba
    // -----------------------------------------------------------------

    private sealed class FakeDiagnostics : ISystemDiagnostics
    {
        private int _collectCount;

        public DiagnosticsSnapshot Snapshot { get; set; } = new();

        public int CollectCount => _collectCount;

        public DiagnosticsSnapshot Collect()
        {
            _collectCount++;
            return Snapshot;
        }
    }

    private sealed class FixedProbe : IFactsEnvironmentProbe
    {
        public DeviceInfo CaptureDevice() => new()
        {
            Manufacturer = "Contoso",
            Model = "Equipo de prueba",
            BoardManufacturer = "Contoso",
            BoardProduct = "Placa de prueba",
            Chassis = ChassisType.Desktop,
            GpuName = "NVIDIA GeForce RTX de prueba",
            GpuVendor = "NVIDIA",
            SystemDrive = @"C:\",
            SystemDriveTotalBytes = 500 * Gib,
            SystemDriveFreeBytes = 200 * Gib,
        };

        public bool IsPendingReboot() => false;

        public bool IsUpdateInProgress() => false;
    }

    private sealed class FixedRegistry : IFactsRegistry
    {
        public string? ReadString(FactsRegistryRoot root, string subKey, string valueName) =>
            valueName switch
            {
                "ProductName" => "Windows 11 Pro",
                "CurrentBuildNumber" => "22631",
                "PagingFiles" => @"?:\pagefile.sys 0 0",
                _ => null,
            };

        public int? ReadInt32(FactsRegistryRoot root, string subKey, string valueName) =>
            valueName switch
            {
                "HwSchMode" => 2,
                "AutoGameModeEnabled" => 1,
                "VisualFXSetting" => 0,
                _ => null,
            };

        public IReadOnlyList<string> GetValueNames(FactsRegistryRoot root, string subKey) =>
            Array.Empty<string>();
    }

    private sealed class EmptyStartupReader : IStartupFolderReader
    {
        public IReadOnlyList<string> ReadStartupEntries() => Array.Empty<string>();
    }

    private sealed class FixedTempScanner : ITempFolderScanner
    {
        public TempScanResult Scan() => new()
        {
            Completed = true,
            Bytes = 128L * 1024 * 1024,
            Entries = 1,
        };
    }

    private sealed class BlockingTempScanner : ITempFolderScanner
    {
        private readonly ManualResetEventSlim _entered;
        private readonly ManualResetEventSlim _proceed;
        private int _signaled;

        public BlockingTempScanner(ManualResetEventSlim entered, ManualResetEventSlim proceed)
        {
            _entered = entered;
            _proceed = proceed;
        }

        public TempScanResult Scan()
        {
            if (Interlocked.Exchange(ref _signaled, 1) == 0)
            {
                _entered.Set();
                _proceed.Wait(TimeSpan.FromSeconds(10));
            }

            return new TempScanResult
            {
                Completed = true,
                Bytes = 128L * 1024 * 1024,
                Entries = 1,
            };
        }
    }
}
