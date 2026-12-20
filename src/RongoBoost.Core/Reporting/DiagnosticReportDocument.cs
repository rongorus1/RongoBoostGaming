using System.Reflection;

namespace RongoBoost.Core.Reporting;

/// <summary>
/// Modelo estructurado del informe diagnóstico (contrato versionado del JSON).
/// Es un objeto mutable solo para que el redactor pueda recorrerlo y
/// sustituir cadenas en profundidad antes de renderizarlo; una vez devuelto
/// en una vista previa se considera de solo lectura para el llamador.
/// </summary>
public sealed class DiagnosticReportDocument
{
    /// <summary>Versión actual del esquema del informe.</summary>
    public const int CurrentSchemaVersion = 1;

    /// <summary>Versión del esquema; permite evolucionar el JSON sin ambigüedad.</summary>
    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    /// <summary>Nombre del producto que genera el informe.</summary>
    public string Generator { get; set; } = ProductInfo.DisplayName;

    /// <summary>Versión de la aplicación.</summary>
    public string AppVersion { get; set; } = string.Empty;

    /// <summary>Instante de generación.</summary>
    public DateTimeOffset GeneratedAt { get; set; }

    /// <summary>Qué datos personales se incluyeron y cuáles se ocultaron.</summary>
    public DiagnosticReportPrivacy Privacy { get; set; } = new();

    /// <summary>Nombre del equipo; null si se ocultó por privacidad.</summary>
    public string? MachineName { get; set; }

    /// <summary>Nombre de usuario; null si se ocultó por privacidad.</summary>
    public string? UserName { get; set; }

    /// <summary>Sección de sistema; null si está desactivada o no hay hechos disponibles.</summary>
    public ReportSystemInfo? System { get; set; }

    /// <summary>Sección de hardware; null si está desactivada o no hay diagnóstico disponible.</summary>
    public ReportHardware? Hardware { get; set; }

    /// <summary>
    /// Resumen del diagnóstico; null si la sección de drivers está desactivada
    /// o no hay captura disponible.
    /// </summary>
    public ReportDiagnosticsSummary? Diagnostics { get; set; }

    /// <summary>
    /// Controladores a revisar por componente; null si está desactivada o no
    /// hay captura disponible.
    /// </summary>
    public List<ReportDriverAdvice>? Advice { get; set; }

    /// <summary>
    /// Dispositivos que merecen revisión; null si está desactivada o no hay
    /// captura disponible.
    /// </summary>
    public List<ReportDriverReview>? DriversToReview { get; set; }

    /// <summary>
    /// Redistribuibles revisados; null si la sección está desactivada o no hay
    /// diagnóstico disponible.
    /// </summary>
    public List<ReportRuntime>? Runtimes { get; set; }

    /// <summary>Recomendaciones; null si la sección está desactivada.</summary>
    public List<ReportRecommendation>? Recommendations { get; set; }

    /// <summary>Avisos; null si la sección está desactivada.</summary>
    public List<string>? Warnings { get; set; }

    /// <summary>Historial de limpiezas; null si no se pidió.</summary>
    public List<ReportHistoryEntry>? History { get; set; }

    /// <summary>Resultados de salud; null si no se pidió.</summary>
    public List<ReportHealthResult>? Health { get; set; }
}

/// <summary>Banderas de privacidad aplicadas al informe.</summary>
public sealed class DiagnosticReportPrivacy
{
    /// <summary>El informe conserva el nombre del equipo.</summary>
    public bool MachineNameIncluded { get; set; }

    /// <summary>El informe conserva el nombre de usuario.</summary>
    public bool UserNameIncluded { get; set; }

    /// <summary>El informe conserva las rutas personales.</summary>
    public bool PersonalPathsIncluded { get; set; }
}

/// <summary>Datos del sistema operativo y del entorno.</summary>
public sealed class ReportSystemInfo
{
    /// <summary>Nombre y edición de Windows.</summary>
    public string OperatingSystem { get; set; } = string.Empty;

    /// <summary>Número de compilación de Windows (0 si no se conoce).</summary>
    public int OsBuild { get; set; }

    /// <summary>Windows 11 detectado.</summary>
    public bool IsWindows11 { get; set; }

    /// <summary>Memoria RAM total en bytes.</summary>
    public long TotalRamBytes { get; set; }

    /// <summary>Espacio libre del disco del sistema en bytes.</summary>
    public long SystemDriveFreeBytes { get; set; }

    /// <summary>Tamaño total del disco del sistema en bytes.</summary>
    public long SystemDriveTotalBytes { get; set; }

    /// <summary>Porcentaje libre del disco del sistema (redondeado a 1 decimal).</summary>
    public double FreeSpacePercent { get; set; }

    /// <summary>Hay un reinicio de Windows pendiente.</summary>
    public bool PendingReboot { get; set; }

    /// <summary>Hay una actualización de Windows pendiente de instalar.</summary>
    public bool WindowsUpdatePending { get; set; }

    /// <summary>Game Mode activo.</summary>
    public bool GameModeEnabled { get; set; }

    /// <summary>HAGS activo.</summary>
    public bool HagsEnabled { get; set; }

    /// <summary>Aplicaciones que se inician con Windows.</summary>
    public int StartupAppCount { get; set; }

    /// <summary>Tamaño de los archivos temporales en bytes.</summary>
    public long TempFilesBytes { get; set; }

    /// <summary>Proveedor de la GPU detectada.</summary>
    public string GpuVendor { get; set; } = string.Empty;

    /// <summary>Días desde la fecha del driver de GPU (0 si se desconoce).</summary>
    public int GpuDriverAgeDays { get; set; }
}

/// <summary>Hardware identificado sin red.</summary>
public sealed class ReportHardware
{
    /// <summary>Nombre comercial de la CPU.</summary>
    public string CpuName { get; set; } = "Desconocido";

    /// <summary>Fabricante de la CPU.</summary>
    public string CpuVendor { get; set; } = "Desconocido";

    /// <summary>Procesadores lógicos.</summary>
    public int CpuLogicalProcessors { get; set; }

    /// <summary>Frecuencia nominal en MHz (0 si se desconoce).</summary>
    public int CpuMhz { get; set; }

    /// <summary>Familia de chipset.</summary>
    public string ChipsetFamily { get; set; } = "Desconocido";

    /// <summary>Fabricante de la placa base.</summary>
    public string BoardManufacturer { get; set; } = "Desconocido";

    /// <summary>Producto de la placa base.</summary>
    public string BoardProduct { get; set; } = "Desconocido";

    /// <summary>Fabricante del sistema.</summary>
    public string SystemManufacturer { get; set; } = "Desconocido";

    /// <summary>Modelo del sistema.</summary>
    public string SystemModel { get; set; } = "Desconocido";

    /// <summary>Chasis: "desktop", "laptop", "tablet" o "unknown".</summary>
    public string Chassis { get; set; } = "unknown";

    /// <summary>Nombre del adaptador gráfico principal.</summary>
    public string GpuName { get; set; } = "Desconocido";

    /// <summary>Fabricante de la GPU.</summary>
    public string GpuVendor { get; set; } = "Desconocido";
}

/// <summary>Resumen de la captura del diagnóstico.</summary>
public sealed class ReportDiagnosticsSummary
{
    /// <summary>Instante de la captura; null si no hubo captura.</summary>
    public DateTimeOffset? CapturedAt { get; set; }

    /// <summary>Número total de dispositivos del inventario.</summary>
    public int TotalDriverCount { get; set; }

    /// <summary>Número de dispositivos con problema.</summary>
    public int ProblemDeviceCount { get; set; }

    /// <summary>La consulta de dispositivos con problema respondió.</summary>
    public bool ProblemDevicesAvailable { get; set; }
}

/// <summary>Controladores a revisar por componente.</summary>
public sealed class ReportDriverAdvice
{
    /// <summary>Componente ("CPU y chipset", "Placa", "GPU").</summary>
    public string Component { get; set; } = string.Empty;

    /// <summary>Dato concreto identificado.</summary>
    public string Value { get; set; } = string.Empty;

    /// <summary>Qué cubre la revisión.</summary>
    public string Detail { get; set; } = string.Empty;

    /// <summary>Etiqueta del enlace oficial.</summary>
    public string SourceLabel { get; set; } = string.Empty;

    /// <summary>Enlace oficial de soporte.</summary>
    public string SourceUrl { get; set; } = string.Empty;
}

/// <summary>Dispositivo que merece una revisión de driver.</summary>
public sealed class ReportDriverReview
{
    /// <summary>Severidad: "critical", "high" o "medium".</summary>
    public string Severity { get; set; } = string.Empty;

    /// <summary>Clase del dispositivo.</summary>
    public string DeviceClass { get; set; } = string.Empty;

    /// <summary>Nombre del dispositivo.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Proveedor declarado.</summary>
    public string Provider { get; set; } = string.Empty;

    /// <summary>Versión declarada.</summary>
    public string Version { get; set; } = string.Empty;

    /// <summary>Fecha del driver, si existe.</summary>
    public DateTimeOffset? Date { get; set; }

    /// <summary>Importancia: "critical", "high", "medium" o "low".</summary>
    public string Importance { get; set; } = string.Empty;

    /// <summary>Motivo de la revisión.</summary>
    public string Reason { get; set; } = string.Empty;

    /// <summary>Etiqueta de la acción de actualización recomendada.</summary>
    public string UpdateLabel { get; set; } = string.Empty;
}

/// <summary>Redistribuible revisado.</summary>
public sealed class ReportRuntime
{
    /// <summary>Id estable del redistribuible.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>Nombre para mostrar.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>La ausencia suele impedir jugar.</summary>
    public bool RequiredForGaming { get; set; }

    /// <summary>Está presente en el equipo.</summary>
    public bool Detected { get; set; }

    /// <summary>Versión declarada, si la hay.</summary>
    public string? Version { get; set; }

    /// <summary>La versión instalada es anterior a la esperada.</summary>
    public bool IsOutdated { get; set; }

    /// <summary>Motivo en lenguaje llano.</summary>
    public string Why { get; set; } = string.Empty;

    /// <summary>Enlace oficial de descarga.</summary>
    public string DownloadUrl { get; set; } = string.Empty;
}

/// <summary>Recomendación del motor.</summary>
public sealed class ReportRecommendation
{
    /// <summary>Id estable de la regla.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>Título corto.</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>Motivo.</summary>
    public string Why { get; set; } = string.Empty;

    /// <summary>Evidencia medida.</summary>
    public string Evidence { get; set; } = string.Empty;

    /// <summary>Impacto: "high", "medium", "low" o "info".</summary>
    public string Impact { get; set; } = string.Empty;

    /// <summary>Riesgo: "none", "low", "medium" o "high".</summary>
    public string Risk { get; set; } = string.Empty;

    /// <summary>Es reversible.</summary>
    public bool IsReversible { get; set; }

    /// <summary>Fuente oficial.</summary>
    public string SourceUrl { get; set; } = string.Empty;

    /// <summary>Acción: "openSettings", "openLink", "runCleanup" o "inform".</summary>
    public string ActionKind { get; set; } = string.Empty;

    /// <summary>Destino de la acción.</summary>
    public string ActionTarget { get; set; } = string.Empty;
}

/// <summary>Entrada del historial de limpiezas incluida en el informe.</summary>
public sealed class ReportHistoryEntry
{
    /// <summary>Momento local de la limpieza.</summary>
    public DateTime Timestamp { get; set; }

    /// <summary>Fue una simulación.</summary>
    public bool DryRun { get; set; }

    /// <summary>Espacio libre antes, en GB.</summary>
    public double FreeBeforeGb { get; set; }

    /// <summary>Espacio libre después, en GB.</summary>
    public double FreeAfterGb { get; set; }

    /// <summary>Espacio liberado, en GB.</summary>
    public double FreedGb { get; set; }

    /// <summary>Grupos evaluados.</summary>
    public int Groups { get; set; }
}

/// <summary>Resultado de un comando de salud incluido en el informe.</summary>
public sealed class ReportHealthResult
{
    /// <summary>Id del comando.</summary>
    public string CommandId { get; set; } = string.Empty;

    /// <summary>Título legible.</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>Código de salida (-1 si no llegó a ejecutarse).</summary>
    public int ExitCode { get; set; } = -1;

    /// <summary>Se agotó el tiempo.</summary>
    public bool TimedOut { get; set; }

    /// <summary>Faltó elevación.</summary>
    public bool RequiresElevation { get; set; }

    /// <summary>Duración en milisegundos.</summary>
    public long DurationMilliseconds { get; set; }

    /// <summary>Momento UTC de finalización.</summary>
    public DateTimeOffset FinishedAtUtc { get; set; }

    /// <summary>Salida y error capturados, en orden de llegada.</summary>
    public List<string> Lines { get; set; } = new();
}

/// <summary>Versión de producto leída del ensamblado de Core.</summary>
internal static class ReportProductVersion
{
    private static readonly string Value = Resolve();

    /// <summary>Versión actual de la aplicación (sin metadatos de build).</summary>
    public static string Current => Value;

    private static string Resolve()
    {
        var assembly = typeof(ProductInfo).Assembly;
        var informational = assembly
            .GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>()?
            .InformationalVersion;
        if (!string.IsNullOrWhiteSpace(informational))
        {
            var trimmed = informational.Trim();
            var plus = trimmed.IndexOf('+');
            return plus > 0 ? trimmed[..plus] : trimmed;
        }

        return assembly.GetName().Version?.ToString(3) ?? "desconocida";
    }
}
