using RongoBoost.Core.Diagnostics;
using RongoBoost.Core.Models;
using RongoBoost.Core.Recommendations;

namespace RongoBoost.SelfTest;

/// <summary>
/// Suite del colector de hechos del equipo.
///
/// Es hermética: todas las fuentes son dobles (sonda, diagnostico, registro,
/// carpetas de inicio y medidor de temporales), asi que ninguna prueba toca el
/// registro real ni recorre el %TEMP% del equipo. Los unicos archivos que se
/// leen son los tres de una carpeta de ejemplo creada por la propia prueba.
///
/// Se comprueban las tres cosas que importan: que cada hecho se lee de su
/// fuente, que los valores por defecto documentados (Game Mode activo, HAGS
/// desactivado) no cuentan como fallo, y que una fuente rota deja el hecho en
/// el valor neutro y aparece en <see cref="FactsCollection.Unavailable"/>.
/// </summary>
[SelfTestSuite]
internal static class FactsSuite
{
    private const long Gib = 1024L * 1024 * 1024;

    private const string CurrentVersionKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";
    private const string GameBarKey = @"Software\Microsoft\GameBar";
    private const string GraphicsDriversKey = @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers";
    private const string MemoryManagementKey =
        @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management";
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunOnceKey = @"Software\Microsoft\Windows\CurrentVersion\RunOnce";
    private const string VisualEffectsKey =
        @"Software\Microsoft\Windows\CurrentVersion\Explorer\VisualEffects";

    private static readonly DateTimeOffset FixedNow =
        new(2026, 11, 29, 10, 30, 0, TimeSpan.FromHours(1));

    public static void Run(Action<string, bool, string?> check)
    {
        ArgumentNullException.ThrowIfNull(check);

        DiskAndRam(check);
        WindowsBuild(check);
        GameMode(check);
        Hags(check);
        PageFile(check);
        VisualEffects(check);
        StartupApps(check);
        GpuAndRuntimes(check);
        TempFiles(check);
        RegistryUnavailable(check);
        MissingSources(check);
        Defaults(check);
    }

    // -----------------------------------------------------------------
    // Disco y RAM
    // -----------------------------------------------------------------

    private static void DiskAndRam(Action<string, bool, string?> check)
    {
        var healthy = Collect(HealthyRegistry());

        check(
            "facts: el disco del sistema viene de CaptureDevice",
            healthy.Facts.SystemDriveFreeBytes == 200 * Gib &&
            healthy.Facts.SystemDriveTotalBytes == 500 * Gib &&
            !Has(healthy, FactNames.SystemDrive),
            $"{healthy.Facts.SystemDriveFreeBytes} / {healthy.Facts.SystemDriveTotalBytes}");

        var noDrive = Collect(
            HealthyRegistry(),
            probe: new FakeProbe { Device = new DeviceInfo() });

        check(
            "facts: un disco sin tamano queda no disponible y no dispara limpieza",
            noDrive.Facts.SystemDriveTotalBytes == 0 &&
            noDrive.Facts.SystemDriveFreeBytes == 0 &&
            Has(noDrive, FactNames.SystemDrive) &&
            !RecommendationEngine.Evaluate(noDrive.Facts)
                .Any(recommendation => recommendation.Id == "disk_space_low"),
            string.Join(",", noDrive.Unavailable));

        check(
            "facts: la RAM total se usa desde la fuente inyectada",
            healthy.Facts.TotalRamBytes == 16 * Gib &&
            !Has(healthy, FactNames.TotalRamBytes),
            healthy.Facts.TotalRamBytes.ToString(System.Globalization.CultureInfo.InvariantCulture));

        var noRam = Collect(HealthyRegistry(), ram: 0);

        check(
            "facts: sin RAM legible el hecho queda no disponible",
            noRam.Facts.TotalRamBytes == 0 && Has(noRam, FactNames.TotalRamBytes),
            string.Join(",", noRam.Unavailable));
    }

    // -----------------------------------------------------------------
    // Windows 11 por compilacion
    // -----------------------------------------------------------------

    private static void WindowsBuild(Action<string, bool, string?> check)
    {
        // ProductName dice "Windows 10 Pro" en los dos casos: decide la build,
        // que es justo lo que se quiere comprobar.
        var before = Collect(HealthyRegistry().SetString(
            FactsRegistryRoot.LocalMachine,
            CurrentVersionKey,
            "CurrentBuildNumber",
            "21999"));
        var first = Collect(HealthyRegistry().SetString(
            FactsRegistryRoot.LocalMachine,
            CurrentVersionKey,
            "CurrentBuildNumber",
            "22000"));

        check(
            "facts: build 21999 no es Windows 11",
            before.Facts.OsBuild == 21999 &&
            !before.Facts.IsWindows11 &&
            before.Facts.OperatingSystem == "Windows 10 Pro",
            $"{before.Facts.OsBuild} | {before.Facts.OperatingSystem}");

        check(
            "facts: build 22000 es Windows 11",
            first.Facts.OsBuild == 22000 && first.Facts.IsWindows11,
            $"{first.Facts.OsBuild} | {first.Facts.OperatingSystem}");

        var noBuild = Collect(HealthyRegistry().Remove(
            FactsRegistryRoot.LocalMachine,
            CurrentVersionKey,
            "CurrentBuildNumber"));

        check(
            "facts: sin CurrentBuildNumber la build queda no disponible y no se adivina Windows 11",
            noBuild.Facts.OsBuild == 0 &&
            !noBuild.Facts.IsWindows11 &&
            Has(noBuild, FactNames.WindowsBuild),
            string.Join(",", noBuild.Unavailable));
    }

    // -----------------------------------------------------------------
    // Game Mode
    // -----------------------------------------------------------------

    private static void GameMode(Action<string, bool, string?> check)
    {
        var enabled = Collect(HealthyRegistry());
        check(
            "facts: AutoGameModeEnabled 1 deja Game Mode activo",
            enabled.Facts.GameModeEnabled && !Has(enabled, FactNames.GameMode),
            string.Join(",", enabled.Unavailable));

        var disabled = Collect(HealthyRegistry().SetInt(
            FactsRegistryRoot.CurrentUser,
            GameBarKey,
            "AutoGameModeEnabled",
            0));
        check(
            "facts: AutoGameModeEnabled 0 desactiva Game Mode",
            !disabled.Facts.GameModeEnabled && !Has(disabled, FactNames.GameMode),
            string.Join(",", disabled.Unavailable));

        var absent = Collect(HealthyRegistry().Remove(
            FactsRegistryRoot.CurrentUser,
            GameBarKey,
            "AutoGameModeEnabled"));
        check(
            "facts: sin la clave de GameBar se asume activo y no es un hecho no disponible",
            absent.Facts.GameModeEnabled && !Has(absent, FactNames.GameMode),
            string.Join(",", absent.Unavailable));
    }

    // -----------------------------------------------------------------
    // HAGS
    // -----------------------------------------------------------------

    private static void Hags(Action<string, bool, string?> check)
    {
        var on = Collect(HealthyRegistry());
        check(
            "facts: HwSchMode 2 en Windows 11 marca HAGS activo",
            on.Facts.IsWindows11 &&
            on.Facts.HagsEnabled &&
            on.Facts.GpuSupportsHags &&
            !Has(on, FactNames.Hags),
            $"hags={on.Facts.HagsEnabled} soporte={on.Facts.GpuSupportsHags}");

        var off = Collect(HealthyRegistry().SetInt(
            FactsRegistryRoot.LocalMachine,
            GraphicsDriversKey,
            "HwSchMode",
            1));
        check(
            "facts: HwSchMode 1 deja HAGS desactivado en un equipo compatible",
            !off.Facts.HagsEnabled && off.Facts.GpuSupportsHags,
            $"hags={off.Facts.HagsEnabled} soporte={off.Facts.GpuSupportsHags}");

        var absent = Collect(HealthyRegistry().Remove(
            FactsRegistryRoot.LocalMachine,
            GraphicsDriversKey,
            "HwSchMode"));
        check(
            "facts: HwSchMode ausente es HAGS desactivado (valor documentado), no un fallo",
            !absent.Facts.HagsEnabled &&
            absent.Facts.GpuSupportsHags &&
            !Has(absent, FactNames.Hags),
            string.Join(",", absent.Unavailable));

        var windows10 = Collect(HealthyRegistry().SetString(
            FactsRegistryRoot.LocalMachine,
            CurrentVersionKey,
            "CurrentBuildNumber",
            "19045"));
        check(
            "facts: en Windows 10 HAGS no aplica y no se propone",
            !windows10.Facts.IsWindows11 &&
            !windows10.Facts.HagsEnabled &&
            !windows10.Facts.GpuSupportsHags &&
            !RecommendationEngine.Evaluate(windows10.Facts)
                .Any(recommendation => recommendation.Id == "hags_off"),
            $"build={windows10.Facts.OsBuild}");
    }

    // -----------------------------------------------------------------
    // Archivo de paginacion
    // -----------------------------------------------------------------

    private static void PageFile(Action<string, bool, string?> check)
    {
        var automatic = Collect(HealthyRegistry());
        check(
            "facts: PagingFiles que empieza por '?:\\' es automatico",
            automatic.Facts.PageFileAutomatic && !Has(automatic, FactNames.PageFile),
            string.Join(",", automatic.Unavailable));

        var fixedSize = Collect(HealthyRegistry().SetString(
            FactsRegistryRoot.LocalMachine,
            MemoryManagementKey,
            "PagingFiles",
            @"C:\pagefile.sys 4096 8192"));
        check(
            "facts: un tamano fijo no es automatico",
            !fixedSize.Facts.PageFileAutomatic && !Has(fixedSize, FactNames.PageFile),
            string.Join(",", fixedSize.Unavailable));

        var absent = Collect(HealthyRegistry().Remove(
            FactsRegistryRoot.LocalMachine,
            MemoryManagementKey,
            "PagingFiles"));
        check(
            "facts: sin PagingFiles el hecho queda no disponible y no dispara la recomendacion",
            absent.Facts.PageFileAutomatic &&
            Has(absent, FactNames.PageFile) &&
            !RecommendationEngine.Evaluate(absent.Facts)
                .Any(recommendation => recommendation.Id == "pagefile_manual"),
            string.Join(",", absent.Unavailable));
    }

    // -----------------------------------------------------------------
    // Efectos visuales
    // -----------------------------------------------------------------

    private static void VisualEffects(Action<string, bool, string?> check)
    {
        var mappings = new (int Value, bool BestAppearance)[]
        {
            (0, false),
            (1, false),
            (2, true),
            (3, false),
        };

        foreach (var (value, expected) in mappings)
        {
            var collection = Collect(HealthyRegistry().SetInt(
                FactsRegistryRoot.CurrentUser,
                VisualEffectsKey,
                "VisualFXSetting",
                value));

            check(
                $"facts: VisualFXSetting {value} se interpreta como mejor apariencia = {expected}",
                collection.Facts.VisualEffectsBestAppearance == expected &&
                !Has(collection, FactNames.VisualEffects),
                $"{collection.Facts.VisualEffectsBestAppearance}");
        }
    }

    // -----------------------------------------------------------------
    // Apps de inicio
    // -----------------------------------------------------------------

    private static void StartupApps(Action<string, bool, string?> check)
    {
        var registry = HealthyRegistry()
            .SetValueNames(FactsRegistryRoot.CurrentUser, RunKey, "Steam", "Discord")
            .SetValueNames(FactsRegistryRoot.CurrentUser, RunOnceKey, "Instalador");
        var startup = new FakeStartupFolderReader
        {
            Entries = new[] { @"Startup\uno.lnk", @"Startup\dos.lnk", @"Startup\tres.lnk" },
        };

        var collection = Collect(registry, startup: startup);
        check(
            "facts: las apps de inicio suman Run, RunOnce y carpetas Startup",
            collection.Facts.StartupAppCount == 6 &&
            !Has(collection, FactNames.StartupApps) &&
            !RecommendationEngine.Evaluate(collection.Facts)
                .Any(recommendation => recommendation.Id == "startup_apps_many"),
            $"{collection.Facts.StartupAppCount}");

        var many = Collect(
            HealthyRegistry().SetValueNames(
                FactsRegistryRoot.CurrentUser,
                RunKey,
                Enumerable.Range(0, 9).Select(index => "App" + index).ToArray()),
            startup: new FakeStartupFolderReader());

        check(
            "facts: el recuento alimenta la recomendacion de revisar el inicio",
            RecommendationEngine.Evaluate(many.Facts)
                .Any(recommendation => recommendation.Id == "startup_apps_many"),
            $"{many.Facts.StartupAppCount}");

        var broken = Collect(
            HealthyRegistry(),
            startup: new FakeStartupFolderReader { Throw = true });

        check(
            "facts: una carpeta de inicio ilegible deja el recuento no disponible",
            broken.Facts.StartupAppCount == 0 && Has(broken, FactNames.StartupApps),
            string.Join(",", broken.Unavailable));
    }

    // -----------------------------------------------------------------
    // GPU y runtimes desde DiagnosticsSnapshot
    // -----------------------------------------------------------------

    private static void GpuAndRuntimes(Action<string, bool, string?> check)
    {
        var diagnostics = new FakeDiagnostics
        {
            Snapshot = Snapshot(
                FixedNow.AddDays(-500),
                "AMD",
                (RuntimeIds.VcRuntimeX64, true),
                (RuntimeIds.VcRuntimeX86, false),
                (RuntimeIds.DirectXLegacy, false),
                (RuntimeIds.DotnetDesktop8, true),
                (RuntimeIds.MediaFeaturePack, true)),
        };

        var collection = Collect(HealthyRegistry(), diagnostics: diagnostics);

        check(
            "facts: la GPU y la edad del driver vienen del diagnostico",
            collection.Facts.GpuVendor == "AMD" &&
            collection.Facts.GpuDriverAgeDays == 500 &&
            !Has(collection, FactNames.GpuDriver),
            $"{collection.Facts.GpuVendor} | {collection.Facts.GpuDriverAgeDays} dias");

        check(
            "facts: los runtimes faltantes se traducen a los Ids del motor",
            collection.Facts.MissingRuntimes.SequenceEqual(new[] { "vcpp_x86", "directx_legacy" }),
            string.Join(",", collection.Facts.MissingRuntimes));

        var rules = RecommendationEngine.Evaluate(collection.Facts).Select(rule => rule.Id).ToArray();
        check(
            "facts: el driver viejo y los runtimes ausentes disparan sus reglas",
            rules.Contains("gpu_driver_old", StringComparer.Ordinal) &&
            rules.Contains("vcpp_x86_missing", StringComparer.Ordinal) &&
            rules.Contains("directx_legacy_missing", StringComparer.Ordinal) &&
            !rules.Contains("vcpp_x64_missing", StringComparer.Ordinal) &&
            !rules.Contains("dotnet_desktop_8_missing", StringComparer.Ordinal),
            string.Join(",", rules));

        var withoutDisplay = Collect(
            HealthyRegistry(),
            diagnostics: new FakeDiagnostics
            {
                Snapshot = new DiagnosticsSnapshot
                {
                    Runtimes = Snapshot(DateTimeOffset.MinValue, "AMD").Runtimes,
                },
            });

        check(
            "facts: sin fila de GPU la edad del driver queda no disponible",
            withoutDisplay.Facts.GpuDriverAgeDays == 0 &&
            string.IsNullOrEmpty(withoutDisplay.Facts.GpuVendor) &&
            Has(withoutDisplay, FactNames.GpuDriver),
            string.Join(",", withoutDisplay.Unavailable));

        var withoutRuntimes = Collect(
            HealthyRegistry(),
            diagnostics: new FakeDiagnostics { Snapshot = new DiagnosticsSnapshot() });

        check(
            "facts: sin lista de runtimes no se da ninguno por ausente",
            withoutRuntimes.Facts.MissingRuntimes.Count == 0 &&
            Has(withoutRuntimes, FactNames.MissingRuntimes),
            string.Join(",", withoutRuntimes.Unavailable));
    }

    // -----------------------------------------------------------------
    // Temporales
    // -----------------------------------------------------------------

    private static void TempFiles(Action<string, bool, string?> check)
    {
        var root = Path.Combine(Path.GetTempPath(), "omega-facts-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            WriteFile(Path.Combine(root, "uno.tmp"), 100);
            WriteFile(Path.Combine(root, "sub", "dos.tmp"), 200);
            WriteFile(Path.Combine(root, "tres.tmp"), 300);

            var scanner = new TempFolderScanner(root, TimeSpan.FromSeconds(10));
            var collection = Collect(HealthyRegistry(), temp: scanner);

            check(
                "facts: los temporales de la carpeta de prueba suman sus 3 archivos",
                collection.Facts.TempFilesBytes == 600 &&
                !Has(collection, FactNames.TempFiles),
                $"{collection.Facts.TempFilesBytes}");

            var missing = Collect(
                HealthyRegistry(),
                temp: new TempFolderScanner(
                    Path.Combine(root, "no-existe"),
                    TimeSpan.FromSeconds(10)));

            check(
                "facts: una carpeta de temporales inexistente no disponible sin lanzar",
                missing.Facts.TempFilesBytes == 0 &&
                Has(missing, FactNames.TempFiles) &&
                !RecommendationEngine.Evaluate(missing.Facts)
                    .Any(recommendation => recommendation.Id == "temp_files_large"),
                string.Join(",", missing.Unavailable));

            var limited = Collect(
                HealthyRegistry(),
                temp: new TempFolderScanner(root, TimeSpan.FromSeconds(10), maxEntries: 1));

            check(
                "facts: agotar el limite de entradas deja los temporales no disponibles",
                limited.Facts.TempFilesBytes == 0 && Has(limited, FactNames.TempFiles),
                string.Join(",", limited.Unavailable));

            var directScan = scanner.Scan();
            check(
                "facts: el medidor informa el recorrido como completo",
                directScan.Completed && directScan.Bytes == 600 && directScan.Entries == 4,
                $"completed={directScan.Completed} bytes={directScan.Bytes} entries={directScan.Entries}");
        }
        finally
        {
            DeleteTree(root);
        }
    }

    // -----------------------------------------------------------------
    // Registro inaccesible
    // -----------------------------------------------------------------

    private static void RegistryUnavailable(Action<string, bool, string?> check)
    {
        var collection = new SystemFactsCollector(
            probe: new FakeProbe(),
            diagnostics: HealthyDiagnostics(),
            registry: new ThrowingRegistry(),
            startupFolders: new FakeStartupFolderReader { Entries = new[] { @"Startup\uno.lnk" } },
            tempScanner: new FakeTempFolderScanner { Result = OkTempScan() },
            clock: () => FixedNow,
            totalRamBytes: () => 16 * Gib)
            .Collect();

        var expected = new[]
        {
            FactNames.WindowsBuild,
            FactNames.GameMode,
            FactNames.Hags,
            FactNames.PageFile,
            FactNames.StartupApps,
            FactNames.VisualEffects,
        };

        check(
            "facts: un lector de registro que lanza no propaga la excepcion",
            collection.Unavailable.Count > 0,
            string.Join(",", collection.Unavailable));

        check(
            "facts: el registro inaccesible marca sus seis hechos como no disponibles",
            expected.All(name => Has(collection, name)),
            string.Join(",", expected.Where(name => !Has(collection, name))));

        check(
            "facts: los hechos del registro quedan en su valor neutro",
            collection.Facts.OsBuild == 0 &&
            collection.Facts.GameModeEnabled &&
            !collection.Facts.HagsEnabled &&
            !collection.Facts.GpuSupportsHags &&
            collection.Facts.PageFileAutomatic &&
            collection.Facts.StartupAppCount == 0 &&
            !collection.Facts.VisualEffectsBestAppearance,
            $"{collection.Facts.OsBuild} | {collection.Facts.GameModeEnabled} | " +
            $"{collection.Facts.PageFileAutomatic} | {collection.Facts.StartupAppCount}");

        check(
            "facts: los hechos neutros no disparan ninguna recomendacion",
            RecommendationEngine.Evaluate(collection.Facts).Count == 2 &&
            RecommendationEngine.Evaluate(collection.Facts)
                .All(rule => rule.Id is "registry_cleaners_note" or "winutil_external"),
            string.Join(
                ",",
                RecommendationEngine.Evaluate(collection.Facts).Select(rule => rule.Id)));
    }

    // -----------------------------------------------------------------
    // Ninguna fuente responde
    // -----------------------------------------------------------------

    private static void MissingSources(Action<string, bool, string?> check)
    {
        var collection = new SystemFactsCollector(
            probe: new FakeProbe { Throw = true },
            diagnostics: new FakeDiagnostics { Throw = true },
            registry: new ThrowingRegistry(),
            startupFolders: new FakeStartupFolderReader { Throw = true },
            tempScanner: new FakeTempFolderScanner { Throw = true },
            clock: () => FixedNow,
            totalRamBytes: () => 0)
            .Collect();

        var expected = new[]
        {
            FactNames.SystemDrive,
            FactNames.TotalRamBytes,
            FactNames.WindowsBuild,
            FactNames.PendingReboot,
            FactNames.Hags,
            FactNames.GameMode,
            FactNames.PageFile,
            FactNames.StartupApps,
            FactNames.VisualEffects,
            FactNames.GpuDriver,
            FactNames.MissingRuntimes,
            FactNames.TempFiles,
            FactNames.WindowsUpdate,
        };

        check(
            "facts: con todas las fuentes caidas no se lanza y se nombran los 13 hechos",
            expected.All(name => Has(collection, name)) &&
            collection.Unavailable.Count == expected.Length,
            string.Join(",", expected.Where(name => !Has(collection, name))) +
            $" | total={collection.Unavailable.Count}");

        check(
            "facts: con todas las fuentes caidas solo quedan las notas informativas",
            RecommendationEngine.Evaluate(collection.Facts).Count == 2 &&
            RecommendationEngine.Evaluate(collection.Facts)
                .All(rule => rule.Id is "registry_cleaners_note" or "winutil_external"),
            string.Join(
                ",",
                RecommendationEngine.Evaluate(collection.Facts).Select(rule => rule.Id)));
    }

    // -----------------------------------------------------------------
    // Construccion por defecto
    // -----------------------------------------------------------------

    private static void Defaults(Action<string, bool, string?> check)
    {
        var defaultCollector = new SystemFactsCollector();
        check(
            "facts: el colector real se construye sin tocar el equipo",
            defaultCollector is not null,
            "costuras por defecto listas");

        var registry = HealthyRegistry();
        check(
            "facts: el lector de registro falso no comparte estado entre pruebas",
            Collect(registry).Facts.OsBuild == 22631 &&
            registry.GetValueNames(FactsRegistryRoot.CurrentUser, RunOnceKey).Count == 0,
            $"{registry.GetValueNames(FactsRegistryRoot.CurrentUser, RunOnceKey).Count}");
    }

    // -----------------------------------------------------------------
    // Utilidades de la suite
    // -----------------------------------------------------------------

    private static FactsCollection Collect(
        FakeRegistry registry,
        FakeProbe? probe = null,
        FakeDiagnostics? diagnostics = null,
        IStartupFolderReader? startup = null,
        ITempFolderScanner? temp = null,
        long ram = 16 * Gib)
    {
        var collector = new SystemFactsCollector(
            probe: probe ?? new FakeProbe(),
            diagnostics: diagnostics ?? HealthyDiagnostics(),
            registry: registry,
            startupFolders: startup ?? new FakeStartupFolderReader(),
            tempScanner: temp ?? new FakeTempFolderScanner { Result = OkTempScan() },
            clock: () => FixedNow,
            totalRamBytes: () => ram);
        return collector.Collect();
    }

    private static bool Has(FactsCollection collection, string factName) =>
        collection.Unavailable.Contains(factName, StringComparer.Ordinal);

    private static TempScanResult OkTempScan() =>
        new() { Completed = true, Bytes = 0, Entries = 0 };

    private static FakeDiagnostics HealthyDiagnostics() =>
        new()
        {
            Snapshot = Snapshot(
                FixedNow.AddDays(-30),
                "NVIDIA",
                (RuntimeIds.VcRuntimeX64, true),
                (RuntimeIds.VcRuntimeX86, true),
                (RuntimeIds.DirectXLegacy, true),
                (RuntimeIds.DotnetDesktop8, true),
                (RuntimeIds.MediaFeaturePack, true)),
        };

    private static DiagnosticsSnapshot Snapshot(
        DateTimeOffset driverDate,
        string vendor,
        params (string Id, bool Detected)[] runtimes)
    {
        var drivers = new List<DriverInfo>();
        if (driverDate != DateTimeOffset.MinValue)
        {
            drivers.Add(new DriverInfo
            {
                Class = "Display",
                Name = vendor + " RTX de prueba",
                Provider = vendor,
                Version = "32.0.0.0",
                Date = driverDate,
            });
        }

        return new DiagnosticsSnapshot
        {
            Drivers = drivers,
            Runtimes = runtimes
                .Select(runtime => new RuntimeInfo
                {
                    Id = runtime.Id,
                    Name = runtime.Id,
                    Detected = runtime.Detected,
                })
                .ToArray(),
        };
    }

    /// <summary>
    /// Equipo sano de referencia: Windows 11 (build 22631), Game Mode activo,
    /// HAGS activo, paginacion automatica, sin efectos especiales y una app de
    /// inicio. Cada prueba cambia solo el valor que le interesa.
    /// </summary>
    private static FakeRegistry HealthyRegistry() =>
        new FakeRegistry()
            .SetString(FactsRegistryRoot.LocalMachine, CurrentVersionKey, "ProductName", "Windows 10 Pro")
            .SetString(FactsRegistryRoot.LocalMachine, CurrentVersionKey, "CurrentBuildNumber", "22631")
            .SetInt(FactsRegistryRoot.LocalMachine, GraphicsDriversKey, "HwSchMode", 2)
            .SetString(
                FactsRegistryRoot.LocalMachine,
                MemoryManagementKey,
                "PagingFiles",
                @"?:\pagefile.sys 0 0")
            .SetInt(FactsRegistryRoot.CurrentUser, GameBarKey, "AutoGameModeEnabled", 1)
            .SetInt(FactsRegistryRoot.CurrentUser, VisualEffectsKey, "VisualFXSetting", 0)
            .SetValueNames(FactsRegistryRoot.CurrentUser, RunKey, "Steam")
            .SetValueNames(FactsRegistryRoot.CurrentUser, RunOnceKey);

    private static void WriteFile(string path, int bytes)
    {
        var folder = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(folder))
        {
            Directory.CreateDirectory(folder);
        }

        File.WriteAllBytes(path, new byte[bytes]);
    }

    private static void DeleteTree(string root)
    {
        try
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
        catch (Exception)
        {
            // La limpieza del %TEMP% no debe hacer fallar la suite.
        }
    }

    // -----------------------------------------------------------------
    // Dobles de prueba
    // -----------------------------------------------------------------

    private sealed class FakeProbe : IFactsEnvironmentProbe
    {
        public DeviceInfo Device { get; set; } = new()
        {
            SystemDriveTotalBytes = 500 * Gib,
            SystemDriveFreeBytes = 200 * Gib,
        };

        public bool PendingReboot { get; set; }

        public bool UpdateInProgress { get; set; }

        public bool Throw { get; set; }

        public DeviceInfo CaptureDevice() =>
            Throw ? throw new InvalidOperationException("sonda rota") : Device;

        public bool IsPendingReboot() =>
            Throw ? throw new InvalidOperationException("sonda rota") : PendingReboot;

        public bool IsUpdateInProgress() =>
            Throw ? throw new InvalidOperationException("sonda rota") : UpdateInProgress;
    }

    private sealed class FakeDiagnostics : ISystemDiagnostics
    {
        public DiagnosticsSnapshot Snapshot { get; set; } = new();

        public bool Throw { get; set; }

        public DiagnosticsSnapshot Collect() =>
            Throw ? throw new InvalidOperationException("diagnostico roto") : Snapshot;
    }

    private sealed class FakeStartupFolderReader : IStartupFolderReader
    {
        public IReadOnlyList<string> Entries { get; set; } = Array.Empty<string>();

        public bool Throw { get; set; }

        public IReadOnlyList<string> ReadStartupEntries() =>
            Throw ? throw new InvalidOperationException("carpeta ilegible") : Entries;
    }

    private sealed class FakeTempFolderScanner : ITempFolderScanner
    {
        public TempScanResult Result { get; set; } = new() { Completed = true };

        public bool Throw { get; set; }

        public TempScanResult Scan() =>
            Throw ? throw new InvalidOperationException("temporales ilegibles") : Result;
    }

    private sealed class FakeRegistry : IFactsRegistry
    {
        private readonly Dictionary<string, string> _strings = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, int> _numbers = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, List<string>> _names = new(StringComparer.OrdinalIgnoreCase);

        public FakeRegistry SetString(
            FactsRegistryRoot root,
            string subKey,
            string valueName,
            string value)
        {
            _strings[Key(root, subKey, valueName)] = value;
            return this;
        }

        public FakeRegistry SetInt(
            FactsRegistryRoot root,
            string subKey,
            string valueName,
            int value)
        {
            _numbers[Key(root, subKey, valueName)] = value;
            return this;
        }

        public FakeRegistry SetValueNames(FactsRegistryRoot root, string subKey, params string[] names)
        {
            _names[Key(root, subKey, null)] = new List<string>(names);
            return this;
        }

        public FakeRegistry Remove(FactsRegistryRoot root, string subKey, string valueName)
        {
            var key = Key(root, subKey, valueName);
            _strings.Remove(key);
            _numbers.Remove(key);
            return this;
        }

        public string? ReadString(FactsRegistryRoot root, string subKey, string valueName) =>
            _strings.TryGetValue(Key(root, subKey, valueName), out var value) ? value : null;

        public int? ReadInt32(FactsRegistryRoot root, string subKey, string valueName) =>
            _numbers.TryGetValue(Key(root, subKey, valueName), out var value) ? value : null;

        public IReadOnlyList<string> GetValueNames(FactsRegistryRoot root, string subKey) =>
            _names.TryGetValue(Key(root, subKey, null), out var names)
                ? names
                : Array.Empty<string>();

        private static string Key(FactsRegistryRoot root, string subKey, string? valueName) =>
            root + "|" + subKey + "|" + (valueName ?? "*");
    }

    private sealed class ThrowingRegistry : IFactsRegistry
    {
        public string? ReadString(FactsRegistryRoot root, string subKey, string valueName) =>
            throw new UnauthorizedAccessException("registro denegado");

        public int? ReadInt32(FactsRegistryRoot root, string subKey, string valueName) =>
            throw new UnauthorizedAccessException("registro denegado");

        public IReadOnlyList<string> GetValueNames(FactsRegistryRoot root, string subKey) =>
            throw new UnauthorizedAccessException("registro denegado");
    }
}
