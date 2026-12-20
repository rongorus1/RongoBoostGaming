using RongoBoost.Core.Diagnostics;
using RongoBoost.Core.Recommendations;

namespace RongoBoost.SelfTest;

/// <summary>
/// Pruebas del motor de recomendaciones basado en el equipo: cada regla se
/// dispara con su hecho y calla con un equipo sano, toda salida cita una fuente
/// oficial, el orden es determinista y un <see cref="SystemFacts"/> vacio no
/// rompe el motor.
/// </summary>
[SelfTestSuite]
public static class RecommendationsSuite
{
    private const long Gib = 1024L * 1024 * 1024;

    private const string PerformanceTips =
        "https://support.microsoft.com/en-us/windows/experience/performance-optimization/tips-to-improve-pc-performance-in-windows";

    private const string WindowsSettings =
        "https://support.microsoft.com/en-us/windows/experience/exploring-windows-settings";

    private const string WindowedGames =
        "https://support.microsoft.com/en-us/windows/hardware/display-graphics/optimizations-for-windowed-games-in-windows-11";

    private const string FileExplorerHelp =
        "https://support.microsoft.com/en-us/windows/experience/fileexplorer/fix-file-explorer-if-it-won-t-open-or-start";

    private const string RegistryCleaner =
        "https://learn.microsoft.com/en-us/troubleshoot/windows-client/performance/registry-cleaner-unsupported";

    private const string VcRedist =
        "https://learn.microsoft.com/en-us/cpp/windows/latest-supported-vc-redist";

    private const string DirectXLegacy =
        "https://www.microsoft.com/en-us/download/details.aspx?id=35";

    private const string MediaFeaturePack =
        "https://support.microsoft.com/en-us/windows/experience/platform-variants/media-feature-pack-for-windows-n";

    private const string WinUtil =
        "https://github.com/ChrisTitusTech/winutil";

    private static readonly string[] AllowedSources =
    {
        PerformanceTips,
        WindowsSettings,
        WindowedGames,
        FileExplorerHelp,
        RegistryCleaner,
        VcRedist,
        DirectXLegacy,
        MediaFeaturePack,
        WinUtil,
    };

    /// <summary>Punto de entrada que descubre <see cref="SelfTestHarness"/>.</summary>
    public static void Run(Action<string, bool, string?> check)
    {
        ArgumentNullException.ThrowIfNull(check);

        // El contrato de la suite usa Action<string, bool, string?> sin parametro
        // opcional; este envoltorio permite omitir el detalle como en el SelfTest.
        void Check(string name, bool condition, string? detail = null) =>
            check(name, condition, detail);

        var healthy = new SystemFacts
        {
            TotalRamBytes = 16 * Gib,
            SystemDriveFreeBytes = 200 * Gib,
            SystemDriveTotalBytes = 500 * Gib,
            OperatingSystem = "Windows 11 Home",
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
            TempFilesBytes = 512L * 1024 * 1024,
            WindowsUpdatePending = false,
        };

        var healthyResult = RecommendationEngine.Evaluate(healthy);
        Check(
            "recommendations: un equipo sano solo recibe las notas informativas",
            healthyResult.Count == 2 &&
            healthyResult.Any(recommendation => recommendation.Id == "registry_cleaners_note") &&
            healthyResult.Any(recommendation => recommendation.Id == "winutil_external"),
            Describe(healthyResult));

        var triggers = new (string Rule, SystemFacts Facts)[]
        {
            ("disk_space_low", healthy with { SystemDriveFreeBytes = 20 * Gib }),
            ("pending_reboot", healthy with { PendingReboot = true }),
            ("game_mode_off", healthy with { GameModeEnabled = false }),
            ("hags_off", healthy with { HagsEnabled = false }),
            ("gpu_driver_old", healthy with { GpuDriverAgeDays = 400 }),
            ("vcpp_x86_missing", healthy with { MissingRuntimes = new[] { "vcpp_x86" } }),
            ("vcpp_x64_missing", healthy with { MissingRuntimes = new[] { "vcpp_x64" } }),
            ("directx_legacy_missing", healthy with { MissingRuntimes = new[] { "directx_legacy" } }),
            ("dotnet_desktop_8_missing", healthy with { MissingRuntimes = new[] { "dotnet_desktop_8" } }),
            ("pagefile_manual", healthy with { PageFileAutomatic = false }),
            ("startup_apps_many", healthy with { StartupAppCount = 9 }),
            ("visual_effects_full", healthy with { VisualEffectsBestAppearance = true, TotalRamBytes = 8 * Gib }),
            ("temp_files_large", healthy with { TempFilesBytes = 6 * Gib }),
        };

        foreach (var (rule, facts) in triggers)
        {
            var result = RecommendationEngine.Evaluate(facts);
            Check(
                $"recommendations: {rule} se dispara con su hecho",
                result.Any(recommendation => recommendation.Id == rule),
                Describe(result));
            Check(
                $"recommendations: {rule} no aparece con hechos sanos",
                !healthyResult.Any(recommendation => recommendation.Id == rule));
        }

        // --- Metadatos de las reglas principales ---
        var disk = Find(healthy with { SystemDriveFreeBytes = 20 * Gib }, "disk_space_low");
        Check(
            "recommendations: la falta de espacio es impacto alto, reversible y limpiable",
            disk is
            {
                Impact: RecommendationImpact.High,
                Risk: RecommendationRisk.Low,
                IsReversible: true,
                ActionKind: RecommendationActionKind.RunCleanup,
            } &&
            disk.ActionTarget == "system-drive" &&
            disk.SourceUrl == PerformanceTips,
            disk?.ActionTarget);

        var reboot = Find(healthy with { PendingReboot = true }, "pending_reboot");
        Check(
            "recommendations: el reinicio pendiente es informativo y de impacto medio",
            reboot is
            {
                Impact: RecommendationImpact.Medium,
                Risk: RecommendationRisk.None,
                ActionKind: RecommendationActionKind.Inform,
            } &&
            reboot.ActionTarget == "restart" &&
            reboot.SourceUrl == PerformanceTips,
            reboot?.SourceUrl);

        var gameMode = Find(healthy with { GameModeEnabled = false }, "game_mode_off");
        Check(
            "recommendations: Game Mode abre la pagina oficial de la funcion",
            gameMode is { Impact: RecommendationImpact.Medium } &&
            gameMode.ActionKind == RecommendationActionKind.OpenSettings &&
            gameMode.ActionTarget == "ms-settings:gaming-gamemode" &&
            gameMode.SourceUrl == WindowsSettings,
            gameMode?.ActionTarget);

        var hags = Find(healthy with { HagsEnabled = false }, "hags_off");
        Check(
            "recommendations: HAGS es impacto bajo, opcional y cita la fuente de juegos en ventana",
            hags is { Impact: RecommendationImpact.Low, Risk: RecommendationRisk.Low } &&
            hags.ActionKind == RecommendationActionKind.OpenSettings &&
            hags.ActionTarget == "ms-settings:display-advancedgraphics" &&
            hags.SourceUrl == WindowedGames,
            hags?.SourceUrl);

        var pageFile = Find(healthy with { PageFileAutomatic = false }, "pagefile_manual");
        Check(
            "recommendations: el archivo de paginacion manual es impacto bajo y reversible",
            pageFile is { Impact: RecommendationImpact.Low, IsReversible: true } &&
            pageFile.ActionKind == RecommendationActionKind.OpenSettings &&
            pageFile.ActionTarget == "SystemPropertiesAdvanced.exe" &&
            pageFile.SourceUrl == FileExplorerHelp,
            pageFile?.SourceUrl);

        var startup = Find(healthy with { StartupAppCount = 9 }, "startup_apps_many");
        Check(
            "recommendations: las apps de inicio abren su pagina de configuracion",
            startup is { Impact: RecommendationImpact.Low } &&
            startup.ActionKind == RecommendationActionKind.OpenSettings &&
            startup.ActionTarget == "ms-settings:startupapps" &&
            startup.SourceUrl == PerformanceTips,
            startup?.ActionTarget);

        var visual = Find(
            healthy with { VisualEffectsBestAppearance = true, TotalRamBytes = 8 * Gib },
            "visual_effects_full");
        Check(
            "recommendations: los efectos visuales se proponen, no se aplican",
            visual is { Impact: RecommendationImpact.Low, IsReversible: true } &&
            visual.ActionKind == RecommendationActionKind.OpenSettings &&
            visual.ActionTarget == "SystemPropertiesPerformance.exe" &&
            visual.SourceUrl == PerformanceTips,
            visual?.ActionTarget);

        var temp = Find(healthy with { TempFilesBytes = 6 * Gib }, "temp_files_large");
        Check(
            "recommendations: los temporales grandes son impacto medio y limpiables",
            temp is
            {
                Impact: RecommendationImpact.Medium,
                Risk: RecommendationRisk.Low,
                IsReversible: true,
                ActionKind: RecommendationActionKind.RunCleanup,
            } &&
            temp.ActionTarget == "temp" &&
            temp.SourceUrl == PerformanceTips,
            temp?.ActionTarget);

        var registry = Find(healthy, "registry_cleaners_note");
        Check(
            "recommendations: la anti-recomendacion es informativa y cita a Microsoft",
            registry is
            {
                Impact: RecommendationImpact.Info,
                Risk: RecommendationRisk.None,
                ActionKind: RecommendationActionKind.Inform,
            } &&
            registry.SourceUrl == RegistryCleaner,
            registry?.SourceUrl);

        // --- Runtimes: enlaces exactos y sin falsos positivos ---
        var vcppBoth = RecommendationEngine.Evaluate(
            healthy with { MissingRuntimes = new[] { "vcpp_x86", "vcpp_x64" } });
        var vcppX86 = vcppBoth.FirstOrDefault(recommendation => recommendation.Id == "vcpp_x86_missing");
        var vcppX64 = vcppBoth.FirstOrDefault(recommendation => recommendation.Id == "vcpp_x64_missing");
        Check(
            "recommendations: VC++ x86 y x64 enlazan al instalador oficial correspondiente",
            vcppX86 is { Impact: RecommendationImpact.High } &&
            vcppX86.ActionTarget == "https://aka.ms/vc14/vc_redist.x86.exe" &&
            vcppX86.SourceUrl == VcRedist &&
            vcppX64 is { Impact: RecommendationImpact.High } &&
            vcppX64.ActionTarget == "https://aka.ms/vc14/vc_redist.x64.exe" &&
            vcppX64.SourceUrl == VcRedist,
            $"{vcppX86?.ActionTarget} | {vcppX64?.ActionTarget}");

        var onlyX86 = RecommendationEngine.Evaluate(healthy with { MissingRuntimes = new[] { "vcpp_x86" } });
        Check(
            "recommendations: VC++ x86 presente no inventa la recomendacion de x64",
            onlyX86.Any(recommendation => recommendation.Id == "vcpp_x86_missing") &&
            !onlyX86.Any(recommendation => recommendation.Id == "vcpp_x64_missing"),
            Describe(onlyX86));

        var directX = Find(healthy with { MissingRuntimes = new[] { "directx_legacy" } }, "directx_legacy_missing");
        Check(
            "recommendations: DirectX heredado enlaza a la descarga oficial",
            directX is { Impact: RecommendationImpact.High } &&
            directX.ActionKind == RecommendationActionKind.OpenLink &&
            directX.ActionTarget == DirectXLegacy &&
            directX.SourceUrl == DirectXLegacy,
            directX?.ActionTarget);

        var dotNet = Find(
            healthy with { MissingRuntimes = new[] { "dotnet_desktop_8" } },
            "dotnet_desktop_8_missing");
        Check(
            "recommendations: .NET Desktop 8 ausente es impacto bajo y enlaza a su descarga",
            dotNet is { Impact: RecommendationImpact.Low } &&
            dotNet.ActionKind == RecommendationActionKind.OpenLink &&
            dotNet.ActionTarget == "https://dotnet.microsoft.com/en-us/download/dotnet/8.0",
            dotNet?.ActionTarget);

        // --- Driver de GPU: enlace segun el fabricante ---
        var vendorLinks = new (string Vendor, string Url)[]
        {
            ("NVIDIA", "https://www.nvidia.com/en-us/drivers/"),
            ("AMD", "https://www.amd.com/en/support"),
            ("Intel", "https://www.intel.com/content/www/us/en/download-center/home.html"),
        };

        foreach (var (vendor, url) in vendorLinks)
        {
            var driver = Find(healthy with { GpuVendor = vendor, GpuDriverAgeDays = 400 }, "gpu_driver_old");
            Check(
                $"recommendations: el driver antiguo de {vendor} enlaza a su fabricante",
                driver is { Impact: RecommendationImpact.Medium } &&
                driver.ActionKind == RecommendationActionKind.OpenLink &&
                driver.ActionTarget == url &&
                driver.SourceUrl == PerformanceTips,
                driver?.ActionTarget);
        }

        var unknownVendor = Find(
            healthy with { GpuVendor = "Desconocido", GpuDriverAgeDays = 400 },
            "gpu_driver_old");
        Check(
            "recommendations: sin fabricante conocido el enlace sigue siendo https",
            unknownVendor is not null &&
            unknownVendor.ActionTarget.StartsWith("https://", StringComparison.Ordinal),
            unknownVendor?.ActionTarget);

        // --- Umbrales: el hecho sano no dispara ---
        Check(
            "recommendations: justo 10 por ciento libre no dispara la limpieza",
            !Has(healthy with { SystemDriveFreeBytes = 50 * Gib }, "disk_space_low"));
        Check(
            "recommendations: 9,8 por ciento libre si dispara la limpieza",
            Has(healthy with { SystemDriveFreeBytes = 49 * Gib }, "disk_space_low"));

        Check(
            "recommendations: 365 dias de driver no disparan la sugerencia de frescura",
            !Has(healthy with { GpuDriverAgeDays = 365 }, "gpu_driver_old"));
        Check(
            "recommendations: 366 dias de driver si disparan la sugerencia de frescura",
            Has(healthy with { GpuDriverAgeDays = 366 }, "gpu_driver_old"));
        Check(
            "recommendations: la sugerencia de frescura (365 dias) y la revision de controladores (1095) son criterios separados",
            RecommendationEngine.GpuDriverRecommendationAgeDays == 365 &&
            DriverReviewPolicy.MaxDriverAgeDays == 1095 &&
            RecommendationEngine.GpuDriverRecommendationAgeDays != DriverReviewPolicy.MaxDriverAgeDays,
            $"engine={RecommendationEngine.GpuDriverRecommendationAgeDays} review={DriverReviewPolicy.MaxDriverAgeDays}");

        var oldDriverText = Find(healthy with { GpuDriverAgeDays = 366 }, "gpu_driver_old");
        Check(
            "recommendations: el aviso de frescura cita un ano y se presenta como senal para revisar",
            oldDriverText is not null &&
            oldDriverText.Evidence.Contains("un ano", StringComparison.Ordinal) &&
            !oldDriverText.Evidence.Contains("3 anos", StringComparison.Ordinal) &&
            oldDriverText.Why.Contains("senal para revisar", StringComparison.Ordinal) &&
            oldDriverText.Title.Contains("Revisa", StringComparison.Ordinal),
            $"{oldDriverText?.Title} | {oldDriverText?.Evidence}");

        // 500 dias: la recomendacion de frescura ya avisa, pero la revision
        // conservadora de controladores (1095 dias) todavia no lo marca.
        var midAge = healthy with { GpuDriverAgeDays = 500 };
        var reviewAt500 = DriverReviewPolicy.Build(
            new[]
            {
                new DriverInfo
                {
                    Class = "Display",
                    Name = "GPU de prueba",
                    Provider = "NVIDIA",
                    Version = "1.0.0.0",
                    Date = new DateTimeOffset(2025, 8, 4, 0, 0, 0, TimeSpan.Zero),
                    Importance = DriverImportance.Critical,
                },
            },
            new DateTimeOffset(2025, 8, 4, 0, 0, 0, TimeSpan.Zero).AddDays(500));
        Check(
            "recommendations: a los 500 dias avisa la frescura pero no la revision de 3 anos",
            Has(midAge, "gpu_driver_old") && reviewAt500.Count == 0,
            $"review={reviewAt500.Count}");

        Check(
            "recommendations: 8 apps de inicio no disparan la revision",
            !Has(healthy with { StartupAppCount = 8 }, "startup_apps_many"));
        Check(
            "recommendations: 9 apps de inicio si disparan la revision",
            Has(healthy with { StartupAppCount = 9 }, "startup_apps_many"));

        Check(
            "recommendations: 5 GB de temporales no disparan la limpieza",
            !Has(healthy with { TempFilesBytes = 5 * Gib }, "temp_files_large"));
        Check(
            "recommendations: mas de 5 GB de temporales si disparan la limpieza",
            Has(healthy with { TempFilesBytes = (5 * Gib) + 1 }, "temp_files_large"));

        Check(
            "recommendations: HAGS no se propone en Windows 10",
            !Has(healthy with { OperatingSystem = "Windows 10 Pro", OsBuild = 19045, HagsEnabled = false }, "hags_off"));
        Check(
            "recommendations: HAGS no se propone si la GPU no lo admite",
            !Has(healthy with { GpuSupportsHags = false, HagsEnabled = false }, "hags_off"));
        Check(
            "recommendations: los efectos visuales no se tocan con 16 GB de RAM",
            !Has(healthy with { VisualEffectsBestAppearance = true }, "visual_effects_full"));
        Check(
            "recommendations: Windows Update pendiente por si solo no inventa una regla",
            RecommendationEngine.Evaluate(healthy with { WindowsUpdatePending = true }).Count == 2);

        // --- Conjunto completo: 14 reglas, 15 recomendaciones ---
        var everything = new SystemFacts
        {
            TotalRamBytes = 8 * Gib,
            SystemDriveFreeBytes = 10 * Gib,
            SystemDriveTotalBytes = 500 * Gib,
            OperatingSystem = "Windows 11 Pro",
            OsBuild = 22631,
            PendingReboot = true,
            GameModeEnabled = false,
            HagsEnabled = false,
            GpuSupportsHags = true,
            PageFileAutomatic = false,
            StartupAppCount = 12,
            VisualEffectsBestAppearance = true,
            GpuVendor = "AMD",
            GpuDriverAgeDays = 500,
            MissingRuntimes = new[] { "vcpp_x86", "vcpp_x64", "directx_legacy", "dotnet_desktop_8" },
            TempFilesBytes = 7 * Gib,
            WindowsUpdatePending = true,
        };

        var all = RecommendationEngine.Evaluate(everything);
        Check(
            "recommendations: el conjunto completo devuelve las 14 reglas (15 recomendaciones)",
            all.Count == 15 && all.Select(recommendation => recommendation.Id).Distinct().Count() == 15,
            Describe(all));

        var expectedRules = new[]
        {
            "disk_space_low",
            "pending_reboot",
            "game_mode_off",
            "hags_off",
            "gpu_driver_old",
            "vcpp_x86_missing",
            "vcpp_x64_missing",
            "directx_legacy_missing",
            "dotnet_desktop_8_missing",
            "pagefile_manual",
            "startup_apps_many",
            "visual_effects_full",
            "temp_files_large",
            "registry_cleaners_note",
            "winutil_external",
        };
        Check(
            "recommendations: todas las reglas tienen un Id estable presente en el conjunto completo",
            expectedRules.All(rule => all.Any(recommendation => recommendation.Id == rule)),
            string.Join(",", expectedRules.Where(rule => !all.Any(recommendation => recommendation.Id == rule))));

        // --- Fuentes permitidas y https ---
        var sample = all
            .Concat(healthyResult)
            .Concat(RecommendationEngine.Evaluate(new SystemFacts()))
            .ToArray();
        var badSources = sample
            .Where(recommendation =>
                !recommendation.SourceUrl.StartsWith("https://", StringComparison.Ordinal) ||
                !AllowedSources.Contains(recommendation.SourceUrl, StringComparer.Ordinal))
            .ToArray();
        Check(
            "recommendations: toda regla cita una fuente https de la lista permitida",
            badSources.Length == 0,
            string.Join(" | ", badSources.Select(recommendation => $"{recommendation.Id}={recommendation.SourceUrl}")));

        // --- Sin promesas de rendimiento ni cifras inventadas ---
        var forbidden = new[] { "FPS", "%", "boost", "mas rapido", "más rápido" };
        var offenses = sample
            .SelectMany(recommendation => new[] { recommendation.Title, recommendation.Why })
            .Where(text => forbidden.Any(word => text.Contains(word, StringComparison.OrdinalIgnoreCase)))
            .ToArray();
        Check(
            "recommendations: ni titulos ni motivos prometen FPS o porcentajes de mejora",
            offenses.Length == 0,
            string.Join(" | ", offenses));

        Check(
            "recommendations: toda recomendacion tiene texto, evidencia y accion coherente",
            sample.All(IsWellFormed),
            string.Join(" | ", sample.Where(recommendation => !IsWellFormed(recommendation))
                .Select(recommendation => recommendation.Id)));

        // --- Orden determinista: impacto y luego Id ---
        var first = RecommendationEngine.Evaluate(everything);
        var second = RecommendationEngine.Evaluate(everything);
        Check(
            "recommendations: el mismo conjunto de hechos produce el mismo resultado",
            first.SequenceEqual(second),
            Describe(first));

        var ordered = true;
        for (var index = 1; index < first.Count; index++)
        {
            var previous = first[index - 1];
            var current = first[index];
            if (previous.Impact > current.Impact ||
                (previous.Impact == current.Impact &&
                 string.CompareOrdinal(previous.Id, current.Id) >= 0))
            {
                ordered = false;
                break;
            }
        }

        Check(
            "recommendations: el orden es impacto descendente y Id ordinal",
            ordered && first.Count > 1 && first[0].Impact == RecommendationImpact.High,
            Describe(first));

        // --- Hechos vacios: no lanza y devuelve algo coherente ---
        var emptyThrew = false;
        IReadOnlyList<Recommendation> empty = Array.Empty<Recommendation>();
        try
        {
            empty = RecommendationEngine.Evaluate(new SystemFacts());
        }
        catch (Exception exception)
        {
            emptyThrew = true;
            Check(
                "recommendations: un SystemFacts vacio no lanza",
                false,
                $"{exception.GetType().Name}: {exception.Message}");
        }

        if (!emptyThrew)
        {
            Check("recommendations: un SystemFacts vacio no lanza", true);
        }

        Check(
            "recommendations: un SystemFacts vacio devuelve una lista coherente",
            !emptyThrew && empty.Count > 0 &&
                empty.All(IsWellFormed) &&
                empty.Any(recommendation => recommendation.Id == "registry_cleaners_note") &&
                !empty.Any(recommendation => recommendation.Id == "disk_space_low") &&
                empty.Select(recommendation => recommendation.Id)
                    .SequenceEqual(RecommendationEngine.Evaluate(new SystemFacts())
                        .Select(recommendation => recommendation.Id)),
            Describe(empty));
    }

    private static bool Has(SystemFacts facts, string ruleId) =>
        RecommendationEngine.Evaluate(facts).Any(recommendation => recommendation.Id == ruleId);

    private static Recommendation? Find(SystemFacts facts, string ruleId) =>
        RecommendationEngine.Evaluate(facts)
            .FirstOrDefault(recommendation => recommendation.Id == ruleId);

    private static string Describe(IEnumerable<Recommendation> recommendations) =>
        string.Join(",", recommendations.Select(recommendation => recommendation.Id));

    private static bool IsWellFormed(Recommendation recommendation) =>
        !string.IsNullOrWhiteSpace(recommendation.Id) &&
        !string.IsNullOrWhiteSpace(recommendation.Title) &&
        !string.IsNullOrWhiteSpace(recommendation.Why) &&
        !string.IsNullOrWhiteSpace(recommendation.Evidence) &&
        recommendation.SourceUrl.StartsWith("https://", StringComparison.Ordinal) &&
        Enum.IsDefined(recommendation.Impact) &&
        Enum.IsDefined(recommendation.Risk) &&
        Enum.IsDefined(recommendation.ActionKind) &&
        (recommendation.ActionKind == RecommendationActionKind.Inform ||
         !string.IsNullOrWhiteSpace(recommendation.ActionTarget));
}
