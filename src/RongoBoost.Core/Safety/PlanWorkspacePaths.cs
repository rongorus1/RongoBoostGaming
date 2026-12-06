namespace RongoBoost.Core.Safety;

/// <summary>
/// Contrato de rutas del modo elevado <c>--execute-plan</c>. El plan y su
/// informe viven en una carpeta temporal propia,
/// <c>%TEMP%\RongoBoostApp\plan-&lt;guid&gt;\</c>, con nombres fijos
/// <c>plan.json</c> y <c>result.json</c>.
///
/// Por que existe esta guarda: el proceso elevado borra el informe anterior y
/// escribe el nuevo. Si aceptara cualquier ruta de <c>--result</c>, un proceso
/// sin privilegios podria pedirle que borrase o sobrescribiese un archivo del
/// sistema con solo convencer al usuario de aceptar el UAC. La validacion es
/// lexica y de atributos, igual que <see cref="HealthPaths"/>: no crea nada y
/// se ejecuta antes de tocar el disco.
///
/// Reglas:
/// - ruta absoluta, local y sin UNC (delegado en <see cref="PathGuard"/>);
/// - el archivo es exactamente <c>plan.json</c> o <c>result.json</c>;
/// - su carpeta es <c>plan-</c> + 32 hexadecimales (un GUID "N");
/// - esa carpeta cuelga directamente de la raiz temporal del producto;
/// - ni el archivo ni sus carpetas hasta la raiz son puntos de reanalisis.
/// </summary>
public static class PlanWorkspacePaths
{
    /// <summary>Nombre fijo del plan que escribe la aplicacion.</summary>
    public const string PlanFileName = "plan.json";

    /// <summary>Nombre fijo del informe que escribe el ejecutor elevado.</summary>
    public const string ResultFileName = "result.json";

    /// <summary>Prefijo obligatorio de la carpeta de trabajo.</summary>
    public const string WorkspacePrefix = "plan-";

    /// <summary>
    /// Raiz temporal del producto. Es la misma en el proceso normal y en el
    /// elevado: la elevacion no cambia el perfil del usuario.
    /// </summary>
    public static string DefaultRoot => Path.Combine(
        Path.GetTempPath(),
        "RongoBoostApp");

    /// <summary>
    /// Valida una ruta contra la raiz por defecto. Devuelve la ruta normalizada
    /// y la carpeta de trabajo a la que pertenece.
    /// </summary>
    public static bool TryResolve(
        string? candidate,
        string expectedFileName,
        out string fullPath,
        out string workspace)
    {
        return TryResolve(DefaultRoot, candidate, expectedFileName, out fullPath, out workspace);
    }

    /// <summary>
    /// Valida una ruta contra una raiz explicita. Pensado tambien para pruebas:
    /// no crea directorios y no lanza.
    /// </summary>
    public static bool TryResolve(
        string rootDirectory,
        string? candidate,
        string expectedFileName,
        out string fullPath,
        out string workspace)
    {
        fullPath = string.Empty;
        workspace = string.Empty;

        if (string.IsNullOrWhiteSpace(expectedFileName) ||
            !PathGuard.TryNormalize(rootDirectory, out var root) ||
            !PathGuard.TryNormalize(candidate, out var target))
        {
            return false;
        }

        var workspaceDirectory = Path.GetDirectoryName(target);
        if (string.IsNullOrEmpty(workspaceDirectory) ||
            !IsWorkspaceName(Path.GetFileName(workspaceDirectory)))
        {
            return false;
        }

        var parent = Path.GetDirectoryName(workspaceDirectory);
        if (string.IsNullOrEmpty(parent) ||
            !parent.Equals(root, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!Path.GetFileName(target).Equals(
                expectedFileName,
                StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (HasReparsePointInChain(root, target))
        {
            return false;
        }

        fullPath = target;
        workspace = workspaceDirectory;
        return true;
    }

    /// <summary>
    /// True si dos rutas validadas comparten carpeta de trabajo. El ejecutor
    /// exige que el plan y el informe sean del mismo lote.
    /// </summary>
    public static bool SameWorkspace(string first, string second)
    {
        return !string.IsNullOrWhiteSpace(first) &&
               !string.IsNullOrWhiteSpace(second) &&
               first.Equals(second, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Nombre <c>plan-</c> seguido de un GUID de 32 hexadecimales.</summary>
    public static bool IsWorkspaceName(string? name)
    {
        if (string.IsNullOrEmpty(name) ||
            !name.StartsWith(WorkspacePrefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var guid = name[WorkspacePrefix.Length..];
        return guid.Length == 32 && Guid.TryParseExact(guid, "N", out _);
    }

    /// <summary>
    /// True si el archivo o alguna carpeta entre el y la raiz (incluida la
    /// raiz) es un punto de reanalisis. Una ruta que no existe no lo es.
    /// </summary>
    private static bool HasReparsePointInChain(string root, string target)
    {
        var current = target;
        while (true)
        {
            if (IsReparsePoint(current))
            {
                return true;
            }

            if (current.Equals(root, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var parent = Path.GetDirectoryName(current);
            if (string.IsNullOrEmpty(parent) ||
                parent.Equals(current, StringComparison.OrdinalIgnoreCase) ||
                !IsContainedIn(root, parent))
            {
                return false;
            }

            current = parent;
        }
    }

    private static bool IsReparsePoint(string path)
    {
        try
        {
            return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
        }
        catch (Exception ex) when (ex is FileNotFoundException
            or DirectoryNotFoundException
            or IOException
            or UnauthorizedAccessException
            or ArgumentException
            or NotSupportedException)
        {
            return false;
        }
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
