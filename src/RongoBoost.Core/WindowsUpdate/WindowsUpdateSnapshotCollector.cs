using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using RongoBoost.Core.Diagnostics;

// Core no declara TFM -windows; estas lecturas son de solo lectura y solo se
// ejecutan en el producto Windows. Cada una degrada a null si falla.
#pragma warning disable CA1416

namespace RongoBoost.Core.WindowsUpdate;

/// <summary>Primera línea CSI (F) localizada en el CbsPersist más reciente.</summary>
public sealed record WindowsUpdateCsiFault
{
    /// <summary>Línea recortada; vacía si el archivo se leyó pero no tenía CSI (F).</summary>
    public required string Line { get; init; }

    /// <summary>Nombre del archivo CbsPersist leído.</summary>
    public string? LogName { get; init; }
}

/// <summary>
/// Fuente de evidencia de solo lectura del equipo. Es la costura que permite
/// probar el colector sin tocar el registro, el disco ni lanzar wevtutil.
/// Cada método devuelve null cuando la fuente no está disponible.
/// </summary>
public interface IWindowsUpdateEvidenceReader
{
    /// <summary>XML de eventos 19/20/43, o null si no se pudo leer.</summary>
    string? ReadEventLogXml();

    /// <summary>Contenido (o cola) de ReportingEvents.log, o null si no se pudo leer.</summary>
    string? ReadReportingEventsLog();

    /// <summary>Paquetes RollupFix leídos de CBS, o null si no se pudo leer.</summary>
    IReadOnlyList<ServicingPackageInfo>? ReadRollupFixPackages();

    /// <summary>Primera línea CSI (F) del CbsPersist más reciente, o null si no se pudo leer.</summary>
    WindowsUpdateCsiFault? ReadLatestCsiFault();

    /// <summary>Datos de solo lectura del sistema (los campos desconocidos van null).</summary>
    WindowsUpdateSystemFacts ReadSystemFacts();
}

/// <summary>
/// Construye la instantánea de Windows Update leyendo las fuentes
/// disponibles. Solo lee: no repara, no descarga y no toca el registro.
/// La línea CSI (F) solo se busca cuando hay un fallo 0x800736B3, porque
/// recorrer un CbsPersist de cientos de MB es costoso.
/// </summary>
public sealed class WindowsUpdateSnapshotCollector
{
    private readonly IWindowsUpdateEvidenceReader _reader;

    /// <summary>Crea el colector; sin lector usa el del sistema real.</summary>
    public WindowsUpdateSnapshotCollector(IWindowsUpdateEvidenceReader? reader = null)
    {
        _reader = reader ?? new SystemWindowsUpdateEvidenceReader();
    }

    /// <summary>Recoge la instantánea degradando por fuente.</summary>
    public WindowsUpdateSnapshot Collect()
    {
        var availability = new WindowsUpdateSourceAvailability();
        var events = new List<WindowsUpdateEvent>();

        var eventLogRead = false;
        try
        {
            var xml = _reader.ReadEventLogXml();
            if (xml is not null &&
                WindowsUpdateEventLogParser.TryParseXml(xml, out var parsedEvents))
            {
                eventLogRead = true;
                events.AddRange(parsedEvents);
            }
            else if (xml is not null)
            {
                // XML no interpretable: la fuente queda como no leida, nunca
                // como historial valido vacio.
                eventLogRead = false;
            }
        }
        catch (Exception)
        {
            eventLogRead = false;
        }

        var reportingRead = false;
        try
        {
            var log = _reader.ReadReportingEventsLog();
            if (log is not null)
            {
                reportingRead = true;
                events.AddRange(ReportingEventsParser.Parse(log));
            }
        }
        catch (Exception)
        {
            reportingRead = false;
        }

        var merged = WindowsUpdateHistory.Merge(events);

        IReadOnlyList<ServicingPackageInfo>? packages = null;
        try
        {
            packages = _reader.ReadRollupFixPackages();
        }
        catch (Exception)
        {
            packages = null;
        }

        WindowsUpdateSystemFacts facts;
        var factsRead = true;
        try
        {
            facts = _reader.ReadSystemFacts() ?? new WindowsUpdateSystemFacts();
        }
        catch (Exception)
        {
            facts = new WindowsUpdateSystemFacts();
            factsRead = false;
        }

        WindowsUpdateCsiFault? csi = null;
        var needsCsi = merged.Any(item =>
            item.Kind == WindowsUpdateEventKind.Failed &&
            item.ErrorCode == WindowsUpdateErrorCatalog.ComponentStoreMissingOrOrphan);
        if (needsCsi)
        {
            try
            {
                csi = _reader.ReadLatestCsiFault();
            }
            catch (Exception)
            {
                csi = null;
            }
        }

        availability = new WindowsUpdateSourceAvailability
        {
            EventLogRead = eventLogRead,
            ReportingEventsRead = reportingRead,
            PackagesRead = packages is not null,
            CbsPersistRead = csi is not null,
            SystemFactsRead = factsRead,
        };

        return new WindowsUpdateSnapshot
        {
            Events = merged,
            Availability = availability,
            Facts = facts,
            RollupFixPackages = packages ?? Array.Empty<ServicingPackageInfo>(),
            LatestCsiFaultLine = csi?.Line,
            LatestCsiFaultLog = csi?.LogName,
        };
    }
}

/// <summary>
/// Lector real de solo lectura: <c>wevtutil</c> para los eventos,
/// <c>ReportingEvents.log</c> y el <c>CbsPersist_*.log</c> más reciente para
/// las líneas CSI (F), el registro de CBS para los paquetes RollupFix y APIs
/// locales (DriveInfo, FileVersionInfo, sc.exe query) para los prerrequisitos.
/// Nunca lanza: devuelve null o campos null cuando algo no está disponible.
/// </summary>
public sealed class SystemWindowsUpdateEvidenceReader : IWindowsUpdateEvidenceReader
{
    /// <summary>Máximo de eventos que se piden a wevtutil.</summary>
    public const int MaxEvents = 300;

    /// <summary>Cola máxima leída de ReportingEvents.log (4 MB).</summary>
    public const int MaxReportingLogBytes = 4 * 1024 * 1024;

    /// <summary>Longitud máxima guardada de la línea CSI (F).</summary>
    public const int MaxCsiLineLength = 600;

    private const int MaxMeasuredEntries = 200000;
    private const string PackagesRegistryPath =
        @"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\Packages";

    private static readonly Regex ServiceStateRegex = new(
        @":\s*(\d+)\s+(RUNNING|STOPPED|START_PENDING|STOP_PENDING|PAUSED|PAUSE_PENDING|CONTINUE_PENDING)",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private readonly ICommandRunner _runner;
    private readonly string _windowsDirectory;
    private readonly string _reportingEventsPath;
    private readonly string _cbsLogDirectory;
    private readonly string _systemDrive;

    /// <summary>Crea el lector real; las rutas se pueden inyectar en pruebas.</summary>
    public SystemWindowsUpdateEvidenceReader(
        ICommandRunner? runner = null,
        WindowsUpdateLocations? locations = null,
        string? reportingEventsPath = null,
        string? cbsLogDirectory = null)
    {
        _runner = runner ?? new ProcessCommandRunner();
        var resolved = locations ?? WindowsUpdateLocations.Default;
        _windowsDirectory = resolved.WindowsDirectory;
        _systemDrive = Path.GetPathRoot(_windowsDirectory) ?? @"C:\";
        _reportingEventsPath = reportingEventsPath ??
            Path.Combine(resolved.WindowsDirectory, "SoftwareDistribution", "ReportingEvents.log");
        _cbsLogDirectory = cbsLogDirectory ??
            Path.Combine(resolved.WindowsDirectory, "Logs", "CBS");
    }

    /// <inheritdoc />
    public string? ReadEventLogXml()
    {
        try
        {
            var wevtutil = Path.Combine(Environment.SystemDirectory, "wevtutil.exe");
            var query =
                "*[System[Provider[@Name='Microsoft-Windows-WindowsUpdateClient'] " +
                "and (EventID=19 or EventID=20 or EventID=43)]]";
            var arguments =
                $"qe System /q:\"{query}\" /f:xml /c:{MaxEvents} /rd:true";
            var result = _runner.Run(wevtutil, arguments, TimeSpan.FromSeconds(30));
            if (!result.Started || result.TimedOut || result.ExitCode != 0)
            {
                return null;
            }

            return result.Output ?? string.Empty;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <inheritdoc />
    public string? ReadReportingEventsLog()
    {
        try
        {
            if (!File.Exists(_reportingEventsPath))
            {
                return null;
            }

            using var stream = new FileStream(
                _reportingEventsPath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);

            if (stream.Length <= MaxReportingLogBytes)
            {
                using var reader = new StreamReader(
                    stream,
                    Encoding.UTF8,
                    detectEncodingFromByteOrderMarks: true);
                return reader.ReadToEnd();
            }

            stream.Seek(-MaxReportingLogBytes, SeekOrigin.End);
            var buffer = new byte[MaxReportingLogBytes];
            var read = 0;
            while (read < buffer.Length)
            {
                var chunk = stream.Read(buffer, read, buffer.Length - read);
                if (chunk <= 0)
                {
                    break;
                }

                read += chunk;
            }

            var text = Encoding.UTF8.GetString(buffer, 0, read);
            var newline = text.IndexOf('\n');
            return newline >= 0 ? text[(newline + 1)..] : text;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<ServicingPackageInfo>? ReadRollupFixPackages()
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default);
            using var packagesKey = baseKey.OpenSubKey(PackagesRegistryPath, writable: false);
            if (packagesKey is null)
            {
                return null;
            }

            var packages = new List<ServicingPackageInfo>();
            foreach (var name in packagesKey.GetSubKeyNames())
            {
                if (!name.Contains("RollupFix", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var state = 0;
                try
                {
                    using var subKey = packagesKey.OpenSubKey(name, writable: false);
                    state = subKey?.GetValue("CurrentState") switch
                    {
                        int value => value,
                        long value when value is >= int.MinValue and <= int.MaxValue => (int)value,
                        _ => 0,
                    };
                }
                catch (Exception)
                {
                    state = 0;
                }

                packages.Add(new ServicingPackageInfo
                {
                    Name = name,
                    CurrentState = state,
                    Version = WindowsUpdatePackageStates.ExtractVersion(name),
                });
            }

            return packages;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <inheritdoc />
    public WindowsUpdateCsiFault? ReadLatestCsiFault()
    {
        try
        {
            if (!Directory.Exists(_cbsLogDirectory))
            {
                return null;
            }

            var latest = new DirectoryInfo(_cbsLogDirectory)
                .GetFiles("CbsPersist_*.log")
                .OrderByDescending(file => file.LastWriteTimeUtc)
                .ThenByDescending(file => file.Name, StringComparer.Ordinal)
                .FirstOrDefault();
            if (latest is null)
            {
                return null;
            }

            using var stream = new FileStream(
                latest.FullName,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(
                stream,
                Encoding.UTF8,
                detectEncodingFromByteOrderMarks: true,
                bufferSize: 64 * 1024);

            string? line;
            while ((line = reader.ReadLine()) is not null)
            {
                if (!WindowsUpdateCsiEvidence.IsCsiFaultLine(line))
                {
                    continue;
                }

                var trimmed = line.Trim();
                if (trimmed.Length > MaxCsiLineLength)
                {
                    trimmed = trimmed[..MaxCsiLineLength] + "...";
                }

                return new WindowsUpdateCsiFault
                {
                    Line = trimmed,
                    LogName = latest.Name,
                };
            }

            return new WindowsUpdateCsiFault
            {
                Line = string.Empty,
                LogName = latest.Name,
            };
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <inheritdoc />
    public WindowsUpdateSystemFacts ReadSystemFacts()
    {
        long? free = null;
        long? total = null;
        try
        {
            var drive = new DriveInfo(_systemDrive);
            if (drive.IsReady)
            {
                free = drive.AvailableFreeSpace;
                total = drive.TotalSize;
            }
        }
        catch (Exception)
        {
            free = null;
            total = null;
        }

        return new WindowsUpdateSystemFacts
        {
            CurrentBuild = ReadCurrentBuild(),
            SystemDriveFreeBytes = free,
            SystemDriveTotalBytes = total,
            PendingReboot = ReadPendingReboot(),
            WinRePresent = DetectWinRe(),
            ServicingStackVersion = ReadServicingStackVersion(),
            RequiredServicingStackVersion = null,
            UpdateServices = ReadServiceStates(),
            SoftwareDistributionBytes = TryMeasureDirectory(
                Path.Combine(_windowsDirectory, "SoftwareDistribution")),
            Catroot2Bytes = TryMeasureDirectory(
                Path.Combine(_windowsDirectory, "System32", "catroot2")),
            LastBuildUpdatedAtUtc = null,
        };
    }

    private static string? ReadCurrentBuild()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(
                @"SOFTWARE\Microsoft\Windows NT\CurrentVersion",
                writable: false);
            if (key is null)
            {
                return null;
            }

            var build = key.GetValue("CurrentBuildNumber") as string;
            if (string.IsNullOrWhiteSpace(build))
            {
                return null;
            }

            var ubr = key.GetValue("UBR") switch
            {
                int value => value,
                long value when value is >= 0 and <= int.MaxValue => (int)value,
                _ => (int?)null,
            };

            return ubr is int revision
                ? $"{build.Trim()}.{revision.ToString(CultureInfo.InvariantCulture)}"
                : build.Trim();
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static bool? ReadPendingReboot()
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default);
            using var cbs = baseKey.OpenSubKey(
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending",
                writable: false);
            if (cbs is not null)
            {
                return true;
            }

            using var wu = baseKey.OpenSubKey(
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired",
                writable: false);
            if (wu is not null)
            {
                return true;
            }

            return false;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private bool? DetectWinRe()
    {
        try
        {
            var recovery = Path.Combine(_windowsDirectory, "System32", "Recovery");
            if (!Directory.Exists(recovery))
            {
                return null;
            }

            return File.Exists(Path.Combine(recovery, "Winre.wim")) ||
                File.Exists(Path.Combine(recovery, "ReAgent.xml"));
        }
        catch (Exception)
        {
            return null;
        }
    }

    private string? ReadServicingStackVersion()
    {
        try
        {
            var path = Path.Combine(_windowsDirectory, "Servicing", "TrustedInstaller.exe");
            if (!File.Exists(path))
            {
                return null;
            }

            var version = FileVersionInfo.GetVersionInfo(path).FileVersion;
            return string.IsNullOrWhiteSpace(version) ? null : version.Trim();
        }
        catch (Exception)
        {
            return null;
        }
    }

    private IReadOnlyList<WindowsUpdateServiceState> ReadServiceStates()
    {
        var states = new List<WindowsUpdateServiceState>();
        foreach (var name in UpdateRepairStepCatalog.UpdateServices)
        {
            bool? running = null;
            try
            {
                var result = _runner.Run("sc.exe", $"query {name}", TimeSpan.FromSeconds(10));
                if (result.Started && !result.TimedOut)
                {
                    var match = ServiceStateRegex.Match(result.Output ?? string.Empty);
                    if (match.Success)
                    {
                        var state = match.Groups[2].Value.ToUpperInvariant();
                        running = state == "RUNNING"
                            ? true
                            : state == "STOPPED"
                                ? false
                                : null;
                    }
                }
            }
            catch (Exception)
            {
                running = null;
            }

            states.Add(new WindowsUpdateServiceState
            {
                Name = name,
                Running = running,
            });
        }

        return states;
    }

    private static long? TryMeasureDirectory(string root)
    {
        try
        {
            if (!Directory.Exists(root))
            {
                return 0;
            }

            long total = 0;
            var counted = 0;
            var pending = new Stack<string>();
            pending.Push(root);

            while (pending.Count > 0)
            {
                var directory = pending.Pop();
                IEnumerable<string> files;
                IEnumerable<string> subdirectories;
                try
                {
                    files = Directory.EnumerateFiles(directory);
                    subdirectories = Directory.EnumerateDirectories(directory);
                }
                catch (Exception)
                {
                    continue;
                }

                foreach (var file in files)
                {
                    if (++counted > MaxMeasuredEntries)
                    {
                        return null;
                    }

                    try
                    {
                        total += new FileInfo(file).Length;
                    }
                    catch (Exception)
                    {
                        // Un archivo que desaparece mientras se mide no invalida el total.
                    }
                }

                foreach (var subdirectory in subdirectories)
                {
                    if (WindowsUpdatePaths.IsReparsePoint(subdirectory))
                    {
                        continue;
                    }

                    pending.Push(subdirectory);
                }
            }

            return total;
        }
        catch (Exception)
        {
            return null;
        }
    }
}

#pragma warning restore CA1416
