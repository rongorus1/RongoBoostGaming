using RongoBoost.Core.Safety;

namespace RongoBoost.Core.WindowsUpdate;

/// <summary>
/// Reglas de ruta para resultados y registros de Windows Update. Viven bajo
/// <c>%LOCALAPPDATA%\RongoBoostApp\windows-update\</c>, con nombre GUID para
/// los resultados JSON y nombres seguros <c>.log</c> para los registros.
/// </summary>
public static class WindowsUpdatePaths
{
    /// <summary>Carpeta por defecto de resultados, registros y evidencia local.</summary>
    public static string DefaultRoot => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "RongoBoostApp",
        "windows-update");

    /// <summary>Normaliza la raíz y la exige absoluta y local.</summary>
    public static string NormalizeRoot(string? rootDirectory)
    {
        if (!PathGuard.TryNormalize(rootDirectory, out var root))
        {
            throw new ArgumentException(
                $"Raiz de Windows Update no valida: {rootDirectory}",
                nameof(rootDirectory));
        }

        return root;
    }

    /// <summary>
    /// True si la ruta es un resultado válido: <c>.json</c> con nombre GUID
    /// directamente bajo la raíz.
    /// </summary>
    public static bool TryResolveResultPath(
        string rootDirectory,
        string? candidate,
        out string fullPath)
    {
        fullPath = string.Empty;
        if (!TryResolveDirectChild(rootDirectory, candidate, out var target))
        {
            return false;
        }

        var fileName = Path.GetFileName(target);
        if (fileName.Length != 32 + 5 ||
            !fileName.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ||
            !Guid.TryParseExact(fileName[..32], "N", out _))
        {
            return false;
        }

        if (HasReparsePointInChain(rootDirectory, target))
        {
            return false;
        }

        fullPath = target;
        return true;
    }

    /// <summary>
    /// True si la ruta es un registro válido: archivo <c>.log</c> con nombre
    /// seguro (letras, dígitos, punto, guion y guion bajo) directamente bajo
    /// la raíz.
    /// </summary>
    public static bool TryResolveLogPath(
        string rootDirectory,
        string? candidate,
        out string fullPath)
    {
        fullPath = string.Empty;
        if (!TryResolveDirectChild(rootDirectory, candidate, out var target))
        {
            return false;
        }

        var fileName = Path.GetFileName(target);
        if (fileName.Length <= 4 ||
            fileName.Length > 80 ||
            !fileName.EndsWith(".log", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        foreach (var character in fileName)
        {
            if (!(char.IsAsciiLetterOrDigit(character) || character is '.' or '-' or '_'))
            {
                return false;
            }
        }

        if (HasReparsePointInChain(rootDirectory, target))
        {
            return false;
        }

        fullPath = target;
        return true;
    }

    /// <summary>
    /// True si la ruta, sus padres o cualquiera de los ancestros fiables hasta
    /// LocalAppData (o la raíz de unidad si la raíz no cuelga de ella) es un
    /// punto de reanálisis o no se puede inspeccionar. Ante la duda, rechaza.
    /// </summary>
    public static bool HasReparsePointInChain(string rootDirectory, string path)
    {
        if (!PathGuard.TryNormalize(rootDirectory, out var root) ||
            !PathGuard.TryNormalize(path, out var current))
        {
            return true;
        }

        if (!IsContainedIn(root, current))
        {
            return true;
        }

        if (!TryResolveTrustedAnchor(root, out var anchor) ||
            !IsContainedIn(anchor, current))
        {
            return true;
        }

        var cursor = current;
        while (true)
        {
            if (IsReparseOrIndeterminate(cursor))
            {
                return true;
            }

            if (cursor.Equals(anchor, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var parent = Path.GetDirectoryName(cursor);
            if (string.IsNullOrEmpty(parent) ||
                parent.Equals(cursor, StringComparison.OrdinalIgnoreCase) ||
                !IsContainedIn(anchor, parent))
            {
                return true;
            }

            cursor = parent;
        }
    }

    /// <summary>True si la ruta existe y tiene el atributo de reanálisis.</summary>
    public static bool IsReparsePoint(string path)
    {
        try
        {
            return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
        }
        catch (Exception ex) when (ex is FileNotFoundException
            or DirectoryNotFoundException
            or IOException
            or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static bool TryResolveTrustedAnchor(string root, out string anchor)
    {
        anchor = string.Empty;
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!string.IsNullOrWhiteSpace(localAppData) &&
            PathGuard.TryNormalize(localAppData, out var local) &&
            IsContainedIn(local, root))
        {
            anchor = local;
            return true;
        }

        var pathRoot = Path.GetPathRoot(root);
        if (!string.IsNullOrWhiteSpace(pathRoot) &&
            PathGuard.TryNormalize(pathRoot, out var drive) &&
            IsContainedIn(drive, root))
        {
            anchor = drive;
            return true;
        }

        return false;
    }

    private static bool IsReparseOrIndeterminate(string path)
    {
        try
        {
            return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return false;
        }
        catch (Exception ex) when (ex is IOException
            or UnauthorizedAccessException
            or ArgumentException
            or NotSupportedException)
        {
            // Si existe pero no se puede inspeccionar, no se puede afirmar que sea segura.
            return true;
        }
    }

    private static bool TryResolveDirectChild(
        string rootDirectory,
        string? candidate,
        out string target)
    {
        target = string.Empty;
        if (!PathGuard.TryNormalize(rootDirectory, out var root) ||
            !PathGuard.TryNormalize(candidate, out var normalized))
        {
            return false;
        }

        if (normalized.Equals(root, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var parent = Path.GetDirectoryName(normalized);
        if (string.IsNullOrEmpty(parent) ||
            !parent.Equals(root, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var fileName = Path.GetFileName(normalized);
        if (string.IsNullOrEmpty(fileName))
        {
            return false;
        }

        target = normalized;
        return true;
    }

    private static bool IsContainedIn(string root, string path)
    {
        if (path.Equals(root, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var prefix = root.EndsWith('\\') ? root : root + "\\";
        return path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }
}
