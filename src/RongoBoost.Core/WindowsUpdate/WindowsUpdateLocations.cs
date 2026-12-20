using RongoBoost.Core.Safety;

namespace RongoBoost.Core.WindowsUpdate;

/// <summary>
/// Rutas fijas que toca la reparacion de Windows Update. No se aceptan rutas
/// libres: solo se derivan de la carpeta de Windows (la del sistema por
/// defecto, o una carpeta temporal inyectada en pruebas).
/// </summary>
public sealed class WindowsUpdateLocations
{
    /// <summary>Carpeta de Windows del equipo actual.</summary>
    public static WindowsUpdateLocations Default => new(ResolveDefaultWindowsDirectory());

    /// <summary>Valida y normaliza la carpeta de Windows indicada.</summary>
    public WindowsUpdateLocations(string windowsDirectory)
    {
        if (!PathGuard.TryNormalize(windowsDirectory, out var normalized))
        {
            throw new ArgumentException(
                $"Carpeta de Windows no valida: {windowsDirectory}",
                nameof(windowsDirectory));
        }

        var root = Path.GetPathRoot(normalized);
        if (string.IsNullOrEmpty(root) ||
            normalized.Equals(root, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException(
                "La carpeta de Windows no puede ser la raiz de una unidad.",
                nameof(windowsDirectory));
        }

        if (normalized.StartsWith(@"\\", StringComparison.Ordinal))
        {
            throw new ArgumentException(
                "La carpeta de Windows debe ser una ruta local, no UNC.",
                nameof(windowsDirectory));
        }

        WindowsDirectory = normalized;
    }

    /// <summary>Carpeta de Windows (p. ej. C:\Windows).</summary>
    public string WindowsDirectory { get; }

    /// <summary>Carpeta System32 derivada.</summary>
    public string System32Directory => Path.Combine(WindowsDirectory, "System32");

    /// <summary>Caché de Windows Update.</summary>
    public string SoftwareDistributionPath => Path.Combine(WindowsDirectory, "SoftwareDistribution");

    /// <summary>Almacén de catálogos criptográficos.</summary>
    public string Catroot2Path => Path.Combine(System32Directory, "catroot2");

    private static string ResolveDefaultWindowsDirectory()
    {
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        if (!string.IsNullOrWhiteSpace(windows) && PathGuard.TryNormalize(windows, out var normalized))
        {
            return normalized;
        }

        var systemDrive = Path.GetPathRoot(Environment.SystemDirectory);
        return Path.Combine(string.IsNullOrWhiteSpace(systemDrive) ? @"C:\" : systemDrive, "Windows");
    }
}
