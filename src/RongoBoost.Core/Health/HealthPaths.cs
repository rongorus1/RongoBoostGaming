using RongoBoost.Core.Safety;

namespace RongoBoost.Core.Health;

/// <summary>
/// Reglas de ruta para los archivos de salud. Todo informe vive bajo
/// <c>%LOCALAPPDATA%\RongoBoostApp\health\</c>, con nombre GUID y sin puntos
/// de reanalisis en el camino.
///
/// La validacion es lexica y de atributos; no crea nada. Se usa tanto en el
/// proceso normal como en el elevado, que revalida antes de escribir.
/// </summary>
public static class HealthPaths
{
    /// <summary>Carpeta por defecto de informes y registros de salud.</summary>
    public static string DefaultRoot => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "RongoBoostApp",
        "health");

    /// <summary>
    /// Normaliza una raiz y la exige absoluta, local y sin UNC. Lanza
    /// <see cref="ArgumentException"/> si no sirve.
    /// </summary>
    public static string NormalizeRoot(string? rootDirectory)
    {
        if (!PathGuard.TryNormalize(rootDirectory, out var root))
        {
            throw new ArgumentException(
                $"Raiz de salud no valida: {rootDirectory}",
                nameof(rootDirectory));
        }

        return root;
    }

    /// <summary>
    /// Comprueba que <paramref name="candidate"/> es un archivo directamente
    /// dentro de <paramref name="rootDirectory"/>, con nombre GUID y extension
    /// <c>.json</c> cuando <paramref name="requireGuidName"/> es true.
    ///
    /// Las rutas relativas, las UNC, las de otro volumen, las que escapan con
    /// <c>..</c> y las de subcarpetas se rechazan.
    /// </summary>
    public static bool TryResolve(
        string rootDirectory,
        string? candidate,
        bool requireGuidName,
        out string fullPath)
    {
        fullPath = string.Empty;

        if (!PathGuard.TryNormalize(rootDirectory, out var root) ||
            !PathGuard.TryNormalize(candidate, out var target))
        {
            return false;
        }

        if (target.Equals(root, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var parent = Path.GetDirectoryName(target);
        if (string.IsNullOrEmpty(parent) ||
            !parent.Equals(root, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var fileName = Path.GetFileName(target);
        if (string.IsNullOrEmpty(fileName))
        {
            return false;
        }

        if (requireGuidName && !IsGuidJsonName(fileName))
        {
            return false;
        }

        fullPath = target;
        return true;
    }

    /// <summary>
    /// True si la ruta o alguno de sus padres, hasta la raiz, es un punto de
    /// reanalisis (junction, symlink). Una ruta que no existe no lo es.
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

        var cursor = current;
        while (true)
        {
            if (IsReparsePoint(cursor))
            {
                return true;
            }

            if (cursor.Equals(root, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var parent = Path.GetDirectoryName(cursor);
            if (string.IsNullOrEmpty(parent) ||
                parent.Equals(cursor, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            cursor = parent;
        }
    }

    /// <summary>True si la ruta existe y tiene el atributo de reanalisis.</summary>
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

    /// <summary>Nombre de 32 hexadecimales y extension <c>.json</c>.</summary>
    public static bool IsGuidJsonName(string fileName)
    {
        if (fileName.Length != 32 + 5 ||
            !fileName.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return Guid.TryParseExact(fileName[..32], "N", out _);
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
