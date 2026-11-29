using RongoBoost.Core.Models;

namespace RongoBoost.App.Services;

/// <summary>
/// Traduce los datos de <see cref="DeviceInfo"/> a textos cortos para la
/// interfaz. Es solo presentación: no decide nada y no consulta el equipo.
/// </summary>
public static class DeviceDescription
{
    /// <summary>Texto del equipo: "Portátil · Fabricante Modelo".</summary>
    public static string Format(DeviceInfo device)
    {
        ArgumentNullException.ThrowIfNull(device);

        var chassis = FormatChassis(device);
        var name = FormatName(device);
        return name == UnknownName ? chassis : $"{chassis} · {name}";
    }

    /// <summary>Tipo de equipo: "Portátil", "Sobremesa", "Tableta" o "Equipo".</summary>
    public static string FormatChassis(DeviceInfo device)
    {
        ArgumentNullException.ThrowIfNull(device);

        return device.Chassis switch
        {
            ChassisType.Laptop => "Portátil",
            ChassisType.Desktop => "Sobremesa",
            ChassisType.Tablet => "Tableta",
            _ => "Equipo",
        };
    }

    /// <summary>Fabricante y modelo, sin el tipo de chasis.</summary>
    public static string FormatName(DeviceInfo device)
    {
        ArgumentNullException.ThrowIfNull(device);

        var name = string.Join(
            " ",
            new[] { device.Manufacturer, device.Model }
                .Where(part => !string.IsNullOrWhiteSpace(part)));

        return string.IsNullOrWhiteSpace(name) ? UnknownName : name;
    }

    /// <summary>Texto de la GPU, sin repetir el proveedor si el nombre ya lo lleva.</summary>
    public static string FormatGpu(DeviceInfo device)
    {
        ArgumentNullException.ThrowIfNull(device);

        var name = device.GpuName?.Trim();
        if (string.IsNullOrWhiteSpace(name) ||
            name.Equals("Desconocido", StringComparison.OrdinalIgnoreCase))
        {
            return "GPU sin dato";
        }

        var vendor = device.GpuVendor?.Trim();
        if (string.IsNullOrWhiteSpace(vendor) ||
            vendor.Equals("Desconocido", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith(vendor, StringComparison.OrdinalIgnoreCase))
        {
            return name;
        }

        return $"{vendor} · {name}";
    }

    private const string UnknownName = "Equipo no identificado";
}
