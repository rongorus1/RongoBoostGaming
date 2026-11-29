using RongoBoost.Core.Catalog;
using RongoBoost.Core.Models;

namespace RongoBoost.Core.Services;

/// <summary>
/// Mide el inventario del catalogo sin borrar ni mover nada. Recorre las
/// rutas declaradas por cada <see cref="GroupEntry"/> con <see cref="FileWalker"/>,
/// que aplica exclusiones, antiguedad, filtros y recursion, ignora los puntos
/// de reanalisis y cuenta lo que no puede leer.
///
/// Reglas por <see cref="GroupKind"/> (las implementa el recorrido comun):
/// - <see cref="GroupKind.FolderContents"/>: mide los hijos directos (archivo
///   o subarbol), con <see cref="GroupEntry.Excludes"/> y
///   <see cref="GroupEntry.MinAgeDays"/> por elemento.
/// - <see cref="GroupKind.FolderPath"/>: mide la carpeta completa; el ejemplo
///   es la propia carpeta.
/// - <see cref="GroupKind.File"/>: sin filtro mide la ruta como archivo; con
///   filtro busca globs (separados por ';') en <c>Path</c> y, si
///   <see cref="GroupEntry.Recursive"/>, en todo el subarbol.
/// - <see cref="GroupKind.Pattern"/>: glob por segmentos; '<c>*</c>' y '<c>?</c>'
///   casan con un solo segmento salvo <see cref="GroupEntry.Recursive"/>, que
///   permite atravesar separadores. Sin recorrer puntos de reanalisis.
/// - <see cref="GroupKind.SearchDirectory"/>: busca carpetas cuyo nombre casa
///   con <see cref="GroupEntry.Filter"/> bajo <c>Path</c> (subarbol si
///   <see cref="GroupEntry.Recursive"/>) y mide cada una entera.
///
/// Nunca lanza por acceso denegado: cuenta el fallo y sigue. No borra.
/// </summary>
public sealed class InventoryScanner
{
    private readonly CleaningCatalog _catalog;
    private readonly WorkSoftwareDetector _softwareDetector;
    private readonly IEnvironmentProbe _environmentProbe;
    private readonly FileWalker _walker;
    private readonly Func<DateTime> _utcNow;

    /// <summary>
    /// Crea el escaner. Sin argumentos usa el catalogo por defecto, la
    /// deteccion de software del producto, la sonda de entorno real y el
    /// reloj del sistema. Todo es inyectable para los tests.
    /// </summary>
    public InventoryScanner(
        CleaningCatalog? catalog = null,
        WorkSoftwareDetector? softwareDetector = null,
        IEnvironmentProbe? environmentProbe = null,
        Func<DateTime>? utcNow = null,
        FileWalker? walker = null)
    {
        _catalog = catalog ?? CleaningCatalog.Default;
        _softwareDetector = softwareDetector ?? new WorkSoftwareDetector();
        _environmentProbe = environmentProbe ?? new EnvironmentProbe();
        _utcNow = utcNow ?? (static () => DateTime.UtcNow);
        _walker = walker ?? new FileWalker();
    }

    /// <summary>Catalogo que mide este escaner.</summary>
    public CleaningCatalog Catalog => _catalog;

    /// <summary>
    /// Mide todos los grupos del catalogo. Los grupos omitidos por deteccion
    /// o condicion solo aparecen si
    /// <see cref="ScanOptions.IncludeUndetectedGroups"/> esta activo.
    /// </summary>
    public ScanResult ScanAll(ScanOptions? options = null)
    {
        var effective = options ?? new ScanOptions();
        var context = new ScanContext(effective, _softwareDetector, _environmentProbe, _utcNow());

        var groups = new List<GroupScanResult>(_catalog.All.Count);
        foreach (var group in _catalog.All)
        {
            var result = ScanGroupCore(group, context);
            if (IsEnvironmentSkip(result.SkippedReason) && !effective.IncludeUndetectedGroups)
            {
                continue;
            }

            groups.Add(result);
        }

        return new ScanResult { Groups = groups };
    }

    /// <summary>Mide un grupo con las opciones por defecto.</summary>
    public GroupScanResult ScanGroup(GroupDefinition group)
    {
        return ScanGroup(group, null);
    }

    /// <summary>Mide un grupo con opciones concretas (top N, reloj, deteccion).</summary>
    public GroupScanResult ScanGroup(GroupDefinition group, ScanOptions? options)
    {
        ArgumentNullException.ThrowIfNull(group);
        var effective = options ?? new ScanOptions();
        var context = new ScanContext(effective, _softwareDetector, _environmentProbe, _utcNow());
        return ScanGroupCore(group, context);
    }

    private static bool IsEnvironmentSkip(string? reason)
    {
        return reason is ScanSkipReasons.NotDetected or ScanSkipReasons.ConditionNotMet;
    }

    private GroupScanResult ScanGroupCore(GroupDefinition group, ScanContext context)
    {
        if (group.RequiresDetection is { Length: > 0 } detection && !context.IsDetected(detection))
        {
            return Skipped(group, ScanSkipReasons.NotDetected);
        }

        if (group.RequiresCondition is { Length: > 0 } condition && !context.IsConditionMet(condition))
        {
            return Skipped(group, ScanSkipReasons.ConditionNotMet);
        }

        var processRunning = group.RequiresProcess is { Length: > 0 } process &&
                             context.IsProcessRunning(process);

        if (group.Entries.Count == 0)
        {
            return Skipped(group, ScanSkipReasons.NoEntries) with { ProcessRunning = processRunning };
        }

        var accumulator = new Accumulator();
        foreach (var entry in group.Entries)
        {
            MeasureEntry(entry, accumulator, context);
        }

        var entries = accumulator.Candidates
            .OrderByDescending(candidate => candidate.SizeBytes)
            .ThenBy(candidate => candidate.Path, StringComparer.OrdinalIgnoreCase)
            .Take(context.Options.EffectiveTopEntries)
            .ToArray();

        string? skippedReason = null;
        if (accumulator.Candidates.Count == 0 &&
            accumulator.SizeBytes == 0 &&
            accumulator.FileCount == 0)
        {
            if (!accumulator.AnyPathExisted)
            {
                skippedReason = ScanSkipReasons.NotFound;
            }
            else if (accumulator.Denied > 0)
            {
                skippedReason = ScanSkipReasons.AccessDenied;
            }
        }

        return new GroupScanResult
        {
            GroupId = group.Id,
            SizeBytes = accumulator.SizeBytes,
            FileCount = accumulator.FileCount,
            Entries = entries,
            SkippedReason = skippedReason,
            ProcessRunning = processRunning,
        };
    }

    private static GroupScanResult Skipped(GroupDefinition group, string reason)
    {
        return new GroupScanResult
        {
            GroupId = group.Id,
            SizeBytes = 0,
            FileCount = 0,
            Entries = Array.Empty<ScanEntry>(),
            SkippedReason = reason,
        };
    }

    /// <summary>
    /// Mide una entrada con el recorrido comun. La regla de que mirar vive en
    /// <see cref="FileWalker"/>; aqui solo se acumulan totales y ejemplos.
    /// </summary>
    private void MeasureEntry(GroupEntry entry, Accumulator accumulator, ScanContext context)
    {
        if (string.IsNullOrWhiteSpace(entry.Path))
        {
            return;
        }

        var walk = _walker.Collect(entry, context.NowUtc);
        accumulator.Denied += walk.DeniedCount;
        accumulator.AnyPathExisted |= walk.AnyPathExisted;

        foreach (var item in walk.Items)
        {
            accumulator.SizeBytes += item.SizeBytes;
            accumulator.FileCount += item.FileCount;
            accumulator.Candidates.Add(new ScanEntry
            {
                Path = item.Path,
                SizeBytes = item.SizeBytes,
                LastWriteUtc = item.LastWriteUtc,
            });
        }
    }

    // -----------------------------------------------------------------
    // Estado interno
    // -----------------------------------------------------------------

    private sealed class Accumulator
    {
        public long SizeBytes;
        public int FileCount;
        public int Denied;
        public bool AnyPathExisted;
        public List<ScanEntry> Candidates { get; } = new();
    }

    private sealed class ScanContext
    {
        private readonly WorkSoftwareDetector _softwareDetector;
        private readonly IEnvironmentProbe _environmentProbe;
        private readonly Dictionary<string, bool> _processCache = new(StringComparer.OrdinalIgnoreCase);
        private IReadOnlyList<string>? _detected;
        private EnvironmentSnapshot? _snapshot;

        public ScanContext(
            ScanOptions options,
            WorkSoftwareDetector softwareDetector,
            IEnvironmentProbe environmentProbe,
            DateTime utcNow)
        {
            Options = options;
            _softwareDetector = softwareDetector;
            _environmentProbe = environmentProbe;
            NowUtc = options.NowUtc ?? utcNow;
        }

        public ScanOptions Options { get; }

        public DateTime NowUtc { get; }

        public bool IsDetected(string id)
        {
            _detected ??= _softwareDetector.Detect();
            return _detected.Contains(id, StringComparer.OrdinalIgnoreCase);
        }

        public bool IsConditionMet(string condition)
        {
            return condition.Equals("nvidia", StringComparison.OrdinalIgnoreCase) &&
                   Environment.HasNvidia;
        }

        public bool IsProcessRunning(string required)
        {
            foreach (var candidate in ProcessCandidates(required))
            {
                if (_processCache.TryGetValue(candidate, out var cached))
                {
                    if (cached)
                    {
                        return true;
                    }

                    continue;
                }

                var running = _environmentProbe.IsProcessRunning(candidate);
                _processCache[candidate] = running;
                if (running)
                {
                    return true;
                }
            }

            return false;
        }

        private EnvironmentSnapshot Environment => _snapshot ??= _environmentProbe.Probe();

        /// <summary>
        /// Traduce el proceso del catalogo a nombres reales de proceso. Es solo
        /// informativo: si no hay coincidencia, el grupo se mide igual.
        /// </summary>
        private static IReadOnlyList<string> ProcessCandidates(string required)
        {
            return required.Trim().ToLowerInvariant() switch
            {
                "navegador" => new[] { "chrome", "msedge", "brave", "firefox" },
                "vscode" => new[] { "code", "code - insiders" },
                "jetbrains" => new[]
                {
                    "idea64", "rider64", "pycharm64", "webstorm64", "studio64",
                    "goland64", "clion64", "datagrip64", "phpstorm64", "rubymine64",
                },
                "adobe" => new[] { "premiere pro", "afterfx", "photoshop", "illustrator" },
                "resolve" => new[] { "resolve" },
                "capcut" => new[] { "capcut" },
                _ => new[] { required.Trim() },
            };
        }
    }
}
