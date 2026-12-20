using System.Text.Json.Serialization;

namespace RongoBoost.Core.WindowsUpdate;

/// <summary>Tipo de evento de Windows Update que interesa al diagnostico.</summary>
public enum WindowsUpdateEventKind
{
    /// <summary>Evento 19: actualizacion instalada correctamente.</summary>
    Installed = 19,

    /// <summary>Evento 20: fallo de instalacion.</summary>
    Failed = 20,

    /// <summary>Evento 43: inicio de instalacion.</summary>
    Started = 43,
}

/// <summary>Fuente de la que salio un evento.</summary>
public enum WindowsUpdateEventSource
{
    /// <summary>Registro de eventos de Windows (System, proveedor WindowsUpdateClient).</summary>
    EventLog,

    /// <summary>Archivo %SystemRoot%\SoftwareDistribution\ReportingEvents.log.</summary>
    ReportingEvents,
}

/// <summary>
/// Un intento de instalacion de Windows Update, ya normalizado desde
/// cualquiera de las dos fuentes. Es un dato inmutable y solo de lectura.
/// </summary>
public sealed record WindowsUpdateEvent
{
    /// <summary>Tipo de evento (19, 20 o 43).</summary>
    public required WindowsUpdateEventKind Kind { get; init; }

    /// <summary>Momento del evento en UTC.</summary>
    public required DateTimeOffset TimestampUtc { get; init; }

    /// <summary>Titulo de la actualizacion tal y como lo publica Windows.</summary>
    public string Title { get; init; } = string.Empty;

    /// <summary>KB o KBs encontrados en el titulo, normalizados en mayusculas.</summary>
    public IReadOnlyList<string> KbIds { get; init; } = Array.Empty<string>();

    /// <summary>GUID de la actualizacion, si la fuente lo trae.</summary>
    public string? UpdateGuid { get; init; }

    /// <summary>Codigo de error (solo eventos de fallo), o null si no se pudo leer.</summary>
    public uint? ErrorCode { get; init; }

    /// <summary>Fuente de la que se obtuvo.</summary>
    public WindowsUpdateEventSource Source { get; init; }

    /// <summary>Primer KB del titulo, o null si no hay.</summary>
    [JsonIgnore]
    public string? PrimaryKb => KbIds.Count == 0 ? null : KbIds[0];
}

/// <summary>
/// Que fuentes de evidencia se pudieron leer en el equipo. Permite degradar
/// de forma honesta: un false se traduce en "sin datos" o en nota de parcial,
/// nunca en una conclusion inventada.
/// </summary>
public sealed record WindowsUpdateSourceAvailability
{
    /// <summary>Se pudo consultar el registro de eventos de Windows.</summary>
    public bool EventLogRead { get; init; }

    /// <summary>Se pudo leer ReportingEvents.log.</summary>
    public bool ReportingEventsRead { get; init; }

    /// <summary>Se pudo leer el CbsPersist mas reciente.</summary>
    public bool CbsPersistRead { get; init; }

    /// <summary>Se pudo leer el estado de los paquetes CBS.</summary>
    public bool PackagesRead { get; init; }

    /// <summary>Se pudieron leer los datos del sistema (disco, build, servicios...).</summary>
    public bool SystemFactsRead { get; init; }
}

/// <summary>Estado de un paquete de servicing tal y como lo guarda CBS.</summary>
public sealed record ServicingPackageInfo
{
    /// <summary>Nombre completo del paquete (p. ej. Package_for_RollupFix~...).</summary>
    public required string Name { get; init; }

    /// <summary>Valor CurrentState del registro de CBS.</summary>
    public int CurrentState { get; init; }

    /// <summary>Version extraida del nombre, p. ej. 26100.9974.1.23.</summary>
    public string? Version { get; init; }
}

/// <summary>Estado conocido de un servicio de Windows Update.</summary>
public sealed record WindowsUpdateServiceState
{
    /// <summary>Nombre corto del servicio (wuauserv, bits, cryptsvc).</summary>
    public required string Name { get; init; }

    /// <summary>true en ejecucion, false detenido, null si no se pudo saber.</summary>
    public bool? Running { get; init; }
}

/// <summary>
/// Datos de solo lectura del equipo que acompanan al diagnostico de Windows
/// Update. Todos los campos son opcionales: null significa "sin datos", nunca
/// un valor por defecto inventado.
/// </summary>
public sealed record WindowsUpdateSystemFacts
{
    /// <summary>Build actual, p. ej. 26300.9818.</summary>
    public string? CurrentBuild { get; init; }

    /// <summary>Espacio libre en el disco del sistema, en bytes.</summary>
    public long? SystemDriveFreeBytes { get; init; }

    /// <summary>Tamano total del disco del sistema, en bytes.</summary>
    public long? SystemDriveTotalBytes { get; init; }

    /// <summary>Hay un reinicio pendiente de Windows Update o servicing.</summary>
    public bool? PendingReboot { get; init; }

    /// <summary>Se detecto el Entorno de recuperacion (WinRE).</summary>
    public bool? WinRePresent { get; init; }

    /// <summary>Version del servicing stack detectada, si se pudo leer.</summary>
    public string? ServicingStackVersion { get; init; }

    /// <summary>Minimo exigido por la KB; null si no hay dato local para contrastar.</summary>
    public string? RequiredServicingStackVersion { get; init; }

    /// <summary>Estado de los servicios de Windows Update.</summary>
    public IReadOnlyList<WindowsUpdateServiceState> UpdateServices { get; init; } =
        Array.Empty<WindowsUpdateServiceState>();

    /// <summary>Tamano de SoftwareDistribution, en bytes.</summary>
    public long? SoftwareDistributionBytes { get; init; }

    /// <summary>Tamano de catroot2, en bytes.</summary>
    public long? Catroot2Bytes { get; init; }

    /// <summary>
    /// Ultima vez que cambio el build del sistema, si el llamador lo conoce.
    /// Null = no verificable; no se usa para afirmar antiguedad.
    /// </summary>
    public DateTimeOffset? LastBuildUpdatedAtUtc { get; init; }
}

/// <summary>Instantanea de solo lectura que consume el diagnostico.</summary>
public sealed record WindowsUpdateSnapshot
{
    /// <summary>Eventos 19/20/43 de todas las fuentes disponibles.</summary>
    public IReadOnlyList<WindowsUpdateEvent> Events { get; init; } = Array.Empty<WindowsUpdateEvent>();

    /// <summary>Fuentes que se pudieron leer.</summary>
    public WindowsUpdateSourceAvailability Availability { get; init; } = new();

    /// <summary>Datos del equipo para prerrequisitos y evidencia local.</summary>
    public WindowsUpdateSystemFacts Facts { get; init; } = new();

    /// <summary>Paquetes RollupFix leidos de CBS.</summary>
    public IReadOnlyList<ServicingPackageInfo> RollupFixPackages { get; init; } =
        Array.Empty<ServicingPackageInfo>();

    /// <summary>Primera linea CSI (F) del CbsPersist mas reciente, si se leyo.</summary>
    public string? LatestCsiFaultLine { get; init; }

    /// <summary>Nombre del archivo CbsPersist del que salio la linea.</summary>
    public string? LatestCsiFaultLog { get; init; }
}

/// <summary>Semaforo de la tarjeta de Windows Update.</summary>
public enum UpdateTrafficLight
{
    /// <summary>Sin datos suficientes.</summary>
    Unknown,

    /// <summary>Verde: sin fallos.</summary>
    Ok,

    /// <summary>Ambar: fallo puntual.</summary>
    Warning,

    /// <summary>Rojo: fallo cronico.</summary>
    Critical,
}

/// <summary>Clasificacion del historial de fallos.</summary>
public enum UpdateFailurePattern
{
    /// <summary>No se pudo leer ninguna fuente del historial.</summary>
    NoData,

    /// <summary>Historial leido y sin fallos.</summary>
    NoFailures,

    /// <summary>Fallo puntual (uno, distinto o resuelto por reintento).</summary>
    Isolated,

    /// <summary>Fallo cronico (mismo error en 2+ KB, 2+ intentos o build parado).</summary>
    Chronic,
}

/// <summary>Fallo concreto del historial, ya deduplicado.</summary>
public sealed record WindowsUpdateFailure
{
    /// <summary>Clave de la actualizacion: KB si la hay; si no, titulo normalizado.</summary>
    public required string UpdateKey { get; init; }

    /// <summary>Titulo publicado por Windows.</summary>
    public string Title { get; init; } = string.Empty;

    /// <summary>KB o KBs del titulo.</summary>
    public IReadOnlyList<string> KbIds { get; init; } = Array.Empty<string>();

    /// <summary>Codigo de error del intento, si se conoce.</summary>
    public uint? ErrorCode { get; init; }

    /// <summary>Momento del fallo en UTC.</summary>
    public DateTimeOffset FailedAtUtc { get; init; }

    /// <summary>Hubo una instalacion correcta posterior de la misma actualizacion.</summary>
    public bool ResolvedByLaterSuccess { get; init; }

    /// <summary>Primer KB, o null.</summary>
    [JsonIgnore]
    public string? PrimaryKb => KbIds.Count == 0 ? null : KbIds[0];
}

/// <summary>Prueba local que respalda la causa probable.</summary>
public sealed record WindowsUpdateEvidenceItem
{
    /// <summary>Fuente de la evidencia (Codigo, Paquetes CBS, CbsPersist, Disco...).</summary>
    public required string Source { get; init; }

    /// <summary>Texto de la evidencia, apto para mostrar.</summary>
    public required string Text { get; init; }
}

/// <summary>Estado de un prerrequisito.</summary>
public enum UpdatePrerequisiteStatus
{
    /// <summary>Cumple.</summary>
    Ok,

    /// <summary>Cumple con reservas.</summary>
    Warning,

    /// <summary>No cumple o falta.</summary>
    Missing,

    /// <summary>Sin datos para decidir.</summary>
    Unknown,
}

/// <summary>Un prerrequisito evaluado.</summary>
public sealed record UpdatePrerequisiteItem
{
    /// <summary>Id estable (space, servicing-stack, winre, reboot, services, cache).</summary>
    public required string Id { get; init; }

    /// <summary>Titulo legible.</summary>
    public required string Title { get; init; }

    /// <summary>Estado.</summary>
    public UpdatePrerequisiteStatus Status { get; init; }

    /// <summary>Detalle honesto, incluido "sin datos".</summary>
    public string Detail { get; init; } = string.Empty;
}

/// <summary>Evaluacion completa de prerequisitos.</summary>
public sealed record WindowsUpdatePrerequisiteReport
{
    /// <summary>Elementos en orden fijo.</summary>
    public IReadOnlyList<UpdatePrerequisiteItem> Items { get; init; } =
        Array.Empty<UpdatePrerequisiteItem>();
}

/// <summary>Informe completo del diagnostico de Windows Update.</summary>
public sealed record WindowsUpdateDiagnosisReport
{
    /// <summary>Patron detectado.</summary>
    public required UpdateFailurePattern Pattern { get; init; }

    /// <summary>Semaforo.</summary>
    public UpdateTrafficLight TrafficLight { get; init; }

    /// <summary>Frase unica con el resumen.</summary>
    public string Summary { get; init; } = string.Empty;

    /// <summary>Causa probable.</summary>
    public UpdateFailureCause Cause { get; init; } = UpdateFailureCause.Unknown;

    /// <summary>Traduccion legible de la causa.</summary>
    public string CauseDescription { get; init; } = string.Empty;

    /// <summary>Codigo de error repetido (o el del fallo puntual).</summary>
    public uint? RepeatedErrorCode { get; init; }

    /// <summary>Codigo en hexadecimal, p. ej. 0x800736B3.</summary>
    public string? RepeatedErrorText { get; init; }

    /// <summary>KBs afectadas por fallos.</summary>
    public IReadOnlyList<string> AffectedKbs { get; init; } = Array.Empty<string>();

    /// <summary>Fallos deduplicados en orden cronologico.</summary>
    public IReadOnlyList<WindowsUpdateFailure> Failures { get; init; } =
        Array.Empty<WindowsUpdateFailure>();

    /// <summary>Numero de intentos fallidos deduplicados.</summary>
    public int FailedAttemptCount { get; init; }

    /// <summary>Ultimo fallo en UTC.</summary>
    public DateTimeOffset? LastFailureAtUtc { get; init; }

    /// <summary>Ultima actualizacion instalada correctamente.</summary>
    public string? LastInstalledUpdate { get; init; }

    /// <summary>Momento de la ultima instalacion correcta.</summary>
    public DateTimeOffset? LastInstalledAtUtc { get; init; }

    /// <summary>Paquete RollupFix en estado anomalo (solo 0x800736B3).</summary>
    public string? OrphanPackageName { get; init; }

    /// <summary>CurrentState del paquete huerfano.</summary>
    public int? OrphanPackageState { get; init; }

    /// <summary>Version del paquete huerfano (p. ej. 26100.9974.1.23).</summary>
    public string? OrphanPackageVersion { get; init; }

    /// <summary>Linea CSI (F) leida de CbsPersist.</summary>
    public string? CsiFaultLine { get; init; }

    /// <summary>Version de componente extraida de la linea CSI, p. ej. 10.0.26100.9974.</summary>
    public string? CsiFaultVersion { get; init; }

    /// <summary>Identidad TLC extraida de la linea CSI.</summary>
    public string? CsiFaultTlc { get; init; }

    /// <summary>Evidencias locales reunidas.</summary>
    public IReadOnlyList<WindowsUpdateEvidenceItem> Evidence { get; init; } =
        Array.Empty<WindowsUpdateEvidenceItem>();

    /// <summary>Notas de degradacion parcial o limites.</summary>
    public IReadOnlyList<string> Notes { get; init; } = Array.Empty<string>();

    /// <summary>True si falto alguna fuente relevante para la conclusion.</summary>
    public bool IsPartial { get; init; }

    /// <summary>Fuentes disponibles.</summary>
    public WindowsUpdateSourceAvailability Availability { get; init; } = new();

    /// <summary>Prerrequisitos evaluados.</summary>
    public WindowsUpdatePrerequisiteReport Prerequisites { get; init; } = new();

    /// <summary>Build actual del sistema.</summary>
    public string? CurrentBuild { get; init; }

    /// <summary>Build sin actualizar mas de 21 dias (solo si hay fecha conocida).</summary>
    public bool BuildStale { get; init; }

    /// <summary>Dias desde la ultima actualizacion de build, si se conoce.</summary>
    public int? BuildAgeDays { get; init; }
}
