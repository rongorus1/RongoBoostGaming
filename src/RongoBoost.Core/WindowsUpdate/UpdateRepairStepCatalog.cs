using RongoBoost.Core.Health;

namespace RongoBoost.Core.WindowsUpdate;

/// <summary>Ids estables de los pasos de reparación.</summary>
public static class UpdateRepairStepIds
{
    /// <summary>Comprobar espacio libre (solo lectura).</summary>
    public const string CheckDiskSpace = "wu-check-space";

    /// <summary>Renombrar SoftwareDistribution y catroot2 con respaldo .old-fecha.</summary>
    public const string ResetUpdateCache = "wu-reset-cache";

    /// <summary>Restaurar el respaldo .old-fecha más reciente.</summary>
    public const string RestoreCacheBackup = "wu-restore-cache";

    /// <summary>DISM /CheckHealth (reutiliza el catálogo de Salud).</summary>
    public const string DismCheckHealth = HealthCommandCatalog.DismCheckHealth;

    /// <summary>DISM /ScanHealth.</summary>
    public const string DismScanHealth = HealthCommandCatalog.DismScanHealth;

    /// <summary>DISM /RestoreHealth.</summary>
    public const string DismRestoreHealth = HealthCommandCatalog.DismRestoreHealth;

    /// <summary>SFC /SCANNOW.</summary>
    public const string SfcScanNow = HealthCommandCatalog.SfcScanNow;

    /// <summary>DISM /StartComponentCleanup.</summary>
    public const string DismStartCleanup = HealthCommandCatalog.DismStartCleanup;

    /// <summary>Guía de RevertPendingActions desde WinRE (nivel 3, informativa).</summary>
    public const string GuideWinReRevertPending = "wu-guide-winre-revert";

    /// <summary>Guía de actualización in-place con ISO oficial (nivel 4, informativa).</summary>
    public const string GuideInPlaceUpgrade = "wu-guide-inplace-upgrade";
}

/// <summary>
/// Catálogo cerrado de pasos de reparación. Es la única fuente de comandos:
/// el CLI eleva solo ids de la lista blanca ejecutable, nunca rutas ni
/// argumentos libres. Las guías (nivel 3 WinRE y nivel 4 ISO) son
/// informativas y no se pueden lanzar.
/// </summary>
public static class UpdateRepairStepCatalog
{
    /// <summary>Servicios que se detienen y arrancan alrededor del renombrado.</summary>
    public static readonly string[] UpdateServices = { "wuauserv", "bits", "cryptsvc" };

    private static readonly string[] ExecutableIdList =
    {
        UpdateRepairStepIds.CheckDiskSpace,
        UpdateRepairStepIds.ResetUpdateCache,
        UpdateRepairStepIds.RestoreCacheBackup,
        UpdateRepairStepIds.DismCheckHealth,
        UpdateRepairStepIds.DismScanHealth,
        UpdateRepairStepIds.DismRestoreHealth,
        UpdateRepairStepIds.SfcScanNow,
        UpdateRepairStepIds.DismStartCleanup,
    };

    /// <summary>Ids que el CLI y el ejecutor aceptan.</summary>
    public static IReadOnlyList<string> ExecutableIds => ExecutableIdList;

    /// <summary>True si el id está en la lista blanca ejecutable.</summary>
    public static bool IsExecutable(string? id)
    {
        return TryGetExecutable(id, out _, null);
    }

    /// <summary>
    /// Resuelve un id ejecutable (sin distinguir mayúsculas) y devuelve el
    /// paso con sus comandos exactos para las rutas indicadas.
    /// </summary>
    public static bool TryGetExecutable(
        string? id,
        out UpdateRepairStep step,
        WindowsUpdateLocations? locations = null)
    {
        step = null!;
        if (string.IsNullOrWhiteSpace(id))
        {
            return false;
        }

        foreach (var candidate in ExecutableIdList)
        {
            if (candidate.Equals(id, StringComparison.OrdinalIgnoreCase))
            {
                step = Create(candidate, locations);
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Crea cualquier paso del catálogo, incluidos los informativos. Un id
    /// desconocido lanza <see cref="ArgumentException"/>.
    /// </summary>
    public static UpdateRepairStep Create(string id, WindowsUpdateLocations? locations = null)
    {
        return CreateStep(id, locations ?? WindowsUpdateLocations.Default);
    }

    private static UpdateRepairStep CreateStep(string id, WindowsUpdateLocations locations)
    {
        if (id.Equals(UpdateRepairStepIds.CheckDiskSpace, StringComparison.OrdinalIgnoreCase))
        {
            return CreateCheckSpace(locations);
        }

        if (id.Equals(UpdateRepairStepIds.ResetUpdateCache, StringComparison.OrdinalIgnoreCase))
        {
            return CreateResetCache(locations);
        }

        if (id.Equals(UpdateRepairStepIds.RestoreCacheBackup, StringComparison.OrdinalIgnoreCase))
        {
            return CreateRestoreCache(locations);
        }

        if (HealthCommandCatalog.TryGet(id, out var health) &&
            (id.Equals(UpdateRepairStepIds.DismCheckHealth, StringComparison.OrdinalIgnoreCase) ||
             id.Equals(UpdateRepairStepIds.DismScanHealth, StringComparison.OrdinalIgnoreCase) ||
             id.Equals(UpdateRepairStepIds.DismRestoreHealth, StringComparison.OrdinalIgnoreCase) ||
             id.Equals(UpdateRepairStepIds.SfcScanNow, StringComparison.OrdinalIgnoreCase) ||
             id.Equals(UpdateRepairStepIds.DismStartCleanup, StringComparison.OrdinalIgnoreCase)))
        {
            return CreateHealth(health);
        }

        if (id.Equals(UpdateRepairStepIds.GuideWinReRevertPending, StringComparison.OrdinalIgnoreCase))
        {
            return CreateWinReGuide(locations);
        }

        if (id.Equals(UpdateRepairStepIds.GuideInPlaceUpgrade, StringComparison.OrdinalIgnoreCase))
        {
            return CreateInPlaceGuide();
        }

        throw new ArgumentException($"Paso de reparación desconocido: {id}", nameof(id));
    }

    private static UpdateRepairStep CreateCheckSpace(WindowsUpdateLocations locations)
    {
        var drive = Path.GetPathRoot(locations.WindowsDirectory) ?? @"C:\";
        return new UpdateRepairStep
        {
            Id = UpdateRepairStepIds.CheckDiskSpace,
            Level = UpdateRepairLevel.Safe,
            Title = "Comprobar espacio libre",
            Description =
                "Lee el espacio libre del disco del sistema. No modifica nada; " +
                "si hay menos de 10 GB conviene liberar espacio antes de seguir.",
            Precondition = "Sesión normal, sin administrador.",
            Touches = $"Solo lectura del disco del sistema ({drive}).",
            Verification = "Espacio libre igual o mayor que 10 GB.",
            Risk = UpdateRepairRisk.Safe,
            RequiresAdmin = false,
            Estimated = TimeSpan.FromSeconds(5),
            Kind = UpdateRepairStepKind.CheckDiskSpace,
            Commands = new[]
            {
                new UpdateRepairCommand
                {
                    Executable = null,
                    Arguments = string.Empty,
                    Display = $"Comprobar espacio libre en {drive} (lectura; mínimo recomendado 10 GB)",
                    ExecutedByApp = true,
                },
            },
        };
    }

    private static UpdateRepairStep CreateResetCache(WindowsUpdateLocations locations)
    {
        var commands = new List<UpdateRepairCommand>();
        commands.AddRange(UpdateServices.Select(name => ScCommand("stop", name)));
        commands.Add(new UpdateRepairCommand
        {
            Executable = null,
            Display = $"Renombrar {locations.SoftwareDistributionPath} -> " +
                $"{locations.SoftwareDistributionPath}.old-<fecha>",
            ExecutedByApp = true,
        });
        commands.Add(new UpdateRepairCommand
        {
            Executable = null,
            Display = $"Renombrar {locations.Catroot2Path} -> " +
                $"{locations.Catroot2Path}.old-<fecha>",
            ExecutedByApp = true,
        });
        commands.AddRange(UpdateServices.Select(name => ScCommand("start", name)));

        return new UpdateRepairStep
        {
            Id = UpdateRepairStepIds.ResetUpdateCache,
            Level = UpdateRepairLevel.Safe,
            Title = "Reiniciar la caché de Windows Update con respaldo",
            Description =
                "Detiene wuauserv, bits y cryptsvc, renombra SoftwareDistribution y " +
                "catroot2 añadiendo .old-<fecha> (no borra nada) y vuelve a arrancar " +
                "los servicios. Tarda menos de un minuto.",
            Precondition =
                "Administrador (UAC). No hay pasos previos obligatorios; si un " +
                "servicio no se puede detener, el renombrado puede fallar y se informa.",
            Touches =
                $"Renombra {locations.SoftwareDistributionPath} y {locations.Catroot2Path} " +
                "a .old-<fecha>; reinicia los servicios wuauserv, bits y cryptsvc. " +
                "No borra archivos ni toca el registro.",
            Verification =
                "Existe el respaldo .old-<fecha>, los servicios quedan en ejecución y un " +
                "nuevo análisis muestra si el fallo desaparece (evento 19 de la KB).",
            Risk = UpdateRepairRisk.Safe,
            RequiresAdmin = true,
            Estimated = TimeSpan.FromMinutes(2),
            Kind = UpdateRepairStepKind.ResetUpdateCache,
            Commands = commands,
        };
    }

    private static UpdateRepairStep CreateRestoreCache(WindowsUpdateLocations locations)
    {
        var commands = new List<UpdateRepairCommand>();
        commands.AddRange(UpdateServices.Select(name => ScCommand("stop", name)));
        commands.Add(new UpdateRepairCommand
        {
            Executable = null,
            Display =
                $"Restaurar el respaldo .old-<fecha> más reciente de " +
                $"{locations.SoftwareDistributionPath} (la carpeta actual se guarda como .replaced-<fecha>)",
            ExecutedByApp = true,
        });
        commands.Add(new UpdateRepairCommand
        {
            Executable = null,
            Display =
                $"Restaurar el respaldo .old-<fecha> más reciente de " +
                $"{locations.Catroot2Path} (la carpeta actual se guarda como .replaced-<fecha>)",
            ExecutedByApp = true,
        });
        commands.AddRange(UpdateServices.Select(name => ScCommand("start", name)));

        return new UpdateRepairStep
        {
            Id = UpdateRepairStepIds.RestoreCacheBackup,
            Level = UpdateRepairLevel.Safe,
            Title = "Restaurar el respaldo de la caché de Windows Update",
            Description =
                "Deshace el renombrado del nivel 1: devuelve la carpeta .old-<fecha> más " +
                "reciente a su sitio. Si mientras tanto Windows creó una carpeta nueva, " +
                "se conserva como .replaced-<fecha>; nunca se borra.",
            Precondition = "Administrador (UAC) y un respaldo .old-<fecha> existente.",
            Touches =
                "Mueve de vuelta los respaldos .old-<fecha> de SoftwareDistribution y " +
                "catroot2; reinicia wuauserv, bits y cryptsvc.",
            Verification =
                "La carpeta original vuelve a existir con su contenido y el respaldo " +
                "deja de estar en su nombre .old-<fecha>.",
            Risk = UpdateRepairRisk.Safe,
            RequiresAdmin = true,
            Estimated = TimeSpan.FromMinutes(2),
            Kind = UpdateRepairStepKind.RestoreCacheBackup,
            Commands = commands,
        };
    }

    private static UpdateRepairStep CreateHealth(HealthCommand health)
    {
        var isSfc = health.Id.Equals(HealthCommandCatalog.SfcScanNow, StringComparison.Ordinal);
        var executable = isSfc ? "sfc.exe" : "dism.exe";
        var arguments = Environment.ExpandEnvironmentVariables(health.Arguments);

        var isCleanup = health.Id.Equals(HealthCommandCatalog.DismStartCleanup, StringComparison.Ordinal);
        var isRestore = health.Id.Equals(HealthCommandCatalog.DismRestoreHealth, StringComparison.Ordinal);

        var level = isCleanup ? UpdateRepairLevel.Advanced : UpdateRepairLevel.Repair;
        var risk = isCleanup ? UpdateRepairRisk.Important : UpdateRepairRisk.Medium;

        var precondition = level == UpdateRepairLevel.Repair
            ? "Haber reevaluado tras el nivel 1 y seguir existiendo el patrón."
            : "Niveles 1 y 2 completados sin resolver el patrón.";

        var touches = isSfc
            ? "Archivos protegidos del sistema: repara desde la copia en caché de WinSxS."
            : isCleanup
                ? "Almacén de componentes: elimina versiones sustituidas sin /ResetBase."
                : isRestore
                    ? "Almacén de componentes: repara usando Windows Update como origen si está configurado."
                    : "Almacén de componentes (solo comprobación, sin cambios).";

        return new UpdateRepairStep
        {
            Id = health.Id,
            Level = level,
            Title = health.Title,
            Description = health.Description,
            Precondition = precondition,
            Touches = touches,
            Verification =
                "Nuevo análisis: evento 19 de la KB afectada, build (UBR) actualizado y " +
                "sin paquete RollupFix en estado anómalo. El detalle está en " + health.LogHint + ".",
            Risk = risk,
            RequiresAdmin = health.RequiresAdmin,
            Estimated = health.Estimated,
            Kind = UpdateRepairStepKind.HealthCommand,
            HealthCommandId = health.Id,
            Commands = new[]
            {
                new UpdateRepairCommand
                {
                    Executable = executable,
                    Arguments = arguments,
                    Display = $"{executable} {arguments}",
                    ExecutedByApp = true,
                },
            },
        };
    }

    private static UpdateRepairStep CreateWinReGuide(WindowsUpdateLocations locations)
    {
        var systemDrive = Path.GetPathRoot(locations.WindowsDirectory) ?? @"C:\";
        var imageArgument = $"/Image:{systemDrive} /Cleanup-Image /RevertPendingActions";
        return new UpdateRepairStep
        {
            Id = UpdateRepairStepIds.GuideWinReRevertPending,
            Level = UpdateRepairLevel.Advanced,
            Title = "Guía: revertir acciones pendientes desde WinRE",
            Description =
                "Solo guía: la app no ejecuta estos comandos. Se usa si el paso anterior " +
                "no basta y hay una actualización a medio aplicar. Requiere reiniciar en " +
                "el Entorno de recuperación.",
            Precondition = "Nivel 2 completado y patrón aún presente, o estado a medio aplicar.",
            Touches = "Solo informativo: lo ejecuta el usuario manualmente desde WinRE.",
            Verification = "Tras reiniciar, nuevo análisis con evento 19 o sin patrón de fallo.",
            Risk = UpdateRepairRisk.Important,
            RequiresAdmin = false,
            InformationalOnly = true,
            Estimated = TimeSpan.FromMinutes(15),
            Kind = UpdateRepairStepKind.Guide,
            Commands = new[]
            {
                new UpdateRepairCommand
                {
                    Display =
                        "Reiniciar en WinRE > Solución de problemas > Opciones avanzadas > " +
                        "Símbolo de comandos.",
                    ExecutedByApp = false,
                },
                new UpdateRepairCommand
                {
                    Executable = "dism.exe",
                    Arguments = imageArgument,
                    Display = $"dism.exe {imageArgument}",
                    ExecutedByApp = false,
                },
                new UpdateRepairCommand
                {
                    Display = "Cerrar el símbolo de comandos y reiniciar en Windows normal.",
                    ExecutedByApp = false,
                },
            },
        };
    }

    private static UpdateRepairStep CreateInPlaceGuide()
    {
        return new UpdateRepairStep
        {
            Id = UpdateRepairStepIds.GuideInPlaceUpgrade,
            Level = UpdateRepairLevel.LastResort,
            Title = "Guía de último recurso: actualización in-place con la ISO oficial",
            Description =
                "Solo guía: la app no descarga ni instala la ISO. Si nada anterior " +
                "resuelve el fallo, actualiza desde la ISO oficial de Microsoft " +
                "conservando archivos y aplicaciones.",
            Precondition = "Pasos 1 a 3 aplicados sin resolver el patrón.",
            Touches =
                "Solo informativo: el usuario descarga la ISO oficial y ejecuta setup.exe. " +
                "La app no descarga, no instala ni toca políticas de Windows Update.",
            Verification = "Windows actualizado y nuevo análisis sin fallos ni patrón crónico.",
            Risk = UpdateRepairRisk.Informational,
            RequiresAdmin = false,
            InformationalOnly = true,
            Estimated = TimeSpan.FromMinutes(60),
            Kind = UpdateRepairStepKind.Guide,
            Commands = new[]
            {
                new UpdateRepairCommand
                {
                    Display =
                        "Descargar la ISO oficial de Windows desde Microsoft (la app no la descarga).",
                    ExecutedByApp = false,
                },
                new UpdateRepairCommand
                {
                    Display =
                        "Ejecutar setup.exe desde la ISO y elegir «Conservar archivos y aplicaciones».",
                    ExecutedByApp = false,
                },
            },
        };
    }

    private static UpdateRepairCommand ScCommand(string action, string service)
    {
        return new UpdateRepairCommand
        {
            Executable = "sc.exe",
            Arguments = $"{action} \"{service}\"",
            Display = $"sc.exe {action} \"{service}\"",
            ExecutedByApp = true,
        };
    }
}
