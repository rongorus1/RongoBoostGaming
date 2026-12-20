using System.Globalization;
using System.Runtime.InteropServices;
using RongoBoost.Core.Diagnostics;
using RongoBoost.Core.Models;
using RongoBoost.Core.Services;

namespace RongoBoost.Core.Recommendations;

/// <summary>
/// Hechos reunidos del equipo. <see cref="Unavailable"/> nombra los hechos que
/// no se pudieron leer (ver <see cref="FactNames"/>); en esos casos
/// <see cref="Facts"/> lleva el valor neutro que no dispara ninguna
/// recomendacion.
/// </summary>
public sealed record FactsCollection(SystemFacts Facts, IReadOnlyList<string> Unavailable);

/// <summary>
/// Nombres estables de los hechos que pueden quedar sin leer. Cada constante
/// documenta el valor neutro que se usa en su lugar y por que ese valor no
/// genera aviso.
/// </summary>
public static class FactNames
{
    /// <summary>
    /// Espacio libre y total del disco del sistema. Neutro: total 0, y el motor
    /// no opina de espacio cuando no conoce el total.
    /// </summary>
    public const string SystemDrive = "system_drive";

    /// <summary>
    /// RAM total (GlobalMemoryStatusEx). Neutro: 0, porque la regla de efectos
    /// visuales exige una RAM conocida y mayor que cero.
    /// </summary>
    public const string TotalRamBytes = "total_ram_bytes";

    /// <summary>
    /// Compilacion de Windows. Neutro: 0, que no es Windows 11; sin ese dato no
    /// se propone HAGS ni se adivina la version.
    /// </summary>
    public const string WindowsBuild = "windows_build";

    /// <summary>Reinicio pendiente. Neutro: false (no se pide reiniciar a ciegas).</summary>
    public const string PendingReboot = "pending_reboot";

    /// <summary>
    /// Game Mode. Neutro: activo, que es el valor por defecto de Windows y el
    /// que no pide cambios al usuario.
    /// </summary>
    public const string GameMode = "game_mode";

    /// <summary>
    /// HAGS. Neutro: desactivado y GPU no compatible; la regla exige las dos
    /// cosas, asi que no se propone nada.
    /// </summary>
    public const string Hags = "hags";

    /// <summary>
    /// Archivo de paginacion. Neutro: automatico (no se pide tocarlo).
    /// </summary>
    public const string PageFile = "page_file";

    /// <summary>
    /// Apps de inicio. Neutro: 0, por debajo del maximo de 8 del motor.
    /// </summary>
    public const string StartupApps = "startup_apps";

    /// <summary>
    /// Efectos visuales. Neutro: false ("no esta en mejor apariencia").
    /// </summary>
    public const string VisualEffects = "visual_effects";

    /// <summary>
    /// GPU y edad del driver. Neutro: edad 0 dias, por debajo de los umbrales
    /// de sugerencia de frescura del motor (365 dias, 1 ano) y de revision de
    /// controladores (1095 dias, 3 anos).
    /// </summary>
    public const string GpuDriver = "gpu_driver";

    /// <summary>
    /// Runtimes faltantes. Neutro: lista vacia (ningun runtime se da por ausente
    /// sin evidencia).
    /// </summary>
    public const string MissingRuntimes = "missing_runtimes";

    /// <summary>
    /// Tamano de los temporales. Neutro: 0 bytes, por debajo del umbral de 5 GB.
    /// </summary>
    public const string TempFiles = "temp_files";

    /// <summary>
    /// Actualizacion de Windows en curso. Neutro: false.
    /// </summary>
    public const string WindowsUpdate = "windows_update";
}

/// <summary>
/// Reune los hechos del equipo que consume <see cref="RecommendationEngine"/>.
/// Es solo lectura: no escribe archivos, no instala, no lanza procesos propios
/// y no cambia ninguna configuracion.
///
/// Cada hecho tiene su fuente y su guarda. Si una fuente falla, el hecho toma
/// el valor neutro documentado en <see cref="FactNames"/> y su nombre se anade
/// a <see cref="FactsCollection.Unavailable"/>; nunca se inventa un valor que
/// pudiera disparar una recomendacion.
/// </summary>
public sealed class SystemFactsCollector
{
    private const string CurrentVersionKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";
    private const string GameBarKey = @"Software\Microsoft\GameBar";
    private const string GraphicsDriversKey = @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers";
    private const string MemoryManagementKey =
        @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management";
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunOnceKey = @"Software\Microsoft\Windows\CurrentVersion\RunOnce";
    private const string VisualEffectsKey =
        @"Software\Microsoft\Windows\CurrentVersion\Explorer\VisualEffects";

    private const string AutoGameModeValue = "AutoGameModeEnabled";
    private const string HagsValue = "HwSchMode";
    private const string PagingFilesValue = "PagingFiles";
    private const string VisualEffectsValue = "VisualFXSetting";
    private const string BuildNumberValue = "CurrentBuildNumber";
    private const string ProductNameValue = "ProductName";

    private const int Windows11FirstBuild = 22000;
    private const int HagsEnabledMode = 2;
    private const int VisualEffectsBestAppearanceMode = 2;
    private const string DisplayClass = "Display";

    private readonly IFactsEnvironmentProbe _probe;
    private readonly ISystemDiagnostics _diagnostics;
    private readonly IFactsRegistry _registry;
    private readonly IStartupFolderReader _startupFolders;
    private readonly ITempFolderScanner _tempScanner;
    private readonly Func<DateTimeOffset> _clock;
    private readonly Func<long> _totalRamBytes;

    /// <summary>
    /// Colector real: sonda de entorno, diagnostico, registro de Windows,
    /// carpetas de inicio, medidor de %TEMP% y reloj del sistema.
    /// </summary>
    public SystemFactsCollector()
        : this(null, null, null, null, null, null, null)
    {
    }

    /// <summary>
    /// Colector con costuras inyectables. Cualquier argumento nulo usa la
    /// implementacion real, de modo que la construccion nunca falla.
    /// </summary>
    /// <param name="probe">Disco, reinicio pendiente y actualizacion en curso.</param>
    /// <param name="diagnostics">Drivers y redistribuibles (GPU, edad y runtimes).</param>
    /// <param name="registry">Lectura del registro (build, Game Mode, HAGS...).</param>
    /// <param name="startupFolders">Carpetas de inicio del usuario y del sistema.</param>
    /// <param name="tempScanner">Medidor de la carpeta de temporales.</param>
    /// <param name="clock">Reloj para la edad del driver; por defecto la hora local.</param>
    /// <param name="totalRamBytes">RAM total; por defecto GlobalMemoryStatusEx.</param>
    public SystemFactsCollector(
        IFactsEnvironmentProbe? probe = null,
        ISystemDiagnostics? diagnostics = null,
        IFactsRegistry? registry = null,
        IStartupFolderReader? startupFolders = null,
        ITempFolderScanner? tempScanner = null,
        Func<DateTimeOffset>? clock = null,
        Func<long>? totalRamBytes = null)
    {
        _probe = probe ?? new EnvironmentProbeSource();
        _diagnostics = diagnostics ?? new SystemDiagnostics();
        _registry = registry ?? new WindowsFactsRegistry();
        _startupFolders = startupFolders ?? new StartupFolderReader();
        _tempScanner = tempScanner ?? new TempFolderScanner();
        _clock = clock ?? (() => DateTimeOffset.Now);
        _totalRamBytes = totalRamBytes ?? ReadTotalRamBytes;
    }

    /// <summary>
    /// Reune todos los hechos. Nunca lanza: los fallos se reflejan en el valor
    /// neutro del hecho y en <see cref="FactsCollection.Unavailable"/>.
    /// </summary>
    public FactsCollection Collect()
    {
        var unavailable = new List<string>();

        void Unavailable(string name)
        {
            if (!unavailable.Contains(name, StringComparer.Ordinal))
            {
                unavailable.Add(name);
            }
        }

        // --- Disco del sistema: EnvironmentProbe.CaptureDevice() ---
        var driveFree = 0L;
        var driveTotal = 0L;
        var device = CaptureDevice();
        if (device is not null && device.SystemDriveTotalBytes > 0)
        {
            driveFree = Math.Clamp(device.SystemDriveFreeBytes, 0, device.SystemDriveTotalBytes);
            driveTotal = device.SystemDriveTotalBytes;
        }
        else
        {
            Unavailable(FactNames.SystemDrive);
        }

        // --- RAM total: GlobalMemoryStatusEx (kernel32) ---
        var totalRam = 0L;
        try
        {
            totalRam = _totalRamBytes();
        }
        catch (Exception)
        {
            totalRam = 0;
        }

        if (totalRam <= 0)
        {
            totalRam = 0;
            Unavailable(FactNames.TotalRamBytes);
        }

        // --- Windows: compilacion y nombre ---
        var (osBuild, osName) = ReadOperatingSystem();
        if (osBuild <= 0)
        {
            Unavailable(FactNames.WindowsBuild);
        }

        var isWindows11 = osBuild >= Windows11FirstBuild ||
            osName.Contains("Windows 11", StringComparison.OrdinalIgnoreCase);

        // --- Reinicio pendiente: EnvironmentProbe.IsPendingReboot() ---
        var pendingReboot = false;
        try
        {
            pendingReboot = _probe.IsPendingReboot();
        }
        catch (Exception)
        {
            pendingReboot = false;
            Unavailable(FactNames.PendingReboot);
        }

        // --- GPU y edad del driver: DiagnosticsSnapshot ---
        var snapshot = CaptureDiagnostics();
        var gpuVendor = string.Empty;
        var driverAgeDays = 0;
        var gpuDriver = FindGpu(snapshot);
        if (gpuDriver is not null)
        {
            gpuVendor = gpuDriver.Provider?.Trim() ?? string.Empty;
            if (gpuDriver.Date is { } driverDate)
            {
                var age = (SafeNow() - driverDate).TotalDays;
                driverAgeDays = age > 0 ? (int)Math.Floor(age) : 0;
            }
            else
            {
                Unavailable(FactNames.GpuDriver);
            }
        }
        else
        {
            Unavailable(FactNames.GpuDriver);
        }

        // --- HAGS: solo aplicable en Windows 11 ---
        // HwSchMode ausente significa desactivado (documentado por Microsoft),
        // pero ademas se exige una GPU de un fabricante de drivers conocido:
        // DXGI ya la identifico y es el unico caso en que la opcion existe.
        var hagsEnabled = false;
        var gpuSupportsHags = false;
        if (isWindows11)
        {
            gpuSupportsHags = IsHagsCapableVendor(gpuVendor);
            try
            {
                hagsEnabled = _registry.ReadInt32(
                    FactsRegistryRoot.LocalMachine,
                    GraphicsDriversKey,
                    HagsValue) == HagsEnabledMode;
            }
            catch (Exception)
            {
                hagsEnabled = false;
                gpuSupportsHags = false;
                Unavailable(FactNames.Hags);
            }
        }
        else if (osBuild <= 0)
        {
            // Sin compilacion no se sabe si HAGS aplica: mejor no opinar.
            Unavailable(FactNames.Hags);
        }

        // --- Game Mode: clave ausente = activo (valor por defecto de Windows) ---
        var gameModeEnabled = true;
        try
        {
            var autoGameMode = _registry.ReadInt32(
                FactsRegistryRoot.CurrentUser,
                GameBarKey,
                AutoGameModeValue);
            gameModeEnabled = autoGameMode is not 0;
        }
        catch (Exception)
        {
            gameModeEnabled = true;
            Unavailable(FactNames.GameMode);
        }

        // --- Archivo de paginacion: empieza por "?:\" = automatico ---
        var pageFileAutomatic = true;
        try
        {
            var pagingFiles = _registry.ReadString(
                FactsRegistryRoot.LocalMachine,
                MemoryManagementKey,
                PagingFilesValue);
            if (string.IsNullOrWhiteSpace(pagingFiles))
            {
                // Sin el valor no se puede distinguir "automatico" de "ausente".
                Unavailable(FactNames.PageFile);
            }
            else
            {
                pageFileAutomatic = IsAutomaticPageFile(pagingFiles);
            }
        }
        catch (Exception)
        {
            pageFileAutomatic = true;
            Unavailable(FactNames.PageFile);
        }

        // --- Apps de inicio: Run + RunOnce + carpetas Startup ---
        var startupAppCount = 0;
        var startupComplete = true;
        try
        {
            startupAppCount += _registry.GetValueNames(FactsRegistryRoot.CurrentUser, RunKey).Count;
            startupAppCount += _registry.GetValueNames(FactsRegistryRoot.CurrentUser, RunOnceKey).Count;
        }
        catch (Exception)
        {
            startupComplete = false;
        }

        try
        {
            startupAppCount += _startupFolders.ReadStartupEntries().Count;
        }
        catch (Exception)
        {
            startupComplete = false;
        }

        if (!startupComplete)
        {
            // Un recuento parcial podria esconder apps reales: se descarta entero.
            startupAppCount = 0;
            Unavailable(FactNames.StartupApps);
        }

        // --- Efectos visuales: 2 = mejor apariencia ---
        var visualEffectsBestAppearance = false;
        try
        {
            visualEffectsBestAppearance = _registry.ReadInt32(
                FactsRegistryRoot.CurrentUser,
                VisualEffectsKey,
                VisualEffectsValue) == VisualEffectsBestAppearanceMode;
        }
        catch (Exception)
        {
            visualEffectsBestAppearance = false;
            Unavailable(FactNames.VisualEffects);
        }

        // --- Runtimes faltantes: DiagnosticsSnapshot.Runtimes ---
        IReadOnlyList<string> missingRuntimes = Array.Empty<string>();
        if (snapshot?.Runtimes is { Count: > 0 } runtimes)
        {
            missingRuntimes = runtimes
                .Where(runtime => !runtime.Detected)
                .Select(runtime => EngineRuntimeId(runtime.Id))
                .Where(id => id is not null)
                .Select(id => id!)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }
        else
        {
            Unavailable(FactNames.MissingRuntimes);
        }

        // --- Temporales: recorrido acotado de %TEMP% ---
        var tempFilesBytes = 0L;
        try
        {
            var scan = _tempScanner.Scan();
            if (scan is { Completed: true })
            {
                tempFilesBytes = Math.Max(0, scan.Bytes);
            }
            else
            {
                Unavailable(FactNames.TempFiles);
            }
        }
        catch (Exception)
        {
            tempFilesBytes = 0;
            Unavailable(FactNames.TempFiles);
        }

        // --- Actualizacion de Windows en curso ---
        var updatePending = false;
        try
        {
            updatePending = _probe.IsUpdateInProgress();
        }
        catch (Exception)
        {
            updatePending = false;
            Unavailable(FactNames.WindowsUpdate);
        }

        var facts = new SystemFacts
        {
            TotalRamBytes = totalRam,
            SystemDriveFreeBytes = driveFree,
            SystemDriveTotalBytes = driveTotal,
            OperatingSystem = osName,
            OsBuild = osBuild,
            PendingReboot = pendingReboot,
            GameModeEnabled = gameModeEnabled,
            HagsEnabled = hagsEnabled,
            GpuSupportsHags = gpuSupportsHags,
            PageFileAutomatic = pageFileAutomatic,
            StartupAppCount = startupAppCount,
            VisualEffectsBestAppearance = visualEffectsBestAppearance,
            GpuVendor = gpuVendor,
            GpuDriverAgeDays = driverAgeDays,
            MissingRuntimes = missingRuntimes,
            TempFilesBytes = tempFilesBytes,
            WindowsUpdatePending = updatePending,
        };

        return new FactsCollection(facts, unavailable.ToArray());
    }

    // -----------------------------------------------------------------
    // Fuentes
    // -----------------------------------------------------------------

    private DeviceInfo? CaptureDevice()
    {
        try
        {
            return _probe.CaptureDevice();
        }
        catch (Exception)
        {
            return null;
        }
    }

    private DiagnosticsSnapshot? CaptureDiagnostics()
    {
        try
        {
            return _diagnostics.Collect();
        }
        catch (Exception)
        {
            return null;
        }
    }

    private DateTimeOffset SafeNow()
    {
        try
        {
            return _clock();
        }
        catch (Exception)
        {
            return DateTimeOffset.Now;
        }
    }

    /// <summary>
    /// Compilacion y nombre del sistema desde
    /// <c>HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion</c>. Si el nombre no
    /// se puede leer se usa la descripcion del runtime, que no contiene
    /// "Windows 11" y por tanto no altera <see cref="SystemFacts.IsWindows11"/>.
    /// </summary>
    private (int Build, string Name) ReadOperatingSystem()
    {
        var name = string.Empty;
        var build = 0;
        try
        {
            name = _registry.ReadString(
                FactsRegistryRoot.LocalMachine,
                CurrentVersionKey,
                ProductNameValue)?.Trim() ?? string.Empty;

            var rawBuild = _registry.ReadString(
                FactsRegistryRoot.LocalMachine,
                CurrentVersionKey,
                BuildNumberValue);
            if (int.TryParse(
                rawBuild?.Trim(),
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out var parsed) &&
                parsed > 0)
            {
                build = parsed;
            }
        }
        catch (Exception)
        {
            // Registro inaccesible: build 0 y nombre de reserva.
        }

        return (build, name.Length > 0 ? name : RuntimeInformation.OSDescription);
    }

    // -----------------------------------------------------------------
    // Interpretes puros
    // -----------------------------------------------------------------

    private static DriverInfo? FindGpu(DiagnosticsSnapshot? snapshot)
    {
        return snapshot?.Drivers?.FirstOrDefault(driver =>
            !driver.IsProblem &&
            string.Equals(driver.Class, DisplayClass, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// HAGS existe solo para adaptadores con driver WDDM de un fabricante
    /// grafico. "Desconocido" o el adaptador basico de Microsoft no cuentan.
    /// </summary>
    private static bool IsHagsCapableVendor(string vendor)
    {
        return vendor.Equals("NVIDIA", StringComparison.OrdinalIgnoreCase) ||
               vendor.Equals("AMD", StringComparison.OrdinalIgnoreCase) ||
               vendor.Equals("Intel", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Windows escribe una entrada por volumen: "?:\pagefile.sys 0 0" cuando lo
    /// gestiona el, o "C:\pagefile.sys 4096 8192" cuando el tamano es fijo.
    /// </summary>
    private static bool IsAutomaticPageFile(string pagingFiles)
    {
        var first = pagingFiles
            .Split(new[] { ';', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(entry => entry.Trim())
            .FirstOrDefault();
        return first is not null && first.StartsWith(@"?:\", StringComparison.Ordinal);
    }

    /// <summary>
    /// Traduce los Ids del diagnostico (con guion) a los del motor (con guion
    /// bajo), que es el contrato de <see cref="SystemFacts.MissingRuntimes"/>.
    /// Los redistribuibles sin regla en el motor (Media Feature Pack) no pasan.
    /// </summary>
    private static string? EngineRuntimeId(string? diagnosticsId)
    {
        if (string.Equals(diagnosticsId, RuntimeIds.VcRuntimeX64, StringComparison.OrdinalIgnoreCase))
        {
            return "vcpp_x64";
        }

        if (string.Equals(diagnosticsId, RuntimeIds.VcRuntimeX86, StringComparison.OrdinalIgnoreCase))
        {
            return "vcpp_x86";
        }

        if (string.Equals(diagnosticsId, RuntimeIds.DirectXLegacy, StringComparison.OrdinalIgnoreCase))
        {
            return "directx_legacy";
        }

        if (string.Equals(diagnosticsId, RuntimeIds.DotnetDesktop8, StringComparison.OrdinalIgnoreCase))
        {
            return "dotnet_desktop_8";
        }

        return null;
    }

    // -----------------------------------------------------------------
    // RAM total (kernel32)
    // -----------------------------------------------------------------

    private static long ReadTotalRamBytes()
    {
        try
        {
            var status = new MemoryStatusEx
            {
                Length = (uint)Marshal.SizeOf<MemoryStatusEx>(),
            };

            return GlobalMemoryStatusEx(ref status) ? (long)status.TotalPhys : 0L;
        }
        catch (Exception)
        {
            return 0L;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatusEx
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhys;
        public ulong AvailPhys;
        public ulong TotalPageFile;
        public ulong AvailPageFile;
        public ulong TotalVirtual;
        public ulong AvailVirtual;
        public ulong AvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);
}
