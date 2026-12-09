using System.Globalization;
using System.Text;

namespace RongoBoost.Core.Diagnostics;

/// <summary>Componente al que se refiere un consejo de controladores.</summary>
public enum HardwareAdviceKind
{
    /// <summary>CPU y familia de chipset.</summary>
    CpuChipset,

    /// <summary>Placa base (audio, red, USB, Wi-Fi/Bluetooth, almacenamiento).</summary>
    Board,

    /// <summary>GPU y su driver Display.</summary>
    Gpu,
}

/// <summary>
/// Una fila de "controladores a revisar" por componente: que hardware se
/// identifico, que cubre la revision y el enlace oficial de soporte. No afirma
/// que exista una version nueva: solo indica donde revisar.
/// </summary>
public sealed record HardwareAdvice
{
    /// <summary>Componente del consejo.</summary>
    public HardwareAdviceKind Kind { get; init; }

    /// <summary>Nombre del componente ("CPU y chipset", "Placa", "GPU").</summary>
    public string Component { get; init; } = string.Empty;

    /// <summary>Dato concreto identificado, o "No identificado".</summary>
    public string Value { get; init; } = "No identificado";

    /// <summary>Que cubre la revision, con las cifras disponibles.</summary>
    public string Detail { get; init; } = string.Empty;

    /// <summary>Etiqueta del enlace oficial.</summary>
    public string SourceLabel { get; init; } = DriverUpdateSources.WindowsUpdateLabel;

    /// <summary>Enlace oficial; nunca vacio (Windows Update por defecto).</summary>
    public string SourceUrl { get; init; } = DriverUpdateSources.WindowsUpdateUrl;
}

/// <summary>
/// Construye la lista de controladores a revisar a partir del hardware
/// identificado y del inventario de drivers. Es pura: no consulta nada.
///
/// Las razones son deliberadamente conservadoras: un enlace de soporte no es
/// prueba de que haya una version nueva y la app no lo comprueba.
/// </summary>
public static class HardwareAdvicePolicy
{
    private const string Unidentified = "No identificado";
    private const string Unknown = "Desconocido";
    private const string LaptopNotice = "En portátiles, prioriza el soporte del fabricante.";

    // Marcadores que los OEM dejan en SMBIOS cuando no rellenan el campo. No
    // son una marca: se tratan como dato ausente y no se usan para elegir una
    // pagina de soporte.
    private static readonly HashSet<string> GenericNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "System manufacturer",
        "System Product Name",
        "System Version",
        "To be filled by O.E.M.",
        "To be filled by OEM",
        "Default string",
        "OEM",
        "Unknown",
        "Not Specified",
        "None",
        "Base Board Manufacturer",
        "Base Board Product Name",
    };

    private static readonly DriverUpdateSource WindowsUpdate = new(
        DriverUpdateKind.WindowsUpdate,
        DriverUpdateSources.WindowsUpdateUrl,
        DriverUpdateSources.WindowsUpdateLabel);

    /// <summary>
    /// Devuelve una fila por componente (CPU/chipset, placa y GPU). Las filas
    /// sin datos se conservan como "No identificado" con Windows Update.
    /// </summary>
    public static IReadOnlyList<HardwareAdvice> Build(
        HardwareInfo hardware,
        IReadOnlyList<DriverInfo> drivers)
    {
        var info = hardware ?? new HardwareInfo();
        var rows = drivers ?? Array.Empty<DriverInfo>();

        return new[]
        {
            BuildCpuChipset(info),
            BuildBoard(info),
            BuildGpu(info, rows),
        };
    }

    private static HardwareAdvice BuildCpuChipset(HardwareInfo hardware)
    {
        var cpuKnown = !IsUnknown(hardware.CpuName);
        var source = cpuKnown
            ? HardwareUpdateSources.ForChipset(hardware.CpuVendor)
            : WindowsUpdate;

        var family = string.IsNullOrWhiteSpace(hardware.ChipsetFamily)
            ? Unknown
            : hardware.ChipsetFamily.Trim();

        var detail = new StringBuilder();
        detail.Append("Chipset ")
            .Append(family)
            .Append(" (familia; el modelo exacto depende de la placa).");

        var stats = new List<string>(2);
        if (hardware.CpuLogicalProcessors > 0)
        {
            stats.Add($"{hardware.CpuLogicalProcessors} hilos");
        }

        if (hardware.CpuMhz > 0)
        {
            stats.Add($"{hardware.CpuMhz} MHz nominal");
        }

        if (stats.Count > 0)
        {
            detail.Append(' ').Append(string.Join(" · ", stats)).Append('.');
        }

        if (hardware.CpuVendor.Equals("Intel", StringComparison.OrdinalIgnoreCase))
        {
            detail.Append(
                " Intel Chipset INF solo aporta nombres de dispositivo; " +
                "el fabricante de la placa puede publicar un paquete específico.");
        }

        if (hardware.IsLaptop)
        {
            detail.Append(' ').Append(LaptopNotice);
        }

        return new HardwareAdvice
        {
            Kind = HardwareAdviceKind.CpuChipset,
            Component = "CPU y chipset",
            Value = cpuKnown ? hardware.CpuName.Trim() : Unidentified,
            Detail = detail.ToString(),
            SourceLabel = source.Label,
            SourceUrl = source.Url,
        };
    }

    private static HardwareAdvice BuildBoard(HardwareInfo hardware)
    {
        // En portatiles manda el soporte del OEM: el modelo exacto de placa no
        // siempre es accesible y el fabricante publica el paquete completo.
        var useSystem = hardware.IsLaptop &&
                        (!IsUnknown(hardware.SystemManufacturer) ||
                         !IsUnknown(hardware.SystemModel));

        var manufacturer = useSystem
            ? hardware.SystemManufacturer
            : hardware.BoardManufacturer;

        var value = useSystem
            ? JoinName(hardware.SystemManufacturer, hardware.SystemModel)
            : JoinName(hardware.BoardManufacturer, hardware.BoardProduct);

        var known = value != Unidentified;
        var source = known
            ? HardwareUpdateSources.ForBoard(manufacturer)
            : WindowsUpdate;

        var detail =
            "Audio, red, USB, Wi-Fi/Bluetooth y almacenamiento. " +
            "BIOS/UEFI queda fuera de este diagnóstico.";

        if (hardware.IsLaptop)
        {
            detail += " " + LaptopNotice;
        }

        return new HardwareAdvice
        {
            Kind = HardwareAdviceKind.Board,
            Component = "Placa",
            Value = value,
            Detail = detail,
            SourceLabel = source.Label,
            SourceUrl = source.Url,
        };
    }

    private static HardwareAdvice BuildGpu(
        HardwareInfo hardware,
        IReadOnlyList<DriverInfo> drivers)
    {
        var gpuKnown = !IsUnknown(hardware.GpuName);
        var source = gpuKnown
            ? HardwareUpdateSources.ForGpu(hardware.GpuVendor)
            : WindowsUpdate;

        var display = drivers.FirstOrDefault(row =>
            row.Class.Equals("Display", StringComparison.OrdinalIgnoreCase) &&
            !row.IsProblem);

        string detail;
        if (display is null)
        {
            detail = "Driver no detectado.";
        }
        else
        {
            var version = string.IsNullOrWhiteSpace(display.Version)
                ? "sin versión"
                : display.Version.Trim();
            var date = display.Date is { } value
                ? value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                : "sin fecha";
            detail =
                $"Driver {version} · {date}. " +
                "La app no consulta si hay una versión más nueva.";
        }

        return new HardwareAdvice
        {
            Kind = HardwareAdviceKind.Gpu,
            Component = "GPU",
            Value = gpuKnown ? hardware.GpuName.Trim() : Unidentified,
            Detail = detail,
            SourceLabel = source.Label,
            SourceUrl = source.Url,
        };
    }

    /// <summary>Une fabricante y producto sin repetir "Desconocido" ni el mismo texto.</summary>
    private static string JoinName(string? manufacturer, string? product)
    {
        var brand = IsUnknown(manufacturer) ? null : manufacturer!.Trim();
        var model = IsUnknown(product) ? null : product!.Trim();

        if (brand is null && model is null)
        {
            return Unidentified;
        }

        if (brand is null)
        {
            return model!;
        }

        if (model is null)
        {
            return brand;
        }

        return brand.Equals(model, StringComparison.OrdinalIgnoreCase)
            ? brand
            : brand + " " + model;
    }

    private static bool IsUnknown(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        var text = value.Trim();
        return text.Equals(Unknown, StringComparison.OrdinalIgnoreCase) ||
               GenericNames.Contains(text);
    }
}
