using System.Security;
using RongoBoost.Core.Models;

namespace RongoBoost.Core.Services;

/// <summary>
/// Elemento candidato descubierto por <see cref="FileWalker"/>: la ruta, si es
/// carpeta, el tamano del subarbol que representa (0 si no se pudo medir) y el
/// numero de archivos que hay dentro (1 cuando es un archivo suelto).
/// </summary>
public sealed record WalkItem
{
    /// <summary>Ruta absoluta del elemento.</summary>
    public required string Path { get; init; }

    /// <summary>True si el elemento es una carpeta (se trata entera).</summary>
    public bool IsDirectory { get; init; }

    /// <summary>Bytes del elemento (subarbol completo si es carpeta).</summary>
    public long SizeBytes { get; init; }

    /// <summary>Archivos que representa: 1 para un archivo, N para una carpeta.</summary>
    public int FileCount { get; init; }

    /// <summary>Ultima escritura en UTC, o el reloj de referencia si no se pudo leer.</summary>
    public DateTime LastWriteUtc { get; init; }
}

/// <summary>
/// Resultado de recorrer una <see cref="GroupEntry"/>: los candidatos, cuantas
/// carpetas no se pudieron enumerar y si la ruta base existia. Es solo un dato:
/// quien lo consume decide si mide (escaner) o si borra (limpiador).
/// </summary>
public sealed record WalkResult
{
    /// <summary>Candidatos encontrados, en orden de descubrimiento.</summary>
    public IReadOnlyList<WalkItem> Items { get; init; } = Array.Empty<WalkItem>();

    /// <summary>Carpetas que no se pudieron enumerar por acceso denegado u otro fallo.</summary>
    public int DeniedCount { get; init; }

    /// <summary>True si la ruta base de la entrada existia al recorrerla.</summary>
    public bool AnyPathExisted { get; init; }

    /// <summary>Suma de los tamanos de los candidatos.</summary>
    public long TotalSizeBytes
    {
        get
        {
            long total = 0;
            foreach (var item in Items)
            {
                total += item.SizeBytes;
            }

            return total;
        }
    }

    /// <summary>Suma de los archivos representados por los candidatos.</summary>
    public int TotalFileCount
    {
        get
        {
            var total = 0;
            foreach (var item in Items)
            {
                total += item.FileCount;
            }

            return total;
        }
    }
}

/// <summary>
/// Enumeracion comun por <see cref="GroupEntry"/>: descubre que elementos toca
/// una entrada sin borrar ni mover nada. La usan el escaner (para medir) y el
/// limpiador (para re-enumerar en el momento del borrado, sin confiar en un
/// inventario viejo).
///
/// Reglas por <see cref="GroupKind"/>:
/// - <see cref="GroupKind.FolderContents"/>: hijos directos (archivo o subarbol),
///   con <see cref="GroupEntry.Excludes"/> y <see cref="GroupEntry.MinAgeDays"/>.
///   La carpeta raiz no es un candidato: se conserva.
/// - <see cref="GroupKind.FolderPath"/>: la carpeta completa como un candidato.
/// - <see cref="GroupKind.File"/>: sin filtro, la ruta como archivo; con filtro,
///   globs separados por ';' en <c>Path</c> y, si <see cref="GroupEntry.Recursive"/>,
///   en todo el subarbol.
/// - <see cref="GroupKind.Pattern"/>: glob por segmentos; '*' y '?' casan con un
///   solo segmento salvo <see cref="GroupEntry.Recursive"/>, que atraviesa
///   separadores.
/// - <see cref="GroupKind.SearchDirectory"/>: carpetas cuyo nombre casa con
///   <see cref="GroupEntry.Filter"/> bajo <c>Path</c> (subarbol si
///   <see cref="GroupEntry.Recursive"/>), cada una entera.
///
/// Nunca sigue puntos de reanalisis, nunca lanza por acceso denegado (lo cuenta)
/// y nunca sale de la ruta declarada por la entrada.
/// </summary>
public sealed class FileWalker
{
    private static readonly EnumerationOptions ChildEnumeration = new()
    {
        RecurseSubdirectories = false,
        IgnoreInaccessible = true,
        AttributesToSkip = 0,
        ReturnSpecialDirectories = false,
    };

    /// <summary>
    /// Recorre una entrada con el reloj indicado (para las reglas de
    /// antiguedad) y devuelve sus candidatos.
    /// </summary>
    public WalkResult Collect(GroupEntry entry, DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(entry);

        if (string.IsNullOrWhiteSpace(entry.Path))
        {
            return new WalkResult();
        }

        var context = new WalkContext(entry, nowUtc);
        switch (entry.Kind)
        {
            case GroupKind.FolderContents:
                CollectFolderContents(context);
                break;
            case GroupKind.FolderPath:
                CollectFolderPath(context);
                break;
            case GroupKind.File:
                CollectFile(context);
                break;
            case GroupKind.Pattern:
                CollectPattern(context);
                break;
            case GroupKind.SearchDirectory:
                CollectSearchDirectory(context);
                break;
            default:
                // RecycleBin y DeepComponent no se recorren por ruta.
                break;
        }

        return context.ToResult();
    }

    // -----------------------------------------------------------------
    // FolderContents
    // -----------------------------------------------------------------

    private static void CollectFolderContents(WalkContext context)
    {
        var entry = context.Entry;
        if (!DirectoryExists(entry.Path))
        {
            return;
        }

        context.AnyPathExisted = true;
        if (IsReparsePoint(entry.Path))
        {
            return;
        }

        if (!TryEnumerate(entry.Path, out var children))
        {
            context.Denied++;
            return;
        }

        foreach (var child in children)
        {
            if (IsExcluded(child.Name, entry.Excludes) || IsReparse(child))
            {
                continue;
            }

            if (!IsOldEnough(child, entry.MinAgeDays, context.NowUtc))
            {
                continue;
            }

            if (child is DirectoryInfo childDirectory)
            {
                var measurement = MeasureTree(childDirectory.FullName);
                context.Denied += measurement.Denied;
                context.Add(new WalkItem
                {
                    Path = childDirectory.FullName,
                    IsDirectory = true,
                    SizeBytes = measurement.Size,
                    FileCount = measurement.Files,
                    LastWriteUtc = SafeLastWrite(childDirectory, context.NowUtc),
                });
            }
            else
            {
                context.Add(new WalkItem
                {
                    Path = child.FullName,
                    SizeBytes = SafeLength(child),
                    FileCount = 1,
                    LastWriteUtc = SafeLastWrite(child, context.NowUtc),
                });
            }
        }
    }

    // -----------------------------------------------------------------
    // FolderPath
    // -----------------------------------------------------------------

    private static void CollectFolderPath(WalkContext context)
    {
        var path = context.Entry.Path;
        if (!DirectoryExists(path))
        {
            return;
        }

        context.AnyPathExisted = true;
        if (IsReparsePoint(path))
        {
            return;
        }

        var measurement = MeasureTree(path);
        context.Denied += measurement.Denied;

        var directory = new DirectoryInfo(path);
        context.Add(new WalkItem
        {
            Path = directory.FullName,
            IsDirectory = true,
            SizeBytes = measurement.Size,
            FileCount = measurement.Files,
            LastWriteUtc = SafeLastWrite(directory, context.NowUtc),
        });
    }

    // -----------------------------------------------------------------
    // File
    // -----------------------------------------------------------------

    private static void CollectFile(WalkContext context)
    {
        var entry = context.Entry;
        var filter = entry.Filter;
        if (string.IsNullOrWhiteSpace(filter))
        {
            if (!FileExists(entry.Path) || IsReparsePoint(entry.Path))
            {
                return;
            }

            context.AnyPathExisted = true;
            var file = new FileInfo(entry.Path);
            if (!IsOldEnough(file, entry.MinAgeDays, context.NowUtc))
            {
                return;
            }

            context.Add(new WalkItem
            {
                Path = file.FullName,
                SizeBytes = SafeLength(file),
                FileCount = 1,
                LastWriteUtc = SafeLastWrite(file, context.NowUtc),
            });
            return;
        }

        if (!DirectoryExists(entry.Path) || IsReparsePoint(entry.Path))
        {
            return;
        }

        context.AnyPathExisted = true;
        var patterns = SplitPatterns(filter);
        if (patterns.Count == 0)
        {
            return;
        }

        var pending = new Stack<string>();
        pending.Push(entry.Path);
        while (pending.Count > 0)
        {
            var directory = pending.Pop();
            if (!TryEnumerate(directory, out var children))
            {
                context.Denied++;
                continue;
            }

            foreach (var child in children)
            {
                if (IsReparse(child))
                {
                    continue;
                }

                if (child is DirectoryInfo childDirectory)
                {
                    if (entry.Recursive)
                    {
                        pending.Push(childDirectory.FullName);
                    }

                    continue;
                }

                if (!MatchesAny(child.Name, patterns) ||
                    !IsOldEnough(child, entry.MinAgeDays, context.NowUtc))
                {
                    continue;
                }

                context.Add(new WalkItem
                {
                    Path = child.FullName,
                    SizeBytes = SafeLength(child),
                    FileCount = 1,
                    LastWriteUtc = SafeLastWrite(child, context.NowUtc),
                });
            }
        }
    }

    // -----------------------------------------------------------------
    // Pattern
    // -----------------------------------------------------------------

    private static void CollectPattern(WalkContext context)
    {
        var segments = SplitPath(context.Entry.Path);
        if (segments.Count == 0)
        {
            return;
        }

        var fixedPrefix = BuildFixedPrefix(segments);
        if (fixedPrefix is not null && DirectoryExists(fixedPrefix))
        {
            context.AnyPathExisted = true;
        }

        ExpandPattern(segments[0] + "\\", segments, 1, context);
    }

    private static void ExpandPattern(
        string current,
        IReadOnlyList<string> segments,
        int index,
        WalkContext context)
    {
        if (index >= segments.Count)
        {
            AddMatchedItem(current, context);
            return;
        }

        var segment = segments[index];
        var isLast = index == segments.Count - 1;

        if (!HasWildcard(segment))
        {
            var next = Path.Combine(current, segment);
            if (isLast)
            {
                AddMatchedItem(next, context);
            }
            else
            {
                ExpandPattern(next, segments, index + 1, context);
            }

            return;
        }

        if (!TryEnumerate(current, out var children))
        {
            context.Denied++;
            return;
        }

        foreach (var child in children)
        {
            if (IsReparse(child) || !GlobMatch(child.Name, segment))
            {
                continue;
            }

            if (isLast)
            {
                AddMatchedItem(child.FullName, context);
            }
            else if (child is DirectoryInfo)
            {
                ExpandPattern(child.FullName, segments, index + 1, context);
            }
        }

        if (!context.Entry.Recursive)
        {
            return;
        }

        foreach (var child in children)
        {
            if (child is not DirectoryInfo childDirectory || IsReparse(childDirectory))
            {
                continue;
            }

            // Una carpeta ya contada entera no se recorre otra vez: evita
            // contar dos veces un subarbol que tambien casa con el patron.
            if (isLast && GlobMatch(childDirectory.Name, segment))
            {
                continue;
            }

            ExpandPattern(childDirectory.FullName, segments, index, context);
        }
    }

    private static void AddMatchedItem(string path, WalkContext context)
    {
        if (DirectoryExists(path))
        {
            if (IsReparsePoint(path))
            {
                return;
            }

            var measurement = MeasureTree(path);
            context.Denied += measurement.Denied;

            var directory = new DirectoryInfo(path);
            context.Add(new WalkItem
            {
                Path = directory.FullName,
                IsDirectory = true,
                SizeBytes = measurement.Size,
                FileCount = measurement.Files,
                LastWriteUtc = SafeLastWrite(directory, context.NowUtc),
            });
            return;
        }

        if (!FileExists(path) || IsReparsePoint(path))
        {
            return;
        }

        var file = new FileInfo(path);
        context.Add(new WalkItem
        {
            Path = file.FullName,
            SizeBytes = SafeLength(file),
            FileCount = 1,
            LastWriteUtc = SafeLastWrite(file, context.NowUtc),
        });
    }

    // -----------------------------------------------------------------
    // SearchDirectory
    // -----------------------------------------------------------------

    private static void CollectSearchDirectory(WalkContext context)
    {
        var entry = context.Entry;
        var filter = entry.Filter;
        if (string.IsNullOrWhiteSpace(filter) ||
            !DirectoryExists(entry.Path) ||
            IsReparsePoint(entry.Path))
        {
            return;
        }

        context.AnyPathExisted = true;

        var pending = new Stack<string>();
        pending.Push(entry.Path);
        while (pending.Count > 0)
        {
            var directory = pending.Pop();
            if (!TryEnumerate(directory, out var children))
            {
                context.Denied++;
                continue;
            }

            foreach (var child in children)
            {
                if (child is not DirectoryInfo childDirectory || IsReparse(childDirectory))
                {
                    continue;
                }

                if (GlobMatch(childDirectory.Name, filter))
                {
                    // Se mide entera y no se baja mas: el subarbol ya cuenta.
                    AddMatchedItem(childDirectory.FullName, context);
                    continue;
                }

                if (entry.Recursive)
                {
                    pending.Push(childDirectory.FullName);
                }
            }
        }
    }

    // -----------------------------------------------------------------
    // Medida de subarboles
    // -----------------------------------------------------------------

    private static TreeMeasurement MeasureTree(string root)
    {
        long size = 0;
        var files = 0;
        var denied = 0;

        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            var directory = pending.Pop();
            if (!TryEnumerate(directory, out var children))
            {
                denied++;
                continue;
            }

            foreach (var child in children)
            {
                if (IsReparse(child))
                {
                    continue;
                }

                if (child is DirectoryInfo childDirectory)
                {
                    pending.Push(childDirectory.FullName);
                }
                else
                {
                    size += SafeLength(child);
                    files++;
                }
            }
        }

        return new TreeMeasurement(size, files, denied);
    }

    // -----------------------------------------------------------------
    // Utilidades de sistema de archivos (sin borrar)
    // -----------------------------------------------------------------

    internal static bool TryEnumerate(string directory, out IReadOnlyList<FileSystemInfo> children)
    {
        try
        {
            children = new DirectoryInfo(directory).GetFileSystemInfos("*", ChildEnumeration);
            return true;
        }
        catch (Exception ex) when (IsRecoverable(ex))
        {
            children = Array.Empty<FileSystemInfo>();
            return false;
        }
    }

    internal static bool DirectoryExists(string path)
    {
        try
        {
            return Directory.Exists(path);
        }
        catch (Exception ex) when (IsRecoverable(ex))
        {
            return false;
        }
    }

    internal static bool FileExists(string path)
    {
        try
        {
            return File.Exists(path);
        }
        catch (Exception ex) when (IsRecoverable(ex))
        {
            return false;
        }
    }

    internal static bool IsReparsePoint(string path)
    {
        try
        {
            return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
        }
        catch (Exception ex) when (IsRecoverable(ex))
        {
            // Sin atributos legibles se actua como si fuera reparse: no se toca.
            return true;
        }
    }

    internal static bool IsReparse(FileSystemInfo info)
    {
        try
        {
            return (info.Attributes & FileAttributes.ReparsePoint) != 0;
        }
        catch (Exception ex) when (IsRecoverable(ex))
        {
            return true;
        }
    }

    internal static long SafeLength(FileSystemInfo info)
    {
        try
        {
            return info is FileInfo file ? file.Length : 0;
        }
        catch (Exception ex) when (IsRecoverable(ex))
        {
            return 0;
        }
    }

    private static DateTime SafeLastWrite(FileSystemInfo info, DateTime fallback)
    {
        try
        {
            var value = info.LastWriteTimeUtc;
            return value > DateTime.MinValue ? value : fallback;
        }
        catch (Exception ex) when (IsRecoverable(ex))
        {
            return fallback;
        }
    }

    private static bool IsOldEnough(FileSystemInfo info, int minAgeDays, DateTime nowUtc)
    {
        if (minAgeDays <= 0)
        {
            return true;
        }

        var lastWrite = SafeLastWrite(info, nowUtc);
        return nowUtc - lastWrite >= TimeSpan.FromDays(minAgeDays);
    }

    private static bool IsExcluded(string name, IReadOnlyList<string> excludes)
    {
        foreach (var exclude in excludes)
        {
            if (!string.IsNullOrWhiteSpace(exclude) &&
                name.Equals(exclude, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static IReadOnlyList<string> SplitPatterns(string filter)
    {
        var parts = filter.Split(';', StringSplitOptions.TrimEntries);
        var patterns = new List<string>(parts.Length);
        foreach (var part in parts)
        {
            if (part.Length > 0)
            {
                patterns.Add(part);
            }
        }

        return patterns;
    }

    private static bool MatchesAny(string name, IReadOnlyList<string> patterns)
    {
        foreach (var pattern in patterns)
        {
            if (GlobMatch(name, pattern))
            {
                return true;
            }
        }

        return false;
    }

    private static IReadOnlyList<string> SplitPath(string path)
    {
        if (!Path.IsPathFullyQualified(path) ||
            path.StartsWith(@"\\", StringComparison.Ordinal))
        {
            return Array.Empty<string>();
        }

        var parts = path.Split('\\');
        var segments = new List<string>(parts.Length);
        foreach (var part in parts)
        {
            if (part.Length > 0)
            {
                segments.Add(part);
            }
        }

        return segments;
    }

    private static string? BuildFixedPrefix(IReadOnlyList<string> segments)
    {
        if (segments.Count <= 1)
        {
            return null;
        }

        var prefix = segments[0] + "\\";
        for (var index = 1; index < segments.Count; index++)
        {
            if (HasWildcard(segments[index]))
            {
                break;
            }

            prefix = Path.Combine(prefix, segments[index]);
        }

        return prefix;
    }

    private static bool HasWildcard(string value)
    {
        return value.Contains('*') || value.Contains('?');
    }

    /// <summary>
    /// Glob de un nombre: '*' casa cualquier secuencia (tambien vacia), '?'
    /// un caracter. No distingue mayusculas. No se usan clases '[...]'.
    /// </summary>
    private static bool GlobMatch(string text, string pattern)
    {
        var textIndex = 0;
        var patternIndex = 0;
        var starIndex = -1;
        var starText = 0;

        while (textIndex < text.Length)
        {
            if (patternIndex < pattern.Length &&
                (pattern[patternIndex] == '?' ||
                 char.ToUpperInvariant(pattern[patternIndex]) ==
                 char.ToUpperInvariant(text[textIndex])))
            {
                textIndex++;
                patternIndex++;
            }
            else if (patternIndex < pattern.Length && pattern[patternIndex] == '*')
            {
                starIndex = patternIndex;
                starText = textIndex;
                patternIndex++;
            }
            else if (starIndex >= 0)
            {
                patternIndex = starIndex + 1;
                starText++;
                textIndex = starText;
            }
            else
            {
                return false;
            }
        }

        while (patternIndex < pattern.Length && pattern[patternIndex] == '*')
        {
            patternIndex++;
        }

        return patternIndex == pattern.Length;
    }

    internal static bool IsRecoverable(Exception exception)
    {
        return exception is IOException or UnauthorizedAccessException or SecurityException
            or ArgumentException or NotSupportedException;
    }

    // -----------------------------------------------------------------
    // Estado interno
    // -----------------------------------------------------------------

    private sealed class WalkContext
    {
        private readonly List<WalkItem> _items = new();

        public WalkContext(GroupEntry entry, DateTime nowUtc)
        {
            Entry = entry;
            NowUtc = nowUtc;
        }

        public GroupEntry Entry { get; }

        public DateTime NowUtc { get; }

        public int Denied;

        public bool AnyPathExisted;

        public void Add(WalkItem item) => _items.Add(item);

        public WalkResult ToResult()
        {
            return new WalkResult
            {
                Items = _items,
                DeniedCount = Denied,
                AnyPathExisted = AnyPathExisted,
            };
        }
    }

    private readonly record struct TreeMeasurement(long Size, int Files, int Denied);
}
