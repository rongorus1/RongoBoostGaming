namespace RongoBoost.Core.Diagnostics;

/// <summary>
/// Politica del inventario de dispositivos instalados: que clases son
/// hardware relevante, con que importancia y de donde se actualizan.
///
/// La clasificacion es por clase de dispositivo, no por nombre de producto:
/// el nombre comercial cambia con cada generacion y no sirve como contrato.
/// Las clases de servicio o virtuales (Extension, SoftwareComponent, Volume...)
/// se descartan antes de leer sus instancias.
/// </summary>
internal static class DriverCatalog
{
    /// <summary>Filas maximas por clase antes de marcar el recorte.</summary>
    public const int MaxRowsPerClass = 12;

    private static readonly DriverUpdateSource WindowsUpdate = new(
        DriverUpdateKind.WindowsUpdate,
        DriverUpdateSources.WindowsUpdateUrl,
        DriverUpdateSources.WindowsUpdateLabel);

    private static readonly DriverUpdateSource Nvidia = new(
        DriverUpdateKind.Vendor,
        "https://www.nvidia.com/en-us/drivers/",
        "Descargar de NVIDIA");

    private static readonly DriverUpdateSource Amd = new(
        DriverUpdateKind.Vendor,
        "https://www.amd.com/en/support/download/drivers.html",
        "Descargar de AMD");

    private static readonly DriverUpdateSource Intel = new(
        DriverUpdateKind.Vendor,
        "https://www.intel.com/content/www/us/en/support/detect.html",
        "Descargar de Intel");

    /// <summary>
    /// Clases que no representan hardware que el usuario vea en el
    /// Administrador de dispositivos. Se excluyen por completo: no se leen
    /// sus instancias ni cuentan para el tope por clase.
    /// </summary>
    private static readonly HashSet<string> NonHardwareClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Extension",
        "SoftwareComponent",
        "SoftwareDevice",
        "Volume",
        "VolumeSnapshot",
        "SecurityDevices",
        "WSDPrintDevice",
        "System",
        "PrintQueue",
        "AudioEndpoint",
        "MidiEndpoint",
        "AudioProcessingObject",
        "XnaComposite",
        "Firmware",
        "Computer",
        "Processor",
    };

    private static readonly Dictionary<string, DriverImportance> ImportanceByClass =
        new(StringComparer.OrdinalIgnoreCase)
        {
            // Critico: sin esto no hay imagen ni acceso al almacenamiento.
            ["Display"] = DriverImportance.Critical,
            ["HDC"] = DriverImportance.Critical,
            ["SCSIAdapter"] = DriverImportance.Critical,

            // Alto: red, sonido, perifericos inalambricos y controladoras USB.
            ["Net"] = DriverImportance.High,
            ["MEDIA"] = DriverImportance.High,
            ["Bluetooth"] = DriverImportance.High,
            ["SmartCardReader"] = DriverImportance.High,
            ["USB"] = DriverImportance.High,

            // Medio: entrada, imagen y energia.
            ["HIDClass"] = DriverImportance.Medium,
            ["Mouse"] = DriverImportance.Medium,
            ["Keyboard"] = DriverImportance.Medium,
            ["Camera"] = DriverImportance.Medium,
            ["Monitor"] = DriverImportance.Medium,
            ["Battery"] = DriverImportance.Medium,

            // Bajo: siguen siendo hardware, pero rara vez afectan al juego.
            ["Printer"] = DriverImportance.Low,
            ["Ports"] = DriverImportance.Low,
            ["Modem"] = DriverImportance.Low,
            ["IrDA"] = DriverImportance.Low,
            ["Image"] = DriverImportance.Low,
        };

    /// <summary>
    /// Respaldo por GUID para equipos donde el valor <c>Class</c> de la clave
    /// no se pueda leer. Solo cubre las clases mas comunes; el nombre real se
    /// toma siempre del registro cuando esta disponible.
    /// </summary>
    private static readonly Dictionary<string, string> KnownClassesByGuid =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["4d36e968-e325-11ce-bfc1-08002be10318"] = "Display",
            ["4d36e96c-e325-11ce-bfc1-08002be10318"] = "MEDIA",
            ["4d36e972-e325-11ce-bfc1-08002be10318"] = "Net",
            ["4d36e96a-e325-11ce-bfc1-08002be10318"] = "HDC",
            ["4d36e97b-e325-11ce-bfc1-08002be10318"] = "SCSIAdapter",
            ["36fc9e60-c465-11cf-8056-444553540000"] = "USB",
            ["e0cbf06c-cd8b-4647-bb8a-263b43f0f974"] = "Bluetooth",
            ["745a17a0-74d3-11d0-b6fe-00a0c90f57da"] = "HIDClass",
            ["4d36e96f-e325-11ce-bfc1-08002be10318"] = "Mouse",
            ["4d36e96b-e325-11ce-bfc1-08002be10318"] = "Keyboard",
            ["4d36e96e-e325-11ce-bfc1-08002be10318"] = "Monitor",
            ["4d36e978-e325-11ce-bfc1-08002be10318"] = "Ports",
            ["4d36e979-e325-11ce-bfc1-08002be10318"] = "Printer",
            ["50dd5230-ba8a-11d1-bf5d-0000f805f530"] = "SmartCardReader",
        };

    /// <summary>
    /// True si la clase es hardware que merece aparecer en el inventario. El
    /// resto (servicio, virtual o no clasificado) se filtra en el colector.
    /// </summary>
    public static bool IsRelevant(string? className)
    {
        if (string.IsNullOrWhiteSpace(className))
        {
            return false;
        }

        var name = className.Trim();
        return !NonHardwareClasses.Contains(name) && ImportanceByClass.ContainsKey(name);
    }

    /// <summary>
    /// Importancia de la clase, o null si la clase no se devuelve. La
    /// comparacion ignora mayusculas porque el registro publica "MEDIA" y
    /// otras fuentes usan "Media".
    /// </summary>
    public static DriverImportance? Classify(string? className)
    {
        if (string.IsNullOrWhiteSpace(className))
        {
            return null;
        }

        var name = className.Trim();
        return NonHardwareClasses.Contains(name)
            ? null
            : ImportanceByClass.TryGetValue(name, out var importance) ? importance : null;
    }

    /// <summary>
    /// Nombre de clase a partir del GUID de la clave, sin llaves. Devuelve
    /// null si el GUID no esta en el respaldo.
    /// </summary>
    public static string? KnownClassName(string? classId)
    {
        if (string.IsNullOrWhiteSpace(classId))
        {
            return null;
        }

        var key = classId.Trim().Trim('{', '}');
        return KnownClassesByGuid.TryGetValue(key, out var name) ? name : null;
    }

    /// <summary>
    /// Fuente de actualizacion: fabricante reconocido por <c>ProviderName</c>
    /// o Windows Update. Nunca devuelve una URL vacia.
    /// </summary>
    public static DriverUpdateSource ResolveUpdate(string? className, string? provider)
    {
        var vendor = provider?.Trim() ?? string.Empty;

        if (vendor.Contains("nvidia", StringComparison.OrdinalIgnoreCase))
        {
            return Nvidia;
        }

        if (vendor.Contains("amd", StringComparison.OrdinalIgnoreCase) ||
            vendor.Contains("advanced micro devices", StringComparison.OrdinalIgnoreCase))
        {
            return Amd;
        }

        if (vendor.Contains("intel", StringComparison.OrdinalIgnoreCase))
        {
            return Intel;
        }

        // Realtek, Microsoft, genericos y desconocidos: no hay una pagina
        // unica fiable por producto, asi que se dirige a Windows Update.
        // Tampoco se inventa un fabricante por la clase: Display sin
        // proveedor reconocido sigue siendo Windows Update.
        _ = className;
        return WindowsUpdate;
    }
}
