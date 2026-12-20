using System.Globalization;

namespace RongoBoost.Core.WindowsUpdate;

/// <summary>
/// Analiza una instantanea de solo lectura y produce el diagnostico:
/// clasifica el historial (sin fallos, puntual, cronico o sin datos), traduce
/// el error, contrasta la causa con evidencia local y evalua prerrequisitos.
///
/// No ejecuta nada ni lee el equipo: todo entra por
/// <see cref="WindowsUpdateSnapshot"/>, de modo que el SelfTest lo prueba con
/// fixtures sin tocar el sistema real.
/// </summary>
public static class WindowsUpdateDiagnosis
{
    /// <summary>Analiza la instantanea con el reloj indicado (o UTC actual).</summary>
    public static WindowsUpdateDiagnosisReport Analyze(
        WindowsUpdateSnapshot? snapshot,
        DateTimeOffset? now = null)
    {
        snapshot ??= new WindowsUpdateSnapshot();
        var reference = now ?? DateTimeOffset.UtcNow;
        var facts = snapshot.Facts ?? new WindowsUpdateSystemFacts();
        var availability = snapshot.Availability ?? new WindowsUpdateSourceAvailability();
        var prerequisites = UpdatePrerequisitesEvaluator.Evaluate(facts);
        var events = WindowsUpdateHistory.Merge(snapshot.Events);

        var notes = new List<string>();
        var partial = false;
        var historyFlags = availability.EventLogRead || availability.ReportingEventsRead;

        // Si el snapshot trae eventos sin marcar fuentes, se consideran leidos
        // (comodo para llamadores que construyen la instantanea a mano).
        var historyRead = historyFlags || events.Count > 0;

        if (!historyRead)
        {
            notes.Add("No se pudo leer el registro de eventos ni ReportingEvents.log.");
            return new WindowsUpdateDiagnosisReport
            {
                Pattern = UpdateFailurePattern.NoData,
                TrafficLight = UpdateTrafficLight.Unknown,
                Summary = "Sin datos: no se pudo leer el historial de Windows Update.",
                Cause = UpdateFailureCause.Unknown,
                CauseDescription = "Sin datos del historial.",
                Availability = availability,
                Prerequisites = prerequisites,
                Notes = notes,
                IsPartial = true,
                CurrentBuild = facts.CurrentBuild,
            };
        }

        if (historyFlags && !(availability.EventLogRead && availability.ReportingEventsRead))
        {
            partial = true;
            notes.Add(
                "Historial parcial: solo se pudo leer " +
                (availability.ReportingEventsRead ? "ReportingEvents.log." : "el registro de eventos."));
        }

        var failures = BuildFailures(events);
        var lastInstalled = events.LastOrDefault(item => item.Kind == WindowsUpdateEventKind.Installed);
        var buildAgeDays = ComputeBuildAgeDays(facts.LastBuildUpdatedAtUtc, reference);
        var buildStale = buildAgeDays is int age && age > WindowsUpdateErrorCatalog.StaleBuildDays;

        if (failures.Count == 0)
        {
            return new WindowsUpdateDiagnosisReport
            {
                Pattern = UpdateFailurePattern.NoFailures,
                TrafficLight = UpdateTrafficLight.Ok,
                Summary = "Sin fallos de Windows Update en el historial disponible.",
                Cause = UpdateFailureCause.Unknown,
                CauseDescription = "Sin fallos que explicar.",
                Failures = failures,
                FailedAttemptCount = 0,
                LastInstalledUpdate = lastInstalled?.Title,
                LastInstalledAtUtc = lastInstalled?.TimestampUtc,
                Availability = availability,
                Prerequisites = prerequisites,
                Notes = notes,
                IsPartial = partial,
                CurrentBuild = facts.CurrentBuild,
                BuildAgeDays = buildAgeDays,
                BuildStale = buildStale,
            };
        }

        var unresolved = failures.Where(failure => !failure.ResolvedByLaterSuccess).ToList();
        var pattern = Classify(failures, unresolved, buildStale);
        var affectedKbs = failures
            .SelectMany(failure => failure.KbIds)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var repeatedCode = PickRepeatedError(unresolved.Count > 0 ? unresolved : failures);
        var repeatedText = repeatedCode is uint repeatedValue
            ? WindowsUpdateErrorCatalog.Format(repeatedValue)
            : null;

        UpdateFailureCause cause;
        string causeDescription;
        if (repeatedCode is uint code &&
            WindowsUpdateErrorCatalog.TryGet(code, out var errorInfo))
        {
            cause = errorInfo.Cause;
            causeDescription = errorInfo.Description;
        }
        else if (repeatedCode is uint unknownCode)
        {
            cause = UpdateFailureCause.Unknown;
            causeDescription =
                $"Codigo de error no catalogado ({WindowsUpdateErrorCatalog.Format(unknownCode)}).";
        }
        else
        {
            cause = UpdateFailureCause.Unknown;
            causeDescription = "Sin codigo de error en el historial.";
        }

        var evidence = new List<WindowsUpdateEvidenceItem>();
        if (repeatedCode is uint evidenceCode)
        {
            evidence.Add(new WindowsUpdateEvidenceItem
            {
                Source = "Codigo",
                Text = $"{WindowsUpdateErrorCatalog.Format(evidenceCode)}: {causeDescription}",
            });
        }

        string? orphanName = null;
        int? orphanState = null;
        string? orphanVersion = null;
        string? csiLine = null;
        string? csiVersion = null;
        string? csiTlc = null;
        string? csiLog = null;

        if (cause == UpdateFailureCause.ComponentStoreMissingOrOrphan)
        {
            CollectOrphanEvidence(
                snapshot,
                availability,
                evidence,
                notes,
                ref partial,
                out orphanName,
                out orphanState,
                out orphanVersion,
                out csiLine,
                out csiVersion,
                out csiTlc,
                out csiLog);
        }

        CollectCauseEvidence(cause, facts, evidence, notes, ref partial);

        if (pattern == UpdateFailurePattern.Isolated &&
            unresolved.Count > 0 &&
            facts.LastBuildUpdatedAtUtc is null)
        {
            partial = true;
            notes.Add(
                "La antiguedad del build no se pudo verificar; el patron podria ser " +
                "cronico si el build lleva mas de 21 dias sin actualizar.");
        }

        var codeLabel = repeatedText ?? "sin código";
        var kbsText = affectedKbs.Count > 0
            ? string.Join(", ", affectedKbs)
            : "actualizaciones sin KB";

        string summary;
        if (pattern == UpdateFailurePattern.Chronic)
        {
            summary =
                $"Fallo crónico de Windows Update: {unresolved.Count} intentos fallidos sobre " +
                $"{kbsText} con {codeLabel}: {causeDescription}";
            if (orphanName is not null)
            {
                var stateText = orphanState is int state
                    ? $" (estado {state}: {WindowsUpdatePackageStates.Describe(state)})"
                    : string.Empty;
                var restText = csiVersion ?? orphanVersion;
                summary += $" Paquete huérfano: {orphanName}{stateText}";
                summary += restText is null
                    ? "."
                    : $"; resto {restText}.";
            }
            else if (csiVersion is not null)
            {
                summary += $" Evidencia CSI (F): resto {csiVersion}.";
            }
            else if (!summary.EndsWith('.'))
            {
                summary += ".";
            }
        }
        else
        {
            var allResolved = failures.All(failure => failure.ResolvedByLaterSuccess);
            summary = allResolved
                ? $"Fallo puntual de {kbsText} ({codeLabel}): resuelto por un reintento " +
                  $"posterior con éxito. {causeDescription}"
                : $"Fallo puntual de {kbsText} ({codeLabel}): {causeDescription}";
        }

        return new WindowsUpdateDiagnosisReport
        {
            Pattern = pattern,
            TrafficLight = pattern == UpdateFailurePattern.Chronic
                ? UpdateTrafficLight.Critical
                : UpdateTrafficLight.Warning,
            Summary = summary,
            Cause = cause,
            CauseDescription = causeDescription,
            RepeatedErrorCode = repeatedCode,
            RepeatedErrorText = repeatedText,
            AffectedKbs = affectedKbs,
            Failures = failures,
            FailedAttemptCount = failures.Count,
            LastFailureAtUtc = failures.Max(failure => failure.FailedAtUtc),
            LastInstalledUpdate = lastInstalled?.Title,
            LastInstalledAtUtc = lastInstalled?.TimestampUtc,
            OrphanPackageName = orphanName,
            OrphanPackageState = orphanState,
            OrphanPackageVersion = orphanVersion,
            CsiFaultLine = csiLine,
            CsiFaultVersion = csiVersion,
            CsiFaultTlc = csiTlc,
            Evidence = evidence,
            Notes = notes,
            IsPartial = partial,
            Availability = availability,
            Prerequisites = prerequisites,
            CurrentBuild = facts.CurrentBuild,
            BuildAgeDays = buildAgeDays,
            BuildStale = buildStale,
        };
    }

    private static List<WindowsUpdateFailure> BuildFailures(IReadOnlyList<WindowsUpdateEvent> events)
    {
        var failures = new List<WindowsUpdateFailure>();
        foreach (var item in events)
        {
            if (item.Kind != WindowsUpdateEventKind.Failed)
            {
                continue;
            }

            var key = FailureKey(item);
            var resolved = events.Any(candidate =>
                candidate.Kind == WindowsUpdateEventKind.Installed &&
                candidate.TimestampUtc > item.TimestampUtc &&
                SameUpdate(candidate, item));

            failures.Add(new WindowsUpdateFailure
            {
                UpdateKey = key,
                Title = item.Title,
                KbIds = item.KbIds,
                ErrorCode = item.ErrorCode,
                FailedAtUtc = item.TimestampUtc,
                ResolvedByLaterSuccess = resolved,
            });
        }

        return failures;
    }

    private static UpdateFailurePattern Classify(
        IReadOnlyList<WindowsUpdateFailure> failures,
        IReadOnlyList<WindowsUpdateFailure> unresolved,
        bool buildStale)
    {
        if (failures.Count == 0)
        {
            return UpdateFailurePattern.NoFailures;
        }

        if (unresolved.Count == 0)
        {
            return UpdateFailurePattern.Isolated;
        }

        var sameErrorMultipleKbs = unresolved
            .Where(failure => failure.ErrorCode.HasValue)
            .GroupBy(failure => failure.ErrorCode!.Value)
            .Any(group => group
                .Select(failure => failure.UpdateKey)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Count() >= 2);

        var repeatedSameKb = unresolved
            .GroupBy(failure => failure.UpdateKey, StringComparer.OrdinalIgnoreCase)
            .Any(group => group.Count() >= 2);

        return sameErrorMultipleKbs || repeatedSameKb || buildStale
            ? UpdateFailurePattern.Chronic
            : UpdateFailurePattern.Isolated;
    }

    private static uint? PickRepeatedError(IReadOnlyList<WindowsUpdateFailure> failures)
    {
        return failures
            .Where(failure => failure.ErrorCode.HasValue)
            .GroupBy(failure => failure.ErrorCode!.Value)
            .Select(group => new
            {
                Code = group.Key,
                Count = group.Count(),
                Last = group.Max(failure => failure.FailedAtUtc),
            })
            .OrderByDescending(item => item.Count)
            .ThenByDescending(item => item.Last)
            .Select(item => (uint?)item.Code)
            .FirstOrDefault();
    }

    private static int? ComputeBuildAgeDays(DateTimeOffset? lastBuildUpdate, DateTimeOffset now)
    {
        if (lastBuildUpdate is not DateTimeOffset last)
        {
            return null;
        }

        var days = (now - last).TotalDays;
        return days <= 0 ? 0 : (int)Math.Floor(days);
    }

    private static void CollectOrphanEvidence(
        WindowsUpdateSnapshot snapshot,
        WindowsUpdateSourceAvailability availability,
        List<WindowsUpdateEvidenceItem> evidence,
        List<string> notes,
        ref bool partial,
        out string? orphanName,
        out int? orphanState,
        out string? orphanVersion,
        out string? csiLine,
        out string? csiVersion,
        out string? csiTlc,
        out string? csiLog)
    {
        orphanName = null;
        orphanState = null;
        orphanVersion = null;
        csiLine = null;
        csiVersion = null;
        csiTlc = null;
        csiLog = null;

        var packagesAvailable =
            availability.PackagesRead || snapshot.RollupFixPackages.Count > 0;
        var csiAvailable =
            availability.CbsPersistRead || !string.IsNullOrWhiteSpace(snapshot.LatestCsiFaultLine);

        if (!csiAvailable)
        {
            partial = true;
            notes.Add("No se pudo leer CbsPersist: no se confirma el resto huerfano.");
        }
        else if (string.IsNullOrWhiteSpace(snapshot.LatestCsiFaultLine))
        {
            evidence.Add(new WindowsUpdateEvidenceItem
            {
                Source = "CbsPersist",
                Text = "CbsPersist mas reciente revisado: sin linea CSI (F).",
            });
        }
        else
        {
            csiLine = snapshot.LatestCsiFaultLine.Trim();
            csiLog = string.IsNullOrWhiteSpace(snapshot.LatestCsiFaultLog)
                ? null
                : snapshot.LatestCsiFaultLog;
            csiVersion = WindowsUpdateCsiEvidence.ExtractComponentVersion(csiLine);
            csiTlc = WindowsUpdateCsiEvidence.ExtractTlcIdentity(csiLine);
            var where = csiLog is null ? string.Empty : $" ({csiLog})";
            evidence.Add(new WindowsUpdateEvidenceItem
            {
                Source = "CbsPersist",
                Text = $"CSI (F){where}: {Truncate(csiLine, 320)}",
            });
        }

        if (!packagesAvailable)
        {
            partial = true;
            notes.Add("No se pudo leer el estado de los paquetes CBS: no se confirma paquete huerfano.");
            return;
        }

        var anomalous = snapshot.RollupFixPackages
            .Where(package => WindowsUpdatePackageStates.IsAnomalous(package.CurrentState))
            .ToList();

        if (anomalous.Count == 0)
        {
            evidence.Add(new WindowsUpdateEvidenceItem
            {
                Source = "Paquetes CBS",
                Text = "Paquetes RollupFix revisados: ninguno en estado anomalo.",
            });
            return;
        }

        ServicingPackageInfo? chosen = null;
        if (csiVersion is string componentVersion)
        {
            var feature = componentVersion.StartsWith("10.0.", StringComparison.Ordinal)
                ? componentVersion[5..]
                : componentVersion;
            chosen = anomalous.FirstOrDefault(package =>
            {
                var version = package.Version ??
                    WindowsUpdatePackageStates.ExtractVersion(package.Name) ??
                    string.Empty;
                return version.StartsWith(feature, StringComparison.OrdinalIgnoreCase);
            });
        }

        chosen ??= anomalous[0];
        orphanName = chosen.Name;
        orphanState = chosen.CurrentState;
        orphanVersion = chosen.Version ??
            WindowsUpdatePackageStates.ExtractVersion(chosen.Name);
        evidence.Add(new WindowsUpdateEvidenceItem
        {
            Source = "Paquetes CBS",
            Text =
                $"Paquete RollupFix en estado anomalo: {chosen.Name} " +
                $"(estado {chosen.CurrentState}: " +
                $"{WindowsUpdatePackageStates.Describe(chosen.CurrentState)}).",
        });
    }

    private static void CollectCauseEvidence(
        UpdateFailureCause cause,
        WindowsUpdateSystemFacts facts,
        List<WindowsUpdateEvidenceItem> evidence,
        List<string> notes,
        ref bool partial)
    {
        switch (cause)
        {
            case UpdateFailureCause.NoSpace:
                if (facts.SystemDriveFreeBytes is long free)
                {
                    evidence.Add(new WindowsUpdateEvidenceItem
                    {
                        Source = "Disco",
                        Text = $"Espacio libre en el disco del sistema: " +
                            $"{UpdatePrerequisitesEvaluator.FormatBytes(free)}.",
                    });
                }
                else
                {
                    partial = true;
                    notes.Add("No se pudo leer el espacio libre del disco del sistema.");
                }

                break;

            case UpdateFailureCause.SystemPartitionOrWinRe:
                if (facts.WinRePresent is bool winRe)
                {
                    evidence.Add(new WindowsUpdateEvidenceItem
                    {
                        Source = "WinRE",
                        Text = winRe
                            ? "WinRE presente en el equipo."
                            : "WinRE no detectado en el equipo.",
                    });
                }
                else
                {
                    partial = true;
                    notes.Add("No se pudo comprobar el Entorno de recuperacion (WinRE).");
                }

                break;

            case UpdateFailureCause.PartiallyApplied:
                if (facts.PendingReboot is bool pending)
                {
                    evidence.Add(new WindowsUpdateEvidenceItem
                    {
                        Source = "Reinicio",
                        Text = pending
                            ? "Hay un reinicio pendiente de finalizar la instalacion."
                            : "No se detecta reinicio pendiente.",
                    });
                }
                else
                {
                    partial = true;
                    notes.Add(
                        "No se pudo comprobar si hay un reinicio pendiente: no se confirma " +
                        "el estado de la actualizacion a medio aplicar.");
                }

                break;

            case UpdateFailureCause.NetworkDownload:
                var services = facts.UpdateServices ?? Array.Empty<WindowsUpdateServiceState>();
                if (services.Count == 0 || services.All(service => service.Running is null))
                {
                    partial = true;
                    notes.Add(
                        "No se pudo consultar el estado de los servicios de Windows Update " +
                        "(wuauserv, bits y cryptsvc).");
                }
                else
                {
                    evidence.Add(new WindowsUpdateEvidenceItem
                    {
                        Source = "Servicios",
                        Text = string.Join(
                            "; ",
                            services.Select(service =>
                                $"{service.Name}: " +
                                (service.Running switch
                                {
                                    true => "en ejecucion",
                                    false => "detenido",
                                    _ => "sin datos",
                                }))),
                    });

                    if (services.Any(service => service.Running is null))
                    {
                        partial = true;
                        notes.Add(
                            "Estado parcial de los servicios de Windows Update: alguno quedo sin datos.");
                    }
                }

                break;
        }
    }

    private static string FailureKey(WindowsUpdateEvent item)
    {
        if (item.KbIds.Count > 0)
        {
            return item.KbIds[0];
        }

        var title = item.Title.Trim();
        return title.Length == 0 ? "Desconocida" : title;
    }

    private static bool SameUpdate(WindowsUpdateEvent left, WindowsUpdateEvent right)
    {
        if (left.KbIds.Count > 0 && right.KbIds.Count > 0)
        {
            return left.KbIds.Any(kb =>
                right.KbIds.Contains(kb, StringComparer.OrdinalIgnoreCase));
        }

        return string.Equals(
            left.Title.Trim(),
            right.Title.Trim(),
            StringComparison.OrdinalIgnoreCase);
    }

    private static string Truncate(string value, int maxLength)
    {
        return value.Length <= maxLength ? value : value[..maxLength] + "...";
    }
}
