namespace RongoBoost.Core.WindowsUpdate;

/// <summary>
/// Construye la escalera de reparación a partir del diagnóstico. Los pasos
/// salen siempre de <see cref="UpdateRepairStepCatalog"/> (nunca de texto
/// libre) y el alcance se acota según el patrón y la causa:
/// - Sin datos o sin fallos: sin pasos.
/// - Fallo puntual: solo nivel 1 (seguro).
/// - Crónico: escalera según causa (1→2→3 + guía 4, 2→3 + guía 4, o solo 1).
/// </summary>
public static class UpdateRepairPlanner
{
    /// <summary>Crea el plan acotado para el diagnóstico indicado.</summary>
    /// <param name="diagnosis">Diagnóstico previo de solo lectura.</param>
    /// <param name="cacheBackupAvailable">
    /// True si existe un respaldo .old-fecha: añade el paso de restauración al nivel 1.
    /// </param>
    /// <param name="locations">Rutas de Windows; por defecto las del sistema.</param>
    public static UpdateRepairPlan CreatePlan(
        WindowsUpdateDiagnosisReport? diagnosis,
        bool cacheBackupAvailable = false,
        WindowsUpdateLocations? locations = null)
    {
        if (diagnosis is null || diagnosis.Pattern == UpdateFailurePattern.NoData)
        {
            return new UpdateRepairPlan
            {
                Pattern = UpdateFailurePattern.NoData,
                Cause = UpdateFailureCause.Unknown,
                CauseDescription = "Sin datos del historial.",
                Summary = "Sin datos: no hay historial suficiente para proponer un plan de reparación.",
                Prerequisites = diagnosis?.Prerequisites.Items ?? Array.Empty<UpdatePrerequisiteItem>(),
            };
        }

        if (diagnosis.Pattern == UpdateFailurePattern.NoFailures)
        {
            return new UpdateRepairPlan
            {
                Pattern = UpdateFailurePattern.NoFailures,
                Cause = UpdateFailureCause.Unknown,
                CauseDescription = diagnosis.CauseDescription,
                Summary = "Sin fallos de Windows Update: no hay nada que reparar.",
                Prerequisites = diagnosis.Prerequisites.Items,
            };
        }

        var windows = locations ?? WindowsUpdateLocations.Default;
        var notes = new List<string>();
        var levels = new List<UpdateRepairLevel>();
        var includeGuide = false;

        if (diagnosis.Pattern == UpdateFailurePattern.Isolated)
        {
            levels.Add(UpdateRepairLevel.Safe);
            notes.Add(
                "Fallo puntual: empieza por el nivel seguro. Si se repite, repite el " +
                "análisis para ampliar el plan.");
        }
        else
        {
            switch (diagnosis.Cause)
            {
                case UpdateFailureCause.ComponentStoreMissingOrOrphan:
                case UpdateFailureCause.ComponentStoreInconsistent:
                case UpdateFailureCause.Corruption:
                case UpdateFailureCause.SystemPartitionOrWinRe:
                case UpdateFailureCause.PartiallyApplied:
                    levels.AddRange(new[]
                    {
                        UpdateRepairLevel.Safe,
                        UpdateRepairLevel.Repair,
                        UpdateRepairLevel.Advanced,
                    });
                    includeGuide = true;
                    break;

                case UpdateFailureCause.SourceNotFound:
                    levels.AddRange(new[]
                    {
                        UpdateRepairLevel.Repair,
                        UpdateRepairLevel.Advanced,
                    });
                    includeGuide = true;
                    notes.Add(
                        "Origen no encontrado: la escalera empieza en el nivel reparador " +
                        "(DISM /RestoreHealth).");
                    break;

                case UpdateFailureCause.NoSpace:
                    levels.Add(UpdateRepairLevel.Safe);
                    notes.Add(
                        "Sin espacio: libera espacio en el disco del sistema y repite el " +
                        "análisis; el plan se limita al nivel seguro.");
                    break;

                case UpdateFailureCause.NetworkDownload:
                    levels.Add(UpdateRepairLevel.Safe);
                    notes.Add(
                        "Error de red o descarga: reinicia la caché y revisa la conexión. " +
                        "La app no descarga actualizaciones.");
                    break;

                default:
                    levels.AddRange(new[]
                    {
                        UpdateRepairLevel.Safe,
                        UpdateRepairLevel.Repair,
                    });
                    includeGuide = true;
                    notes.Add(
                        "Causa no identificada: plan acotado a los niveles 1 y 2; si el " +
                        "patrón persiste, la guía de último recurso explica la alternativa.");
                    break;
            }
        }

        var steps = new List<UpdateRepairStep>();
        foreach (var level in levels)
        {
            steps.AddRange(BuildLevel(level, windows, cacheBackupAvailable));
        }

        if (includeGuide)
        {
            notes.Add(
                "El nivel 4 es solo una guía informativa: la app no descarga ni instala la ISO.");
        }

        if (diagnosis.IsPartial)
        {
            notes.Add("Diagnóstico parcial: el plan se basa en la evidencia disponible.");
        }

        var guide = includeGuide
            ? UpdateRepairStepCatalog.Create(UpdateRepairStepIds.GuideInPlaceUpgrade, windows)
            : null;

        var levelNames = levels
            .Select(level => $"{(int)level}. {LevelLabel(level)}")
            .ToList();
        var patternLabel = diagnosis.Pattern == UpdateFailurePattern.Isolated
            ? "fallo puntual"
            : "fallo crónico";
        var summary =
            $"Plan de reparación para {patternLabel} ({diagnosis.CauseDescription}): " +
            string.Join(" → ", levelNames) +
            (includeGuide ? " → guía de último recurso (informativa)." : ".");

        var first = steps.Count > 0 ? steps[0] : null;

        return new UpdateRepairPlan
        {
            Pattern = diagnosis.Pattern,
            ErrorCode = diagnosis.RepeatedErrorCode,
            Cause = diagnosis.Cause,
            CauseDescription = diagnosis.CauseDescription,
            Summary = summary,
            RecommendedStartLevel = first?.Level,
            RecommendedStepId = first?.Id,
            Steps = steps,
            LastResortGuide = guide,
            Prerequisites = diagnosis.Prerequisites.Items,
            Notes = notes,
        };
    }

    private static IEnumerable<UpdateRepairStep> BuildLevel(
        UpdateRepairLevel level,
        WindowsUpdateLocations locations,
        bool cacheBackupAvailable)
    {
        switch (level)
        {
            case UpdateRepairLevel.Safe:
                yield return UpdateRepairStepCatalog.Create(UpdateRepairStepIds.CheckDiskSpace, locations);
                yield return UpdateRepairStepCatalog.Create(UpdateRepairStepIds.ResetUpdateCache, locations);
                if (cacheBackupAvailable)
                {
                    yield return UpdateRepairStepCatalog.Create(
                        UpdateRepairStepIds.RestoreCacheBackup,
                        locations);
                }

                break;

            case UpdateRepairLevel.Repair:
                yield return UpdateRepairStepCatalog.Create(UpdateRepairStepIds.DismCheckHealth, locations);
                yield return UpdateRepairStepCatalog.Create(UpdateRepairStepIds.DismScanHealth, locations);
                yield return UpdateRepairStepCatalog.Create(UpdateRepairStepIds.DismRestoreHealth, locations);
                yield return UpdateRepairStepCatalog.Create(UpdateRepairStepIds.SfcScanNow, locations);
                break;

            case UpdateRepairLevel.Advanced:
                yield return UpdateRepairStepCatalog.Create(UpdateRepairStepIds.DismStartCleanup, locations);
                yield return UpdateRepairStepCatalog.Create(
                    UpdateRepairStepIds.GuideWinReRevertPending,
                    locations);
                break;
        }
    }

    private static string LevelLabel(UpdateRepairLevel level)
    {
        return level switch
        {
            UpdateRepairLevel.Safe => "Seguro",
            UpdateRepairLevel.Repair => "Reparador",
            UpdateRepairLevel.Advanced => "Avanzado",
            UpdateRepairLevel.LastResort => "Último recurso",
            _ => level.ToString(),
        };
    }
}
