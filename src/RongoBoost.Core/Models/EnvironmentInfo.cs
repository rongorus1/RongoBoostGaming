namespace RongoBoost.Core.Models;

/// <summary>Tipo de chasis declarado por el firmware (SMBIOS tipo 3).</summary>
public enum ChassisType
{
    /// <summary>Sin dato o tipo no reconocido.</summary>
    Unknown,

    /// <summary>Sobremesa, torre, todo en uno o mini PC.</summary>
    Desktop,

    /// <summary>Portatil, notebook, convertible o tableta con teclado.</summary>
    Laptop,

    /// <summary>Tableta.</summary>
    Tablet,
}

/// <summary>
/// Datos del equipo obtenidos sin WMI y sin paquetes: SMBIOS para fabricante,
/// modelo, chasis y placa base; DXGI para la GPU; DriveInfo para el disco del
/// sistema. Todo con valor de reserva si la consulta falla.
/// </summary>
public sealed record DeviceInfo
{
    /// <summary>Fabricante del equipo, o "Desconocido".</summary>
    public string Manufacturer { get; init; } = "Desconocido";

    /// <summary>Modelo del equipo, o el nombre del equipo como reserva.</summary>
    public string Model { get; init; } = "Desconocido";

    /// <summary>Fabricante de la placa base (SMBIOS tipo 2), o "Desconocido".</summary>
    public string BoardManufacturer { get; init; } = "Desconocido";

    /// <summary>Producto de la placa base (SMBIOS tipo 2), o "Desconocido".</summary>
    public string BoardProduct { get; init; } = "Desconocido";

    /// <summary>Tipo de equipo deducido del chasis.</summary>
    public ChassisType Chassis { get; init; }

    /// <summary>Nombre del adaptador grafico principal, o "Desconocido".</summary>
    public string GpuName { get; init; } = "Desconocido";

    /// <summary>Proveedor de la GPU (NVIDIA, AMD, Intel...), o "Desconocido".</summary>
    public string GpuVendor { get; init; } = "Desconocido";

    /// <summary>Raiz del disco del sistema (p. ej. "C:\").</summary>
    public string SystemDrive { get; init; } = @"C:\";

    /// <summary>Tamano total del disco del sistema en bytes (0 si no se pudo leer).</summary>
    public long SystemDriveTotalBytes { get; init; }

    /// <summary>Espacio libre del disco del sistema en bytes (0 si no se pudo leer).</summary>
    public long SystemDriveFreeBytes { get; init; }
}

/// <summary>
/// Foto del entorno en el momento del analisis. Solo informacion: el motor
/// de limpieza decide con el catalogo y las guardas, no con esto.
/// </summary>
public sealed record EnvironmentSnapshot
{
    /// <summary>Datos del equipo.</summary>
    public required DeviceInfo Device { get; init; }

    /// <summary>Procesos vigilados que estan abiertos (discord, steam...).</summary>
    public IReadOnlyList<string> OpenApps { get; init; } = Array.Empty<string>();

    /// <summary>Hay un reinicio de Windows pendiente (pending.xml).</summary>
    public bool PendingReboot { get; init; }

    /// <summary>Heuristica: TiWorker o TrustedInstaller en ejecucion.</summary>
    public bool UpdateInProgress { get; init; }

    /// <summary>La GPU detectada es NVIDIA (o el sistema declara una).</summary>
    public bool HasNvidia { get; init; }
}
