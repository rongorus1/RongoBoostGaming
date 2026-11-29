using System.Diagnostics;
using RongoBoost.Core.Models;
using RongoBoost.Core.Safety;

namespace RongoBoost.Core.Services;

/// <summary>
/// Ejecuta la limpieza de grupos ya decididos. No mide inventarios viejos:
/// por cada <see cref="GroupEntry"/> vuelve a recorrer el disco con
/// <see cref="FileWalker"/> en el momento de borrar, y antes de tocar cada
/// elemento pregunta a <see cref="PathGuard"/>.
///
/// Reglas:
/// - Un grupo de riesgo <see cref="RiskLevel.Work"/> nunca se ejecuta, aunque
///   <see cref="CleanOptions.AllowProtected"/> este activo.
/// - Un grupo <see cref="RiskLevel.Important"/> solo se ejecuta con
///   <see cref="CleanOptions.AllowProtected"/> (fase avanzada).
/// - Un grupo informativo (papelera) solo se mide: no se ejecuta aqui.
/// - <see cref="GroupKind.FolderContents"/> borra los hijos y conserva la
///   carpeta raiz; <see cref="GroupKind.FolderPath"/> borra la carpeta entera
///   (la guarda rechaza las raices permitidas); <see cref="GroupKind.File"/>,
///   <see cref="GroupKind.Pattern"/> y <see cref="GroupKind.SearchDirectory"/>
///   borran cada coincidencia.
/// - Cada elemento debe cumplir <see cref="PathGuard.IsSafeToDelete"/>; si no,
///   se omite y se cuenta. Nunca se sigue ni se borra un punto de reanalisis.
/// - Un archivo en uso (IOException o acceso denegado) se cuenta y se sigue
///   con el resto; el grupo queda <see cref="CleanStatus.InUse"/> si no se
///   pudo borrar nada.
/// - <see cref="CleanOptions.DryRun"/> enumera, suma tamanos y devuelve
///   <see cref="CleanStatus.Simulated"/> sin tocar el disco.
///
/// No usa servicios de Windows, DISM ni la papelera: eso es otra fase.
/// </summary>
public sealed class Cleaner
{
    private readonly PathGuard _guard;
    private readonly FileWalker _walker;
    private readonly Func<DateTime> _utcNow;

    /// <summary>
    /// Crea el limpiador. Sin argumentos usa la guarda del producto, el
    /// recorrido comun y el reloj del sistema; los tests inyectan los tres.
    /// </summary>
    public Cleaner(PathGuard? guard = null, FileWalker? walker = null, Func<DateTime>? utcNow = null)
    {
        _guard = guard ?? PathGuard.CreateDefault();
        _walker = walker ?? new FileWalker();
        _utcNow = utcNow ?? (static () => DateTime.UtcNow);
    }

    /// <summary>Guarda de rutas que consulta este limpiador.</summary>
    public PathGuard Guard => _guard;

    /// <summary>
    /// Limpia los grupos indicados, uno por uno, y devuelve el informe. No
    /// lanza por fallos de disco: cada grupo termina con su propio estado.
    /// </summary>
    public CleanReport Clean(IEnumerable<GroupDefinition> groups, CleanOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(groups);

        var effective = options ?? new CleanOptions();
        var nowUtc = effective.NowUtc == default ? _utcNow() : effective.NowUtc;

        var results = new List<CleanResult>();
        var stopwatch = Stopwatch.StartNew();
        foreach (var group in groups)
        {
            if (group is null)
            {
                continue;
            }

            results.Add(CleanGroup(group, effective, nowUtc));
        }

        stopwatch.Stop();
        return new CleanReport
        {
            Results = results,
            Duration = stopwatch.Elapsed,
            DryRun = effective.DryRun,
        };
    }

    private CleanResult CleanGroup(GroupDefinition group, CleanOptions options, DateTime nowUtc)
    {
        if (group.Risk == RiskLevel.Work)
        {
            return Protected(group, "grupo de trabajo: nunca se ejecuta");
        }

        if (group.Risk == RiskLevel.Important && !options.AllowProtected)
        {
            return Protected(group, "grupo importante: requiere permiso explicito");
        }

        if (group.IsInformational)
        {
            return Skipped(group, "grupo informativo: solo se mide");
        }

        if (group.Entries.Count == 0)
        {
            return Skipped(group, "sin entradas que borrar");
        }

        var stats = new GroupStats();
        try
        {
            foreach (var entry in group.Entries)
            {
                if (stats.Processed >= options.EffectiveTopEntries)
                {
                    break;
                }

                ProcessEntry(entry, options, nowUtc, stats);
            }
        }
        catch (Exception)
        {
            // Un fallo inesperado no debe tumbar la pasada ni fingir exito.
            return new CleanResult
            {
                GroupId = group.Id,
                Status = CleanStatus.Error,
                FreedBytes = 0,
                Message = "error inesperado durante la limpieza",
            };
        }

        return BuildResult(group, stats, options);
    }

    private void ProcessEntry(GroupEntry entry, CleanOptions options, DateTime nowUtc, GroupStats stats)
    {
        if (string.IsNullOrWhiteSpace(entry.Path))
        {
            stats.Skipped++;
            return;
        }

        // Papelera y DISM no se resuelven por ruta: no hay nada que borrar aqui.
        if (entry.Kind is GroupKind.RecycleBin or GroupKind.DeepComponent)
        {
            stats.Skipped++;
            return;
        }

        if (!IsEntryAllowed(entry))
        {
            stats.Skipped++;
            return;
        }

        WalkResult walk;
        try
        {
            walk = _walker.Collect(entry, nowUtc);
        }
        catch (Exception ex) when (FileWalker.IsRecoverable(ex))
        {
            stats.Failures++;
            return;
        }

        stats.Failures += walk.DeniedCount;

        foreach (var item in walk.Items)
        {
            if (stats.Processed >= options.EffectiveTopEntries)
            {
                break;
            }

            stats.Processed++;

            if (!_guard.IsSafeToDelete(item.Path))
            {
                stats.Skipped++;
                continue;
            }

            stats.Candidates++;
            stats.CandidateBytes += item.SizeBytes;

            if (options.DryRun)
            {
                continue;
            }

            try
            {
                if (item.IsDirectory)
                {
                    DeleteTree(item.Path, stats);
                }
                else
                {
                    DeleteFile(item.Path, stats);
                }
            }
            catch (Exception ex) when (FileWalker.IsRecoverable(ex))
            {
                stats.Failures++;
            }
        }
    }

    /// <summary>
    /// Decide si la ruta declarada por una entrada puede tocarse. Las entradas
    /// cuyo <c>Path</c> es solo un contenedor (contenido, busqueda, patron o
    /// filtro) se conforman con estar dentro de una raiz permitida y no estar
    /// vetadas; las que borran la ruta entera exigen
    /// <see cref="PathGuard.IsSafeToDelete"/>.
    /// </summary>
    private bool IsEntryAllowed(GroupEntry entry)
    {
        if (entry.Kind == GroupKind.FolderPath)
        {
            return _guard.IsSafeToDelete(entry.Path);
        }

        if (entry.Kind == GroupKind.File && string.IsNullOrWhiteSpace(entry.Filter))
        {
            return _guard.IsSafeToDelete(entry.Path);
        }

        return IsContainerAllowed(entry.Path);
    }

    private bool IsContainerAllowed(string path)
    {
        return _guard.IsUnderAllowedRoot(path) && !_guard.IsBlocked(path);
    }

    /// <summary>
    /// Borra un unico archivo, sumando sus bytes solo si el borrado funciona.
    /// </summary>
    private static void DeleteFile(string path, GroupStats stats)
    {
        long length;
        try
        {
            length = new FileInfo(path).Length;
        }
        catch (Exception ex) when (FileWalker.IsRecoverable(ex))
        {
            length = 0;
        }

        try
        {
            File.Delete(path);
            stats.Deleted++;
            stats.FreedBytes += length;
        }
        catch (Exception ex) when (FileWalker.IsRecoverable(ex))
        {
            stats.Failures++;
        }
    }

    /// <summary>
    /// Borra un subarbol de abajo arriba sin seguir ni borrar puntos de
    /// reanalisis. Si queda contenido omitido, la carpeta no se puede quitar y
    /// se cuenta como fallo; el resto del arbol ya se libero.
    /// </summary>
    private void DeleteTree(string path, GroupStats stats)
    {
        if (FileWalker.IsReparsePoint(path))
        {
            stats.Skipped++;
            return;
        }

        if (!FileWalker.TryEnumerate(path, out var children))
        {
            stats.Failures++;
            return;
        }

        foreach (var child in children)
        {
            if (FileWalker.IsReparse(child))
            {
                stats.Skipped++;
                continue;
            }

            if (!_guard.IsSafeToDelete(child.FullName))
            {
                stats.Skipped++;
                continue;
            }

            if (child is DirectoryInfo childDirectory)
            {
                DeleteTree(childDirectory.FullName, stats);
            }
            else
            {
                DeleteFile(child.FullName, stats);
            }
        }

        try
        {
            Directory.Delete(path);
            stats.Deleted++;
        }
        catch (DirectoryNotFoundException)
        {
            // Ya no estaba: el efecto buscado se cumplio sin contar doble.
        }
        catch (Exception ex) when (FileWalker.IsRecoverable(ex))
        {
            stats.Failures++;
        }
    }

    private static CleanResult BuildResult(GroupDefinition group, GroupStats stats, CleanOptions options)
    {
        if (options.DryRun)
        {
            var hasCandidates = stats.Candidates > 0;
            return new CleanResult
            {
                GroupId = group.Id,
                Status = hasCandidates ? CleanStatus.Simulated : CleanStatus.Skipped,
                FreedBytes = hasCandidates ? stats.CandidateBytes : 0,
                DeletedCount = hasCandidates ? stats.Candidates : 0,
                FailedCount = stats.Failures,
                SkippedCount = stats.Skipped,
                Message = hasCandidates
                    ? $"{stats.Candidates} elemento(s) se borrarian"
                    : "sin coincidencias que borrar",
            };
        }

        if (stats.Deleted > 0)
        {
            return new CleanResult
            {
                GroupId = group.Id,
                Status = CleanStatus.Ok,
                FreedBytes = stats.FreedBytes,
                DeletedCount = stats.Deleted,
                FailedCount = stats.Failures,
                SkippedCount = stats.Skipped,
                Message = stats.Failures > 0
                    ? $"{stats.Failures} elemento(s) no se pudieron borrar"
                    : null,
            };
        }

        if (stats.Failures > 0)
        {
            return new CleanResult
            {
                GroupId = group.Id,
                Status = CleanStatus.InUse,
                FailedCount = stats.Failures,
                SkippedCount = stats.Skipped,
                Message = "en uso o acceso denegado: no se pudo borrar nada",
            };
        }

        if (stats.Skipped > 0)
        {
            return new CleanResult
            {
                GroupId = group.Id,
                Status = CleanStatus.Protected,
                SkippedCount = stats.Skipped,
                Message = "omitido por la guarda de rutas",
            };
        }

        return new CleanResult
        {
            GroupId = group.Id,
            Status = CleanStatus.Skipped,
            Message = "sin coincidencias",
        };
    }

    private static CleanResult Protected(GroupDefinition group, string message)
    {
        return new CleanResult
        {
            GroupId = group.Id,
            Status = CleanStatus.Protected,
            Message = message,
        };
    }

    private static CleanResult Skipped(GroupDefinition group, string message)
    {
        return new CleanResult
        {
            GroupId = group.Id,
            Status = CleanStatus.Skipped,
            Message = message,
        };
    }

    private sealed class GroupStats
    {
        public int Processed;
        public int Candidates;
        public long CandidateBytes;
        public int Deleted;
        public long FreedBytes;
        public int Failures;
        public int Skipped;
    }
}
