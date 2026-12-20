using System.Diagnostics;
using RongoBoost.Core.Health;
using RongoBoost.Core.Models;
using RongoBoost.Core.Services;
using RongoBoost.Core.WindowsUpdate;

namespace RongoBoost.SelfTest;

/// <summary>
/// Suite del diagnóstico y la reparación de Windows Update (propuesta v1.10).
/// Todo es hermético: parseo sobre fixtures, diagnóstico sobre instantáneas,
/// plan sobre diagnósticos, respaldo/restore sobre árboles temporales con
/// abstracciones y ejecutor con dobles. Ninguna prueba lanza DISM, SFC,
/// wevtutil ni sc.exe reales.
/// </summary>
[SelfTestSuite]
public static class WindowsUpdateSuite
{
    /// <inheritdoc />
    public static void Run(Action<string, bool, string?> check)
    {
        ArgumentNullException.ThrowIfNull(check);

        RunErrorCatalog(check);
        RunParsers(check);
        RunDiagnosis(check);
        RunPrerequisites(check);
        RunPlanner(check);
        RunStepCatalog(check);
        RunCliParser(check);
        RunBackupAndRestore(check);
        RunExecutor(check);
        RunCoordinator(check);
        RunStore(check);
        RunCollector(check);
        RunRepairCli(check);
        RunReparseContainment(check);
    }

    // -----------------------------------------------------------------
    // Catálogo de errores
    // -----------------------------------------------------------------
    private static void RunErrorCatalog(Action<string, bool, string?> check)
    {
        void Check(string name, bool condition, string? detail = null) =>
            check(name, condition, detail);

        var all = WindowsUpdateErrorCatalog.All;
        Check(
            "WU errores: el catálogo traduce los 8 códigos documentados",
            all.Count == 8,
            $"Hay {all.Count}");

        var expected = new Dictionary<uint, UpdateFailureCause>
        {
            [0x800736B3] = UpdateFailureCause.ComponentStoreMissingOrOrphan,
            [0x800F081F] = UpdateFailureCause.SourceNotFound,
            [0x800F0922] = UpdateFailureCause.SystemPartitionOrWinRe,
            [0x80070070] = UpdateFailureCause.NoSpace,
            [0x800F0989] = UpdateFailureCause.ComponentStoreInconsistent,
            [0x80073712] = UpdateFailureCause.Corruption,
            [0x8024402C] = UpdateFailureCause.NetworkDownload,
            [0x80242016] = UpdateFailureCause.PartiallyApplied,
        };

        Check(
            "WU errores: cada código documentado mapea a su causa y tiene traducción",
            expected.All(pair =>
                WindowsUpdateErrorCatalog.TryGet(pair.Key, out var info) &&
                info.Cause == pair.Value &&
                !string.IsNullOrWhiteSpace(info.Description) &&
                !string.IsNullOrWhiteSpace(WindowsUpdateErrorCatalog.Translate(pair.Key))),
            string.Join(",", expected.Keys.Select(WindowsUpdateErrorCatalog.Format)));

        Check(
            "WU errores: 0x800736B3 habla de ensamblado ausente o resto huérfano",
            WindowsUpdateErrorCatalog.Translate(0x800736B3).Contains("huerfano", StringComparison.OrdinalIgnoreCase) ||
            WindowsUpdateErrorCatalog.Translate(0x800736B3).Contains("huérfano", StringComparison.OrdinalIgnoreCase),
            WindowsUpdateErrorCatalog.Translate(0x800736B3));

        Check(
            "WU errores: un código no catalogado no se adivina",
            !WindowsUpdateErrorCatalog.TryGet(0x8007FFFF, out _) &&
            WindowsUpdateErrorCatalog.Translate(0x8007FFFF).Contains("no catalogado", StringComparison.OrdinalIgnoreCase));

        Check(
            "WU errores: TryParseCode acepta con o sin 0x y rechaza basura o cero",
            WindowsUpdateErrorCatalog.TryParseCode("0x800736b3", out var withPrefix) &&
            withPrefix == 0x800736B3 &&
            WindowsUpdateErrorCatalog.TryParseCode("800736B3", out var noPrefix) &&
            noPrefix == 0x800736B3 &&
            !WindowsUpdateErrorCatalog.TryParseCode("0", out _) &&
            !WindowsUpdateErrorCatalog.TryParseCode("xyz", out _) &&
            !WindowsUpdateErrorCatalog.TryParseCode(string.Empty, out _) &&
            !WindowsUpdateErrorCatalog.TryParseCode(null, out _));

        Check(
            "WU errores: Format produce 0xXXXXXXXX en mayúsculas",
            WindowsUpdateErrorCatalog.Format(0x80070070) == "0x80070070" &&
            WindowsUpdateErrorCatalog.Format(0x800f081f) == "0x800F081F");
    }

    // -----------------------------------------------------------------
    // Parseo y normalización
    // -----------------------------------------------------------------
    private static void RunParsers(Action<string, bool, string?> check)
    {
        void Check(string name, bool condition, string? detail = null) =>
            check(name, condition, detail);

        var xmlEvents = WindowsUpdateEventLogParser.ParseXml(
            WindowsUpdateFixtures.RealCaseEventLogXml());
        Check(
            "WU parser: el XML del caso real da 10 eventos 19/20/43",
            xmlEvents.Count == 10 &&
            xmlEvents.Count(item => item.Kind == WindowsUpdateEventKind.Failed) == 5 &&
            xmlEvents.Count(item => item.Kind == WindowsUpdateEventKind.Started) == 4 &&
            xmlEvents.Count(item => item.Kind == WindowsUpdateEventKind.Installed) == 1,
            $"eventos={xmlEvents.Count}");

        var realSingle = WindowsUpdateEventLogParser.ParseXml(WindowsUpdateFixtures.RealFailureEventXml);
        Check(
            "WU parser: un evento 20 real da KB, código, GUID y UTC exactos",
            realSingle.Count == 1 &&
            realSingle[0].Kind == WindowsUpdateEventKind.Failed &&
            realSingle[0].ErrorCode == 0x800736B3 &&
            realSingle[0].PrimaryKb == "KB5143899" &&
            realSingle[0].UpdateGuid == WindowsUpdateFixtures.UpdateGuid &&
            realSingle[0].TimestampUtc == new DateTimeOffset(2026, 12, 17, 1, 17, 26, 741, TimeSpan.Zero).AddTicks(6712) &&
            realSingle[0].Source == WindowsUpdateEventSource.EventLog,
            realSingle.Count == 1
                ? $"{realSingle[0].TimestampUtc:o} {realSingle[0].PrimaryKb} {realSingle[0].ErrorCode:X}"
                : "sin eventos");

        Check(
            "WU parser: XML roto o vacío degrada a lista vacía sin lanzar",
            WindowsUpdateEventLogParser.ParseXml("<Event><roto>").Count == 0 &&
            WindowsUpdateEventLogParser.ParseXml(string.Empty).Count == 0 &&
            WindowsUpdateEventLogParser.ParseXml(null).Count == 0);

        var tryValid = WindowsUpdateEventLogParser.TryParseXml(
            WindowsUpdateFixtures.RealFailureEventXml,
            out var tryValidEvents);
        Check(
            "WU parser: TryParseXml distingue XML válido vacío de no interpretable",
            tryValid && tryValidEvents.Count == 1 &&
            WindowsUpdateEventLogParser.TryParseXml(string.Empty, out var tryEmpty) &&
            tryEmpty.Count == 0 &&
            WindowsUpdateEventLogParser.TryParseXml("   ", out var tryBlank) &&
            tryBlank.Count == 0 &&
            WindowsUpdateEventLogParser.TryParseXml("<Events/>", out var tryEmptyDoc) &&
            tryEmptyDoc.Count == 0 &&
            !WindowsUpdateEventLogParser.TryParseXml("<Event><roto>", out _) &&
            !WindowsUpdateEventLogParser.TryParseXml("<Event>", out _) &&
            !WindowsUpdateEventLogParser.TryParseXml("texto que no es xml", out _) &&
            !WindowsUpdateEventLogParser.TryParseXml(null, out _),
            $"valid={tryValid} n={tryValidEvents.Count}");

        var reportingEvents = ReportingEventsParser.Parse(WindowsUpdateFixtures.RealCaseReportingLog());
        Check(
            "WU parser: ReportingEvents da los 5 fallos e ignora líneas ajenas",
            reportingEvents.Count == 5 &&
            reportingEvents.All(item => item.Kind == WindowsUpdateEventKind.Failed) &&
            reportingEvents.All(item => item.ErrorCode == 0x800736B3) &&
            reportingEvents.All(item => item.Source == WindowsUpdateEventSource.ReportingEvents),
            $"eventos={reportingEvents.Count}");

        Check(
            "WU parser: timestamp de ReportingEvents con offset -0500 pasa a UTC",
            ReportingEventsParser.TryParseTimestamp(
                "2026-12-16 20:17:26:741-0500",
                out var parsedTimestamp) &&
            parsedTimestamp.ToUniversalTime() ==
                new DateTimeOffset(2026, 12, 17, 1, 17, 26, 741, TimeSpan.Zero) &&
            !ReportingEventsParser.TryParseTimestamp("no es fecha", out _) &&
            !ReportingEventsParser.TryParseTimestamp("2026-12-16 20:17:26:741+9999", out _));

        Check(
            "WU parser: extrae KBs normalizados y sin duplicados",
            WindowsUpdateEventLogParser.ExtractKbIds("KB5132057 y kb5132057 y KB2267602")
                .SequenceEqual(new[] { "KB5132057", "KB2267602" }) &&
            WindowsUpdateEventLogParser.ExtractKbIds("sin kb").Count == 0);

        var mergedReal = WindowsUpdateHistory.Merge(
            xmlEvents.Concat(reportingEvents));
        Check(
            "WU parser: fusionar EventLog y ReportingEvents deduplica los mismos intentos",
            mergedReal.Count == 10 &&
            mergedReal.Count(item => item.Kind == WindowsUpdateEventKind.Failed) == 5,
            $"fusionados={mergedReal.Count}");

        var baseTime = new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);
        var left = WindowsUpdateFixtures.Failure(
            20, baseTime.ToString("o"), "KB5000001 prueba", 0x80070070, WindowsUpdateEventSource.EventLog);
        var duplicate = WindowsUpdateFixtures.Failure(
            20, baseTime.AddMilliseconds(700).ToString("o"), "KB5000001 prueba", 0x80070070, WindowsUpdateEventSource.ReportingEvents);
        var later = WindowsUpdateFixtures.Failure(
            20, baseTime.AddSeconds(10).ToString("o"), "KB5000001 prueba", 0x80070070, WindowsUpdateEventSource.EventLog);
        var otherKb = WindowsUpdateFixtures.Failure(
            20, baseTime.AddMilliseconds(500).ToString("o"), "KB5000002 prueba", 0x80070070, WindowsUpdateEventSource.EventLog);
        var mergedMixed = WindowsUpdateHistory.Merge(new[] { duplicate, left, later, otherKb });
        Check(
            "WU parser: dedupe solo dentro de 2 s y misma actualización; conserva el resto",
            mergedMixed.Count == 3 &&
            mergedMixed.Any(item => item.TimestampUtc == baseTime.AddSeconds(10)) &&
            mergedMixed.Any(item => item.PrimaryKb == "KB5000002"),
            $"n={mergedMixed.Count}");

        Check(
            "WU paquetes: IsAnomalous distingue 64 sano de 32/112 anómalos y 0 ausente",
            !WindowsUpdatePackageStates.IsAnomalous(0) &&
            !WindowsUpdatePackageStates.IsAnomalous(64) &&
            WindowsUpdatePackageStates.IsAnomalous(32) &&
            WindowsUpdatePackageStates.IsAnomalous(112) &&
            !WindowsUpdatePackageStates.IsAnomalous(64));

        Check(
            "WU paquetes: Describe(112) nombra Installed, Install Pending y Uninstall Pending",
            WindowsUpdatePackageStates.Describe(112).Contains("Installed", StringComparison.Ordinal) &&
            WindowsUpdatePackageStates.Describe(112).Contains("Install Pending", StringComparison.Ordinal) &&
            WindowsUpdatePackageStates.Describe(112).Contains("Uninstall Pending", StringComparison.Ordinal) &&
            WindowsUpdatePackageStates.ExtractVersion(WindowsUpdateFixtures.OrphanPackage) == "26100.9974.1.23");

        Check(
            "WU CSI: extrae versión 10.0.26100.9974, identidad TLC y reconoce CSI (F)",
            WindowsUpdateCsiEvidence.IsCsiFaultLine(WindowsUpdateFixtures.CsiFaultLine) &&
            !WindowsUpdateCsiEvidence.IsCsiFaultLine("linea normal") &&
            WindowsUpdateCsiEvidence.ExtractComponentVersion(WindowsUpdateFixtures.CsiFaultLine) ==
                "10.0.26100.9974" &&
            WindowsUpdateCsiEvidence.ExtractTlcIdentity(WindowsUpdateFixtures.CsiFaultLine) ==
                "microsoft-w..-deployment_31bf3856ad364e35_10.0.26100.9974_fccdcae9a06219bf",
            WindowsUpdateCsiEvidence.ExtractComponentVersion(WindowsUpdateFixtures.CsiFaultLine) ?? "(null)");
    }

    // -----------------------------------------------------------------
    // Diagnóstico
    // -----------------------------------------------------------------
    private static void RunDiagnosis(Action<string, bool, string?> check)
    {
        void Check(string name, bool condition, string? detail = null) =>
            check(name, condition, detail);

        var noData = Diagnose(new WindowsUpdateSnapshot());
        Check(
            "WU diagnóstico: sin fuentes legibles → Sin datos honesto",
            noData.Pattern == UpdateFailurePattern.NoData &&
            noData.TrafficLight == UpdateTrafficLight.Unknown &&
            noData.Summary.Contains("Sin datos", StringComparison.OrdinalIgnoreCase) &&
            noData.IsPartial,
            noData.Summary);

        var emptyHistory = Diagnose(new WindowsUpdateSnapshot
        {
            Availability = new WindowsUpdateSourceAvailability { EventLogRead = true },
            Facts = WindowsUpdateFixtures.GoodFacts(),
        });
        Check(
            "WU diagnóstico: historial vacío → sin fallos (verde)",
            emptyHistory.Pattern == UpdateFailurePattern.NoFailures &&
            emptyHistory.TrafficLight == UpdateTrafficLight.Ok &&
            emptyHistory.Cause == UpdateFailureCause.Unknown &&
            emptyHistory.Summary.Contains("Sin fallos", StringComparison.OrdinalIgnoreCase) &&
            emptyHistory.FailedAttemptCount == 0,
            emptyHistory.Summary);

        var single = Diagnose(SnapshotWith(
            WindowsUpdateFixtures.Failure(20, "2026-12-10T10:00:00Z", "KB5000001 prueba", 0x800F081F)));
        Check(
            "WU diagnóstico: un solo fallo → puntual (ámbar) con causa traducida",
            single.Pattern == UpdateFailurePattern.Isolated &&
            single.TrafficLight == UpdateTrafficLight.Warning &&
            single.Cause == UpdateFailureCause.SourceNotFound &&
            single.RepeatedErrorText == "0x800F081F" &&
            single.AffectedKbs.SequenceEqual(new[] { "KB5000001" }) &&
            single.Summary.Contains("puntual", StringComparison.OrdinalIgnoreCase),
            single.Summary);

        var retrySuccess = Diagnose(SnapshotWith(
            WindowsUpdateFixtures.Failure(20, "2026-12-10T10:00:00Z", "KB5000001 prueba", 0x800F081F),
            WindowsUpdateFixtures.Failure(20, "2026-12-11T10:00:00Z", "KB5000001 prueba", 0x800F081F),
            WindowsUpdateFixtures.Failure(19, "2026-12-12T10:00:00Z", "KB5000001 prueba", null)));
        Check(
            "WU diagnóstico: reintento posterior con éxito → puntual, no crónico",
            retrySuccess.Pattern == UpdateFailurePattern.Isolated &&
            retrySuccess.Failures.Count == 2 &&
            retrySuccess.Failures.All(failure => failure.ResolvedByLaterSuccess) &&
            retrySuccess.Summary.Contains("reintento", StringComparison.OrdinalIgnoreCase) &&
            retrySuccess.LastInstalledUpdate == "KB5000001 prueba" &&
            retrySuccess.LastInstalledAtUtc == new DateTimeOffset(2026, 12, 12, 10, 0, 0, TimeSpan.Zero),
            retrySuccess.Summary);

        var twoAttemptsSameKb = Diagnose(SnapshotWith(
            WindowsUpdateFixtures.Failure(20, "2026-12-10T10:00:00Z", "KB5000001 prueba", 0x80070070),
            WindowsUpdateFixtures.Failure(20, "2026-12-11T10:00:00Z", "KB5000001 prueba", 0x80070070)));
        Check(
            "WU diagnóstico: dos intentos fallidos de la misma KB → crónico (rojo)",
            twoAttemptsSameKb.Pattern == UpdateFailurePattern.Chronic &&
            twoAttemptsSameKb.TrafficLight == UpdateTrafficLight.Critical &&
            twoAttemptsSameKb.Cause == UpdateFailureCause.NoSpace &&
            twoAttemptsSameKb.FailedAttemptCount == 2 &&
            twoAttemptsSameKb.Summary.Contains("crónic", StringComparison.OrdinalIgnoreCase),
            twoAttemptsSameKb.Summary);

        var sameErrorTwoKbs = Diagnose(SnapshotWith(
            WindowsUpdateFixtures.Failure(20, "2026-12-10T10:00:00Z", "KB5000001 prueba", 0x80073712),
            WindowsUpdateFixtures.Failure(20, "2026-12-11T10:00:00Z", "KB5000002 prueba", 0x80073712)));
        Check(
            "WU diagnóstico: mismo error en 2+ KB distintas → crónico",
            sameErrorTwoKbs.Pattern == UpdateFailurePattern.Chronic &&
            sameErrorTwoKbs.AffectedKbs.Count == 2 &&
            sameErrorTwoKbs.Cause == UpdateFailureCause.Corruption,
            sameErrorTwoKbs.Summary);

        var distinctErrors = Diagnose(SnapshotWith(
            WindowsUpdateFixtures.Failure(20, "2026-12-10T10:00:00Z", "KB5000001 prueba", 0x80073712),
            WindowsUpdateFixtures.Failure(20, "2026-12-11T10:00:00Z", "KB5000002 prueba", 0x8024402C)));
        Check(
            "WU diagnóstico: dos KB distintas con errores distintos y una vez cada una → puntual",
            distinctErrors.Pattern == UpdateFailurePattern.Isolated,
            distinctErrors.Summary);

        var factsStale = WindowsUpdateFixtures.GoodFacts() with
        {
            LastBuildUpdatedAtUtc = WindowsUpdateFixtures.Now.AddDays(-25),
        };
        var stale = Diagnose(new WindowsUpdateSnapshot
        {
            Events = new[]
            {
                WindowsUpdateFixtures.Failure(20, "2026-12-10T10:00:00Z", "KB5000001 prueba", 0x800F081F),
            },
            Availability = new WindowsUpdateSourceAvailability { EventLogRead = true },
            Facts = factsStale,
        });
        Check(
            "WU diagnóstico: build parado más de 21 días con un fallo → crónico",
            stale.Pattern == UpdateFailurePattern.Chronic &&
            stale.BuildStale &&
            stale.BuildAgeDays == 25,
            $"age={stale.BuildAgeDays} stale={stale.BuildStale}");

        var factsAt21 = WindowsUpdateFixtures.GoodFacts() with
        {
            LastBuildUpdatedAtUtc = WindowsUpdateFixtures.Now.AddDays(-21),
        };
        var factsAt22 = WindowsUpdateFixtures.GoodFacts() with
        {
            LastBuildUpdatedAtUtc = WindowsUpdateFixtures.Now.AddDays(-22),
        };
        var at21 = Diagnose(new WindowsUpdateSnapshot
        {
            Events = new[]
            {
                WindowsUpdateFixtures.Failure(20, "2026-12-10T10:00:00Z", "KB5000001 prueba", 0x800F081F),
            },
            Availability = new WindowsUpdateSourceAvailability { EventLogRead = true },
            Facts = factsAt21,
        });
        var at22 = Diagnose(new WindowsUpdateSnapshot
        {
            Events = new[]
            {
                WindowsUpdateFixtures.Failure(20, "2026-12-10T10:00:00Z", "KB5000001 prueba", 0x800F081F),
            },
            Availability = new WindowsUpdateSourceAvailability { EventLogRead = true },
            Facts = factsAt22,
        });
        Check(
            "WU diagnóstico: el umbral de build parado es estrictamente > 21 días",
            !at21.BuildStale && at21.Pattern == UpdateFailurePattern.Isolated &&
            at22.BuildStale && at22.Pattern == UpdateFailurePattern.Chronic,
            $"21={at21.BuildAgeDays}/{at21.Pattern} 22={at22.BuildAgeDays}/{at22.Pattern}");

        // Caso real completo
        var realDiagnosis = Diagnose(WindowsUpdateFixtures.RealCaseSnapshot());
        Check(
            "WU caso real: crónico con 0x800736B3 y las 3 KB afectadas",
            realDiagnosis.Pattern == UpdateFailurePattern.Chronic &&
            realDiagnosis.TrafficLight == UpdateTrafficLight.Critical &&
            realDiagnosis.RepeatedErrorCode == 0x800736B3 &&
            realDiagnosis.RepeatedErrorText == "0x800736B3" &&
            realDiagnosis.AffectedKbs.SequenceEqual(new[] { "KB5132057", "KB5135566", "KB5143899" }) &&
            realDiagnosis.FailedAttemptCount == 5 &&
            realDiagnosis.Cause == UpdateFailureCause.ComponentStoreMissingOrOrphan,
            $"pattern={realDiagnosis.Pattern} kbs={string.Join(",", realDiagnosis.AffectedKbs)} n={realDiagnosis.FailedAttemptCount}");

        Check(
            "WU caso real: nombra el paquete RollupFix huérfano .9974 y su estado 32",
            realDiagnosis.OrphanPackageName == WindowsUpdateFixtures.OrphanPackage &&
            realDiagnosis.OrphanPackageState == 32 &&
            realDiagnosis.OrphanPackageVersion == "26100.9974.1.23",
            $"{realDiagnosis.OrphanPackageName} estado={realDiagnosis.OrphanPackageState}");

        Check(
            "WU caso real: extrae versión y TLC de la primera línea CSI (F) de CbsPersist",
            realDiagnosis.CsiFaultLine == WindowsUpdateFixtures.CsiFaultLine &&
            realDiagnosis.CsiFaultVersion == "10.0.26100.9974" &&
            realDiagnosis.CsiFaultTlc ==
                "microsoft-w..-deployment_31bf3856ad364e35_10.0.26100.9974_fccdcae9a06219bf",
            realDiagnosis.CsiFaultVersion ?? "(null)");

        Check(
            "WU caso real: el resumen enlaza crónico, causa, paquete y resto .9974",
            realDiagnosis.Summary.Contains("crónic", StringComparison.OrdinalIgnoreCase) &&
            realDiagnosis.Summary.Contains("KB5132057", StringComparison.Ordinal) &&
            realDiagnosis.Summary.Contains("KB5135566", StringComparison.Ordinal) &&
            realDiagnosis.Summary.Contains("KB5143899", StringComparison.Ordinal) &&
            realDiagnosis.Summary.Contains("0x800736B3", StringComparison.Ordinal) &&
            realDiagnosis.Summary.Contains(WindowsUpdateFixtures.OrphanPackage, StringComparison.Ordinal) &&
            realDiagnosis.Summary.Contains(".9974", StringComparison.Ordinal),
            realDiagnosis.Summary);

        Check(
            "WU caso real: evidencias de Código, Paquetes CBS y CbsPersist, sin parcial",
            realDiagnosis.Evidence.Any(item => item.Source == "Codigo") &&
            realDiagnosis.Evidence.Any(item =>
                item.Source == "Paquetes CBS" &&
                item.Text.Contains(WindowsUpdateFixtures.OrphanPackage, StringComparison.Ordinal) &&
                item.Text.Contains("Install Pending", StringComparison.Ordinal)) &&
            realDiagnosis.Evidence.Any(item =>
                item.Source == "CbsPersist" &&
                item.Text.Contains("10.0.26100.9974", StringComparison.Ordinal)) &&
            !realDiagnosis.IsPartial &&
            realDiagnosis.Notes.Count == 0,
            string.Join(" | ", realDiagnosis.Evidence.Select(item => item.Source + ":" + item.Text)));

        var realLast = realDiagnosis.LastInstalledUpdate;
        Check(
            "WU caso real: última actualización instalada y último fallo salen del historial",
            realLast == WindowsUpdateFixtures.TitleDefender &&
            realDiagnosis.LastInstalledAtUtc == new DateTimeOffset(2026, 12, 17, 1, 9, 54, TimeSpan.Zero) &&
            realDiagnosis.LastFailureAtUtc == new DateTimeOffset(2026, 12, 17, 1, 17, 26, TimeSpan.Zero) &&
            realDiagnosis.CurrentBuild == "26300.9818",
            $"{realLast} {realDiagnosis.LastFailureAtUtc:o}");

        var eventLogOnly = Diagnose(WindowsUpdateFixtures.RealCaseSnapshot(
            includeEventLog: true,
            includeReporting: false));
        Check(
            "WU degradación: solo EventLog sigue detectando crónico y marca parcial",
            eventLogOnly.Pattern == UpdateFailurePattern.Chronic &&
            eventLogOnly.OrphanPackageName == WindowsUpdateFixtures.OrphanPackage &&
            eventLogOnly.IsPartial &&
            eventLogOnly.Notes.Any(note =>
                note.Contains("Historial parcial", StringComparison.OrdinalIgnoreCase) &&
                note.Contains("registro de eventos", StringComparison.OrdinalIgnoreCase)),
            string.Join(" | ", eventLogOnly.Notes));

        var reportingOnly = Diagnose(WindowsUpdateFixtures.RealCaseSnapshot(
            includeEventLog: false,
            includeReporting: true));
        Check(
            "WU degradación: solo ReportingEvents sigue detectando crónico y marca parcial",
            reportingOnly.Pattern == UpdateFailurePattern.Chronic &&
            reportingOnly.AffectedKbs.SequenceEqual(new[] { "KB5132057", "KB5135566", "KB5143899" }) &&
            reportingOnly.OrphanPackageName == WindowsUpdateFixtures.OrphanPackage &&
            reportingOnly.IsPartial &&
            reportingOnly.Notes.Any(note =>
                note.Contains("ReportingEvents.log", StringComparison.OrdinalIgnoreCase)),
            string.Join(" | ", reportingOnly.Notes));

        var noEvidence = Diagnose(WindowsUpdateFixtures.RealCaseSnapshot(
            includePackagesAndCsi: false));
        Check(
            "WU degradación: sin CBS/paquetes mantiene la causa pero no inventa paquete ni resto",
            noEvidence.Pattern == UpdateFailurePattern.Chronic &&
            noEvidence.Cause == UpdateFailureCause.ComponentStoreMissingOrOrphan &&
            noEvidence.OrphanPackageName is null &&
            noEvidence.CsiFaultLine is null &&
            noEvidence.CsiFaultVersion is null &&
            noEvidence.IsPartial &&
            noEvidence.Notes.Any(note => note.Contains("paquetes CBS", StringComparison.OrdinalIgnoreCase)) &&
            noEvidence.Notes.Any(note => note.Contains("CbsPersist", StringComparison.OrdinalIgnoreCase)) &&
            !noEvidence.Evidence.Any(item => item.Text.Contains(WindowsUpdateFixtures.OrphanPackage, StringComparison.Ordinal)) &&
            noEvidence.Summary.Contains("crónic", StringComparison.OrdinalIgnoreCase),
            string.Join(" | ", noEvidence.Notes));

        var packagesHealthy = WindowsUpdateFixtures.RealCaseSnapshot() with
        {
            RollupFixPackages = new[]
            {
                new ServicingPackageInfo
                {
                    Name = WindowsUpdateFixtures.InstalledPackage,
                    CurrentState = 64,
                    Version = "26100.10248.1.23",
                },
            },
            Availability = new WindowsUpdateSourceAvailability
            {
                EventLogRead = true,
                ReportingEventsRead = true,
                PackagesRead = true,
                CbsPersistRead = true,
            },
        };
        var healthyDiagnosis = Diagnose(packagesHealthy);
        Check(
            "WU diagnóstico: si no hay RollupFix anómalo lo dice sin inventar paquete",
            healthyDiagnosis.OrphanPackageName is null &&
            healthyDiagnosis.Evidence.Any(item =>
                item.Text.Contains("ninguno en estado anomalo", StringComparison.OrdinalIgnoreCase)) &&
            healthyDiagnosis.CsiFaultVersion == "10.0.26100.9974",
            string.Join(" | ", healthyDiagnosis.Evidence.Select(item => item.Text)));

        var unknownCode = Diagnose(SnapshotWith(
            WindowsUpdateFixtures.Failure(20, "2026-12-10T10:00:00Z", "KB5000001 prueba", 0x8007FFFF),
            WindowsUpdateFixtures.Failure(20, "2026-12-11T10:00:00Z", "KB5000002 prueba", 0x8007FFFF)));
        Check(
            "WU diagnóstico: código no catalogado → causa Unknown y texto honesto",
            unknownCode.Pattern == UpdateFailurePattern.Chronic &&
            unknownCode.Cause == UpdateFailureCause.Unknown &&
            unknownCode.CauseDescription.Contains("no catalogado", StringComparison.OrdinalIgnoreCase) &&
            unknownCode.Summary.Contains("0x8007FFFF", StringComparison.Ordinal),
            unknownCode.Summary);

        var noCode = Diagnose(SnapshotWith(
            WindowsUpdateFixtures.Failure(20, "2026-12-10T10:00:00Z", "KB5000001 prueba", null),
            WindowsUpdateFixtures.Failure(20, "2026-12-11T10:00:00Z", "KB5000001 prueba", null)));
        Check(
            "WU diagnóstico: fallos sin código no revientan y quedan como causa Unknown",
            noCode.Pattern == UpdateFailurePattern.Chronic &&
            noCode.RepeatedErrorCode is null &&
            noCode.RepeatedErrorText is null &&
            noCode.Cause == UpdateFailureCause.Unknown,
            noCode.Summary);

        var repeatedMap = Diagnose(SnapshotWith(
            WindowsUpdateFixtures.Failure(20, "2026-12-10T10:00:00Z", "KB5000001 prueba", 0x80070070),
            WindowsUpdateFixtures.Failure(20, "2026-12-11T10:00:00Z", "KB5000002 prueba", 0x800F081F),
            WindowsUpdateFixtures.Failure(20, "2026-12-12T10:00:00Z", "KB5000003 prueba", 0x800F081F)));
        Check(
            "WU diagnóstico: el error repetido es el más frecuente",
            repeatedMap.RepeatedErrorCode == 0x800F081F &&
            repeatedMap.Cause == UpdateFailureCause.SourceNotFound &&
            repeatedMap.AffectedKbs.Count == 3,
            repeatedMap.Summary);

        var noSpaceEvidence = Diagnose(new WindowsUpdateSnapshot
        {
            Events = new[]
            {
                WindowsUpdateFixtures.Failure(20, "2026-12-10T10:00:00Z", "KB5000001 prueba", 0x80070070),
                WindowsUpdateFixtures.Failure(20, "2026-12-11T10:00:00Z", "KB5000001 prueba", 0x80070070),
            },
            Availability = new WindowsUpdateSourceAvailability { EventLogRead = true },
            Facts = WindowsUpdateFixtures.GoodFacts() with { SystemDriveFreeBytes = 512L * 1024 * 1024 },
        });
        Check(
            "WU evidencia: 0x80070070 adjunta el espacio libre real sin inventarlo",
            noSpaceEvidence.Cause == UpdateFailureCause.NoSpace &&
            noSpaceEvidence.Evidence.Any(item =>
                item.Source == "Disco" && item.Text.Contains("MB", StringComparison.Ordinal)),
            string.Join(" | ", noSpaceEvidence.Evidence.Select(item => item.Text)));

        var winReEvidence = Diagnose(new WindowsUpdateSnapshot
        {
            Events = new[]
            {
                WindowsUpdateFixtures.Failure(20, "2026-12-10T10:00:00Z", "KB5000001 prueba", 0x800F0922),
                WindowsUpdateFixtures.Failure(20, "2026-12-11T10:00:00Z", "KB5000001 prueba", 0x800F0922),
            },
            Availability = new WindowsUpdateSourceAvailability { EventLogRead = true },
            Facts = WindowsUpdateFixtures.GoodFacts() with { WinRePresent = false },
        });
        Check(
            "WU evidencia: 0x800F0922 adjunta el estado de WinRE",
            winReEvidence.Cause == UpdateFailureCause.SystemPartitionOrWinRe &&
            winReEvidence.Evidence.Any(item =>
                item.Source == "WinRE" && item.Text.Contains("no detectado", StringComparison.OrdinalIgnoreCase)),
            string.Join(" | ", winReEvidence.Evidence.Select(item => item.Text)));

        var fullAvailability = new WindowsUpdateSourceAvailability
        {
            EventLogRead = true,
            ReportingEventsRead = true,
        };
        var partiallyAppliedNoReboot = Diagnose(new WindowsUpdateSnapshot
        {
            Events = new[]
            {
                WindowsUpdateFixtures.Failure(20, "2026-12-10T10:00:00Z", "KB5000001 prueba", 0x80242016),
                WindowsUpdateFixtures.Failure(20, "2026-12-11T10:00:00Z", "KB5000001 prueba", 0x80242016),
            },
            Availability = fullAvailability,
            Facts = WindowsUpdateFixtures.GoodFacts() with { PendingReboot = null },
        });
        Check(
            "WU evidencia: PartiallyApplied sin dato de reinicio añade nota y marca parcial",
            partiallyAppliedNoReboot.Cause == UpdateFailureCause.PartiallyApplied &&
            partiallyAppliedNoReboot.IsPartial &&
            partiallyAppliedNoReboot.Notes.Any(note =>
                note.Contains("reinicio", StringComparison.OrdinalIgnoreCase)) &&
            !partiallyAppliedNoReboot.Evidence.Any(item => item.Source == "Reinicio"),
            string.Join(" | ", partiallyAppliedNoReboot.Notes));

        var networkNoServices = Diagnose(new WindowsUpdateSnapshot
        {
            Events = new[]
            {
                WindowsUpdateFixtures.Failure(20, "2026-12-10T10:00:00Z", "KB5000001 prueba", 0x8024402C),
                WindowsUpdateFixtures.Failure(20, "2026-12-11T10:00:00Z", "KB5000001 prueba", 0x8024402C),
            },
            Availability = fullAvailability,
            Facts = WindowsUpdateFixtures.GoodFacts() with
            {
                UpdateServices = Array.Empty<WindowsUpdateServiceState>(),
            },
        });
        Check(
            "WU evidencia: NetworkDownload sin datos de servicios añade nota y marca parcial",
            networkNoServices.Cause == UpdateFailureCause.NetworkDownload &&
            networkNoServices.IsPartial &&
            networkNoServices.Notes.Any(note =>
                note.Contains("servicios", StringComparison.OrdinalIgnoreCase)) &&
            !networkNoServices.Evidence.Any(item => item.Source == "Servicios"),
            string.Join(" | ", networkNoServices.Notes));

        var networkUnknownServices = Diagnose(new WindowsUpdateSnapshot
        {
            Events = new[]
            {
                WindowsUpdateFixtures.Failure(20, "2026-12-10T10:00:00Z", "KB5000001 prueba", 0x8024402C),
                WindowsUpdateFixtures.Failure(20, "2026-12-11T10:00:00Z", "KB5000001 prueba", 0x8024402C),
            },
            Availability = fullAvailability,
            Facts = WindowsUpdateFixtures.GoodFacts() with
            {
                UpdateServices = new[]
                {
                    new WindowsUpdateServiceState { Name = "wuauserv", Running = null },
                    new WindowsUpdateServiceState { Name = "bits", Running = true },
                    new WindowsUpdateServiceState { Name = "cryptsvc", Running = true },
                },
            },
        });
        Check(
            "WU evidencia: NetworkDownload con servicios sin datos también marca parcial",
            networkUnknownServices.Cause == UpdateFailureCause.NetworkDownload &&
            networkUnknownServices.IsPartial &&
            networkUnknownServices.Notes.Any(note =>
                note.Contains("sin datos", StringComparison.OrdinalIgnoreCase) ||
                note.Contains("parcial", StringComparison.OrdinalIgnoreCase)),
            string.Join(" | ", networkUnknownServices.Notes));
    }

    private static WindowsUpdateDiagnosisReport Diagnose(WindowsUpdateSnapshot snapshot)
    {
        return WindowsUpdateDiagnosis.Analyze(snapshot, WindowsUpdateFixtures.Now);
    }

    private static WindowsUpdateSnapshot SnapshotWith(params WindowsUpdateEvent[] events)
    {
        return new WindowsUpdateSnapshot
        {
            Events = events,
            Availability = new WindowsUpdateSourceAvailability { EventLogRead = true },
            Facts = WindowsUpdateFixtures.GoodFacts(),
        };
    }

    // -----------------------------------------------------------------
    // Prerrequisitos
    // -----------------------------------------------------------------
    private static void RunPrerequisites(Action<string, bool, string?> check)
    {
        void Check(string name, bool condition, string? detail = null) =>
            check(name, condition, detail);

        var good = UpdatePrerequisitesEvaluator.Evaluate(WindowsUpdateFixtures.GoodFacts());
        Check(
            "WU prerequisitos: orden fijo de los 6 elementos",
            good.Items.Select(item => item.Id).SequenceEqual(new[]
            {
                "space", "servicing-stack", "winre", "reboot", "services", "cache",
            }),
            string.Join(",", good.Items.Select(item => item.Id)));

        var space = Item(good, "space");
        Check(
            "WU prerequisitos: 80 GB libres → space Ok con detalle en GB",
            space.Status == UpdatePrerequisiteStatus.Ok &&
            space.Detail.Contains("GB", StringComparison.Ordinal));

        var lowSpace = Item(
            UpdatePrerequisitesEvaluator.Evaluate(
                WindowsUpdateFixtures.GoodFacts() with { SystemDriveFreeBytes = 5L * 1024 * 1024 * 1024 }),
            "space");
        var criticalSpace = Item(
            UpdatePrerequisitesEvaluator.Evaluate(
                WindowsUpdateFixtures.GoodFacts() with { SystemDriveFreeBytes = 1024L * 1024 * 1024 }),
            "space");
        var unknownSpace = Item(
            UpdatePrerequisitesEvaluator.Evaluate(
                WindowsUpdateFixtures.GoodFacts() with { SystemDriveFreeBytes = null }),
            "space");
        Check(
            "WU prerequisitos: espacio 5 GB avisa, 1 GB falta y null es sin datos",
            lowSpace.Status == UpdatePrerequisiteStatus.Warning &&
            criticalSpace.Status == UpdatePrerequisiteStatus.Missing &&
            unknownSpace.Status == UpdatePrerequisiteStatus.Unknown &&
            unknownSpace.Detail.Contains("Sin datos", StringComparison.OrdinalIgnoreCase),
            $"{lowSpace.Status}/{criticalSpace.Status}/{unknownSpace.Status}");

        var stack = Item(good, "servicing-stack");
        var stackUnknownVersion = Item(
            UpdatePrerequisitesEvaluator.Evaluate(
                WindowsUpdateFixtures.GoodFacts() with { ServicingStackVersion = null }),
            "servicing-stack");
        var stackBelow = Item(
            UpdatePrerequisitesEvaluator.Evaluate(
                WindowsUpdateFixtures.GoodFacts() with { RequiredServicingStackVersion = "10.0.26300.9999" }),
            "servicing-stack");
        var stackOk = Item(
            UpdatePrerequisitesEvaluator.Evaluate(
                WindowsUpdateFixtures.GoodFacts() with { RequiredServicingStackVersion = "10.0.26100.7000" }),
            "servicing-stack");
        Check(
            "WU prerequisitos: servicing stack distingue sin datos, por debajo y por encima del mínimo",
            stack.Status == UpdatePrerequisiteStatus.Unknown &&
            stack.Detail.Contains("Sin minimo", StringComparison.OrdinalIgnoreCase) &&
            stackUnknownVersion.Status == UpdatePrerequisiteStatus.Unknown &&
            stackBelow.Status == UpdatePrerequisiteStatus.Missing &&
            stackOk.Status == UpdatePrerequisiteStatus.Ok,
            $"{stack.Status}/{stackUnknownVersion.Status}/{stackBelow.Status}/{stackOk.Status}");

        var winRe = Item(good, "winre");
        var winReMissing = Item(
            UpdatePrerequisitesEvaluator.Evaluate(
                WindowsUpdateFixtures.GoodFacts() with { WinRePresent = false }),
            "winre");
        var winReUnknown = Item(
            UpdatePrerequisitesEvaluator.Evaluate(
                WindowsUpdateFixtures.GoodFacts() with { WinRePresent = null }),
            "winre");
        Check(
            "WU prerequisitos: WinRE presente, ausente y sin datos son estados distintos",
            winRe.Status == UpdatePrerequisiteStatus.Ok &&
            winReMissing.Status == UpdatePrerequisiteStatus.Missing &&
            winReUnknown.Status == UpdatePrerequisiteStatus.Unknown);

        var reboot = Item(
            UpdatePrerequisitesEvaluator.Evaluate(
                WindowsUpdateFixtures.GoodFacts() with { PendingReboot = true }),
            "reboot");
        var rebootUnknown = Item(
            UpdatePrerequisitesEvaluator.Evaluate(
                WindowsUpdateFixtures.GoodFacts() with { PendingReboot = null }),
            "reboot");
        Check(
            "WU prerequisitos: reinicio pendiente avisa; sin dato es Unknown",
            reboot.Status == UpdatePrerequisiteStatus.Warning &&
            reboot.Detail.Contains("reinicio", StringComparison.OrdinalIgnoreCase) &&
            rebootUnknown.Status == UpdatePrerequisiteStatus.Unknown &&
            Item(good, "reboot").Status == UpdatePrerequisiteStatus.Ok);

        var stoppedServices = Item(
            UpdatePrerequisitesEvaluator.Evaluate(
                WindowsUpdateFixtures.GoodFacts() with
                {
                    UpdateServices = new[]
                    {
                        new WindowsUpdateServiceState { Name = "wuauserv", Running = false },
                        new WindowsUpdateServiceState { Name = "bits", Running = true },
                    },
                }),
            "services");
        var noServices = Item(
            UpdatePrerequisitesEvaluator.Evaluate(
                WindowsUpdateFixtures.GoodFacts() with
                {
                    UpdateServices = Array.Empty<WindowsUpdateServiceState>(),
                }),
            "services");
        Check(
            "WU prerequisitos: servicios detenidos avisan y lista vacía es sin datos",
            Item(good, "services").Status == UpdatePrerequisiteStatus.Ok &&
            stoppedServices.Status == UpdatePrerequisiteStatus.Warning &&
            stoppedServices.Detail.Contains("detenido", StringComparison.OrdinalIgnoreCase) &&
            noServices.Status == UpdatePrerequisiteStatus.Unknown);

        var partialServices = Item(
            UpdatePrerequisitesEvaluator.Evaluate(
                WindowsUpdateFixtures.GoodFacts() with
                {
                    UpdateServices = new[]
                    {
                        new WindowsUpdateServiceState { Name = "wuauserv", Running = true },
                        new WindowsUpdateServiceState { Name = "bits", Running = true },
                    },
                }),
            "services");
        var unknownServiceState = Item(
            UpdatePrerequisitesEvaluator.Evaluate(
                WindowsUpdateFixtures.GoodFacts() with
                {
                    UpdateServices = new[]
                    {
                        new WindowsUpdateServiceState { Name = "wuauserv", Running = true },
                        new WindowsUpdateServiceState { Name = "bits", Running = null },
                        new WindowsUpdateServiceState { Name = "cryptsvc", Running = true },
                    },
                }),
            "services");
        Check(
            "WU prerequisitos: ausencia de cryptsvc o estado sin datos no da services Ok parcial",
            partialServices.Status == UpdatePrerequisiteStatus.Unknown &&
            partialServices.Detail.Contains("cryptsvc", StringComparison.Ordinal) &&
            partialServices.Detail.Contains("sin datos", StringComparison.OrdinalIgnoreCase) &&
            unknownServiceState.Status == UpdatePrerequisiteStatus.Unknown &&
            unknownServiceState.Detail.Contains("bits", StringComparison.Ordinal) &&
            unknownServiceState.Detail.Contains("sin datos", StringComparison.OrdinalIgnoreCase),
            $"{partialServices.Status}: {partialServices.Detail} || " +
            $"{unknownServiceState.Status}: {unknownServiceState.Detail}");

        var cache = Item(good, "cache");
        var cacheUnknown = Item(
            UpdatePrerequisitesEvaluator.Evaluate(
                WindowsUpdateFixtures.GoodFacts() with
                {
                    SoftwareDistributionBytes = null,
                    Catroot2Bytes = null,
                }),
            "cache");
        Check(
            "WU prerequisitos: tamaño de caché informa ambos o queda sin datos",
            cache.Status == UpdatePrerequisiteStatus.Ok &&
            cache.Detail.Contains("SoftwareDistribution", StringComparison.Ordinal) &&
            cache.Detail.Contains("catroot2", StringComparison.Ordinal) &&
            cacheUnknown.Status == UpdatePrerequisiteStatus.Unknown);
    }

    private static UpdatePrerequisiteItem Item(
        WindowsUpdatePrerequisiteReport report,
        string id)
    {
        return report.Items.Single(item => item.Id == id);
    }

    // -----------------------------------------------------------------
    // Planificador
    // -----------------------------------------------------------------
    private static void RunPlanner(Action<string, bool, string?> check)
    {
        void Check(string name, bool condition, string? detail = null) =>
            check(name, condition, detail);

        var realDiagnosis = Diagnose(WindowsUpdateFixtures.RealCaseSnapshot());
        var realPlan = UpdateRepairPlanner.CreatePlan(realDiagnosis);

        Check(
            "WU plan caso real: escalera 1→2→3 en orden y empieza en Seguro",
            realPlan.Steps.Select(step => step.Level).Distinct().SequenceEqual(new[]
            {
                UpdateRepairLevel.Safe,
                UpdateRepairLevel.Repair,
                UpdateRepairLevel.Advanced,
            }) &&
            realPlan.RecommendedStartLevel == UpdateRepairLevel.Safe &&
            realPlan.RecommendedStepId == UpdateRepairStepIds.CheckDiskSpace,
            string.Join(",", realPlan.Steps.Select(step => (int)step.Level)));

        Check(
            "WU plan caso real: incluye comprobar espacio, renombrar caché, DISM, SFC, limpieza y guía WinRE",
            Contains(realPlan, UpdateRepairStepIds.CheckDiskSpace) &&
            Contains(realPlan, UpdateRepairStepIds.ResetUpdateCache) &&
            Contains(realPlan, UpdateRepairStepIds.DismCheckHealth) &&
            Contains(realPlan, UpdateRepairStepIds.DismScanHealth) &&
            Contains(realPlan, UpdateRepairStepIds.DismRestoreHealth) &&
            Contains(realPlan, UpdateRepairStepIds.SfcScanNow) &&
            Contains(realPlan, UpdateRepairStepIds.DismStartCleanup) &&
            Contains(realPlan, UpdateRepairStepIds.GuideWinReRevertPending) &&
            !Contains(realPlan, UpdateRepairStepIds.RestoreCacheBackup),
            string.Join(",", realPlan.Steps.Select(step => step.Id)));

        Check(
            "WU plan caso real: el nivel 4 es una guía informativa, no ejecutable",
            realPlan.LastResortGuide is not null &&
            realPlan.LastResortGuide.Level == UpdateRepairLevel.LastResort &&
            realPlan.LastResortGuide.InformationalOnly &&
            realPlan.LastResortGuide.Kind == UpdateRepairStepKind.Guide &&
            realPlan.LastResortGuide.Commands.Count > 0 &&
            realPlan.LastResortGuide.Commands.All(command => !command.ExecutedByApp && command.Executable is null) &&
            realPlan.FullLadder.Select(step => step.Level).Distinct().SequenceEqual(new[]
            {
                UpdateRepairLevel.Safe,
                UpdateRepairLevel.Repair,
                UpdateRepairLevel.Advanced,
                UpdateRepairLevel.LastResort,
            }),
            string.Join(",", realPlan.FullLadder.Select(step => (int)step.Level)));

        Check(
            "WU plan caso real: resumen cita niveles y la guía de último recurso",
            realPlan.Summary.Contains("1. Seguro", StringComparison.Ordinal) &&
            realPlan.Summary.Contains("2. Reparador", StringComparison.Ordinal) &&
            realPlan.Summary.Contains("3. Avanzado", StringComparison.Ordinal) &&
            realPlan.Summary.Contains("último recurso", StringComparison.OrdinalIgnoreCase) &&
            realPlan.Prerequisites.Count == realDiagnosis.Prerequisites.Items.Count,
            realPlan.Summary);

        var withBackupPlan = UpdateRepairPlanner.CreatePlan(realDiagnosis, cacheBackupAvailable: true);
        Check(
            "WU plan: si hay respaldo .old, el nivel 1 incluye restaurarlo",
            Contains(withBackupPlan, UpdateRepairStepIds.RestoreCacheBackup) &&
            Step(withBackupPlan, UpdateRepairStepIds.RestoreCacheBackup).Level == UpdateRepairLevel.Safe &&
            !Contains(realPlan, UpdateRepairStepIds.RestoreCacheBackup));

        var noDataPlan = UpdateRepairPlanner.CreatePlan(Diagnose(new WindowsUpdateSnapshot()));
        var noFailuresPlan = UpdateRepairPlanner.CreatePlan(emptyDiagnosis());
        Check(
            "WU plan: Sin datos y Sin fallos no proponen pasos ni guía",
            noDataPlan.Steps.Count == 0 &&
            noDataPlan.LastResortGuide is null &&
            noDataPlan.Summary.Contains("Sin datos", StringComparison.OrdinalIgnoreCase) &&
            noFailuresPlan.Steps.Count == 0 &&
            noFailuresPlan.LastResortGuide is null &&
            noFailuresPlan.Summary.Contains("Sin fallos", StringComparison.OrdinalIgnoreCase),
            noDataPlan.Summary + " | " + noFailuresPlan.Summary);

        var isolatedDiagnosis = Diagnose(SnapshotWith(
            WindowsUpdateFixtures.Failure(20, "2026-12-10T10:00:00Z", "KB5000001 prueba", 0x800F081F)));
        var isolatedPlan = UpdateRepairPlanner.CreatePlan(isolatedDiagnosis);
        Check(
            "WU plan: fallo puntual se limita al nivel 1 (sin DISM/SFC ni guía 4)",
            isolatedPlan.Steps.Count == 2 &&
            isolatedPlan.Steps.All(step => step.Level == UpdateRepairLevel.Safe) &&
            isolatedPlan.LastResortGuide is null &&
            isolatedPlan.Notes.Any(note => note.Contains("puntual", StringComparison.OrdinalIgnoreCase)) &&
            isolatedPlan.Summary.Contains("puntual", StringComparison.OrdinalIgnoreCase) &&
            !isolatedPlan.Summary.Contains("crónic", StringComparison.OrdinalIgnoreCase),
            isolatedPlan.Summary);

        var noSpaceDiagnosis = Diagnose(TwoFailuresSnapshot(0x80070070));
        var noSpacePlan = UpdateRepairPlanner.CreatePlan(noSpaceDiagnosis);
        Check(
            "WU plan: sin espacio se queda en nivel 1 y pide liberar espacio",
            noSpaceDiagnosis.Pattern == UpdateFailurePattern.Chronic &&
            noSpacePlan.Steps.All(step => step.Level == UpdateRepairLevel.Safe) &&
            noSpacePlan.LastResortGuide is null &&
            noSpacePlan.Notes.Any(note => note.Contains("espacio", StringComparison.OrdinalIgnoreCase)));

        var networkDiagnosis = Diagnose(TwoFailuresSnapshot(0x8024402C));
        var networkPlan = UpdateRepairPlanner.CreatePlan(networkDiagnosis);
        Check(
            "WU plan: error de red/descarga se queda en nivel 1 y no descarga nada",
            networkPlan.Steps.All(step => step.Level == UpdateRepairLevel.Safe) &&
            networkPlan.LastResortGuide is null &&
            networkPlan.Notes.Any(note => note.Contains("red", StringComparison.OrdinalIgnoreCase)));

        var sourceDiagnosis = Diagnose(TwoFailuresSnapshot(0x800F081F));
        var sourcePlan = UpdateRepairPlanner.CreatePlan(sourceDiagnosis);
        Check(
            "WU plan: origen no encontrado empieza en nivel 2 (DISM) y sigue a 3 + guía 4",
            sourceDiagnosis.Pattern == UpdateFailurePattern.Chronic &&
            sourcePlan.Steps.Select(step => step.Level).Distinct().SequenceEqual(new[]
            {
                UpdateRepairLevel.Repair,
                UpdateRepairLevel.Advanced,
            }) &&
            sourcePlan.RecommendedStartLevel == UpdateRepairLevel.Repair &&
            sourcePlan.RecommendedStepId == UpdateRepairStepIds.DismCheckHealth &&
            sourcePlan.LastResortGuide is not null,
            string.Join(",", sourcePlan.Steps.Select(step => (int)step.Level)));

        var unknownDiagnosis = Diagnose(TwoFailuresSnapshot(0x8007FFFF));
        var unknownPlan = UpdateRepairPlanner.CreatePlan(unknownDiagnosis);
        Check(
            "WU plan: causa desconocida acota a niveles 1 y 2 con guía 4",
            unknownPlan.Steps.Select(step => step.Level).Distinct().SequenceEqual(new[]
            {
                UpdateRepairLevel.Safe,
                UpdateRepairLevel.Repair,
            }) &&
            unknownPlan.LastResortGuide is not null &&
            unknownPlan.Notes.Any(note => note.Contains("niveles 1 y 2", StringComparison.OrdinalIgnoreCase)),
            string.Join(",", unknownPlan.Steps.Select(step => (int)step.Level)));

        var allSteps = realPlan.FullLadder
            .Concat(withBackupPlan.FullLadder)
            .Concat(sourcePlan.FullLadder)
            .Concat(noSpacePlan.FullLadder)
            .Concat(isolatedPlan.FullLadder)
            .ToList();
        Check(
            "WU plan: todos los pasos tienen id único, textos, duración y comandos",
            allSteps.All(step =>
                !string.IsNullOrWhiteSpace(step.Id) &&
                !string.IsNullOrWhiteSpace(step.Title) &&
                !string.IsNullOrWhiteSpace(step.Description) &&
                !string.IsNullOrWhiteSpace(step.Precondition) &&
                !string.IsNullOrWhiteSpace(step.Touches) &&
                !string.IsNullOrWhiteSpace(step.Verification) &&
                step.Estimated > TimeSpan.Zero &&
                step.Commands.Count > 0) &&
            realPlan.FullLadder.Select(step => step.Id).Distinct(StringComparer.Ordinal).Count() ==
                realPlan.FullLadder.Count,
            string.Join(",", allSteps.Select(step => step.Id).Distinct()));

        var forbidden = new[]
        {
            "reg add", "reg.exe", "set-itemproperty", "new-itemproperty", "powershell",
            "invoke-webrequest", "curl", "wget", "bitsadmin", "start-bitstransfer",
            "wuauclt", "usoclient", "/resetbase", "download", "auservice",
        };
        var allCommands = realPlan.FullLadder
            .Concat(withBackupPlan.FullLadder)
            .SelectMany(step => step.Commands)
            .ToList();
        Check(
            "WU plan: ningún comando toca políticas/registro de WU, descarga ni usa shell",
            allCommands.All(command =>
                !forbidden.Any(bad =>
                    (command.Display + " " + command.Arguments)
                        .Contains(bad, StringComparison.OrdinalIgnoreCase))),
            string.Join(" | ", allCommands
                .Select(command => command.Display)
                .Where(display => forbidden.Any(bad =>
                    display.Contains(bad, StringComparison.OrdinalIgnoreCase)))));

        var scCommands = realPlan.FullLadder
            .Concat(withBackupPlan.FullLadder.Where(step =>
                step.Id == UpdateRepairStepIds.RestoreCacheBackup))
            .SelectMany(step => step.Commands)
            .Where(command => string.Equals(command.Executable, "sc.exe", StringComparison.OrdinalIgnoreCase))
            .ToList();
        Check(
            "WU plan: sc.exe solo para stop/start de wuauserv, bits y cryptsvc",
            scCommands.Count == 12 &&
            scCommands.All(command =>
                (command.Arguments.StartsWith("stop \"", StringComparison.Ordinal) ||
                 command.Arguments.StartsWith("start \"", StringComparison.Ordinal)) &&
                new[] { "wuauserv", "bits", "cryptsvc" }.Any(service =>
                    command.Arguments.EndsWith($"\"{service}\"", StringComparison.Ordinal))),
            string.Join(" | ", scCommands.Select(command => command.Arguments)));

        var healthSteps = realPlan.Steps
            .Where(step => step.Kind == UpdateRepairStepKind.HealthCommand)
            .ToList();
        Check(
            "WU plan: los pasos DISM/SFC reutilizan argumentos exactos del catálogo de Salud",
            healthSteps.Count == 5 &&
            healthSteps.All(step =>
            {
                if (!HealthCommandCatalog.TryGet(step.HealthCommandId, out var health))
                {
                    return false;
                }

                var command = step.Commands.Single();
                var executable = step.HealthCommandId == HealthCommandCatalog.SfcScanNow ? "sfc.exe" : "dism.exe";
                return health.RequiresAdmin == step.RequiresAdmin &&
                    step.RequiresAdmin &&
                    command.Executable == executable &&
                    command.Arguments == Environment.ExpandEnvironmentVariables(health.Arguments) &&
                    command.Display == executable + " " + Environment.ExpandEnvironmentVariables(health.Arguments);
            }),
            string.Join(" | ", healthSteps.Select(step => step.Commands.Single().Display)));

        var cleanup = Step(realPlan, UpdateRepairStepIds.DismStartCleanup);
        var winReGuide = Step(realPlan, UpdateRepairStepIds.GuideWinReRevertPending);
        Check(
            "WU plan: limpieza es riesgo Importante y WinRE es guía no ejecutable sin admin",
            cleanup.Risk == UpdateRepairRisk.Important &&
            cleanup.Level == UpdateRepairLevel.Advanced &&
            winReGuide.InformationalOnly &&
            !winReGuide.RequiresAdmin &&
            winReGuide.Commands.All(command => !command.ExecutedByApp) &&
            winReGuide.Commands.Any(command =>
                command.Display.Contains("/RevertPendingActions", StringComparison.Ordinal)));

        Check(
            "WU plan: expansión acotada (máximo 12 pasos accionables por plan)",
            new[]
            {
                realPlan, withBackupPlan, sourcePlan, unknownPlan, isolatedPlan, noSpacePlan, networkPlan,
            }.All(plan => plan.Steps.Count <= 12 && plan.Steps.All(step => (int)step.Level <= 3)),
            string.Join(",", new[] { realPlan, withBackupPlan, sourcePlan }.Select(plan => plan.Steps.Count)));
    }

    private static WindowsUpdateDiagnosisReport emptyDiagnosis()
    {
        return Diagnose(new WindowsUpdateSnapshot
        {
            Availability = new WindowsUpdateSourceAvailability { EventLogRead = true },
            Facts = WindowsUpdateFixtures.GoodFacts(),
        });
    }

    private static WindowsUpdateSnapshot TwoFailuresSnapshot(uint errorCode)
    {
        return SnapshotWith(
            WindowsUpdateFixtures.Failure(20, "2026-12-10T10:00:00Z", "KB5000001 prueba", errorCode),
            WindowsUpdateFixtures.Failure(20, "2026-12-11T10:00:00Z", "KB5000001 prueba", errorCode));
    }

    private static bool Contains(UpdateRepairPlan plan, string stepId)
    {
        return plan.Steps.Any(step => step.Id == stepId);
    }

    private static UpdateRepairStep Step(UpdateRepairPlan plan, string stepId)
    {
        return plan.Steps.Single(step => step.Id == stepId);
    }

    // -----------------------------------------------------------------
    // Catálogo de pasos y lista blanca
    // -----------------------------------------------------------------
    private static void RunStepCatalog(Action<string, bool, string?> check)
    {
        void Check(string name, bool condition, string? detail = null) =>
            check(name, condition, detail);

        var ids = UpdateRepairStepCatalog.ExecutableIds;
        Check(
            "WU catálogo: 8 ids ejecutables únicos y ninguna guía en la lista blanca",
            ids.Count == 8 &&
            ids.Distinct(StringComparer.OrdinalIgnoreCase).Count() == ids.Count &&
            !ids.Contains(UpdateRepairStepIds.GuideWinReRevertPending, StringComparer.OrdinalIgnoreCase) &&
            !ids.Contains(UpdateRepairStepIds.GuideInPlaceUpgrade, StringComparer.OrdinalIgnoreCase),
            string.Join(",", ids));

        Check(
            "WU catálogo: TryGetExecutable resuelve los 8 ids y no distingue mayúsculas",
            ids.All(id =>
                UpdateRepairStepCatalog.TryGetExecutable(id, out var step, null) &&
                step.Id == id &&
                step.Commands.Count > 0 &&
                !step.InformationalOnly &&
                step.Kind != UpdateRepairStepKind.Guide) &&
            UpdateRepairStepCatalog.TryGetExecutable("WU-RESET-CACHE", out var upperStep, null) &&
            upperStep.Id == UpdateRepairStepIds.ResetUpdateCache);

        Check(
            "WU catálogo: rechaza guías, ids inventados, en blanco o null",
            !UpdateRepairStepCatalog.TryGetExecutable(UpdateRepairStepIds.GuideWinReRevertPending, out _, null) &&
            !UpdateRepairStepCatalog.TryGetExecutable(UpdateRepairStepIds.GuideInPlaceUpgrade, out _, null) &&
            !UpdateRepairStepCatalog.TryGetExecutable("wu-formatear", out _, null) &&
            !UpdateRepairStepCatalog.TryGetExecutable(" wu-reset-cache", out _, null) &&
            !UpdateRepairStepCatalog.TryGetExecutable("   ", out _, null) &&
            !UpdateRepairStepCatalog.TryGetExecutable(null, out _, null) &&
            !UpdateRepairStepCatalog.IsExecutable(UpdateRepairStepIds.GuideInPlaceUpgrade) &&
            UpdateRepairStepCatalog.IsExecutable(UpdateRepairStepIds.ResetUpdateCache));

        Check(
            "WU catálogo: solo comprobar espacio va sin admin; el resto exige administrador",
            UpdateRepairStepCatalog.TryGetExecutable(UpdateRepairStepIds.CheckDiskSpace, out var checkSpace, null) &&
            !checkSpace.RequiresAdmin &&
            ids.Where(id => id != UpdateRepairStepIds.CheckDiskSpace).All(id =>
                UpdateRepairStepCatalog.TryGetExecutable(id, out var step, null) && step.RequiresAdmin));

        Check(
            "WU catálogo: Create reconoce las dos guías informativas",
            UpdateRepairStepCatalog.Create(UpdateRepairStepIds.GuideWinReRevertPending).InformationalOnly &&
            UpdateRepairStepCatalog.Create(UpdateRepairStepIds.GuideInPlaceUpgrade).InformationalOnly &&
            Throws<ArgumentException>(() => UpdateRepairStepCatalog.Create("wu-inexistente")));
    }

    // -----------------------------------------------------------------
    // CLI: parser estricto
    // -----------------------------------------------------------------
    private static void RunCliParser(Action<string, bool, string?> check)
    {
        void Check(string name, bool condition, string? detail = null) =>
            check(name, condition, detail);

        var resultPath = DefaultResultPath();
        var logPath = DefaultLogPath();

        Check(
            "WU CLI: sin argumentos no hay petición",
            WindowsUpdateCliParser.Parse(Array.Empty<string>()).Status == WindowsUpdateCliStatus.None);

        var valid = WindowsUpdateCliParser.Parse(
            new[] { "--wu-repair", "wu-reset-cache", "--result", resultPath });
        Check(
            "WU CLI: --wu-repair con id de lista blanca y --result válido",
            valid.Status == WindowsUpdateCliStatus.Valid &&
            valid.Request is { StepId: "wu-reset-cache", DryRun: false, LogPath: null } &&
            valid.Request.ResultPath.Equals(resultPath, StringComparison.OrdinalIgnoreCase) &&
            valid.Request.ResultPath.StartsWith(WindowsUpdatePaths.DefaultRoot, StringComparison.OrdinalIgnoreCase),
            valid.Error ?? valid.Status.ToString());

        var withFlags = WindowsUpdateCliParser.Parse(
            new[] { "--wu-repair", "dism-restorehealth", "--result", resultPath, "--log", logPath, "--dry-run" });
        Check(
            "WU CLI: --dry-run y --log se conservan; el id se normaliza al canónico",
            withFlags.Status == WindowsUpdateCliStatus.Valid &&
            withFlags.Request is { StepId: "dism-restorehealth", DryRun: true } &&
            withFlags.Request.LogPath == logPath,
            withFlags.Error ?? withFlags.Status.ToString());

        var upperId = WindowsUpdateCliParser.Parse(
            new[] { "--wu-repair", "WU-RESET-CACHE", "--result", resultPath });
        Check(
            "WU CLI: el id no distingue mayúsculas y se guarda el canónico",
            upperId.Status == WindowsUpdateCliStatus.Valid &&
            upperId.Request?.StepId == "wu-reset-cache",
            upperId.Error ?? upperId.Status.ToString());

        var missingResult = WindowsUpdateCliParser.Parse(new[] { "--wu-repair", "wu-reset-cache" });
        var missingRepair = WindowsUpdateCliParser.Parse(new[] { "--result", resultPath });
        Check(
            "WU CLI: faltan --result o --wu-repair → inválido con motivo",
            missingResult.Status == WindowsUpdateCliStatus.Invalid &&
            missingResult.Error?.Contains("--result", StringComparison.Ordinal) == true &&
            missingRepair.Status == WindowsUpdateCliStatus.Invalid &&
            missingRepair.Error?.Contains("--wu-repair", StringComparison.Ordinal) == true,
            (missingResult.Error ?? "") + " | " + (missingRepair.Error ?? ""));

        var unknownId = WindowsUpdateCliParser.Parse(
            new[] { "--wu-repair", "wu-formatear", "--result", resultPath });
        Check(
            "WU CLI: un id inventado se rechaza y se listan los válidos",
            unknownId.Status == WindowsUpdateCliStatus.Invalid &&
            unknownId.Error is not null &&
            unknownId.Error.Contains("desconocido", StringComparison.OrdinalIgnoreCase) &&
            unknownId.Error.Contains("wu-reset-cache", StringComparison.Ordinal),
            unknownId.Error ?? "(sin error)");

        var guideId = WindowsUpdateCliParser.Parse(
            new[] { "--wu-repair", "wu-guide-inplace-upgrade", "--result", resultPath });
        var guideWinRe = WindowsUpdateCliParser.Parse(
            new[] { "--wu-repair", "wu-guide-winre-revert", "--result", resultPath });
        Check(
            "WU CLI: las guías informativas no se pueden lanzar por CLI",
            guideId.Status == WindowsUpdateCliStatus.Invalid &&
            guideWinRe.Status == WindowsUpdateCliStatus.Invalid,
            guideId.Error ?? guideWinRe.Error ?? "(sin error)");

        var duplicateRepair = WindowsUpdateCliParser.Parse(
            new[] { "--wu-repair", "wu-reset-cache", "--wu-repair", "wu-check-space", "--result", resultPath });
        var duplicateResult = WindowsUpdateCliParser.Parse(
            new[] { "--wu-repair", "wu-reset-cache", "--result", resultPath, "--result", resultPath });
        var duplicateLog = WindowsUpdateCliParser.Parse(
            new[] { "--wu-repair", "wu-reset-cache", "--result", resultPath, "--log", logPath, "--log", logPath });
        var duplicateDryRun = WindowsUpdateCliParser.Parse(
            new[] { "--wu-repair", "wu-reset-cache", "--result", resultPath, "--dry-run", "--dry-run" });
        Check(
            "WU CLI: duplicados de --wu-repair, --result, --log y --dry-run se rechazan",
            duplicateRepair.Status == WindowsUpdateCliStatus.Invalid &&
            duplicateResult.Status == WindowsUpdateCliStatus.Invalid &&
            duplicateLog.Status == WindowsUpdateCliStatus.Invalid &&
            duplicateDryRun.Status == WindowsUpdateCliStatus.Invalid);

        var unknownFlag = WindowsUpdateCliParser.Parse(
            new[] { "--wu-repair", "wu-reset-cache", "--result", resultPath, "--force" });
        var combinedWithHealth = WindowsUpdateCliParser.Parse(
            new[] { "--wu-repair", "wu-reset-cache", "--result", resultPath, "--health", "sfc-scannow" });
        var combinedWithPlan = WindowsUpdateCliParser.Parse(
            new[] { "--wu-repair", "wu-reset-cache", "--result", resultPath, "--execute-plan", resultPath });
        Check(
            "WU CLI: argumentos desconocidos o de otros modos se rechazan",
            unknownFlag.Status == WindowsUpdateCliStatus.Invalid &&
            unknownFlag.Error?.Contains("--force", StringComparison.Ordinal) == true &&
            combinedWithHealth.Status == WindowsUpdateCliStatus.Invalid &&
            combinedWithPlan.Status == WindowsUpdateCliStatus.Invalid,
            unknownFlag.Error ?? "");

        var missingValueRepair = WindowsUpdateCliParser.Parse(
            new[] { "--wu-repair", "--result", resultPath });
        var missingValueResult = WindowsUpdateCliParser.Parse(
            new[] { "--wu-repair", "wu-reset-cache", "--result" });
        var missingValueLog = WindowsUpdateCliParser.Parse(
            new[] { "--wu-repair", "wu-reset-cache", "--result", resultPath, "--log" });
        Check(
            "WU CLI: opciones sin valor se rechazan",
            missingValueRepair.Status == WindowsUpdateCliStatus.Invalid &&
            missingValueResult.Status == WindowsUpdateCliStatus.Invalid &&
            missingValueLog.Status == WindowsUpdateCliStatus.Invalid);

        var escapePath = Path.Combine(WindowsUpdatePaths.DefaultRoot, "..", Guid.NewGuid().ToString("N") + ".json");
        var foreignPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json");
        var relativePath = Guid.NewGuid().ToString("N") + ".json";
        var nonGuidPath = Path.Combine(WindowsUpdatePaths.DefaultRoot, "resultado.json");
        var subdirPath = Path.Combine(WindowsUpdatePaths.DefaultRoot, "sub", Guid.NewGuid().ToString("N") + ".json");
        var uncPath = @"\\servidor\recurso\" + Guid.NewGuid().ToString("N") + ".json";
        Check(
            "WU CLI: rechaza rutas de resultado con .., externas, relativas, no GUID, subcarpeta o UNC",
            new[] { escapePath, foreignPath, relativePath, nonGuidPath, subdirPath, uncPath }
                .All(path => WindowsUpdateCliParser.Parse(
                    new[] { "--wu-repair", "wu-reset-cache", "--result", path })
                    .Status == WindowsUpdateCliStatus.Invalid),
            string.Join(" | ", new[] { escapePath, foreignPath, relativePath, nonGuidPath, subdirPath, uncPath }
                .Where(path => WindowsUpdateCliParser.Parse(
                    new[] { "--wu-repair", "wu-reset-cache", "--result", path })
                    .Status != WindowsUpdateCliStatus.Invalid)));

        var badLogExtension = Path.Combine(WindowsUpdatePaths.DefaultRoot, "wu-prueba.txt");
        var badLogChars = Path.Combine(WindowsUpdatePaths.DefaultRoot, "wu prueba.log");
        var badLogSubdir = Path.Combine(WindowsUpdatePaths.DefaultRoot, "sub", "wu.log");
        var badLogEscape = Path.Combine(WindowsUpdatePaths.DefaultRoot, "..", "wu.log");
        Check(
            "WU CLI: rechaza --log fuera de la carpeta, con extensión o caracteres no permitidos",
            new[] { badLogExtension, badLogChars, badLogSubdir, badLogEscape }
                .All(path => WindowsUpdateCliParser.Parse(
                    new[] { "--wu-repair", "wu-reset-cache", "--result", resultPath, "--log", path })
                    .Status == WindowsUpdateCliStatus.Invalid),
            string.Join(" | ", new[] { badLogExtension, badLogChars, badLogSubdir, badLogEscape }
                .Where(path => WindowsUpdateCliParser.Parse(
                    new[] { "--wu-repair", "wu-reset-cache", "--result", resultPath, "--log", path })
                    .Status != WindowsUpdateCliStatus.Invalid)));

        Check(
            "WU CLI: --wu-repair es obligatorio si se usa este modo",
            WindowsUpdateCliParser.Parse(new[] { "--dry-run", "--result", resultPath }).Status ==
                WindowsUpdateCliStatus.Invalid);
    }

    private static string DefaultResultPath()
    {
        return Path.Combine(
            WindowsUpdatePaths.DefaultRoot,
            Guid.NewGuid().ToString("N") + WindowsUpdateResultStore.FileExtension);
    }

    private static string DefaultLogPath()
    {
        return Path.Combine(
            WindowsUpdatePaths.DefaultRoot,
            "wu-" + Guid.NewGuid().ToString("N")[..8] + ".log");
    }

    // -----------------------------------------------------------------
    // Respaldo y restauración en árboles temporales
    // -----------------------------------------------------------------
    private static void RunBackupAndRestore(Action<string, bool, string?> check)
    {
        void Check(string name, bool condition, string? detail = null) =>
            check(name, condition, detail);

        var tempRoot = TempRoot("wu-backup-");
        try
        {
            var windowsRoot = Path.Combine(tempRoot, "Windows");
            var locations = new WindowsUpdateLocations(windowsRoot);
            var softwareDistribution = locations.SoftwareDistributionPath;
            var catroot2 = locations.Catroot2Path;
            Directory.CreateDirectory(Path.Combine(softwareDistribution, "Download"));
            Directory.CreateDirectory(catroot2);
            File.WriteAllText(Path.Combine(softwareDistribution, "Download", "a.bin"), "update-cache");
            File.WriteAllText(Path.Combine(catroot2, "cat.db"), "cat-root");

            var services = new RecordingServices();
            var fileSystem = new GuardFileSystem(new PhysicalUpdateFileSystem());
            var stampTime = new DateTimeOffset(2026, 12, 16, 20, 0, 0, TimeSpan.FromHours(-5));
            var executor = new UpdateRepairExecutor(
                healthRunner: new FakeHealthRunner(),
                serviceControl: services,
                fileSystem: fileSystem,
                locations: locations,
                isElevated: () => true,
                clock: () => stampTime,
                systemDriveFreeBytes: () => 80L * 1024 * 1024 * 1024);

            var reset = Run(executor.ExecuteAsync("wu-reset-cache", false, null, CancellationToken.None));
            var expectedSdBackup = softwareDistribution + ".old-20261216-200000";
            var expectedCatBackup = catroot2 + ".old-20261216-200000";
            Check(
                "WU respaldo: renombrar crea .old-<fecha> para SoftwareDistribution y catroot2",
                reset.Outcome == UpdateRepairOutcome.Succeeded &&
                reset.Backups.Count == 2 &&
                reset.Backups.All(item => item.Succeeded) &&
                File.Exists(Path.Combine(expectedSdBackup, "Download", "a.bin")) &&
                File.ReadAllText(Path.Combine(expectedSdBackup, "Download", "a.bin")) == "update-cache" &&
                File.Exists(Path.Combine(expectedCatBackup, "cat.db")) &&
                File.ReadAllText(Path.Combine(expectedCatBackup, "cat.db")) == "cat-root" &&
                !Directory.Exists(softwareDistribution) &&
                !Directory.Exists(catroot2),
                reset.Summary + " | " + string.Join(";", reset.Backups.Select(item => item.BackupPath)));

            Check(
                "WU respaldo: detiene y arranca wuauserv, bits y cryptsvc en orden y deja acciones registradas",
                services.Calls.SequenceEqual(new[] { "stop", "start" }) &&
                services.Stops.Count == 1 &&
                services.Stops[0].SequenceEqual(new[] { "wuauserv", "bits", "cryptsvc" }) &&
                services.Starts.Count == 1 &&
                services.Starts[0].SequenceEqual(new[] { "wuauserv", "bits", "cryptsvc" }) &&
                reset.ServiceActions.Count == 6 &&
                reset.ServiceActions.All(action => action.Succeeded),
                string.Join(",", reset.ServiceActions.Select(action => action.Action + ":" + action.ServiceName)));

            var manager = new UpdateCacheManager(fileSystem, services, locations);
            var found = manager.FindBackups();
            Check(
                "WU respaldo: FindBackups localiza los dos respaldos con su marca",
                found.Count == 2 &&
                found.Any(item =>
                    item.SourceName == "SoftwareDistribution" &&
                    item.Stamp == "20261216-200000" &&
                    item.OriginalPath == softwareDistribution) &&
                found.Any(item =>
                    item.SourceName == "catroot2" &&
                    item.Stamp == "20261216-200000"),
                string.Join(" | ", found.Select(item => item.SourceName + ":" + item.Stamp)));

            // Windows regenera SoftwareDistribution mientras tanto; restaurar no debe borrarla.
            Directory.CreateDirectory(softwareDistribution);
            File.WriteAllText(Path.Combine(softwareDistribution, "regen.bin"), "regenerado");

            var restoreTime = new DateTimeOffset(2026, 12, 16, 20, 1, 1, TimeSpan.FromHours(-5));
            var restoreExecutor = new UpdateRepairExecutor(
                healthRunner: new FakeHealthRunner(),
                serviceControl: services,
                fileSystem: fileSystem,
                locations: locations,
                isElevated: () => true,
                clock: () => restoreTime,
                systemDriveFreeBytes: () => 80L * 1024 * 1024 * 1024);

            var restore = Run(restoreExecutor.ExecuteAsync("wu-restore-cache", false, null, CancellationToken.None));
            var replaced = softwareDistribution + ".replaced-20261216-200101";
            Check(
                "WU restore: devuelve el contenido original desde .old-<fecha>",
                restore.Outcome == UpdateRepairOutcome.Succeeded &&
                File.ReadAllText(Path.Combine(softwareDistribution, "Download", "a.bin")) == "update-cache" &&
                File.ReadAllText(Path.Combine(catroot2, "cat.db")) == "cat-root" &&
                !Directory.Exists(expectedSdBackup) &&
                !Directory.Exists(expectedCatBackup),
                restore.Summary + " | " + string.Join(";", restore.Messages));

            Check(
                "WU restore: la carpeta regenerada se conserva como .replaced-<fecha>, no se borra",
                Directory.Exists(replaced) &&
                File.ReadAllText(Path.Combine(replaced, "regen.bin")) == "regenerado" &&
                restore.Backups.Count >= 3 &&
                restore.Backups.All(item => item.Succeeded),
                string.Join(";", restore.Backups.Select(item => item.OriginalPath + "->" + item.BackupPath)));

            Check(
                "WU restore: reinicia servicios alrededor de la restauración",
                services.Calls.SequenceEqual(new[] { "stop", "start", "stop", "start" }) &&
                restore.ServiceActions.Count == 6 &&
                restore.ServiceActions.All(action => action.Succeeded));

            // Restaurar sin respaldos: no toca nada.
            var emptyRoot = Path.Combine(tempRoot, "Windows-vacio");
            var emptyLocations = new WindowsUpdateLocations(emptyRoot);
            var emptyServices = new RecordingServices();
            var emptyExecutor = new UpdateRepairExecutor(
                healthRunner: new FakeHealthRunner(),
                serviceControl: emptyServices,
                fileSystem: new PhysicalUpdateFileSystem(),
                locations: emptyLocations,
                isElevated: () => true,
                clock: () => stampTime,
                systemDriveFreeBytes: () => 80L * 1024 * 1024 * 1024);
            var nothing = Run(emptyExecutor.ExecuteAsync("wu-restore-cache", false, null, CancellationToken.None));
            Check(
                "WU restore: sin respaldos devuelve NothingToRestore sin llamar a servicios",
                nothing.Outcome == UpdateRepairOutcome.NothingToRestore &&
                nothing.Messages.Any(message => message.Contains("No hay respaldos", StringComparison.OrdinalIgnoreCase)) &&
                emptyServices.Calls.Count == 0,
                nothing.Summary);

            // DryRun: comandos con fecha propuesta y cero efectos.
            var dryRoot = Path.Combine(tempRoot, "Windows-dry");
            var dryLocations = new WindowsUpdateLocations(dryRoot);
            Directory.CreateDirectory(dryLocations.SoftwareDistributionPath);
            var dryServices = new RecordingServices();
            var dryFileSystem = new ThrowingFileSystem();
            var dryExecutor = new UpdateRepairExecutor(
                healthRunner: new FakeHealthRunner(),
                serviceControl: dryServices,
                fileSystem: dryFileSystem,
                locations: dryLocations,
                isElevated: () => false,
                clock: () => stampTime,
                systemDriveFreeBytes: () => 80L * 1024 * 1024 * 1024);
            var dry = Run(dryExecutor.ExecuteAsync("wu-reset-cache", true, null, CancellationToken.None));
            Check(
                "WU DryRun: muestra comandos con la fecha propuesta sin tocar servicios ni disco",
                dry.Outcome == UpdateRepairOutcome.DryRun &&
                dry.DryRun &&
                !dry.RequiresElevation &&
                dryServices.Calls.Count == 0 &&
                dryFileSystem.Calls == 0 &&
                Directory.Exists(dryLocations.SoftwareDistributionPath),
                $"{dry.Outcome} services={dryServices.Calls.Count} fs={dryFileSystem.Calls}");

            Check(
                "WU DryRun: los comandos incluyen sc stop/start y los renombrados con .old-20261216-200000",
                dry.Commands.Count == 8 &&
                dry.Commands.Contains("sc.exe stop \"wuauserv\"") &&
                dry.Commands.Contains("sc.exe start \"cryptsvc\"") &&
                dry.Commands.Any(command =>
                    command.Contains("Renombrar", StringComparison.Ordinal) &&
                    command.Contains("SoftwareDistribution.old-20261216-200000", StringComparison.Ordinal)) &&
                dry.Commands.Any(command =>
                    command.Contains("catroot2.old-20261216-200000", StringComparison.Ordinal)) &&
                dry.Commands.All(command => !command.Contains("<fecha>", StringComparison.Ordinal)),
                string.Join(" | ", dry.Commands));

            // Sin elevación: no se toca nada.
            var realRoot = Path.Combine(tempRoot, "Windows-noelev");
            var realLocations = new WindowsUpdateLocations(realRoot);
            Directory.CreateDirectory(realLocations.SoftwareDistributionPath);
            File.WriteAllText(Path.Combine(realLocations.SoftwareDistributionPath, "x.bin"), "x");
            var noElevServices = new RecordingServices();
            var noElevExecutor = new UpdateRepairExecutor(
                healthRunner: new FakeHealthRunner(),
                serviceControl: noElevServices,
                fileSystem: new PhysicalUpdateFileSystem(),
                locations: realLocations,
                isElevated: () => false,
                clock: () => stampTime,
                systemDriveFreeBytes: () => 80L * 1024 * 1024 * 1024);
            var noElev = Run(noElevExecutor.ExecuteAsync("wu-reset-cache", false, null, CancellationToken.None));
            Check(
                "WU ejecutor: sin administrador devuelve RequiresElevation sin tocar el árbol",
                noElev.Outcome == UpdateRepairOutcome.RequiresElevation &&
                noElev.RequiresElevation &&
                noElevServices.Calls.Count == 0 &&
                Directory.Exists(realLocations.SoftwareDistributionPath) &&
                Directory.GetDirectories(realRoot).All(path => !path.Contains(".old-", StringComparison.OrdinalIgnoreCase)),
                noElev.Summary);

            // Fallo a mitad del renombrado: se informa y los servicios se arrancan igual.
            var failRoot = Path.Combine(tempRoot, "Windows-fallo");
            var failLocations = new WindowsUpdateLocations(failRoot);
            Directory.CreateDirectory(failLocations.SoftwareDistributionPath);
            Directory.CreateDirectory(failLocations.Catroot2Path);
            File.WriteAllText(Path.Combine(failLocations.Catroot2Path, "c.db"), "c");
            var failServices = new RecordingServices();
            var failFs = new GuardFileSystem(new PhysicalUpdateFileSystem())
            {
                FailSourceContaining = "catroot2",
            };
            var failExecutor = new UpdateRepairExecutor(
                healthRunner: new FakeHealthRunner(),
                serviceControl: failServices,
                fileSystem: failFs,
                locations: failLocations,
                isElevated: () => true,
                clock: () => stampTime,
                systemDriveFreeBytes: () => 80L * 1024 * 1024 * 1024);
            var failedReset = Run(failExecutor.ExecuteAsync("wu-reset-cache", false, null, CancellationToken.None));
            Check(
                "WU respaldo: si un renombrado falla, informa el error y arranca los servicios igualmente",
                failedReset.Outcome == UpdateRepairOutcome.Failed &&
                failedReset.Backups.Count == 2 &&
                failedReset.Backups[0].Succeeded &&
                !failedReset.Backups[1].Succeeded &&
                failedReset.Backups[1].Error is not null &&
                failServices.Calls.SequenceEqual(new[] { "stop", "start" }) &&
                Directory.Exists(failLocations.SoftwareDistributionPath + ".old-20261216-200000") &&
                Directory.Exists(failLocations.Catroot2Path),
                failedReset.Error ?? failedReset.Summary);

            // Colisión de nombres: no pisa un respaldo existente.
            var collisionRoot = Path.Combine(tempRoot, "Windows-colision");
            var collisionLocations = new WindowsUpdateLocations(collisionRoot);
            Directory.CreateDirectory(collisionLocations.SoftwareDistributionPath);
            var existingBackup = collisionLocations.SoftwareDistributionPath + ".old-20261216-200000";
            Directory.CreateDirectory(existingBackup);
            File.WriteAllText(Path.Combine(existingBackup, "previo.bin"), "previo");
            var collisionExecutor = new UpdateRepairExecutor(
                healthRunner: new FakeHealthRunner(),
                serviceControl: new RecordingServices(),
                fileSystem: new PhysicalUpdateFileSystem(),
                locations: collisionLocations,
                isElevated: () => true,
                clock: () => stampTime,
                systemDriveFreeBytes: () => 80L * 1024 * 1024 * 1024);
            var collision = Run(collisionExecutor.ExecuteAsync("wu-reset-cache", false, null, CancellationToken.None));
            Check(
                "WU respaldo: una colisión de marca añade sufijo -2 y conserva el respaldo previo",
                collision.Outcome == UpdateRepairOutcome.Succeeded &&
                Directory.Exists(existingBackup) &&
                File.Exists(Path.Combine(existingBackup, "previo.bin")) &&
                collision.Backups.Any(item =>
                    item.BackupPath.EndsWith(".old-20261216-200000-2", StringComparison.Ordinal)),
                string.Join(";", collision.Backups.Select(item => item.BackupPath)));

            // Comprobar espacio.
            var freeProbeCalls = 0;
            var spaceExecutor = new UpdateRepairExecutor(
                healthRunner: new FakeHealthRunner(),
                serviceControl: new RecordingServices(),
                fileSystem: new ThrowingFileSystem(),
                locations: new WindowsUpdateLocations(Path.Combine(tempRoot, "Windows-space")),
                isElevated: () => false,
                clock: () => stampTime,
                systemDriveFreeBytes: () =>
                {
                    freeProbeCalls++;
                    return 50L * 1024 * 1024 * 1024;
                });
            var spaceOk = Run(spaceExecutor.ExecuteAsync("wu-check-space", false, null, CancellationToken.None));
            var spaceDryCalls = 0;
            var spaceDryExecutor = new UpdateRepairExecutor(
                healthRunner: new FakeHealthRunner(),
                serviceControl: new RecordingServices(),
                fileSystem: new ThrowingFileSystem(),
                locations: new WindowsUpdateLocations(Path.Combine(tempRoot, "Windows-space")),
                isElevated: () => false,
                clock: () => stampTime,
                systemDriveFreeBytes: () =>
                {
                    spaceDryCalls++;
                    return null;
                });
            var spaceDry = Run(spaceDryExecutor.ExecuteAsync("wu-check-space", true, null, CancellationToken.None));
            var spaceLowExecutor = new UpdateRepairExecutor(
                healthRunner: new FakeHealthRunner(),
                serviceControl: new RecordingServices(),
                fileSystem: new ThrowingFileSystem(),
                locations: new WindowsUpdateLocations(Path.Combine(tempRoot, "Windows-space")),
                isElevated: () => false,
                clock: () => stampTime,
                systemDriveFreeBytes: () => 512L * 1024 * 1024);
            var spaceLow = Run(spaceLowExecutor.ExecuteAsync("wu-check-space", false, null, CancellationToken.None));
            var spaceMissingExecutor = new UpdateRepairExecutor(
                healthRunner: new FakeHealthRunner(),
                serviceControl: new RecordingServices(),
                fileSystem: new ThrowingFileSystem(),
                locations: new WindowsUpdateLocations(Path.Combine(tempRoot, "Windows-space")),
                isElevated: () => false,
                clock: () => stampTime,
                systemDriveFreeBytes: () => null);
            var spaceMissing = Run(spaceMissingExecutor.ExecuteAsync("wu-check-space", false, null, CancellationToken.None));
            Check(
                "WU espacio: suficiente OK, poco espacio falla, sin dato falla honesto y DryRun no sondea",
                spaceOk.Outcome == UpdateRepairOutcome.Succeeded &&
                spaceOk.Messages.Any(message => message.Contains("GB", StringComparison.Ordinal)) &&
                spaceLow.Outcome == UpdateRepairOutcome.Failed &&
                spaceMissing.Outcome == UpdateRepairOutcome.Failed &&
                (spaceMissing.Error?.Contains("Sin datos", StringComparison.OrdinalIgnoreCase) ?? false) &&
                spaceDry.Outcome == UpdateRepairOutcome.DryRun &&
                spaceDryCalls == 0 &&
                freeProbeCalls == 1,
                $"{spaceOk.Outcome}/{spaceLow.Outcome}/{spaceMissing.Outcome} dryCalls={spaceDryCalls}");
        }
        finally
        {
            DeleteTree(tempRoot);
        }

        Check("WU respaldo: el árbol temporal de respaldo queda limpio", !Directory.Exists(tempRoot));
    }

    // -----------------------------------------------------------------
    // Ejecutor: comandos de Salud con doble, sin procesos reales
    // -----------------------------------------------------------------
    private static void RunExecutor(Action<string, bool, string?> check)
    {
        void Check(string name, bool condition, string? detail = null) =>
            check(name, condition, detail);

        var runner = new FakeHealthRunner
        {
            Handler = id => new HealthExecution
            {
                CommandId = id,
                ExitCode = 0,
                Lines = new[] { "ok", "fin" },
            },
        };
        var executor = new UpdateRepairExecutor(
            healthRunner: runner,
            serviceControl: new RecordingServices(),
            fileSystem: new ThrowingFileSystem(),
            locations: WindowsUpdateLocations.Default,
            isElevated: () => true,
            clock: () => WindowsUpdateFixtures.Now,
            systemDriveFreeBytes: () => 50L * 1024 * 1024 * 1024);

        var dism = Run(executor.ExecuteAsync("dism-restorehealth", false, null, CancellationToken.None));
        Check(
            "WU ejecutor: dism-restorehealth invoca el comando de Salud por id y conserva su resultado",
            dism.Outcome == UpdateRepairOutcome.Succeeded &&
            runner.CalledIds.SequenceEqual(new[] { "dism-restorehealth" }) &&
            dism.Health is not null &&
            dism.Health.CommandId == "dism-restorehealth" &&
            dism.Health.ExitCode == 0 &&
            dism.Health.Lines.SequenceEqual(new[] { "ok", "fin" }) &&
            dism.Commands.SequenceEqual(new[] { "dism.exe /Online /Cleanup-Image /RestoreHealth" }) &&
            dism.Messages.Any(message => message.Contains("código 0", StringComparison.Ordinal)),
            dism.Summary);

        var failingRunner = new FakeHealthRunner
        {
            Handler = id => new HealthExecution
            {
                CommandId = id,
                ExitCode = 1,
                Lines = new[] { "error de prueba" },
            },
        };
        var failingExecutor = new UpdateRepairExecutor(
            healthRunner: failingRunner,
            serviceControl: new RecordingServices(),
            fileSystem: new ThrowingFileSystem(),
            locations: WindowsUpdateLocations.Default,
            isElevated: () => true,
            clock: () => WindowsUpdateFixtures.Now,
            systemDriveFreeBytes: () => null);
        var failed = Run(failingExecutor.ExecuteAsync("sfc-scannow", false, null, CancellationToken.None));
        Check(
            "WU ejecutor: un comando con código distinto de 0 queda como Failed con su Health",
            failed.Outcome == UpdateRepairOutcome.Failed &&
            failed.Error is not null &&
            failed.Error.Contains("1", StringComparison.Ordinal) &&
            failed.Health is not null &&
            failed.Health.ExitCode == 1 &&
            failed.Health.Lines.Contains("error de prueba"),
            failed.Summary);

        var elevationRunner = new FakeHealthRunner
        {
            Handler = id => new HealthExecution
            {
                CommandId = id,
                ExitCode = -1,
                RequiresElevation = true,
                Lines = new[] { "necesita administrador" },
            },
        };
        var elevationExecutor = new UpdateRepairExecutor(
            healthRunner: elevationRunner,
            serviceControl: new RecordingServices(),
            fileSystem: new ThrowingFileSystem(),
            locations: WindowsUpdateLocations.Default,
            isElevated: () => true,
            clock: () => WindowsUpdateFixtures.Now,
            systemDriveFreeBytes: () => null);
        var needsElevation = Run(elevationExecutor.ExecuteAsync("dism-checkhealth", false, null, CancellationToken.None));
        Check(
            "WU ejecutor: si el motor de Salud devuelve RequiresElevation se propaga",
            needsElevation.Outcome == UpdateRepairOutcome.RequiresElevation &&
            needsElevation.RequiresElevation);

        var notElevatedRunner = new FakeHealthRunner();
        var notElevatedExecutor = new UpdateRepairExecutor(
            healthRunner: notElevatedRunner,
            serviceControl: new RecordingServices(),
            fileSystem: new ThrowingFileSystem(),
            locations: WindowsUpdateLocations.Default,
            isElevated: () => false,
            clock: () => WindowsUpdateFixtures.Now,
            systemDriveFreeBytes: () => null);
        var blocked = Run(notElevatedExecutor.ExecuteAsync("dism-scanhealth", false, null, CancellationToken.None));
        Check(
            "WU ejecutor: sin administrador no llama al motor de Salud",
            blocked.Outcome == UpdateRepairOutcome.RequiresElevation &&
            notElevatedRunner.CalledIds.Count == 0,
            blocked.Summary);

        var dryRunner = new FakeHealthRunner();
        var dryExecutor = new UpdateRepairExecutor(
            healthRunner: dryRunner,
            serviceControl: new RecordingServices(),
            fileSystem: new ThrowingFileSystem(),
            locations: WindowsUpdateLocations.Default,
            isElevated: () => false,
            clock: () => WindowsUpdateFixtures.Now,
            systemDriveFreeBytes: () => null);
        var drySfc = Run(dryExecutor.ExecuteAsync("sfc-scannow", true, null, CancellationToken.None));
        Check(
            "WU ejecutor: DryRun de SFC muestra el comando sin lanzarlo",
            drySfc.Outcome == UpdateRepairOutcome.DryRun &&
            dryRunner.CalledIds.Count == 0 &&
            drySfc.Commands.SequenceEqual(new[] { "sfc.exe /SCANNOW" }),
            string.Join(" | ", drySfc.Commands));

        var guideStep = UpdateRepairStepCatalog.Create(UpdateRepairStepIds.GuideWinReRevertPending);
        var guideResult = Run(dryExecutor.ExecuteAsync(guideStep, false, null, CancellationToken.None));
        Check(
            "WU ejecutor: una guía informativa nunca se ejecuta aunque se pase al ejecutor",
            guideResult.Outcome == UpdateRepairOutcome.Failed &&
            (guideResult.Error?.Contains("guía", StringComparison.OrdinalIgnoreCase) ?? false) &&
            Throws<ArgumentException>(() =>
                Run(dryExecutor.ExecuteAsync("wu-inexistente", false, null, CancellationToken.None))),
            guideResult.Error ?? "(sin error)");
    }

    // -----------------------------------------------------------------
    // Coordinador con reevaluación y confirmación
    // -----------------------------------------------------------------
    private static void RunCoordinator(Action<string, bool, string?> check)
    {
        void Check(string name, bool condition, string? detail = null) =>
            check(name, condition, detail);

        var realPlan = UpdateRepairPlanner.CreatePlan(
            Diagnose(WindowsUpdateFixtures.RealCaseSnapshot()));
        var chronic = Diagnose(WindowsUpdateFixtures.RealCaseSnapshot());
        var noFailures = emptyDiagnosis();

        var declinedExecutor = new FakeStepExecutor();
        var confirmCalls = 0;
        var declinedCoordinator = new UpdateRepairCoordinator(
            declinedExecutor,
            () => chronic);
        var declined = Run(declinedCoordinator.RunAsync(
            realPlan,
            new UpdateRepairSessionOptions
            {
                Confirm = _ =>
                {
                    confirmCalls++;
                    return false;
                },
            },
            CancellationToken.None));
        Check(
            "WU coordinador: si el usuario no confirma, no se ejecuta ningún paso",
            declined.StopReason == UpdateRepairStopReason.ConfirmationDeclined &&
            declined.Executed.Count == 0 &&
            declinedExecutor.Called.Count == 0 &&
            confirmCalls == 1 &&
            declined.Summary.Contains("no confirmó", StringComparison.OrdinalIgnoreCase),
            declined.Summary);

        var noConfirmExecutor = new FakeStepExecutor();
        var noConfirm = Run(new UpdateRepairCoordinator(noConfirmExecutor, () => chronic).RunAsync(
            realPlan,
            new UpdateRepairSessionOptions(),
            CancellationToken.None));
        Check(
            "WU coordinador: sin delegado de confirmación tampoco se ejecuta nada",
            noConfirm.StopReason == UpdateRepairStopReason.ConfirmationDeclined &&
            noConfirmExecutor.Called.Count == 0);

        var executor = new FakeStepExecutor();
        var diagnoseCalls = 0;
        var confirmSteps = new List<string>();
        var allGood = Run(new UpdateRepairCoordinator(
            executor,
            () =>
            {
                diagnoseCalls++;
                return chronic;
            }).RunAsync(
                realPlan,
                new UpdateRepairSessionOptions
                {
                    Confirm = step =>
                    {
                        confirmSteps.Add(step.Id);
                        return true;
                    },
                },
                CancellationToken.None));
        var executableSteps = realPlan.Steps
            .Where(step => !step.InformationalOnly && UpdateRepairStepCatalog.IsExecutable(step.Id))
            .ToList();
        Check(
            "WU coordinador: ejecuta los 7 pasos ejecutables y omite la guía de WinRE",
            allGood.StopReason == UpdateRepairStopReason.Completed &&
            allGood.Executed.Count == executableSteps.Count &&
            executableSteps.Count == 7 &&
            allGood.SkippedStepIds.SequenceEqual(new[] { UpdateRepairStepIds.GuideWinReRevertPending }) &&
            executor.Called.SequenceEqual(executableSteps.Select(step => step.Id)),
            $"{allGood.StopReason} ejecutados={allGood.Executed.Count} omitidos={string.Join(",", allGood.SkippedStepIds)}");

        Check(
            "WU coordinador: pide confirmación y reevalúa el diagnóstico antes de cada paso",
            confirmSteps.SequenceEqual(executableSteps.Select(step => step.Id)) &&
            diagnoseCalls == executableSteps.Count &&
            allGood.LastDiagnosis?.Pattern == UpdateFailurePattern.Chronic,
            $"confirm={confirmSteps.Count} diagnostico={diagnoseCalls}");

        var stopExecutor = new FakeStepExecutor();
        var stopCoordinator = new UpdateRepairCoordinator(
            stopExecutor,
            Sequence(chronic, chronic, noFailures));
        var stopped = Run(stopCoordinator.RunAsync(
            realPlan,
            new UpdateRepairSessionOptions { Confirm = _ => true },
            CancellationToken.None));
        Check(
            "WU coordinador: si el patrón crónico desaparece se detiene sin ejecutar el siguiente paso",
            stopped.StopReason == UpdateRepairStopReason.PatternGone &&
            stopped.Executed.Count == 2 &&
            stopExecutor.Called.Count == 2 &&
            stopped.LastDiagnosis?.Pattern == UpdateFailurePattern.NoFailures &&
            stopExecutor.Called.SequenceEqual(new[]
            {
                UpdateRepairStepIds.CheckDiskSpace,
                UpdateRepairStepIds.ResetUpdateCache,
            }),
            stopped.Summary);

        var failExecutor = new FakeStepExecutor
        {
            Handler = step => new UpdateRepairResult
            {
                StepId = step.Id,
                Title = step.Title,
                Outcome = UpdateRepairOutcome.Failed,
                Summary = "fallo simulado",
                Error = "fallo simulado",
            },
        };
        var failedSession = Run(new UpdateRepairCoordinator(failExecutor, () => chronic).RunAsync(
            realPlan,
            new UpdateRepairSessionOptions { Confirm = _ => true },
            CancellationToken.None));
        Check(
            "WU coordinador: si un paso falla no escala al siguiente",
            failedSession.StopReason == UpdateRepairStopReason.StepFailed &&
            failedSession.Executed.Count == 1 &&
            failExecutor.Called.Count == 1,
            failedSession.Summary);

        var dryExecutor = new FakeStepExecutor();
        var dryDiagnoseCalls = 0;
        var drySession = Run(new UpdateRepairCoordinator(
            dryExecutor,
            () =>
            {
                dryDiagnoseCalls++;
                return chronic;
            }).RunAsync(
                realPlan,
                new UpdateRepairSessionOptions { DryRun = true },
                CancellationToken.None));
        Check(
            "WU coordinador: DryRun recorre los pasos en simulación sin confirmación ni diagnóstico",
            drySession.StopReason == UpdateRepairStopReason.Completed &&
            drySession.Executed.Count == executableSteps.Count &&
            drySession.Executed.All(result => result.Outcome == UpdateRepairOutcome.DryRun) &&
            dryExecutor.DryRuns.All(value => value) &&
            dryDiagnoseCalls == 0 &&
            drySession.Summary.Contains("Simulación", StringComparison.OrdinalIgnoreCase),
            drySession.Summary);

        var cappedExecutor = new FakeStepExecutor();
        var capped = Run(new UpdateRepairCoordinator(cappedExecutor, () => chronic).RunAsync(
            realPlan,
            new UpdateRepairSessionOptions { Confirm = _ => true, MaxSteps = 2 },
            CancellationToken.None));
        Check(
            "WU coordinador: MaxSteps acota la sesión y deja el resto como omitidos",
            capped.StopReason == UpdateRepairStopReason.Completed &&
            capped.Executed.Count == 2 &&
            cappedExecutor.Called.Count == 2 &&
            capped.SkippedStepIds.Count == realPlan.Steps.Count - 2,
            $"ejecutados={capped.Executed.Count} omitidos={capped.SkippedStepIds.Count}");

        var isolatedDiagnosis = Diagnose(SnapshotWith(
            WindowsUpdateFixtures.Failure(20, "2026-12-10T10:00:00Z", "KB5000001 prueba", 0x800F081F)));
        var isolatedPlan = UpdateRepairPlanner.CreatePlan(isolatedDiagnosis);
        var isolatedExecutor = new FakeStepExecutor();
        var isolatedSession = Run(new UpdateRepairCoordinator(
            isolatedExecutor,
            () => isolatedDiagnosis).RunAsync(
            isolatedPlan,
            new UpdateRepairSessionOptions { Confirm = _ => true },
            CancellationToken.None));
        Check(
            "WU coordinador: un plan puntual también se ejecuta con confirmación (no se detiene por patrón)",
            isolatedSession.StopReason == UpdateRepairStopReason.Completed &&
            isolatedSession.Executed.Count == isolatedPlan.Steps.Count &&
            isolatedExecutor.Called.SequenceEqual(isolatedPlan.Steps.Select(step => step.Id)),
            $"{isolatedSession.StopReason} ejecutados={isolatedSession.Executed.Count}");

        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var cancelledExecutor = new FakeStepExecutor();
        var cancelled = Run(new UpdateRepairCoordinator(cancelledExecutor, () => chronic).RunAsync(
            realPlan,
            new UpdateRepairSessionOptions { Confirm = _ => true },
            cancellation.Token));
        Check(
            "WU coordinador: cancelación devuelve Cancelled sin ejecutar",
            cancelled.StopReason == UpdateRepairStopReason.Cancelled &&
            cancelledExecutor.Called.Count == 0,
            cancelled.Summary);
    }

    private static Func<WindowsUpdateDiagnosisReport> Sequence(
        params WindowsUpdateDiagnosisReport[] reports)
    {
        var index = 0;
        return () => reports[Math.Min(index++, reports.Length - 1)];
    }

    // -----------------------------------------------------------------
    // Almacén de resultados y JSON estricto
    // -----------------------------------------------------------------
    private static void RunStore(Action<string, bool, string?> check)
    {
        void Check(string name, bool condition, string? detail = null) =>
            check(name, condition, detail);

        var sample = new UpdateRepairResult
        {
            StepId = "dism-restorehealth",
            Title = "DISM: reparar el almacén de componentes",
            Outcome = UpdateRepairOutcome.Failed,
            StartedAtUtc = new DateTimeOffset(2026, 12, 17, 2, 0, 0, TimeSpan.Zero),
            FinishedAtUtc = new DateTimeOffset(2026, 12, 17, 2, 5, 0, TimeSpan.Zero),
            DurationMilliseconds = 300000,
            Commands = new[] { "dism.exe /Online /Cleanup-Image /RestoreHealth" },
            Messages = new[] { "mensaje de prueba" },
            Backups = new[]
            {
                new UpdateCacheRename
                {
                    OriginalPath = @"C:\Windows\SoftwareDistribution",
                    BackupPath = @"C:\Windows\SoftwareDistribution.old-20261216-200000",
                    Succeeded = true,
                },
            },
            ServiceActions = new[]
            {
                new UpdateCacheServiceAction
                {
                    ServiceName = "wuauserv",
                    Action = "stop",
                    Succeeded = true,
                },
            },
            Health = new HealthResult
            {
                CommandId = "dism-restorehealth",
                Title = "DISM",
                LogHint = HealthCommandCatalog.DismLogHint,
                ExitCode = 1,
                Lines = new[] { "línea uno", "línea dos" },
            },
            Summary = "resumen de prueba",
        };

        var json = WindowsUpdateResultJson.Serialize(sample);
        var restored = WindowsUpdateResultJson.Deserialize(json);
        Check(
            "WU JSON: ida y vuelta conserva resultado, respaldos, servicios y Health anidado",
            restored.StepId == sample.StepId &&
            restored.Outcome == UpdateRepairOutcome.Failed &&
            restored.Commands.SequenceEqual(sample.Commands) &&
            restored.Messages.SequenceEqual(sample.Messages) &&
            restored.Backups.Single().BackupPath == sample.Backups[0].BackupPath &&
            restored.ServiceActions.Single().ServiceName == "wuauserv" &&
            restored.Health is not null &&
            restored.Health.CommandId == "dism-restorehealth" &&
            restored.Health.ExitCode == 1 &&
            restored.Health.Lines.SequenceEqual(new[] { "línea uno", "línea dos" }),
            json);

        var withUnknown = json.TrimEnd().TrimEnd('}') + ",\"Extra\":1}";
        Check(
            "WU JSON: un campo desconocido se rechaza",
            Throws<WindowsUpdateResultException>(() =>
                WindowsUpdateResultJson.Deserialize(withUnknown)));

        Check(
            "WU JSON: un JSON truncado se rechaza",
            Throws<WindowsUpdateResultException>(() =>
                WindowsUpdateResultJson.Deserialize(json[..(json.Length / 2)])));

        var oversized = sample with
        {
            Messages = new[] { new string('x', WindowsUpdateResultJson.MaxResultBytes) },
        };
        Check(
            "WU JSON: un resultado mayor que el límite se rechaza",
            Throws<WindowsUpdateResultException>(() => WindowsUpdateResultJson.Serialize(oversized)));

        var root = TempRoot("wu-store-");
        try
        {
            var store = new WindowsUpdateResultStore(root);
            var path = store.CreateResultPath();
            Check(
                "WU store: CreateResultPath usa nombre GUID .json bajo la raíz",
                path.EndsWith(".json", StringComparison.OrdinalIgnoreCase) &&
                Path.GetDirectoryName(path)!.Equals(store.RootDirectory, StringComparison.OrdinalIgnoreCase) &&
                Guid.TryParseExact(Path.GetFileNameWithoutExtension(path), "N", out _),
                path);

            store.Save(sample, path);
            var loaded = store.Load(path);
            Check(
                "WU store: guarda y carga el resultado con escritura exclusiva",
                File.Exists(path) &&
                loaded.StepId == sample.StepId &&
                loaded.Health?.Lines.SequenceEqual(sample.Health.Lines) == true,
                path);

            Check(
                "WU store: no sobrescribe un resultado existente",
                Throws<WindowsUpdateResultException>(() => store.Save(sample, path)));

            var partialPath = store.CreateResultPath();
            File.WriteAllText(partialPath, json[..(json.Length / 3)]);
            Check(
                "WU store: un archivo parcial o ausente se devuelve como null en TryLoad",
                store.TryLoad(partialPath) is null &&
                Throws<WindowsUpdateResultException>(() => store.Load(partialPath)) &&
                store.TryLoad(store.CreateResultPath()) is null);

            var guidName = Guid.NewGuid().ToString("N") + ".json";
            var escape = Path.Combine(root, "..", guidName);
            var foreign = Path.Combine(Path.GetTempPath(), guidName);
            var relative = guidName;
            var nonGuid = Path.Combine(root, "resultado.json");
            var subdir = Path.Combine(root, "sub", guidName);
            var unc = @"\\servidor\recurso\" + guidName;
            Check(
                "WU store: rechaza .., ruta ajena, relativa, no GUID, subcarpeta y UNC",
                new[] { escape, foreign, relative, nonGuid, subdir, unc }
                    .All(candidate =>
                        !store.TryResolveResultPath(candidate, out _) &&
                        Throws<WindowsUpdateResultException>(() => store.Save(sample, candidate))));

            Check(
                "WU store: valida las rutas de registro .log bajo la raíz",
                store.TryResolveLogPath(Path.Combine(root, "wu-repair-1.log"), out var resolvedLog) &&
                resolvedLog.EndsWith("wu-repair-1.log", StringComparison.OrdinalIgnoreCase) &&
                !store.TryResolveLogPath(Path.Combine(root, "wu.txt"), out _) &&
                !store.TryResolveLogPath(Path.Combine(root, "wu prueba.log"), out _) &&
                !store.TryResolveLogPath(Path.Combine(root, "sub", "wu.log"), out _) &&
                !store.TryResolveLogPath(Path.Combine(Path.GetTempPath(), "wu.log"), out _) &&
                !store.TryResolveLogPath(Path.Combine(root, "..", "wu.log"), out _));
        }
        finally
        {
            DeleteTree(root);
        }

        Check("WU store: el árbol temporal del almacén queda limpio", !Directory.Exists(root));
    }

    // -----------------------------------------------------------------
    // Colector con lector falso (sin wevtutil, registro ni disco real)
    // -----------------------------------------------------------------
    private static void RunCollector(Action<string, bool, string?> check)
    {
        void Check(string name, bool condition, string? detail = null) =>
            check(name, condition, detail);

        var reader = new FakeEvidenceReader();
        var collector = new WindowsUpdateSnapshotCollector(reader);
        var snapshot = collector.Collect();
        var diagnosis = Diagnose(snapshot);
        Check(
            "WU colector: fusiona ambas fuentes, paquetes y CSI en una instantánea completa",
            snapshot.Events.Count == 10 &&
            snapshot.Events.Count(item => item.Kind == WindowsUpdateEventKind.Failed) == 5 &&
            snapshot.Availability.EventLogRead &&
            snapshot.Availability.ReportingEventsRead &&
            snapshot.Availability.PackagesRead &&
            snapshot.Availability.CbsPersistRead &&
            snapshot.RollupFixPackages.Count == 4 &&
            snapshot.LatestCsiFaultLine == WindowsUpdateFixtures.CsiFaultLine &&
            snapshot.LatestCsiFaultLog == WindowsUpdateFixtures.CsiFaultLog &&
            reader.CsiCalls == 1 &&
            diagnosis.Pattern == UpdateFailurePattern.Chronic &&
            diagnosis.OrphanPackageName == WindowsUpdateFixtures.OrphanPackage,
            $"eventos={snapshot.Events.Count} csi={reader.CsiCalls} patron={diagnosis.Pattern}");

        var reportingOnlyReader = new FakeEvidenceReader { EventLogXml = null };
        var reportingOnly = Diagnose(
            new WindowsUpdateSnapshotCollector(reportingOnlyReader).Collect());
        Check(
            "WU colector: sin registro de eventos degrada a ReportingEvents y marca parcial",
            reportingOnlyReader.CsiCalls == 1 &&
            reportingOnly.Pattern == UpdateFailurePattern.Chronic &&
            reportingOnly.AffectedKbs.Count == 3 &&
            reportingOnly.IsPartial &&
            reportingOnly.Notes.Any(note =>
                note.Contains("ReportingEvents.log", StringComparison.OrdinalIgnoreCase)),
            string.Join(" | ", reportingOnly.Notes));

        var noneReader = new FakeEvidenceReader
        {
            EventLogXml = null,
            ReportingLog = null,
        };
        var noneSnapshot = new WindowsUpdateSnapshotCollector(noneReader).Collect();
        var noneDiagnosis = Diagnose(noneSnapshot);
        Check(
            "WU colector: sin ninguna fuente devuelve Sin datos y no busca CSI",
            noneSnapshot.Events.Count == 0 &&
            !noneSnapshot.Availability.EventLogRead &&
            !noneSnapshot.Availability.ReportingEventsRead &&
            noneReader.CsiCalls == 0 &&
            noneDiagnosis.Pattern == UpdateFailurePattern.NoData,
            noneDiagnosis.Summary);

        var otherErrorReader = new FakeEvidenceReader
        {
            EventLogXml = WindowsUpdateFixtures.EventXml(
                20,
                "2026-12-10T10:00:00.000Z",
                "KB5000001 prueba",
                "0x80070070"),
            ReportingLog = null,
        };
        var otherSnapshot = new WindowsUpdateSnapshotCollector(otherErrorReader).Collect();
        var otherDiagnosis = Diagnose(otherSnapshot);
        Check(
            "WU colector: solo busca CbsPersist cuando hay un fallo 0x800736B3",
            otherErrorReader.CsiCalls == 0 &&
            !otherSnapshot.Availability.CbsPersistRead &&
            otherDiagnosis.Cause == UpdateFailureCause.NoSpace,
            $"csi={otherErrorReader.CsiCalls} causa={otherDiagnosis.Cause}");

        var noPackagesReader = new FakeEvidenceReader { Packages = null };
        var noPackagesSnapshot = new WindowsUpdateSnapshotCollector(noPackagesReader).Collect();
        var noPackagesDiagnosis = Diagnose(noPackagesSnapshot);
        Check(
            "WU colector: sin paquetes CBS lo marca como no leído y el diagnóstico degrada honesto",
            !noPackagesSnapshot.Availability.PackagesRead &&
            noPackagesSnapshot.RollupFixPackages.Count == 0 &&
            noPackagesDiagnosis.OrphanPackageName is null &&
            noPackagesDiagnosis.IsPartial &&
            noPackagesDiagnosis.Notes.Any(note =>
                note.Contains("paquetes CBS", StringComparison.OrdinalIgnoreCase)),
            string.Join(" | ", noPackagesDiagnosis.Notes));

        var throwingReader = new FakeEvidenceReader { ThrowEventLog = true };
        var throwingCollector = new WindowsUpdateSnapshotCollector(throwingReader);
        var throwingSnapshot = throwingCollector.Collect();
        Check(
            "WU colector: si una fuente lanza, degrada sin propagar la excepción",
            !throwingSnapshot.Availability.EventLogRead &&
            throwingSnapshot.Availability.ReportingEventsRead &&
            throwingSnapshot.Events.Count(item => item.Kind == WindowsUpdateEventKind.Failed) == 5);

        var brokenXmlReader = new FakeEvidenceReader
        {
            EventLogXml = "<Event><roto>",
            ReportingLog = null,
        };
        var brokenXmlSnapshot = new WindowsUpdateSnapshotCollector(brokenXmlReader).Collect();
        var brokenXmlDiagnosis = Diagnose(brokenXmlSnapshot);
        Check(
            "WU colector: XML de eventos roto no cuenta como fuente leída ni produce verde",
            !brokenXmlSnapshot.Availability.EventLogRead &&
            !brokenXmlSnapshot.Availability.ReportingEventsRead &&
            brokenXmlSnapshot.Events.Count == 0 &&
            brokenXmlDiagnosis.Pattern == UpdateFailurePattern.NoData &&
            brokenXmlDiagnosis.TrafficLight == UpdateTrafficLight.Unknown &&
            brokenXmlDiagnosis.IsPartial &&
            brokenXmlDiagnosis.Notes.Count > 0 &&
            brokenXmlReader.CsiCalls == 0,
            $"eventLogRead={brokenXmlSnapshot.Availability.EventLogRead} " +
            $"pattern={brokenXmlDiagnosis.Pattern} notes={string.Join(" | ", brokenXmlDiagnosis.Notes)}");

        var brokenWithReportingReader = new FakeEvidenceReader
        {
            EventLogXml = "<Event><roto>",
        };
        var brokenWithReportingSnapshot =
            new WindowsUpdateSnapshotCollector(brokenWithReportingReader).Collect();
        var brokenWithReportingDiagnosis = Diagnose(brokenWithReportingSnapshot);
        Check(
            "WU colector: XML roto con ReportingEvents presentes degrada y marca parcial",
            !brokenWithReportingSnapshot.Availability.EventLogRead &&
            brokenWithReportingSnapshot.Availability.ReportingEventsRead &&
            brokenWithReportingSnapshot.Events.Count(item =>
                item.Kind == WindowsUpdateEventKind.Failed) == 5 &&
            brokenWithReportingDiagnosis.Pattern == UpdateFailurePattern.Chronic &&
            brokenWithReportingDiagnosis.IsPartial &&
            brokenWithReportingDiagnosis.Notes.Any(note =>
                note.Contains("Historial parcial", StringComparison.OrdinalIgnoreCase)),
            string.Join(" | ", brokenWithReportingDiagnosis.Notes));

        var emptyXmlReader = new FakeEvidenceReader
        {
            EventLogXml = string.Empty,
            ReportingLog = null,
        };
        var emptyXmlSnapshot = new WindowsUpdateSnapshotCollector(emptyXmlReader).Collect();
        var emptyXmlDiagnosis = Diagnose(emptyXmlSnapshot);
        var emptyDocReader = new FakeEvidenceReader
        {
            EventLogXml = "<Events></Events>",
            ReportingLog = null,
        };
        var emptyDocSnapshot = new WindowsUpdateSnapshotCollector(emptyDocReader).Collect();
        var emptyDocDiagnosis = Diagnose(emptyDocSnapshot);
        Check(
            "WU colector: XML válido vacío se lee como historial vacío (NoFailures/Ok)",
            emptyXmlSnapshot.Availability.EventLogRead &&
            !emptyXmlSnapshot.Availability.ReportingEventsRead &&
            emptyXmlSnapshot.Events.Count == 0 &&
            emptyXmlDiagnosis.Pattern == UpdateFailurePattern.NoFailures &&
            emptyXmlDiagnosis.TrafficLight == UpdateTrafficLight.Ok &&
            emptyDocSnapshot.Availability.EventLogRead &&
            emptyDocSnapshot.Events.Count == 0 &&
            emptyDocDiagnosis.Pattern == UpdateFailurePattern.NoFailures &&
            emptyDocDiagnosis.TrafficLight == UpdateTrafficLight.Ok,
            $"empty={emptyXmlDiagnosis.Pattern}/{emptyXmlDiagnosis.TrafficLight} " +
            $"doc={emptyDocDiagnosis.Pattern}/{emptyDocDiagnosis.TrafficLight}");
    }

    // -----------------------------------------------------------------
    // Ejecutor CLI de reparación (Core, con dobles)
    // -----------------------------------------------------------------
    private static void RunRepairCli(Action<string, bool, string?> check)
    {
        void Check(string name, bool condition, string? detail = null) =>
            check(name, condition, detail);

        var root = TempRoot("wu-cli-");
        Directory.CreateDirectory(root);
        try
        {
            var store = new WindowsUpdateResultStore(root);
            var resultPath = store.CreateResultPath();
            var logPath = Path.Combine(root, "wu-repair.log");

            var unusedExecutor = new FakeStepExecutor();
            var invalidId = WindowsUpdateRepairCli.Run(
                new WindowsUpdateCliRequest
                {
                    StepId = "wu-formatear",
                    ResultPath = resultPath,
                },
                unusedExecutor,
                store);
            var invalidPath = WindowsUpdateRepairCli.Run(
                new WindowsUpdateCliRequest
                {
                    StepId = "wu-reset-cache",
                    ResultPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json"),
                },
                unusedExecutor,
                store);
            var invalidLog = WindowsUpdateRepairCli.Run(
                new WindowsUpdateCliRequest
                {
                    StepId = "wu-reset-cache",
                    ResultPath = resultPath,
                    LogPath = Path.Combine(root, "wu.txt"),
                },
                unusedExecutor,
                store);
            Check(
                "WU CLI repair: id, ruta de resultado o log inválidos → salida 2 sin ejecutar ni escribir",
                invalidId == WindowsUpdateRepairExitCodes.InvalidRequest &&
                invalidPath == WindowsUpdateRepairExitCodes.InvalidRequest &&
                invalidLog == WindowsUpdateRepairExitCodes.InvalidRequest &&
                unusedExecutor.Called.Count == 0 &&
                !File.Exists(resultPath),
                $"{invalidId}/{invalidPath}/{invalidLog}");

            // Resultado viejo que no debe parecer de esta ejecución.
            var successExecutor = new FakeStepExecutor
            {
                Handler = step => new UpdateRepairResult
                {
                    StepId = step.Id,
                    Title = step.Title,
                    Outcome = UpdateRepairOutcome.Succeeded,
                    StartedAtUtc = WindowsUpdateFixtures.Now,
                    FinishedAtUtc = WindowsUpdateFixtures.Now,
                    Commands = new[] { "sc.exe stop \"wuauserv\"" },
                    Messages = new[] { "renombrado de prueba" },
                    Summary = "ok",
                },
            };
            File.WriteAllText(resultPath, "{\"basura\":true}");
            var successExit = WindowsUpdateRepairCli.Run(
                new WindowsUpdateCliRequest
                {
                    StepId = "wu-reset-cache",
                    ResultPath = resultPath,
                    LogPath = logPath,
                },
                successExecutor,
                store);
            var saved = store.TryLoad(resultPath);
            var logText = File.Exists(logPath) ? File.ReadAllText(logPath) : string.Empty;
            Check(
                "WU CLI repair: éxito devuelve 0, escribe el resultado y sustituye el resultado viejo",
                successExit == WindowsUpdateRepairExitCodes.Success &&
                saved is not null &&
                saved.StepId == "wu-reset-cache" &&
                saved.Outcome == UpdateRepairOutcome.Succeeded &&
                successExecutor.Called.SequenceEqual(new[] { "wu-reset-cache" }),
                $"exit={successExit} saved={saved?.Outcome}");

            Check(
                "WU CLI repair: escribe el registro local con comandos, mensajes y cierre",
                logText.Contains("wu-reset-cache", StringComparison.Ordinal) &&
                logText.Contains("[comando] sc.exe stop \"wuauserv\"", StringComparison.Ordinal) &&
                logText.Contains("[mensaje] renombrado de prueba", StringComparison.Ordinal) &&
                logText.Contains("[fin]", StringComparison.Ordinal),
                logText);

            var dryExecutor = new FakeStepExecutor
            {
                Handler = step => new UpdateRepairResult
                {
                    StepId = step.Id,
                    Title = step.Title,
                    Outcome = UpdateRepairOutcome.DryRun,
                    DryRun = true,
                    Summary = "simulación",
                },
            };
            var dryExit = WindowsUpdateRepairCli.Run(
                new WindowsUpdateCliRequest
                {
                    StepId = "wu-reset-cache",
                    ResultPath = store.CreateResultPath(),
                    DryRun = true,
                },
                dryExecutor,
                store);
            Check(
                "WU CLI repair: DryRun sale 0 y el ejecutor recibe dryRun=true",
                dryExit == WindowsUpdateRepairExitCodes.Success &&
                dryExecutor.DryRuns.SequenceEqual(new[] { true }) &&
                dryExecutor.Called.SequenceEqual(new[] { "wu-reset-cache" }),
                $"exit={dryExit}");

            var elevationExecutor = new FakeStepExecutor
            {
                Handler = step => new UpdateRepairResult
                {
                    StepId = step.Id,
                    Title = step.Title,
                    Outcome = UpdateRepairOutcome.RequiresElevation,
                    RequiresElevation = true,
                    Summary = "requiere administrador",
                    Error = "requiere administrador",
                },
            };
            var elevationPath = store.CreateResultPath();
            var elevationExit = WindowsUpdateRepairCli.Run(
                new WindowsUpdateCliRequest { StepId = "wu-reset-cache", ResultPath = elevationPath },
                elevationExecutor,
                store);
            var elevationResult = store.TryLoad(elevationPath);
            Check(
                "WU CLI repair: falta de elevación sale 4 y deja resultado RequiresElevation",
                elevationExit == WindowsUpdateRepairExitCodes.ElevationRequired &&
                elevationResult?.Outcome == UpdateRepairOutcome.RequiresElevation &&
                elevationResult.RequiresElevation,
                $"exit={elevationExit}");

            var failedExecutor = new FakeStepExecutor
            {
                Handler = step => new UpdateRepairResult
                {
                    StepId = step.Id,
                    Title = step.Title,
                    Outcome = UpdateRepairOutcome.Failed,
                    Summary = "fallo",
                    Error = "fallo",
                },
            };
            var failedPath = store.CreateResultPath();
            var failedExit = WindowsUpdateRepairCli.Run(
                new WindowsUpdateCliRequest { StepId = "wu-reset-cache", ResultPath = failedPath },
                failedExecutor,
                store);
            var nothingExecutor = new FakeStepExecutor
            {
                Handler = step => new UpdateRepairResult
                {
                    StepId = step.Id,
                    Title = step.Title,
                    Outcome = UpdateRepairOutcome.NothingToRestore,
                    Summary = "sin respaldos",
                },
            };
            var nothingPath = store.CreateResultPath();
            var nothingExit = WindowsUpdateRepairCli.Run(
                new WindowsUpdateCliRequest { StepId = "wu-restore-cache", ResultPath = nothingPath },
                nothingExecutor,
                store);
            Check(
                "WU CLI repair: paso fallido o sin respaldos sale 1 y deja resultado",
                failedExit == WindowsUpdateRepairExitCodes.StepFailed &&
                store.TryLoad(failedPath)?.Outcome == UpdateRepairOutcome.Failed &&
                nothingExit == WindowsUpdateRepairExitCodes.StepFailed &&
                store.TryLoad(nothingPath)?.Outcome == UpdateRepairOutcome.NothingToRestore,
                $"{failedExit}/{nothingExit}");

            var crashingExecutor = new FakeStepExecutor
            {
                Handler = _ => throw new InvalidOperationException("fallo inesperado de prueba"),
            };
            var crashPath = store.CreateResultPath();
            var crashExit = WindowsUpdateRepairCli.Run(
                new WindowsUpdateCliRequest { StepId = "wu-reset-cache", ResultPath = crashPath },
                crashingExecutor,
                store);
            Check(
                "WU CLI repair: una excepción inesperada sale 3 sin propagar",
                crashExit == WindowsUpdateRepairExitCodes.InternalError &&
                !File.Exists(crashPath),
                $"exit={crashExit}");

            var cancelExecutor = new FakeStepExecutor
            {
                Handler = _ => throw new OperationCanceledException(),
            };
            var cancelPath = store.CreateResultPath();
            var cancelExit = WindowsUpdateRepairCli.Run(
                new WindowsUpdateCliRequest { StepId = "wu-reset-cache", ResultPath = cancelPath },
                cancelExecutor,
                store);
            var cancelResult = store.TryLoad(cancelPath);
            Check(
                "WU CLI repair: cancelación deja resultado Failed con mensaje y sale 1",
                cancelExit == WindowsUpdateRepairExitCodes.StepFailed &&
                cancelResult?.Outcome == UpdateRepairOutcome.Failed &&
                cancelResult.Messages.Any(message =>
                    message.Contains("cancelada", StringComparison.OrdinalIgnoreCase)),
                cancelResult?.Summary ?? "(sin resultado)");
        }
        finally
        {
            DeleteTree(root);
        }

        Check("WU CLI repair: el árbol temporal del CLI queda limpio", !Directory.Exists(root));
    }

    // -----------------------------------------------------------------
    // Contención de reparse (junction real en árbol TEMP)
    // -----------------------------------------------------------------
    private static void RunReparseContainment(Action<string, bool, string?> check)
    {
        void Check(string name, bool condition, string? detail = null) =>
            check(name, condition, detail);

        var baseRoot = TempRoot("wu-reparse-");
        var junctions = new List<string>();
        try
        {
            Directory.CreateDirectory(baseRoot);

            // 1) La raíz del almacén es un junction que apunta fuera.
            var targetRoot = Path.Combine(baseRoot, "destino-raiz");
            Directory.CreateDirectory(targetRoot);
            var rootLink = Path.Combine(baseRoot, "raiz-enlace");
            var rootLinkCreated = TryCreateJunction(rootLink, targetRoot);
            Check(
                "WU reparse: junction de raíz creado en TEMP",
                rootLinkCreated,
                rootLink);
            if (rootLinkCreated)
            {
                junctions.Add(rootLink);
                CheckStorageReparseScenario("WU reparse raíz", rootLink, targetRoot, check);
            }

            // 2) Un padre de la raíz es un junction.
            var realParent = Path.Combine(baseRoot, "padre-real");
            Directory.CreateDirectory(realParent);
            var parentLink = Path.Combine(baseRoot, "padre-enlace");
            var parentLinkCreated = TryCreateJunction(parentLink, realParent);
            Check(
                "WU reparse: junction de padre creado en TEMP",
                parentLinkCreated,
                parentLink);
            if (parentLinkCreated)
            {
                junctions.Add(parentLink);
                CheckStorageReparseScenario(
                    "WU reparse padre",
                    Path.Combine(parentLink, "windows-update"),
                    Path.Combine(realParent, "windows-update"),
                    check);

                // 2b) Padre junction y raíz inexistente: no se crea nada fuera.
                var missingRoot = Path.Combine(parentLink, "windows-update-nuevo");
                var missingOutside = Path.Combine(realParent, "windows-update-nuevo");
                var missingStore = new WindowsUpdateResultStore(missingRoot);
                var missingExecutor = new FakeStepExecutor();
                var missingExit = WindowsUpdateRepairCli.Run(
                    new WindowsUpdateCliRequest
                    {
                        StepId = "wu-reset-cache",
                        ResultPath = missingStore.CreateResultPath(),
                        LogPath = Path.Combine(missingRoot, "wu-nuevo.log"),
                    },
                    missingExecutor,
                    missingStore);
                Check(
                    "WU reparse padre: no crea carpeta, log ni ejecuta con raíz inexistente",
                    missingExit == WindowsUpdateRepairExitCodes.InvalidRequest &&
                    missingExecutor.Called.Count == 0 &&
                    !Directory.Exists(missingOutside),
                    $"exit={missingExit} exists={Directory.Exists(missingOutside)}");
            }

            // 3) El propio archivo .log es un reparse: no se borra el resultado viejo.
            var normalRoot = Path.Combine(baseRoot, "normal");
            var outsideLogDir = Path.Combine(baseRoot, "destino-log");
            Directory.CreateDirectory(normalRoot);
            Directory.CreateDirectory(outsideLogDir);
            var logLink = Path.Combine(normalRoot, "wu-enlace.log");
            var logLinkCreated = TryCreateJunction(logLink, outsideLogDir);
            Check(
                "WU reparse: junction de log creado en TEMP",
                logLinkCreated,
                logLink);
            if (logLinkCreated)
            {
                junctions.Add(logLink);
                var normalStore = new WindowsUpdateResultStore(normalRoot);
                var oldResult = normalStore.CreateResultPath();
                File.WriteAllText(oldResult, "resultado-viejo");
                var logExecutor = new FakeStepExecutor();
                var logExit = WindowsUpdateRepairCli.Run(
                    new WindowsUpdateCliRequest
                    {
                        StepId = "wu-reset-cache",
                        ResultPath = oldResult,
                        LogPath = logLink,
                    },
                    logExecutor,
                    normalStore);
                Check(
                    "WU reparse log: se rechaza antes de borrar el resultado o ejecutar",
                    logExit == WindowsUpdateRepairExitCodes.InvalidRequest &&
                    logExecutor.Called.Count == 0 &&
                    File.Exists(oldResult) &&
                    File.ReadAllText(oldResult) == "resultado-viejo" &&
                    Directory.GetFileSystemEntries(outsideLogDir).Length == 0,
                    $"exit={logExit}");
            }
        }
        finally
        {
            foreach (var junction in junctions)
            {
                TryDeleteJunction(junction);
            }

            DeleteTree(baseRoot);
        }

        Check(
            "WU reparse: el árbol temporal de junctions queda limpio",
            !Directory.Exists(baseRoot));
    }

    private static void CheckStorageReparseScenario(
        string label,
        string storeRoot,
        string outsideRoot,
        Action<string, bool, string?> check)
    {
        void Check(string name, bool condition, string? detail = null) =>
            check(name, condition, detail);

        Directory.CreateDirectory(outsideRoot);
        var store = new WindowsUpdateResultStore(storeRoot);
        var guidName = Guid.NewGuid().ToString("N") + ".json";
        var resultPath = Path.Combine(storeRoot, guidName);
        var outsideResult = Path.Combine(outsideRoot, guidName);
        const string oldContent = "{\"basura\":true}";
        File.WriteAllText(outsideResult, oldContent);

        const string logName = "wu-repair.log";
        const string oldLog = "contenido previo\n";
        var logPath = Path.Combine(storeRoot, logName);
        var outsideLog = Path.Combine(outsideRoot, logName);
        File.WriteAllText(outsideLog, oldLog);
        var newLogPath = Path.Combine(storeRoot, "wu-nuevo.log");
        var outsideNewLog = Path.Combine(outsideRoot, "wu-nuevo.log");

        var executor = new FakeStepExecutor();
        var existingLogExit = WindowsUpdateRepairCli.Run(
            new WindowsUpdateCliRequest
            {
                StepId = "wu-reset-cache",
                ResultPath = resultPath,
                LogPath = logPath,
            },
            executor,
            store);
        var newLogExit = WindowsUpdateRepairCli.Run(
            new WindowsUpdateCliRequest
            {
                StepId = "wu-reset-cache",
                ResultPath = resultPath,
                LogPath = newLogPath,
            },
            executor,
            store);

        Check(
            $"{label}: rechaza reparse antes de borrar, abrir log o ejecutar",
            !store.TryResolveResultPath(resultPath, out _) &&
            !store.TryResolveLogPath(logPath, out _) &&
            existingLogExit == WindowsUpdateRepairExitCodes.InvalidRequest &&
            newLogExit == WindowsUpdateRepairExitCodes.InvalidRequest &&
            executor.Called.Count == 0 &&
            File.Exists(outsideResult) &&
            File.ReadAllText(outsideResult) == oldContent &&
            File.Exists(outsideLog) &&
            File.ReadAllText(outsideLog) == oldLog &&
            !File.Exists(outsideNewLog) &&
            Directory.GetFiles(outsideRoot).Length == 2,
            $"exits={existingLogExit}/{newLogExit} called={executor.Called.Count} " +
            $"files={string.Join(",", Directory.GetFiles(outsideRoot).Select(Path.GetFileName))}");

        var sample = new UpdateRepairResult
        {
            StepId = "wu-check-space",
            Title = "Comprobar espacio",
            Outcome = UpdateRepairOutcome.Succeeded,
            Summary = "ok",
        };
        File.WriteAllText(outsideResult, WindowsUpdateResultJson.Serialize(sample));
        var loadThrew = Throws<WindowsUpdateResultException>(() => store.Load(resultPath));
        var tryLoadNull = store.TryLoad(resultPath) is null;
        var newResultPath = Path.Combine(
            storeRoot,
            Guid.NewGuid().ToString("N") + WindowsUpdateResultStore.FileExtension);
        var saveThrew = Throws<WindowsUpdateResultException>(() => store.Save(sample, newResultPath));
        Check(
            $"{label}: Load no lee ni Save escribe a través del reparse",
            loadThrew &&
            tryLoadNull &&
            saveThrew &&
            Directory.GetFiles(outsideRoot).Length == 2,
            $"loadThrew={loadThrew} tryLoadNull={tryLoadNull} saveThrew={saveThrew} " +
            $"files={Directory.GetFiles(outsideRoot).Length}");
    }

    // -----------------------------------------------------------------
    // Utilidades y dobles
    // -----------------------------------------------------------------
    private static UpdateRepairResult Run(Task<UpdateRepairResult> task)
    {
        return task.GetAwaiter().GetResult();
    }

    private static UpdateRepairSessionResult Run(Task<UpdateRepairSessionResult> task)
    {
        return task.GetAwaiter().GetResult();
    }

    private static bool Throws<TException>(Action action)
        where TException : Exception
    {
        try
        {
            action();
            return false;
        }
        catch (TException)
        {
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static string TempRoot(string prefix)
    {
        return Path.Combine(
            Path.GetTempPath(),
            "omega-" + prefix + Guid.NewGuid().ToString("N"));
    }

    private static void DeleteTree(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch (Exception)
        {
            // Un residuo en %TEMP% no debe tumbar la suite.
        }
    }

    private static bool TryCreateJunction(string link, string target)
    {
        try
        {
            var start = new ProcessStartInfo(
                "cmd.exe",
                $"/c mklink /J \"{link}\" \"{target}\"")
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };

            using var process = Process.Start(start);
            if (process is null)
            {
                return false;
            }

            process.StandardOutput.ReadToEnd();
            process.StandardError.ReadToEnd();
            if (!process.WaitForExit(10000))
            {
                try
                {
                    process.Kill();
                }
                catch (Exception)
                {
                    // Sin proceso que matar.
                }

                return false;
            }

            return process.ExitCode == 0 &&
                Directory.Exists(link) &&
                (File.GetAttributes(link) & FileAttributes.ReparsePoint) != 0;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static void TryDeleteJunction(string path)
    {
        try
        {
            if (Directory.Exists(path) &&
                (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            {
                Directory.Delete(path);
            }
        }
        catch (Exception)
        {
            // La limpieza final lo delata si queda un residuo.
        }
    }

    private sealed class RecordingServices : IServiceControl
    {
        public List<string> Calls { get; } = new();

        public List<string[]> Stops { get; } = new();

        public List<string[]> Starts { get; } = new();

        public ServiceOperationStatus StopStatus { get; set; } = ServiceOperationStatus.Ok;

        public ServiceOperationStatus StartStatus { get; set; } = ServiceOperationStatus.Ok;

        public IReadOnlyList<ServiceControlResult> Stop(string[] serviceNames)
        {
            Calls.Add("stop");
            Stops.Add(serviceNames);
            return Build(serviceNames, StopStatus);
        }

        public IReadOnlyList<ServiceControlResult> Start(string[] serviceNames)
        {
            Calls.Add("start");
            Starts.Add(serviceNames);
            return Build(serviceNames, StartStatus);
        }

        private static IReadOnlyList<ServiceControlResult> Build(
            string[] serviceNames,
            ServiceOperationStatus status)
        {
            return serviceNames
                .Select(name => new ServiceControlResult
                {
                    ServiceName = name,
                    Status = status,
                    ExitCode = status == ServiceOperationStatus.Ok ? 0 : 1,
                    Message = status == ServiceOperationStatus.Ok ? null : "fallo simulado",
                })
                .ToArray();
        }
    }

    private sealed class GuardFileSystem : IUpdateFileSystem
    {
        private readonly IUpdateFileSystem _inner;

        public GuardFileSystem(IUpdateFileSystem inner)
        {
            _inner = inner;
        }

        public string? FailSourceContaining { get; init; }

        public bool DirectoryExists(string path) => _inner.DirectoryExists(path);

        public void MoveDirectory(string source, string destination)
        {
            if (FailSourceContaining is not null &&
                source.Contains(FailSourceContaining, StringComparison.OrdinalIgnoreCase))
            {
                throw new IOException("bloqueado por prueba");
            }

            _inner.MoveDirectory(source, destination);
        }

        public IReadOnlyList<string> GetDirectoryPaths(string path) => _inner.GetDirectoryPaths(path);

        public bool IsReparsePoint(string path) => _inner.IsReparsePoint(path);
    }

    private sealed class ThrowingFileSystem : IUpdateFileSystem
    {
        public int Calls { get; private set; }

        public bool DirectoryExists(string path)
        {
            Calls++;
            throw new InvalidOperationException("disco real no permitido en la prueba");
        }

        public void MoveDirectory(string source, string destination)
        {
            Calls++;
            throw new InvalidOperationException("disco real no permitido en la prueba");
        }

        public IReadOnlyList<string> GetDirectoryPaths(string path)
        {
            Calls++;
            throw new InvalidOperationException("disco real no permitido en la prueba");
        }

        public bool IsReparsePoint(string path)
        {
            Calls++;
            throw new InvalidOperationException("disco real no permitido en la prueba");
        }
    }

    private sealed class FakeHealthRunner : IHealthCommandRunner
    {
        public List<string> CalledIds { get; } = new();

        public Func<string, HealthExecution>? Handler { get; init; }

        public Task<HealthExecution> RunAsync(
            string id,
            IProgress<string>? progress,
            CancellationToken ct)
        {
            CalledIds.Add(id);
            progress?.Report("línea simulada de " + id);
            var execution = Handler is not null
                ? Handler(id)
                : new HealthExecution
                {
                    CommandId = id,
                    ExitCode = 0,
                    Lines = Array.Empty<string>(),
                };
            return Task.FromResult(execution);
        }
    }

    private sealed class FakeStepExecutor : IUpdateRepairStepExecutor
    {
        public List<string> Called { get; } = new();

        public List<bool> DryRuns { get; } = new();

        public Func<UpdateRepairStep, UpdateRepairResult>? Handler { get; init; }

        public Task<UpdateRepairResult> ExecuteAsync(
            UpdateRepairStep step,
            bool dryRun,
            IProgress<string>? progress,
            CancellationToken ct)
        {
            Called.Add(step.Id);
            DryRuns.Add(dryRun);
            var result = Handler is not null
                ? Handler(step)
                : new UpdateRepairResult
                {
                    StepId = step.Id,
                    Title = step.Title,
                    Outcome = dryRun ? UpdateRepairOutcome.DryRun : UpdateRepairOutcome.Succeeded,
                    DryRun = dryRun,
                    Summary = dryRun ? "simulación" : "ok",
                };
            return Task.FromResult(result);
        }
    }

    private sealed class FakeEvidenceReader : IWindowsUpdateEvidenceReader
    {
        public string? EventLogXml { get; set; } = WindowsUpdateFixtures.RealCaseEventLogXml();

        public string? ReportingLog { get; set; } = WindowsUpdateFixtures.RealCaseReportingLog();

        public IReadOnlyList<ServicingPackageInfo>? Packages { get; set; } =
            WindowsUpdateFixtures.RealCasePackages();

        public WindowsUpdateCsiFault? Csi { get; set; } = new()
        {
            Line = WindowsUpdateFixtures.CsiFaultLine,
            LogName = WindowsUpdateFixtures.CsiFaultLog,
        };

        public WindowsUpdateSystemFacts Facts { get; set; } = WindowsUpdateFixtures.GoodFacts();

        public bool ThrowEventLog { get; set; }

        public int CsiCalls { get; private set; }

        public string? ReadEventLogXml()
        {
            if (ThrowEventLog)
            {
                throw new InvalidOperationException("wevtutil simulado roto");
            }

            return EventLogXml;
        }

        public string? ReadReportingEventsLog() => ReportingLog;

        public IReadOnlyList<ServicingPackageInfo>? ReadRollupFixPackages() => Packages;

        public WindowsUpdateCsiFault? ReadLatestCsiFault()
        {
            CsiCalls++;
            return Csi;
        }

        public WindowsUpdateSystemFacts ReadSystemFacts() => Facts;
    }
}
