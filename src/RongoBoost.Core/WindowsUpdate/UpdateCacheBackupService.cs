using System.Globalization;
using RongoBoost.Core.Models;
using RongoBoost.Core.Services;

namespace RongoBoost.Core.WindowsUpdate;

/// <summary>
/// Operaciones mínimas de sistema de archivos que necesita el renombrado con
/// respaldo. Es la costura que permite probar el respaldo y la restauración
/// en árboles temporales o con dobles, sin tocar el sistema real.
/// </summary>
public interface IUpdateFileSystem
{
    /// <summary>True si la carpeta existe.</summary>
    bool DirectoryExists(string path);

    /// <summary>Mueve (renombra) una carpeta. Lanza si no se puede.</summary>
    void MoveDirectory(string source, string destination);

    /// <summary>Rutas completas de las subcarpetas directas, o vacío si no existen.</summary>
    IReadOnlyList<string> GetDirectoryPaths(string path);

    /// <summary>True si la ruta existe y es punto de reanálisis.</summary>
    bool IsReparsePoint(string path);
}

/// <summary>Implementación real sobre System.IO.</summary>
public sealed class PhysicalUpdateFileSystem : IUpdateFileSystem
{
    /// <inheritdoc />
    public bool DirectoryExists(string path)
    {
        try
        {
            return Directory.Exists(path);
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <inheritdoc />
    public void MoveDirectory(string source, string destination)
    {
        Directory.Move(source, destination);
    }

    /// <inheritdoc />
    public IReadOnlyList<string> GetDirectoryPaths(string path)
    {
        try
        {
            return Directory.Exists(path)
                ? Directory.GetDirectories(path)
                : Array.Empty<string>();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Array.Empty<string>();
        }
    }

    /// <inheritdoc />
    public bool IsReparsePoint(string path)
    {
        return WindowsUpdatePaths.IsReparsePoint(path);
    }
}

/// <summary>Respaldo .old-fecha localizado junto a la carpeta original.</summary>
public sealed record UpdateCacheBackup
{
    /// <summary>Nombre original de la carpeta: SoftwareDistribution o catroot2.</summary>
    public required string SourceName { get; init; }

    /// <summary>Ruta original.</summary>
    public required string OriginalPath { get; init; }

    /// <summary>Ruta del respaldo .old-fecha.</summary>
    public required string BackupPath { get; init; }

    /// <summary>Marca de tiempo del respaldo (yyyyMMdd-HHmmss, opcional -N).</summary>
    public string Stamp { get; init; } = string.Empty;
}

/// <summary>
/// Renombra y restaura la caché de Windows Update con respaldo fechado.
/// Nunca borra de golpe: cada carpeta se mueve a <c>.old-yyyyMMdd-HHmmss</c>
/// y, al restaurar, la carpeta actual se conserva como <c>.replaced-...</c>.
/// Solo actúa sobre las rutas derivadas de <see cref="WindowsUpdateLocations"/>.
/// </summary>
public sealed class UpdateCacheManager
{
    /// <summary>Prefijo del respaldo.</summary>
    public const string BackupMarker = ".old-";

    /// <summary>Prefijo de la carpeta actual apartada durante una restauración.</summary>
    public const string ReplacedMarker = ".replaced-";

    private readonly IUpdateFileSystem _fileSystem;
    private readonly IServiceControl _services;
    private readonly WindowsUpdateLocations _locations;

    /// <summary>Crea el gestor con las dependencias indicadas.</summary>
    public UpdateCacheManager(
        IUpdateFileSystem? fileSystem = null,
        IServiceControl? serviceControl = null,
        WindowsUpdateLocations? locations = null)
    {
        _fileSystem = fileSystem ?? new PhysicalUpdateFileSystem();
        _services = serviceControl ?? new ServiceControl();
        _locations = locations ?? WindowsUpdateLocations.Default;
    }

    /// <summary>Rutas sobre las que trabaja.</summary>
    public WindowsUpdateLocations Locations => _locations;

    /// <summary>Formatea la marca de fecha del respaldo: yyyyMMdd-HHmmss.</summary>
    public static string FormatStamp(DateTimeOffset now)
    {
        return now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
    }

    /// <summary>Todos los respaldos .old-* encontrados, ordenados por marca descendente.</summary>
    public IReadOnlyList<UpdateCacheBackup> FindBackups()
    {
        var backups = new List<UpdateCacheBackup>();
        CollectBackups(backups, "SoftwareDistribution", _locations.SoftwareDistributionPath, _locations.WindowsDirectory);
        CollectBackups(backups, "catroot2", _locations.Catroot2Path, _locations.System32Directory);
        return backups
            .OrderByDescending(backup => backup.Stamp, StringComparer.Ordinal)
            .ThenBy(backup => backup.SourceName, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    /// <summary>
    /// Detiene wuauserv, bits y cryptsvc, renombra SoftwareDistribution y
    /// catroot2 a .old-&lt;fecha&gt; y arranca los servicios siempre (aunque
    /// falle un renombrado).
    /// </summary>
    public UpdateCacheOperationResult ResetCache(
        DateTimeOffset now,
        IProgress<string>? progress = null,
        CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var stamp = FormatStamp(now);
        var renames = new List<UpdateCacheRename>();
        var actions = new List<UpdateCacheServiceAction>();
        var messages = new List<string>();
        var succeeded = true;

        StopServices(actions, messages, progress, ref succeeded);

        try
        {
            RenameToBackup(_locations.SoftwareDistributionPath, stamp, renames, messages, progress, ref succeeded);
            ct.ThrowIfCancellationRequested();
            RenameToBackup(_locations.Catroot2Path, stamp, renames, messages, progress, ref succeeded);
        }
        finally
        {
            StartServices(actions, messages, progress, ref succeeded);
        }

        succeeded = succeeded &&
            actions.All(action => action.Succeeded) &&
            renames.All(rename => rename.Succeeded);

        return new UpdateCacheOperationResult
        {
            Succeeded = succeeded,
            ServiceActions = actions,
            Renames = renames,
            Messages = messages,
        };
    }

    /// <summary>
    /// Restaura el respaldo .old-* más reciente de cada carpeta. Si la carpeta
    /// original existe (Windows la regeneró), se aparta como .replaced-&lt;fecha&gt;
    /// en lugar de borrarla.
    /// </summary>
    public UpdateCacheOperationResult RestoreLatestBackup(
        DateTimeOffset now,
        IProgress<string>? progress = null,
        CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var backups = FindBackups();
        var selected = backups
            .GroupBy(backup => backup.SourceName, StringComparer.OrdinalIgnoreCase)
            .Select(group => group
                .OrderByDescending(backup => backup.Stamp, StringComparer.Ordinal)
                .ThenByDescending(backup => backup.BackupPath, StringComparer.OrdinalIgnoreCase)
                .First())
            .OrderBy(backup => backup.SourceName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (selected.Count == 0)
        {
            return new UpdateCacheOperationResult
            {
                Succeeded = false,
                NothingToRestore = true,
                Messages = new[] { "No hay respaldos .old-<fecha> que restaurar." },
            };
        }

        var stamp = FormatStamp(now);
        var renames = new List<UpdateCacheRename>();
        var actions = new List<UpdateCacheServiceAction>();
        var messages = new List<string>();
        var succeeded = true;

        StopServices(actions, messages, progress, ref succeeded);

        try
        {
            foreach (var backup in selected)
            {
                ct.ThrowIfCancellationRequested();

                if (_fileSystem.DirectoryExists(backup.OriginalPath))
                {
                    if (_fileSystem.IsReparsePoint(backup.OriginalPath))
                    {
                        succeeded = false;
                        renames.Add(new UpdateCacheRename
                        {
                            OriginalPath = backup.OriginalPath,
                            BackupPath = backup.BackupPath,
                            Succeeded = false,
                            Error = "La carpeta original es un punto de reanálisis.",
                        });
                        messages.Add(
                            $"No se restaura {backup.SourceName}: la carpeta actual es un punto de reanálisis.");
                        continue;
                    }

                    var replaced = UniquePath(backup.OriginalPath + ReplacedMarker + stamp);
                    try
                    {
                        _fileSystem.MoveDirectory(backup.OriginalPath, replaced);
                        renames.Add(new UpdateCacheRename
                        {
                            OriginalPath = backup.OriginalPath,
                            BackupPath = replaced,
                            Succeeded = true,
                        });
                        messages.Add($"Carpeta actual guardada como {replaced}");
                        progress?.Report($"Carpeta actual guardada como {replaced}");
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        succeeded = false;
                        renames.Add(new UpdateCacheRename
                        {
                            OriginalPath = backup.OriginalPath,
                            BackupPath = replaced,
                            Succeeded = false,
                            Error = ex.Message,
                        });
                        messages.Add(
                            $"No se pudo apartar {backup.OriginalPath}: {ex.Message}");
                        continue;
                    }
                }

                try
                {
                    _fileSystem.MoveDirectory(backup.BackupPath, backup.OriginalPath);
                    renames.Add(new UpdateCacheRename
                    {
                        OriginalPath = backup.BackupPath,
                        BackupPath = backup.OriginalPath,
                        Succeeded = true,
                    });
                    messages.Add($"Restaurado {backup.BackupPath} -> {backup.OriginalPath}");
                    progress?.Report($"Restaurado {backup.BackupPath}");
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    succeeded = false;
                    renames.Add(new UpdateCacheRename
                    {
                        OriginalPath = backup.BackupPath,
                        BackupPath = backup.OriginalPath,
                        Succeeded = false,
                        Error = ex.Message,
                    });
                    messages.Add(
                        $"No se pudo restaurar {backup.BackupPath}: {ex.Message}");
                }
            }
        }
        finally
        {
            StartServices(actions, messages, progress, ref succeeded);
        }

        succeeded = succeeded &&
            actions.All(action => action.Succeeded) &&
            renames.All(rename => rename.Succeeded);

        return new UpdateCacheOperationResult
        {
            Succeeded = succeeded,
            NothingToRestore = false,
            ServiceActions = actions,
            Renames = renames,
            Messages = messages,
        };
    }

    private void CollectBackups(
        List<UpdateCacheBackup> target,
        string sourceName,
        string originalPath,
        string parentDirectory)
    {
        var prefix = sourceName + BackupMarker;
        foreach (var path in _fileSystem.GetDirectoryPaths(parentDirectory))
        {
            var name = Path.GetFileName(path);
            if (!name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var stamp = name[prefix.Length..];
            if (stamp.Length == 0)
            {
                continue;
            }

            target.Add(new UpdateCacheBackup
            {
                SourceName = sourceName,
                OriginalPath = originalPath,
                BackupPath = path,
                Stamp = stamp,
            });
        }
    }

    private void RenameToBackup(
        string target,
        string stamp,
        List<UpdateCacheRename> renames,
        List<string> messages,
        IProgress<string>? progress,
        ref bool succeeded)
    {
        if (!_fileSystem.DirectoryExists(target))
        {
            messages.Add($"No existe {target}; no hay nada que renombrar.");
            return;
        }

        if (_fileSystem.IsReparsePoint(target))
        {
            succeeded = false;
            var error = "La carpeta es un punto de reanálisis; no se renombra.";
            renames.Add(new UpdateCacheRename
            {
                OriginalPath = target,
                BackupPath = target,
                Succeeded = false,
                Error = error,
            });
            messages.Add($"No se renombra {target}: {error}");
            return;
        }

        var backupPath = UniquePath(target + BackupMarker + stamp);
        try
        {
            _fileSystem.MoveDirectory(target, backupPath);
            renames.Add(new UpdateCacheRename
            {
                OriginalPath = target,
                BackupPath = backupPath,
                Succeeded = true,
            });
            messages.Add($"Renombrado {target} -> {backupPath}");
            progress?.Report($"Renombrado {target} -> {backupPath}");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            succeeded = false;
            renames.Add(new UpdateCacheRename
            {
                OriginalPath = target,
                BackupPath = backupPath,
                Succeeded = false,
                Error = ex.Message,
            });
            messages.Add($"No se pudo renombrar {target}: {ex.Message}");
        }
    }

    private string UniquePath(string candidate)
    {
        var path = candidate;
        var suffix = 2;
        while (_fileSystem.DirectoryExists(path))
        {
            path = candidate + "-" + suffix.ToString(CultureInfo.InvariantCulture);
            suffix++;
        }

        return path;
    }

    private void StopServices(
        List<UpdateCacheServiceAction> actions,
        List<string> messages,
        IProgress<string>? progress,
        ref bool succeeded)
    {
        progress?.Report(
            "Deteniendo servicios de Windows Update: " +
            string.Join(", ", UpdateRepairStepCatalog.UpdateServices));

        try
        {
            var results = _services.Stop(UpdateRepairStepCatalog.UpdateServices);
            AddActions("stop", results, actions, messages, ref succeeded);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            succeeded = false;
            messages.Add($"No se pudieron detener los servicios: {ex.Message}");
        }
    }

    private void StartServices(
        List<UpdateCacheServiceAction> actions,
        List<string> messages,
        IProgress<string>? progress,
        ref bool succeeded)
    {
        progress?.Report(
            "Arrancando servicios de Windows Update: " +
            string.Join(", ", UpdateRepairStepCatalog.UpdateServices));

        try
        {
            var results = _services.Start(UpdateRepairStepCatalog.UpdateServices);
            AddActions("start", results, actions, messages, ref succeeded);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            succeeded = false;
            messages.Add($"No se pudieron arrancar los servicios: {ex.Message}");
        }
    }

    private static void AddActions(
        string action,
        IReadOnlyList<ServiceControlResult> results,
        List<UpdateCacheServiceAction> actions,
        List<string> messages,
        ref bool succeeded)
    {
        if (results is null)
        {
            return;
        }

        foreach (var result in results)
        {
            var ok = result.Status == ServiceOperationStatus.Ok ||
                (action == "stop" && result.Status == ServiceOperationStatus.NotRunning);
            actions.Add(new UpdateCacheServiceAction
            {
                ServiceName = result.ServiceName,
                Action = action,
                Succeeded = ok,
                Message = result.Message,
            });

            if (!ok)
            {
                succeeded = false;
                messages.Add(
                    $"No se pudo {action} {result.ServiceName}: " +
                    (result.Message ?? result.Status.ToString()));
            }
        }
    }
}
