using RongoBoost.Core.WindowsUpdate;

namespace RongoBoost.SelfTest;

/// <summary>
/// Fixtures del diagnóstico de Windows Update. El caso real reproduce el
/// equipo del 24-nov a 16-dic de 2026: KB5132057, KB5135566 y KB5143899
/// fallando con 0x800736B3, RollupFix 26100.9974 en estado 32 y la línea
/// CSI (F) «was not marked by this installer». Los datos son sintéticos a
/// partir de la forma real de los eventos; ninguna prueba toca el equipo.
/// </summary>
internal static class WindowsUpdateFixtures
{
    /// <summary>Reloj de referencia posterior a todos los eventos del caso.</summary>
    public static readonly DateTimeOffset Now =
        new(2026, 12, 17, 3, 0, 0, TimeSpan.Zero);

    /// <summary>GUID de actualización del caso real.</summary>
    public const string UpdateGuid = "{a6bcbeb7-f8b5-434c-a241-e582334d25fe}";

    /// <summary>Paquete RollupFix huérfano de la vista previa .9974.</summary>
    public const string OrphanPackage =
        "Package_for_RollupFix~31bf3856ad364e35~amd64~~26100.9974.1.23";

    /// <summary>Paquete sano (instalado).</summary>
    public const string InstalledPackage = "Package_for_RollupFix~31bf3856ad364e35~amd64~~26100.10248.1.23";

    /// <summary>Paquete del build actual con estado combinado anómalo (112).</summary>
    public const string PendingStuckPackage = "Package_for_RollupFix~31bf3856ad364e35~amd64~~26100.9818.1.42";

    /// <summary>Línea CSI (F) real del CbsPersist más reciente del caso.</summary>
    public const string CsiFaultLine =
        "2026-12-16 20:17:06, Error                 CSI    000005ae (F) The TLC " +
        "[[l:74 ml:140]'microsoft-w..-deployment_31bf3856ad364e35_10.0.26100.9974_fccdcae9a06219bf'] " +
        "was not marked by this installer[gle=0x80004005]";

    /// <summary>Nombre del CbsPersist del caso.</summary>
    public const string CsiFaultLog = "CbsPersist_20261217014132.log";

    /// <summary>Título de KB5132057.</summary>
    public const string TitleKb5132057 =
        "2026-11 Actualizacion de version preliminar (KB5132057) (26300.10075)";

    /// <summary>Título de KB5135566.</summary>
    public const string TitleKb5135566 =
        "2026-12 Actualizacion de seguridad (KB5135566) (26300.10248)";

    /// <summary>Título de KB5143899.</summary>
    public const string TitleKb5143899 =
        "2026-12 Actualizacion (KB5143899) (26300.10253)";

    /// <summary>Título de una actualización de Defender que sí se instala.</summary>
    public const string TitleDefender =
        "Actualizacion de inteligencia de seguridad para Microsoft Defender Antivirus - KB2267602 (version 1.467.32.0)";

    /// <summary>Evento XML real (forma exacta de wevtutil /f:xml) de un fallo 20.</summary>
    public const string RealFailureEventXml =
        "<Event xmlns='http://schemas.microsoft.com/win/2004/08/events/event'>" +
        "<System><Provider Name='Microsoft-Windows-WindowsUpdateClient' " +
        "Guid='{945a8954-c147-4acd-923f-40c45405a658}'/><EventID>20</EventID>" +
        "<Version>1</Version><Level>2</Level><Task>1</Task><Opcode>13</Opcode>" +
        "<Keywords>0x8000000000000028</Keywords>" +
        "<TimeCreated SystemTime='2026-12-17T01:17:26.7416712Z'/>" +
        "<EventRecordID>78608</EventRecordID><Correlation/>" +
        "<Execution ProcessID='2316' ThreadID='13436'/><Channel>System</Channel>" +
        "<Computer>DESKTOP-EQUIPO</Computer><Security UserID='S-1-5-18'/></System>" +
        "<EventData><Data Name='errorCode'>0x800736b3</Data>" +
        "<Data Name='updateTitle'>2026-12 Actualizacion (KB5143899) (26300.10253)</Data>" +
        "<Data Name='updateGuid'>{a6bcbeb7-f8b5-434c-a241-e582334d25fe}</Data>" +
        "<Data Name='updateRevisionNumber'>1</Data>" +
        "<Data Name='serviceGuid'>{8b24b027-1dee-babb-9a95-3517dfb9c552}</Data>" +
        "</EventData></Event>";

    /// <summary>Construye un evento XML con la forma de wevtutil.</summary>
    public static string EventXml(
        int id,
        string systemTimeUtc,
        string title,
        string? errorCode = null,
        string? updateGuid = null)
    {
        var errorData = errorCode is null
            ? string.Empty
            : $"<Data Name='errorCode'>{errorCode}</Data>";
        return
            "<Event xmlns='http://schemas.microsoft.com/win/2004/08/events/event'>" +
            "<System><Provider Name='Microsoft-Windows-WindowsUpdateClient' " +
            "Guid='{945a8954-c147-4acd-923f-40c45405a658}'/><EventID>" + id + "</EventID>" +
            "<Version>1</Version><Level>2</Level><Task>1</Task><Opcode>13</Opcode>" +
            "<Keywords>0x8000000000000028</Keywords>" +
            $"<TimeCreated SystemTime='{systemTimeUtc}'/>" +
            "<EventRecordID>1</EventRecordID><Correlation/>" +
            "<Execution ProcessID='2316' ThreadID='1'/><Channel>System</Channel>" +
            "<Computer>EQUIPO</Computer><Security UserID='S-1-5-18'/></System>" +
            "<EventData>" + errorData +
            $"<Data Name='updateTitle'>{title}</Data>" +
            $"<Data Name='updateGuid'>{updateGuid ?? UpdateGuid}</Data>" +
            "<Data Name='updateRevisionNumber'>1</Data>" +
            "</EventData></Event>";
    }

    /// <summary>XML del registro de eventos con el caso real completo.</summary>
    public static string RealCaseEventLogXml()
    {
        return string.Concat(
            EventXml(43, "2026-11-27T02:59:02.000Z", TitleKb5132057),
            EventXml(20, "2026-11-27T03:05:47.000Z", TitleKb5132057, "0x800736b3"),
            EventXml(20, "2026-11-29T22:05:53.000Z", TitleKb5132057, "0x800736b3"),
            EventXml(43, "2026-12-09T04:11:37.000Z", TitleKb5135566),
            EventXml(20, "2026-12-09T04:23:15.000Z", TitleKb5135566, "0x800736b3"),
            EventXml(43, "2026-12-16T00:33:07.000Z", TitleKb5143899),
            EventXml(20, "2026-12-16T00:41:51.000Z", TitleKb5143899, "0x800736b3"),
            EventXml(19, "2026-12-17T01:09:54.000Z", TitleDefender),
            EventXml(43, "2026-12-17T01:05:47.000Z", TitleKb5143899),
            EventXml(20, "2026-12-17T01:17:26.000Z", TitleKb5143899, "0x800736b3"));
    }

    /// <summary>Línea TSV de ReportingEvents.log.</summary>
    public static string ReportingLine(
        string lineGuid,
        string localTimestamp,
        int code,
        string tag,
        string updateGuid,
        string errorHex,
        string status,
        string message)
    {
        var sequence = "seq.1.0";
        return string.Join(
            "\t",
            lineGuid,
            localTimestamp,
            "1",
            code.ToString(),
            tag,
            "101",
            updateGuid,
            "1",
            errorHex,
            "MoUpdateOrchestrator",
            status,
            "Content Install",
            message,
            sequence);
    }

    /// <summary>ReportingEvents.log con los cinco fallos del caso real.</summary>
    public static string RealCaseReportingLog()
    {
        var lines = new[]
        {
            ReportingLine(
                "{69EF9C98-8F2D-45E6-A0BA-2FFE750AAE4C}",
                "2026-11-26 22:05:47:403-0500",
                182,
                "[AGENT_INSTALLING_FAILED]",
                "{71AB9CFC-4BDF-48B7-B7AD-7F4CE4605CD7}",
                "800736b3",
                "Failure",
                "Installation Failure: Windows failed to install the following update with error " +
                "0x800736b3: " + TitleKb5132057 + "."),
            ReportingLine(
                "{E7D9FB60-8868-40C3-8843-29C4944A2D1C}",
                "2026-11-29 17:05:53:860-0500",
                182,
                "[AGENT_INSTALLING_FAILED]",
                "{71AB9CFC-4BDF-48B7-B7AD-7F4CE4605CD7}",
                "800736b3",
                "Failure",
                "Installation Failure: Windows failed to install the following update with error " +
                "0x800736b3: " + TitleKb5132057 + "."),
            ReportingLine(
                "{B393D94E-F525-49B2-9640-E3DF8F7F71B1}",
                "2026-12-08 23:23:15:649-0500",
                182,
                "[AGENT_INSTALLING_FAILED]",
                "{03095886-2DEE-4E03-A436-A7DE29D7A647}",
                "800736b3",
                "Failure",
                "Installation Failure: Windows failed to install the following update with error " +
                "0x800736b3: " + TitleKb5135566 + "."),
            ReportingLine(
                "{99C59520-F23B-4481-9382-C8D3FEF50A68}",
                "2026-12-15 19:41:51:288-0500",
                182,
                "[AGENT_INSTALLING_FAILED]",
                UpdateGuid,
                "800736b3",
                "Failure",
                "Installation Failure: Windows failed to install the following update with error " +
                "0x800736b3: " + TitleKb5143899 + "."),
            ReportingLine(
                "{359DD6D6-BEC1-41B8-9B89-4380FA18C462}",
                "2026-12-16 20:17:26:741-0500",
                182,
                "[AGENT_INSTALLING_FAILED]",
                UpdateGuid,
                "800736b3",
                "Failure",
                "Installation Failure: Windows failed to install the following update with error " +
                "0x800736b3: " + TitleKb5143899 + "."),
            ReportingLine(
                "{60C53693-EAD7-4A47-814D-B0EF8AAE4921}",
                "2026-12-16 20:52:12:255-0500",
                147,
                "[AGENT_DETECTION_FINISHED]",
                "{9482F4B4-E343-43B6-B170-9A65BC822C77}",
                "0",
                "Success",
                "Windows Update Client successfully detected 0 updates."),
        };

        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>Paquetes RollupFix del caso: sanos, atascado y huérfano .9974.</summary>
    public static IReadOnlyList<ServicingPackageInfo> RealCasePackages()
    {
        return new[]
        {
            new ServicingPackageInfo
            {
                Name = InstalledPackage,
                CurrentState = 64,
                Version = "26100.10248.1.23",
            },
            new ServicingPackageInfo
            {
                Name = "Package_for_RollupFix~31bf3856ad364e35~amd64~~26100.10253.1.1",
                CurrentState = 64,
                Version = "26100.10253.1.1",
            },
            new ServicingPackageInfo
            {
                Name = PendingStuckPackage,
                CurrentState = 112,
                Version = "26100.9818.1.42",
            },
            new ServicingPackageInfo
            {
                Name = OrphanPackage,
                CurrentState = 32,
                Version = "26100.9974.1.23",
            },
        };
    }

    /// <summary>Datos del sistema completos y razonables.</summary>
    public static WindowsUpdateSystemFacts GoodFacts()
    {
        return new WindowsUpdateSystemFacts
        {
            CurrentBuild = "26300.9818",
            SystemDriveFreeBytes = 80L * 1024 * 1024 * 1024,
            SystemDriveTotalBytes = 500L * 1024 * 1024 * 1024,
            PendingReboot = false,
            WinRePresent = true,
            ServicingStackVersion = "10.0.26100.7019",
            RequiredServicingStackVersion = null,
            UpdateServices = new[]
            {
                new WindowsUpdateServiceState { Name = "wuauserv", Running = true },
                new WindowsUpdateServiceState { Name = "bits", Running = true },
                new WindowsUpdateServiceState { Name = "cryptsvc", Running = true },
            },
            SoftwareDistributionBytes = 2L * 1024 * 1024 * 1024,
            Catroot2Bytes = 50L * 1024 * 1024,
            LastBuildUpdatedAtUtc = null,
        };
    }

    /// <summary>Instantánea del caso real; se pueden apagar fuentes para degradar.</summary>
    public static WindowsUpdateSnapshot RealCaseSnapshot(
        bool includeEventLog = true,
        bool includeReporting = true,
        bool includePackagesAndCsi = true)
    {
        var events = new List<WindowsUpdateEvent>();
        if (includeEventLog)
        {
            events.AddRange(WindowsUpdateEventLogParser.ParseXml(RealCaseEventLogXml()));
        }

        if (includeReporting)
        {
            events.AddRange(ReportingEventsParser.Parse(RealCaseReportingLog()));
        }

        return new WindowsUpdateSnapshot
        {
            Events = events,
            Availability = new WindowsUpdateSourceAvailability
            {
                EventLogRead = includeEventLog,
                ReportingEventsRead = includeReporting,
                PackagesRead = includePackagesAndCsi,
                CbsPersistRead = includePackagesAndCsi,
                SystemFactsRead = true,
            },
            Facts = GoodFacts(),
            RollupFixPackages = includePackagesAndCsi
                ? RealCasePackages()
                : Array.Empty<ServicingPackageInfo>(),
            LatestCsiFaultLine = includePackagesAndCsi ? CsiFaultLine : null,
            LatestCsiFaultLog = includePackagesAndCsi ? CsiFaultLog : null,
        };
    }

    /// <summary>Evento de fallo sintético.</summary>
    public static WindowsUpdateEvent Failure(
        int kind,
        string timeUtc,
        string title,
        uint? errorCode,
        WindowsUpdateEventSource source = WindowsUpdateEventSource.EventLog)
    {
        return new WindowsUpdateEvent
        {
            Kind = (WindowsUpdateEventKind)kind,
            TimestampUtc = DateTimeOffset.Parse(
                timeUtc,
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.AssumeUniversal |
                System.Globalization.DateTimeStyles.AdjustToUniversal),
            Title = title,
            KbIds = WindowsUpdateEventLogParser.ExtractKbIds(title),
            ErrorCode = errorCode,
            Source = source,
        };
    }
}
