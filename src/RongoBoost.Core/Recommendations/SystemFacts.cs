namespace RongoBoost.Core.Recommendations;

/// <summary>
/// Hechos del equipo que alimentan al motor de recomendaciones. Son solo datos:
/// quien los reune decide como obtenerlos. Un hecho desconocido se deja en su
/// valor neutro (0, false o cadena vacia) y el motor no lo inventa.
/// </summary>
public sealed record SystemFacts
{
    /// <summary>Memoria RAM total en bytes (0 si no se pudo leer).</summary>
    public long TotalRamBytes { get; init; }

    /// <summary>Espacio libre del disco del sistema en bytes.</summary>
    public long SystemDriveFreeBytes { get; init; }

    /// <summary>Tamano total del disco del sistema en bytes.</summary>
    public long SystemDriveTotalBytes { get; init; }

    /// <summary>Porcentaje libre del disco del sistema, derivado de los bytes.</summary>
    public double FreeSpacePercent => SystemDriveTotalBytes > 0
        ? SystemDriveFreeBytes * 100d / SystemDriveTotalBytes
        : 0d;

    /// <summary>Nombre y edicion del sistema operativo (p. ej. "Windows 11 Home").</summary>
    public string OperatingSystem { get; init; } = string.Empty;

    /// <summary>Numero de compilacion de Windows (0 si no se pudo leer).</summary>
    public int OsBuild { get; init; }

    /// <summary>Windows 11 se reconoce por la compilacion o por el nombre del sistema.</summary>
    public bool IsWindows11 =>
        OsBuild >= 22000 ||
        OperatingSystem.Contains("Windows 11", StringComparison.OrdinalIgnoreCase);

    /// <summary>Hay un reinicio de Windows pendiente.</summary>
    public bool PendingReboot { get; init; }

    /// <summary>Game Mode esta activo.</summary>
    public bool GameModeEnabled { get; init; }

    /// <summary>La programacion de GPU acelerada por hardware (HAGS) esta activa.</summary>
    public bool HagsEnabled { get; init; }

    /// <summary>La GPU detectada admite HAGS.</summary>
    public bool GpuSupportsHags { get; init; }

    /// <summary>El archivo de paginacion lo gestiona Windows de forma automatica.</summary>
    public bool PageFileAutomatic { get; init; }

    /// <summary>Numero de aplicaciones que se inician con Windows.</summary>
    public int StartupAppCount { get; init; }

    /// <summary>Los efectos visuales estan en "mejor apariencia".</summary>
    public bool VisualEffectsBestAppearance { get; init; }

    /// <summary>Proveedor de la GPU (NVIDIA, AMD, Intel...).</summary>
    public string GpuVendor { get; init; } = string.Empty;

    /// <summary>Dias transcurridos desde la fecha del driver de GPU (0 si se desconoce).</summary>
    public int GpuDriverAgeDays { get; init; }

    /// <summary>
    /// Runtimes que faltan, por identificador: "vcpp_x86", "vcpp_x64",
    /// "directx_legacy" y "dotnet_desktop_8".
    /// </summary>
    public IReadOnlyList<string> MissingRuntimes { get; init; } = Array.Empty<string>();

    /// <summary>Tamano de los archivos temporales en bytes.</summary>
    public long TempFilesBytes { get; init; }

    /// <summary>Windows Update tiene una actualizacion pendiente de instalar.</summary>
    public bool WindowsUpdatePending { get; init; }
}
