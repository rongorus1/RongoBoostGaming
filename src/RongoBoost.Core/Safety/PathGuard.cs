using System.Security;

namespace RongoBoost.Core.Safety;

/// <summary>
/// Decide si una ruta puede tocarse. No borra nada: solo responde.
///
/// Modelo de seguridad:
/// - Una ruta solo es candidata si esta contenida en una raiz permitida.
/// - Una ruta vetada por prefijo nunca es candidata, aunque caiga dentro
///   de una raiz permitida (p. ej. System32 dentro de Windows).
/// - El perfil del usuario esta vetado entero salvo LocalAppData y AppData.
/// - Un punto de reanalisis (junction/symlink) en la ruta o en sus padres
///   invalida la operacion completa.
/// - La raiz permitida en si no se puede borrar: solo su contenido.
///
/// La comparacion es OrdinalIgnoreCase porque el destino es Windows.
/// </summary>
public sealed class PathGuard
{
    private static readonly StringComparison PathComparison = StringComparison.OrdinalIgnoreCase;

    private readonly List<string> _allowedRoots;
    private readonly List<string> _blockedPrefixes;
    private readonly string? _userProfileRoot;
    private readonly List<string> _userProfileExceptions;

    /// <summary>
    /// Crea una guarda con las raices y los vetos indicados. Pensado para
    /// pruebas: permite fijar un arbol controlado sin depender del equipo.
    /// </summary>
    /// <param name="allowedRoots">Carpetas donde se permite trabajar.</param>
    /// <param name="blockedPrefixes">Prefijos vetados de forma incondicional.</param>
    /// <param name="userProfileRoot">
    /// Perfil del usuario a vetar entero, o null para no aplicar esa regla.
    /// </param>
    /// <param name="userProfileExceptions">
    /// Subarboles del perfil que quedan exentos del veto anterior
    /// (en el producto: LocalAppData y AppData). No eximen de los vetos
    /// incondicionales.
    /// </param>
    public PathGuard(
        IEnumerable<string?> allowedRoots,
        IEnumerable<string?> blockedPrefixes,
        string? userProfileRoot = null,
        IEnumerable<string?>? userProfileExceptions = null)
    {
        ArgumentNullException.ThrowIfNull(allowedRoots);
        ArgumentNullException.ThrowIfNull(blockedPrefixes);

        _allowedRoots = NormalizeMany(allowedRoots);
        _blockedPrefixes = NormalizeMany(blockedPrefixes);
        _userProfileRoot = TryNormalize(userProfileRoot, out var profile) ? profile : null;
        _userProfileExceptions = userProfileExceptions is null
            ? new List<string>()
            : NormalizeMany(userProfileExceptions);
    }

    /// <summary>Raices permitidas ya normalizadas (solo lectura).</summary>
    public IReadOnlyList<string> AllowedRoots => _allowedRoots;

    /// <summary>Prefijos vetados ya normalizados (solo lectura).</summary>
    public IReadOnlyList<string> BlockedPrefixes => _blockedPrefixes;

    /// <summary>
    /// Guarda con las raices y los vetos del producto. Deriva todo de las
    /// carpetas especiales de Windows; no consulta el CWD.
    ///
    /// La unidad desnuda NO se incluye como raiz: solo es la base desde la
    /// que se construyen Windows.old y $WinREAgent. Asi una ruta inventada
    /// como C:\ZZ_NoPermitida\x no queda cubierta por ninguna raiz.
    /// </summary>
    public static PathGuard CreateDefault()
    {
        var systemDrive = GetSystemDrive();
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        if (string.IsNullOrWhiteSpace(windows))
        {
            windows = Combine(systemDrive, "Windows") ?? @"C:\Windows";
        }

        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        string?[] allowedRoots =
        {
            windows,
            Combine(systemDrive, "Windows.old"),
            Combine(systemDrive, "$WinREAgent"),
            localAppData,
            appData,
            programData,
            programFiles,
            programFilesX86,
            Combine(programFiles, "Steam"),
            Combine(programFilesX86, "Steam"),
        };

        string?[] blockedPrefixes =
        {
            // Carpetas personales: se resuelven por carpeta especial para
            // cubrir tambien las que el usuario haya redirigido a otra unidad.
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Combine(userProfile, "Downloads"),
            Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
            Environment.GetFolderPath(Environment.SpecialFolder.MyMusic),
            Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
            Environment.GetEnvironmentVariable("OneDrive"),

            // Caches de herramientas de desarrollo y modelos: se pueden
            // reconstruir, pero son datos de trabajo.
            Combine(userProfile, ".nuget"),
            Combine(userProfile, ".gradle"),
            Combine(userProfile, ".m2"),
            Combine(userProfile, ".ollama"),
            Combine(userProfile, "miniconda3"),
            Combine(userProfile, "anaconda3"),
            Combine(userProfile, ".conda"),

            // Docker/WSL vive bajo LocalAppData, que esta exento del veto
            // del perfil: se veta aqui de forma incondicional.
            Combine(localAppData, @"Docker\wsl"),

            // Arboles del sistema que nunca se recorren ni se borran.
            Combine(windows, "System32"),
            Combine(windows, "SysWOW64"),
            Combine(windows, "WinSxS"),
            Combine(windows, "Installer"),
            Combine(programData, @"Microsoft\Windows Defender"),
        };

        return new PathGuard(
            allowedRoots,
            blockedPrefixes,
            userProfile,
            new[] { localAppData, appData });
    }

    /// <summary>
    /// Normaliza una ruta a forma canonica absoluta, sin barra final salvo
    /// en la raiz de unidad (C:\).
    /// Reglas:
    /// - 'C:' (unidad desnuda) se convierte en 'C:\' antes de resolverla;
    ///   jamas se interpreta como el directorio actual de la unidad.
    /// - 'C:ruta' (relativa a la unidad) se rechaza.
    /// - Las rutas relativas se rechazan: dependen del CWD.
    /// - UNC y prefijos de dispositivo (\\, //) se rechazan.
    /// - '..' y separadores dobles se resuelven con GetFullPath, asi que no
    ///   pueden usarse para escapar de una raiz.
    /// </summary>
    public static bool TryNormalize(string? path, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        var candidate = path.Trim();

        // UNC (\\servidor\recurso) y dispositivo (\\?\, \\.\): fuera del
        // modelo de raices locales de esta capa.
        if (candidate.StartsWith(@"\\", StringComparison.Ordinal) ||
            candidate.StartsWith("//", StringComparison.Ordinal))
        {
            return false;
        }

        // Unidad desnuda 'C:' -> 'C:\'. GetFullPath la resolveria contra el
        // directorio actual de esa unidad, que es justo lo que no queremos.
        if (candidate.Length == 2 && candidate[1] == ':' && char.IsLetter(candidate[0]))
        {
            candidate += "\\";
        }

        // 'C:ruta' es relativa al directorio actual de la unidad: se rechaza.
        if (candidate.Length > 2 && char.IsLetter(candidate[0]) && candidate[1] == ':' &&
            candidate[2] != '\\' && candidate[2] != '/')
        {
            return false;
        }

        // Solo rutas absolutas: una relativa se resolveria contra el CWD.
        if (!Path.IsPathFullyQualified(candidate))
        {
            return false;
        }

        try
        {
            var full = Path.GetFullPath(candidate);

            // Quitar la barra final, salvo en la raiz de unidad.
            if (full.Length > 3)
            {
                full = full.TrimEnd('\\');
            }

            // Defensa: dejar siempre 'C:\' y no 'C:'.
            if (full.Length == 2 && full[1] == ':')
            {
                full += "\\";
            }

            // Letra de unidad canonica en mayuscula.
            if (full.Length >= 2 && full[1] == ':')
            {
                full = char.ToUpperInvariant(full[0]) + full[1..];
            }

            normalized = full;
            return true;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException
            or PathTooLongException or SecurityException)
        {
            return false;
        }
    }

    /// <summary>Indica si la ruta esta contenida en alguna raiz permitida.</summary>
    public bool IsUnderAllowedRoot(string path)
    {
        return TryNormalize(path, out var normalized) && IsUnderAnyRoot(normalized);
    }

    /// <summary>Indica si la ruta es exactamente una raiz permitida.</summary>
    public bool IsAllowedRoot(string path)
    {
        return TryNormalize(path, out var normalized) && IsAllowedRootNormalized(normalized);
    }

    /// <summary>
    /// Indica si la ruta cae bajo un prefijo vetado o bajo el perfil del
    /// usuario sin estar en una excepcion. Una ruta no normalizable se
    /// considera vetada.
    /// </summary>
    public bool IsBlocked(string path)
    {
        if (!TryNormalize(path, out var normalized))
        {
            return true;
        }

        return IsBlockedNormalized(normalized);
    }

    /// <summary>
    /// Indica si la ruta o alguno de sus padres (hasta la raiz permitida)
    /// es un punto de reanalisis. Una ruta que no existe no es reparse.
    /// </summary>
    public bool IsReparsePoint(string path)
    {
        return TryNormalize(path, out var normalized) && IsReparsePointNormalized(normalized);
    }

    /// <summary>
    /// Veredicto final: dentro de una raiz permitida, no vetada, no es la
    /// raiz entera y sin puntos de reanalisis en el camino.
    /// </summary>
    public bool IsSafeToDelete(string path)
    {
        if (!TryNormalize(path, out var normalized))
        {
            return false;
        }

        if (!IsUnderAnyRoot(normalized))
        {
            return false;
        }

        // Borrar la raiz completa (C:\Windows, C:\ProgramData, ...) no es
        // una operacion de limpieza: solo se permite su contenido.
        if (IsAllowedRootNormalized(normalized))
        {
            return false;
        }

        if (IsBlockedNormalized(normalized))
        {
            return false;
        }

        return !IsReparsePointNormalized(normalized);
    }

    /// <summary>Raiz del sistema normalizada ('C:\'), nunca 'C:'.</summary>
    private static string GetSystemDrive()
    {
        var raw = Environment.GetEnvironmentVariable("SystemDrive");
        if (!string.IsNullOrWhiteSpace(raw) && TryNormalize(raw, out var normalized))
        {
            return normalized;
        }

        return @"C:\";
    }

    private static string? Combine(string? basePath, string child)
    {
        if (string.IsNullOrWhiteSpace(basePath))
        {
            return null;
        }

        return Path.Combine(basePath, child);
    }

    private static List<string> NormalizeMany(IEnumerable<string?> values)
    {
        var result = new List<string>();
        foreach (var value in values)
        {
            if (!TryNormalize(value, out var normalized))
            {
                continue;
            }

            if (result.Contains(normalized, StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            result.Add(normalized);
        }

        return result;
    }

    private bool IsUnderAnyRoot(string normalized)
    {
        foreach (var root in _allowedRoots)
        {
            if (IsContainedIn(normalized, root))
            {
                return true;
            }
        }

        return false;
    }

    private bool IsAllowedRootNormalized(string normalized)
    {
        foreach (var root in _allowedRoots)
        {
            if (normalized.Equals(root, PathComparison))
            {
                return true;
            }
        }

        return false;
    }

    private bool IsBlockedNormalized(string normalized)
    {
        foreach (var prefix in _blockedPrefixes)
        {
            if (IsContainedIn(normalized, prefix))
            {
                return true;
            }
        }

        // Perfil completo vetado, con excepcion de las raices de cache que
        // el producto limpia a proposito (LocalAppData y AppData).
        if (_userProfileRoot is not null && IsContainedIn(normalized, _userProfileRoot))
        {
            foreach (var exception in _userProfileExceptions)
            {
                if (IsContainedIn(normalized, exception))
                {
                    return false;
                }
            }

            return true;
        }

        return false;
    }

    private bool IsReparsePointNormalized(string normalized)
    {
        if (!IsUnderAnyRoot(normalized))
        {
            return false;
        }

        var current = normalized;
        while (true)
        {
            if (HasReparsePointAttribute(current))
            {
                return true;
            }

            // La raiz permitida ya se comprobo; no se sube por encima.
            if (IsAllowedRootNormalized(current))
            {
                return false;
            }

            var parent = Path.GetDirectoryName(current);
            if (string.IsNullOrEmpty(parent) || parent.Equals(current, PathComparison))
            {
                return false;
            }

            if (!IsUnderAnyRoot(parent))
            {
                return false;
            }

            current = parent;
        }
    }

    private static bool HasReparsePointAttribute(string path)
    {
        try
        {
            return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
        }
        catch (FileNotFoundException)
        {
            return false;
        }
        catch (DirectoryNotFoundException)
        {
            return false;
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// Contencion por segmento: igual o dentro con separador. Evita que
    /// C:\Windows.old se confunda con C:\Windows o que System32foo cuele.
    /// </summary>
    private static bool IsContainedIn(string path, string root)
    {
        if (path.Equals(root, PathComparison))
        {
            return true;
        }

        var prefix = root.EndsWith('\\') ? root : root + "\\";
        return path.StartsWith(prefix, PathComparison);
    }
}
