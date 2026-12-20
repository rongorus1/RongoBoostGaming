using RongoBoost.Core.Diagnostics;
using RongoBoost.Core.Health;
using RongoBoost.Core.Models;
using RongoBoost.Core.Recommendations;
using RongoBoost.Core.Services;

namespace RongoBoost.Core.Reporting;

/// <summary>
/// Traduce la entrada del informe (<see cref="DiagnosticReportInput"/>) al
/// modelo versionado (<see cref="DiagnosticReportDocument"/>). Es una
/// proyección pura: no lee archivos, no consulta el sistema y no redacta (de
/// la redacción se encarga <see cref="DiagnosticReportRedactor"/> después).
/// </summary>
internal static class DiagnosticReportBuilder
{
    public static DiagnosticReportDocument Build(DiagnosticReportInput input, DiagnosticReportOptions options)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(options);

        var document = new DiagnosticReportDocument
        {
            SchemaVersion = DiagnosticReportDocument.CurrentSchemaVersion,
            Generator = ProductInfo.DisplayName,
            AppVersion = string.IsNullOrWhiteSpace(input.AppVersion)
                ? ReportProductVersion.Current
                : input.AppVersion.Trim(),
            GeneratedAt = input.GeneratedAt,
            Privacy = new DiagnosticReportPrivacy
            {
                MachineNameIncluded = options.IncludeMachineName,
                UserNameIncluded = options.IncludeUserName,
                PersonalPathsIncluded = options.IncludePersonalPaths,
            },
            MachineName = options.IncludeMachineName ? CleanText(input.MachineName) : null,
            UserName = options.IncludeUserName ? CleanText(input.UserName) : null,
        };

        if (options.IncludeSystemInfo && input.Facts is not null)
        {
            document.System = MapSystem(input.Facts);
        }

        if (options.IncludeHardware && input.Diagnostics?.Hardware is { } hardware)
        {
            document.Hardware = MapHardware(hardware);
        }

        if (options.IncludeDrivers && input.Diagnostics is not null)
        {
            var snapshot = input.Diagnostics;
            document.Diagnostics = new ReportDiagnosticsSummary
            {
                CapturedAt = snapshot.CapturedAt,
                TotalDriverCount = snapshot.TotalDriverCount,
                ProblemDeviceCount = snapshot.ProblemDeviceCount,
                ProblemDevicesAvailable = snapshot.ProblemDevicesAvailable,
            };

            document.Advice = (snapshot.Advice ?? Array.Empty<HardwareAdvice>())
                .Where(static advice => advice is not null)
                .Select(MapAdvice)
                .ToList();

            document.DriversToReview = (snapshot.Reviews ?? Array.Empty<DriverReview>())
                .Where(static review => review is not null)
                .Select(MapReview)
                .ToList();
        }

        if (options.IncludeRuntimes && input.Diagnostics is not null)
        {
            document.Runtimes = (input.Diagnostics.Runtimes ?? Array.Empty<RuntimeInfo>())
                .Where(static runtime => runtime is not null)
                .Select(MapRuntime)
                .ToList();
        }

        if (options.IncludeRecommendations)
        {
            document.Recommendations = (input.Recommendations ?? Array.Empty<Recommendation>())
                .Where(static recommendation => recommendation is not null)
                .Select(MapRecommendation)
                .ToList();
        }

        if (options.IncludeWarnings)
        {
            var warnings = new List<string>();
            foreach (var warning in input.Warnings ?? Array.Empty<string>())
            {
                if (!string.IsNullOrWhiteSpace(warning))
                {
                    warnings.Add(warning.Trim());
                }
            }

            foreach (var note in input.Diagnostics?.Notes ?? Array.Empty<string>())
            {
                if (!string.IsNullOrWhiteSpace(note))
                {
                    warnings.Add(note.Trim());
                }
            }

            document.Warnings = warnings;
        }

        if (options.IncludeHistory)
        {
            document.History = (input.History ?? Array.Empty<HistoryEntry>())
                .Where(static entry => entry is not null)
                .Select(static entry => new ReportHistoryEntry
                {
                    Timestamp = entry.Timestamp,
                    DryRun = entry.DryRun,
                    FreeBeforeGb = entry.FreeBeforeGb,
                    FreeAfterGb = entry.FreeAfterGb,
                    FreedGb = entry.FreedGb,
                    Groups = entry.Groups,
                })
                .ToList();
        }

        if (options.IncludeHealth)
        {
            document.Health = (input.Health ?? Array.Empty<HealthResult>())
                .Where(static result => result is not null)
                .Select(static result => new ReportHealthResult
                {
                    CommandId = result.CommandId ?? string.Empty,
                    Title = result.Title ?? string.Empty,
                    ExitCode = result.ExitCode,
                    TimedOut = result.TimedOut,
                    RequiresElevation = result.RequiresElevation,
                    DurationMilliseconds = result.DurationMilliseconds,
                    FinishedAtUtc = result.FinishedAtUtc,
                    Lines = new List<string>(result.Lines ?? Array.Empty<string>()),
                })
                .ToList();
        }

        return document;
    }

    private static ReportSystemInfo MapSystem(SystemFacts facts)
    {
        return new ReportSystemInfo
        {
            OperatingSystem = facts.OperatingSystem ?? string.Empty,
            OsBuild = facts.OsBuild,
            IsWindows11 = facts.IsWindows11,
            TotalRamBytes = facts.TotalRamBytes,
            SystemDriveFreeBytes = facts.SystemDriveFreeBytes,
            SystemDriveTotalBytes = facts.SystemDriveTotalBytes,
            FreeSpacePercent = Math.Round(facts.FreeSpacePercent, 1),
            PendingReboot = facts.PendingReboot,
            WindowsUpdatePending = facts.WindowsUpdatePending,
            GameModeEnabled = facts.GameModeEnabled,
            HagsEnabled = facts.HagsEnabled,
            StartupAppCount = facts.StartupAppCount,
            TempFilesBytes = facts.TempFilesBytes,
            GpuVendor = facts.GpuVendor ?? string.Empty,
            GpuDriverAgeDays = facts.GpuDriverAgeDays,
        };
    }

    private static ReportHardware MapHardware(HardwareInfo hardware)
    {
        return new ReportHardware
        {
            CpuName = hardware.CpuName ?? "Desconocido",
            CpuVendor = hardware.CpuVendor ?? "Desconocido",
            CpuLogicalProcessors = hardware.CpuLogicalProcessors,
            CpuMhz = hardware.CpuMhz,
            ChipsetFamily = hardware.ChipsetFamily ?? "Desconocido",
            BoardManufacturer = hardware.BoardManufacturer ?? "Desconocido",
            BoardProduct = hardware.BoardProduct ?? "Desconocido",
            SystemManufacturer = hardware.SystemManufacturer ?? "Desconocido",
            SystemModel = hardware.SystemModel ?? "Desconocido",
            Chassis = ChassisName(hardware.Chassis),
            GpuName = hardware.GpuName ?? "Desconocido",
            GpuVendor = hardware.GpuVendor ?? "Desconocido",
        };
    }

    private static ReportDriverAdvice MapAdvice(HardwareAdvice advice)
    {
        return new ReportDriverAdvice
        {
            Component = advice.Component ?? string.Empty,
            Value = advice.Value ?? string.Empty,
            Detail = advice.Detail ?? string.Empty,
            SourceLabel = advice.SourceLabel ?? string.Empty,
            SourceUrl = advice.SourceUrl ?? string.Empty,
        };
    }

    private static ReportDriverReview MapReview(DriverReview review)
    {
        var driver = review.Driver ?? new DriverInfo();
        return new ReportDriverReview
        {
            Severity = SeverityName(review.Severity),
            DeviceClass = driver.Class ?? string.Empty,
            Name = driver.Name ?? string.Empty,
            Provider = driver.Provider ?? string.Empty,
            Version = driver.Version ?? string.Empty,
            Date = driver.Date,
            Importance = ImportanceName(driver.Importance),
            Reason = review.Reason ?? string.Empty,
            UpdateLabel = driver.UpdateLabel ?? string.Empty,
        };
    }

    private static ReportRuntime MapRuntime(RuntimeInfo runtime)
    {
        return new ReportRuntime
        {
            Id = runtime.Id ?? string.Empty,
            Name = runtime.Name ?? string.Empty,
            RequiredForGaming = runtime.RequiredForGaming,
            Detected = runtime.Detected,
            Version = CleanText(runtime.Version),
            IsOutdated = runtime.IsOutdated,
            Why = runtime.Why ?? string.Empty,
            DownloadUrl = runtime.DownloadUrl ?? string.Empty,
        };
    }

    private static ReportRecommendation MapRecommendation(Recommendation recommendation)
    {
        return new ReportRecommendation
        {
            Id = recommendation.Id ?? string.Empty,
            Title = recommendation.Title ?? string.Empty,
            Why = recommendation.Why ?? string.Empty,
            Evidence = recommendation.Evidence ?? string.Empty,
            Impact = ImpactName(recommendation.Impact),
            Risk = RiskName(recommendation.Risk),
            IsReversible = recommendation.IsReversible,
            SourceUrl = recommendation.SourceUrl ?? string.Empty,
            ActionKind = ActionKindName(recommendation.ActionKind),
            ActionTarget = recommendation.ActionTarget ?? string.Empty,
        };
    }

    private static string? CleanText(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    private static string ChassisName(ChassisType chassis)
    {
        return chassis switch
        {
            ChassisType.Desktop => "desktop",
            ChassisType.Laptop => "laptop",
            ChassisType.Tablet => "tablet",
            _ => "unknown",
        };
    }

    private static string SeverityName(DriverReviewSeverity severity)
    {
        return severity switch
        {
            DriverReviewSeverity.Critical => "critical",
            DriverReviewSeverity.High => "high",
            _ => "medium",
        };
    }

    private static string ImportanceName(DriverImportance importance)
    {
        return importance switch
        {
            DriverImportance.Critical => "critical",
            DriverImportance.High => "high",
            DriverImportance.Medium => "medium",
            _ => "low",
        };
    }

    private static string ImpactName(RecommendationImpact impact)
    {
        return impact switch
        {
            RecommendationImpact.High => "high",
            RecommendationImpact.Medium => "medium",
            RecommendationImpact.Low => "low",
            _ => "info",
        };
    }

    private static string RiskName(RecommendationRisk risk)
    {
        return risk switch
        {
            RecommendationRisk.None => "none",
            RecommendationRisk.Low => "low",
            RecommendationRisk.Medium => "medium",
            _ => "high",
        };
    }

    private static string ActionKindName(RecommendationActionKind kind)
    {
        return kind switch
        {
            RecommendationActionKind.OpenSettings => "openSettings",
            RecommendationActionKind.OpenLink => "openLink",
            RecommendationActionKind.RunCleanup => "runCleanup",
            _ => "inform",
        };
    }
}
