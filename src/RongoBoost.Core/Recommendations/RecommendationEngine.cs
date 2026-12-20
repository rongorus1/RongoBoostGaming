using System.Globalization;
using RongoBoost.Core.Diagnostics;

namespace RongoBoost.Core.Recommendations;

/// <summary>
/// Motor de recomendaciones basado en el equipo. Es logica pura: evalua los
/// hechos y devuelve objetos. No escribe archivos, no lanza procesos y no toca
/// el registro; aplicar una recomendacion es decision de la interfaz.
/// </summary>
public static class RecommendationEngine
{
    private const string DiskCleanupTarget = "system-drive";
    private const string TempCleanupTarget = "temp";
    private const string RestartTarget = "restart";

    private const double MinimumFreeSpacePercent = 10d;

    /// <summary>
    /// Antiguedad a partir de la cual el motor sugiere revisar el driver de la
    /// GPU: 365 dias (un ano). Es un criterio de frescura distinto de la
    /// revision conservadora de controladores de
    /// <see cref="DriverReviewPolicy.MaxDriverAgeDays"/> (1095 dias, 3 anos):
    /// la recomendacion avisa antes y la lista de revision solo marca fechas
    /// muy antiguas para no generar ruido. Ambas son senales para revisar, no
    /// pruebas de que exista una version nueva.
    /// </summary>
    public const int GpuDriverRecommendationAgeDays = 365;

    private const int MaximumStartupApps = 8;
    private const long LargeTempFilesBytes = 5L * 1024 * 1024 * 1024;
    private const long ModestRamBytes = 8L * 1024 * 1024 * 1024;

    /// <summary>
    /// Evalua todos los hechos y devuelve las recomendaciones aplicables,
    /// ordenadas por impacto (High primero) y, a igual impacto, por Id.
    /// </summary>
    public static IReadOnlyList<Recommendation> Evaluate(SystemFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);

        var recommendations = new List<Recommendation>();
        AddLowDiskSpace(facts, recommendations);
        AddPendingReboot(facts, recommendations);
        AddGameMode(facts, recommendations);
        AddHardwareGpuScheduling(facts, recommendations);
        AddGpuDriverAge(facts, recommendations);
        AddVisualCppRuntime(facts, recommendations, "vcpp_x86", "x86", "https://aka.ms/vc14/vc_redist.x86.exe");
        AddVisualCppRuntime(facts, recommendations, "vcpp_x64", "x64", "https://aka.ms/vc14/vc_redist.x64.exe");
        AddDirectXLegacy(facts, recommendations);
        AddDotNetDesktop(facts, recommendations);
        AddPageFile(facts, recommendations);
        AddStartupApps(facts, recommendations);
        AddVisualEffects(facts, recommendations);
        AddLargeTempFiles(facts, recommendations);
        AddRegistryCleanerNote(recommendations);
        AddWinUtilNote(facts, recommendations);

        return recommendations
            .OrderBy(recommendation => recommendation.Impact)
            .ThenBy(recommendation => recommendation.Id, StringComparer.Ordinal)
            .ToArray();
    }

    private static void AddLowDiskSpace(SystemFacts facts, List<Recommendation> recommendations)
    {
        if (facts.SystemDriveTotalBytes <= 0 || facts.FreeSpacePercent >= MinimumFreeSpacePercent)
        {
            return;
        }

        recommendations.Add(new Recommendation(
            "disk_space_low",
            "Libera espacio en el disco del sistema",
            "Windows y los juegos necesitan espacio libre para actualizaciones, sombreadores y cache; " +
            "por debajo del 10 por ciento aparecen errores y esperas.",
            $"Disco del sistema con {FormatGigabytes(facts.SystemDriveFreeBytes)} libres de " +
            $"{FormatGigabytes(facts.SystemDriveTotalBytes)} ({FormatNumber(facts.FreeSpacePercent)} por ciento).",
            RecommendationImpact.High,
            RecommendationRisk.Low,
            true,
            Sources.PerformanceTips,
            RecommendationActionKind.RunCleanup,
            DiskCleanupTarget));
    }

    private static void AddPendingReboot(SystemFacts facts, List<Recommendation> recommendations)
    {
        if (!facts.PendingReboot)
        {
            return;
        }

        var updateNote = facts.WindowsUpdatePending
            ? " Windows Update tambien tiene cambios esperando."
            : string.Empty;

        recommendations.Add(new Recommendation(
            "pending_reboot",
            "Reinicia Windows antes de jugar",
            "Un reinicio pendiente puede dejar actualizaciones y drivers a medio aplicar; " +
            "conviene completarlo antes de abrir el juego.",
            $"Windows tiene cambios pendientes de aplicar.{updateNote}",
            RecommendationImpact.Medium,
            RecommendationRisk.None,
            true,
            Sources.PerformanceTips,
            RecommendationActionKind.Inform,
            RestartTarget));
    }

    private static void AddGameMode(SystemFacts facts, List<Recommendation> recommendations)
    {
        if (facts.GameModeEnabled)
        {
            return;
        }

        recommendations.Add(new Recommendation(
            "game_mode_off",
            "Activa el modo de juego",
            "El modo de juego de Windows reduce interrupciones del sistema mientras juegas; " +
            "viene desactivado en algunas instalaciones.",
            "Game Mode esta desactivado en la configuracion de Windows.",
            RecommendationImpact.Medium,
            RecommendationRisk.None,
            true,
            Sources.WindowsSettings,
            RecommendationActionKind.OpenSettings,
            "ms-settings:gaming-gamemode"));
    }

    private static void AddHardwareGpuScheduling(SystemFacts facts, List<Recommendation> recommendations)
    {
        if (!facts.IsWindows11 || !facts.GpuSupportsHags || facts.HagsEnabled)
        {
            return;
        }

        recommendations.Add(new Recommendation(
            "hags_off",
            "Considera la programacion de GPU acelerada por hardware",
            "En Windows 11 esta opcion delega parte del trabajo de la GPU en hardware dedicado; " +
            "el efecto depende del juego, del driver y del equipo.",
            $"Windows 11 ({FormatBuild(facts)}) con una GPU compatible y HAGS desactivado.",
            RecommendationImpact.Low,
            RecommendationRisk.Low,
            true,
            Sources.WindowedGames,
            RecommendationActionKind.OpenSettings,
            "ms-settings:display-advancedgraphics"));
    }

    private static void AddGpuDriverAge(SystemFacts facts, List<Recommendation> recommendations)
    {
        if (facts.GpuDriverAgeDays <= GpuDriverRecommendationAgeDays)
        {
            return;
        }

        var vendor = string.IsNullOrWhiteSpace(facts.GpuVendor) ? "la GPU" : facts.GpuVendor;

        recommendations.Add(new Recommendation(
            "gpu_driver_old",
            "Revisa el driver de la GPU en la web del fabricante",
            "Los drivers con mas de un ano sin actualizar pueden acumular errores corregidos y " +
            "perder compatibilidad con juegos nuevos; la antiguedad es una senal para revisar el " +
            "driver en la web del fabricante, no una prueba de que exista una version nueva.",
            $"Driver de {vendor} con {facts.GpuDriverAgeDays} dias desde su fecha (mas de un ano; " +
            "sugerencia de frescura).",
            RecommendationImpact.Medium,
            RecommendationRisk.Low,
            false,
            Sources.PerformanceTips,
            RecommendationActionKind.OpenLink,
            DriverDownloadUrl(facts.GpuVendor)));
    }

    private static void AddVisualCppRuntime(
        SystemFacts facts,
        List<Recommendation> recommendations,
        string runtimeId,
        string architecture,
        string downloadUrl)
    {
        if (!IsRuntimeMissing(facts, runtimeId))
        {
            return;
        }

        recommendations.Add(new Recommendation(
            $"{runtimeId}_missing",
            $"Instala Microsoft Visual C++ 2015-2022 ({architecture})",
            "Es una causa habitual de que un juego no arranque: el juego necesita la biblioteca " +
            "y Windows no la incluye de serie.",
            $"El runtime {runtimeId} no aparece entre los instalados.",
            RecommendationImpact.High,
            RecommendationRisk.Low,
            true,
            Sources.VcRedist,
            RecommendationActionKind.OpenLink,
            downloadUrl));
    }

    private static void AddDirectXLegacy(SystemFacts facts, List<Recommendation> recommendations)
    {
        if (!IsRuntimeMissing(facts, "directx_legacy"))
        {
            return;
        }

        recommendations.Add(new Recommendation(
            "directx_legacy_missing",
            "Instala DirectX 9 heredado",
            "Muchos juegos antiguos cargan d3dx9_43.dll; sin ese componente no llegan a arrancar.",
            "El componente DirectX heredado (d3dx9_43.dll) no esta instalado.",
            RecommendationImpact.High,
            RecommendationRisk.Low,
            true,
            Sources.DirectXLegacy,
            RecommendationActionKind.OpenLink,
            Sources.DirectXLegacy));
    }

    private static void AddDotNetDesktop(SystemFacts facts, List<Recommendation> recommendations)
    {
        if (!IsRuntimeMissing(facts, "dotnet_desktop_8"))
        {
            return;
        }

        recommendations.Add(new Recommendation(
            "dotnet_desktop_8_missing",
            "Instala .NET Desktop Runtime 8",
            "Algunos juegos y lanzadores de escritorio estan escritos para .NET 8; " +
            "si falta el runtime no arrancan.",
            "El runtime .NET Desktop 8 no aparece entre los instalados.",
            RecommendationImpact.Low,
            RecommendationRisk.Low,
            true,
            Sources.PerformanceTips,
            RecommendationActionKind.OpenLink,
            "https://dotnet.microsoft.com/en-us/download/dotnet/8.0"));
    }

    private static void AddPageFile(SystemFacts facts, List<Recommendation> recommendations)
    {
        if (facts.PageFileAutomatic)
        {
            return;
        }

        recommendations.Add(new Recommendation(
            "pagefile_manual",
            "Deja el archivo de paginacion en automatico",
            "Windows ajusta el archivo de paginacion segun la carga; fijarlo a mano o desactivarlo " +
            "puede limitar la memoria disponible para juegos.",
            "El archivo de paginacion esta desactivado o con un tamano fijo.",
            RecommendationImpact.Low,
            RecommendationRisk.Low,
            true,
            Sources.FileExplorerHelp,
            RecommendationActionKind.OpenSettings,
            "SystemPropertiesAdvanced.exe"));
    }

    private static void AddStartupApps(SystemFacts facts, List<Recommendation> recommendations)
    {
        if (facts.StartupAppCount <= MaximumStartupApps)
        {
            return;
        }

        recommendations.Add(new Recommendation(
            "startup_apps_many",
            "Revisa las aplicaciones de inicio",
            "Cada aplicacion de inicio consume memoria y tiempo de arranque; las que no uses " +
            "se pueden desactivar sin desinstalarlas.",
            $"{facts.StartupAppCount} aplicaciones se inician con Windows.",
            RecommendationImpact.Low,
            RecommendationRisk.Low,
            true,
            Sources.PerformanceTips,
            RecommendationActionKind.OpenSettings,
            "ms-settings:startupapps"));
    }

    private static void AddVisualEffects(SystemFacts facts, List<Recommendation> recommendations)
    {
        if (!facts.VisualEffectsBestAppearance ||
            facts.TotalRamBytes <= 0 ||
            facts.TotalRamBytes > ModestRamBytes)
        {
            return;
        }

        recommendations.Add(new Recommendation(
            "visual_effects_full",
            "Ajusta los efectos visuales al equipo",
            "Con 8 GB de RAM o menos, las animaciones y sombras dejan menos memoria para el juego; " +
            "se pueden desactivar y volver a activar cuando quieras.",
            $"Equipo con {FormatGigabytes(facts.TotalRamBytes)} de RAM y efectos visuales en mejor apariencia.",
            RecommendationImpact.Low,
            RecommendationRisk.Low,
            true,
            Sources.PerformanceTips,
            RecommendationActionKind.OpenSettings,
            "SystemPropertiesPerformance.exe"));
    }

    private static void AddLargeTempFiles(SystemFacts facts, List<Recommendation> recommendations)
    {
        if (facts.TempFilesBytes <= LargeTempFilesBytes)
        {
            return;
        }

        recommendations.Add(new Recommendation(
            "temp_files_large",
            "Limpia los archivos temporales",
            "Los temporales se acumulan y ocupan espacio que Windows puede necesitar para " +
            "actualizaciones y cache.",
            $"{FormatGigabytes(facts.TempFilesBytes)} en archivos temporales.",
            RecommendationImpact.Medium,
            RecommendationRisk.Low,
            true,
            Sources.PerformanceTips,
            RecommendationActionKind.RunCleanup,
            TempCleanupTarget));
    }

    private static void AddRegistryCleanerNote(List<Recommendation> recommendations)
    {
        recommendations.Add(new Recommendation(
            "registry_cleaners_note",
            "Desconfia de los limpiadores de registro y de los atajos milagrosos",
            "Microsoft no da soporte a los limpiadores de registro y no hay evidencia de que mejoren " +
            "el rendimiento; pueden dejar el sistema en un estado no soportado.",
            "Microsoft documenta que estas herramientas no son compatibles y desaconseja su uso.",
            RecommendationImpact.Info,
            RecommendationRisk.None,
            true,
            Sources.RegistryCleaner,
            RecommendationActionKind.Inform,
            string.Empty));
    }

    /// <summary>
    /// Recomienda una herramienta externa de ajustes (WinUtil de Chris Titus)
    /// como complemento, nunca como sustituto. Es informativa: la aplicacion no
    /// descarga ni ejecuta el script; solo enlaza a su repositorio.
    /// </summary>
    private static void AddWinUtilNote(SystemFacts facts, List<Recommendation> recommendations)
    {
        var context = facts.StartupAppCount > 0 && facts.GpuDriverAgeDays > 0
            ? $"En este equipo hay {facts.StartupAppCount} apps de inicio y el driver de GPU " +
              $"tiene {facts.GpuDriverAgeDays} dias. "
            : "En este equipo no hay datos suficientes de inicio o del driver. ";

        recommendations.Add(new Recommendation(
            "winutil_external",
            "Herramienta externa: WinUtil de Chris Titus",
            "Script de codigo abierto (MIT) que reune instalacion de programas, desbloat, ajustes " +
            "y configuracion de Windows Update. Se lanza como administrador con " +
            "\"irm https://christitus.com/win | iex\" y conviene empezar por el preset Standard. " +
            "No forma parte de Rongo y la aplicacion no lo ejecuta.",
            context + "Rongo mide y limpia; WinUtil aplica ajustes. Usalos en ese orden y revisa " +
            "cada cambio antes de aplicarlo.",
            RecommendationImpact.Low,
            RecommendationRisk.Medium,
            false,
            Sources.WinUtil,
            RecommendationActionKind.OpenLink,
            Sources.WinUtil));
    }

    private static bool IsRuntimeMissing(SystemFacts facts, string runtimeId) =>
        facts.MissingRuntimes?.Any(id =>
            string.Equals(id, runtimeId, StringComparison.OrdinalIgnoreCase)) == true;

    private static string DriverDownloadUrl(string vendor)
    {
        if (vendor.Contains("nvidia", StringComparison.OrdinalIgnoreCase))
        {
            return "https://www.nvidia.com/en-us/drivers/";
        }

        if (vendor.Contains("amd", StringComparison.OrdinalIgnoreCase) ||
            vendor.Contains("radeon", StringComparison.OrdinalIgnoreCase))
        {
            return "https://www.amd.com/en/support";
        }

        if (vendor.Contains("intel", StringComparison.OrdinalIgnoreCase))
        {
            return "https://www.intel.com/content/www/us/en/download-center/home.html";
        }

        return "https://www.microsoft.com/en-us/windows/windows-update";
    }

    private static string FormatBuild(SystemFacts facts) => facts.OsBuild > 0
        ? $"build {facts.OsBuild}"
        : "build desconocida";

    private static string FormatGigabytes(long bytes)
    {
        var gigabytes = bytes / (double)(1024L * 1024 * 1024);
        return FormatNumber(gigabytes) + " GB";
    }

    private static string FormatNumber(double value) =>
        value.ToString("0.#", CultureInfo.InvariantCulture);

    /// <summary>Fuentes oficiales admitidas. Cada regla cita exactamente una.</summary>
    private static class Sources
    {
        internal const string PerformanceTips =
            "https://support.microsoft.com/en-us/windows/experience/performance-optimization/tips-to-improve-pc-performance-in-windows";

        internal const string WindowsSettings =
            "https://support.microsoft.com/en-us/windows/experience/exploring-windows-settings";

        internal const string WindowedGames =
            "https://support.microsoft.com/en-us/windows/hardware/display-graphics/optimizations-for-windowed-games-in-windows-11";

        internal const string FileExplorerHelp =
            "https://support.microsoft.com/en-us/windows/experience/fileexplorer/fix-file-explorer-if-it-won-t-open-or-start";

        internal const string RegistryCleaner =
            "https://learn.microsoft.com/en-us/troubleshoot/windows-client/performance/registry-cleaner-unsupported";

        internal const string WinUtil =
            "https://github.com/ChrisTitusTech/winutil";

        internal const string VcRedist =
            "https://learn.microsoft.com/en-us/cpp/windows/latest-supported-vc-redist";

        internal const string DirectXLegacy =
            "https://www.microsoft.com/en-us/download/details.aspx?id=35";
    }
}
