using RongoBoost.Core.Models;

namespace RongoBoost.Core.Diagnostics;

/// <summary>
/// Identidad del hardware que el diagnostico puede leer sin red y sin WMI:
/// CPU desde el registro, placa y chasis desde SMBIOS, y GPU desde DXGI o,
/// como respaldo, desde el driver Display instalado.
///
/// Es solo informacion: no se deduce el modelo exacto del chipset (depende de
/// la placa) ni se afirma si un driver esta al dia. Todo valor no identificado
/// queda como "Desconocido"; los numeros, en 0.
/// </summary>
public sealed record HardwareInfo
{
    /// <summary>Nombre comercial de la CPU, o "Desconocido".</summary>
    public string CpuName { get; init; } = "Desconocido";

    /// <summary>Fabricante de la CPU: "AMD", "Intel" o "Desconocido".</summary>
    public string CpuVendor { get; init; } = "Desconocido";

    /// <summary>Procesadores logicos que ve el sistema (Environment.ProcessorCount).</summary>
    public int CpuLogicalProcessors { get; init; }

    /// <summary>Frecuencia nominal declarada por Windows en MHz, o 0.</summary>
    public int CpuMhz { get; init; }

    /// <summary>
    /// Familia de chipset deducida del fabricante de la CPU ("AMD", "Intel" o
    /// "Desconocido"). El modelo exacto depende de la placa y no se inventa.
    /// </summary>
    public string ChipsetFamily { get; init; } = "Desconocido";

    /// <summary>Fabricante de la placa base, o "Desconocido".</summary>
    public string BoardManufacturer { get; init; } = "Desconocido";

    /// <summary>Producto de la placa base, o "Desconocido".</summary>
    public string BoardProduct { get; init; } = "Desconocido";

    /// <summary>Fabricante del sistema (SMBIOS tipo 1), o "Desconocido".</summary>
    public string SystemManufacturer { get; init; } = "Desconocido";

    /// <summary>Modelo del sistema (SMBIOS tipo 1), o "Desconocido".</summary>
    public string SystemModel { get; init; } = "Desconocido";

    /// <summary>Tipo de chasis declarado por el firmware.</summary>
    public ChassisType Chassis { get; init; }

    /// <summary>Nombre del adaptador grafico principal, o "Desconocido".</summary>
    public string GpuName { get; init; } = "Desconocido";

    /// <summary>Fabricante de la GPU (NVIDIA, AMD, Intel...), o "Desconocido".</summary>
    public string GpuVendor { get; init; } = "Desconocido";

    /// <summary>El chasis declara un portatil; el soporte del OEM pasa a ser prioritario.</summary>
    public bool IsLaptop => Chassis == ChassisType.Laptop;
}
