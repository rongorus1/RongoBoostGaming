using System.Text;

namespace RongoBoost.Core.Diagnostics;

/// <summary>
/// Enlaces oficiales para revisar controladores por componente (CPU/chipset,
/// placa y GPU). Solo se usan paginas de soporte, deteccion o descarga del
/// fabricante: la app no consulta webs ni construye URLs por modelo de placa.
///
/// Cuando no hay una pagina fiable se devuelve Windows Update, de modo que
/// <see cref="DriverUpdateSource.Url"/> nunca queda vacia.
/// </summary>
public static class HardwareUpdateSources
{
    private static readonly DriverUpdateSource WindowsUpdate = new(
        DriverUpdateKind.WindowsUpdate,
        DriverUpdateSources.WindowsUpdateUrl,
        DriverUpdateSources.WindowsUpdateLabel);

    private static readonly DriverUpdateSource AmdChipset = new(
        DriverUpdateKind.Vendor,
        "https://www.amd.com/en/support/download/drivers.html",
        "Chipset AMD");

    private static readonly DriverUpdateSource IntelChipset = new(
        DriverUpdateKind.Vendor,
        "https://www.intel.com/content/www/us/en/download/19347/chipset-inf-utility.html",
        "Chipset Intel");

    private static readonly DriverUpdateSource Asus = new(
        DriverUpdateKind.Vendor,
        "https://www.asus.com/support/",
        "Soporte ASUS");

    private static readonly DriverUpdateSource Msi = new(
        DriverUpdateKind.Vendor,
        "https://www.msi.com/support/download",
        "Soporte MSI");

    private static readonly DriverUpdateSource Gigabyte = new(
        DriverUpdateKind.Vendor,
        "https://www.gigabyte.com/Support",
        "Soporte Gigabyte");

    private static readonly DriverUpdateSource AsRock = new(
        DriverUpdateKind.Vendor,
        "https://www.asrock.com/support/index.asp",
        "Soporte ASRock");

    private static readonly DriverUpdateSource Dell = new(
        DriverUpdateKind.Vendor,
        "https://www.dell.com/support/home",
        "Soporte Dell");

    private static readonly DriverUpdateSource Hp = new(
        DriverUpdateKind.Vendor,
        "https://support.hp.com/us-en/drivers",
        "Soporte HP");

    private static readonly DriverUpdateSource Lenovo = new(
        DriverUpdateKind.Vendor,
        "https://pcsupport.lenovo.com/",
        "Soporte Lenovo");

    private static readonly DriverUpdateSource Acer = new(
        DriverUpdateKind.Vendor,
        "https://www.acer.com/us-en/support",
        "Soporte Acer");

    /// <summary>
    /// Fuente del chipset segun el fabricante de la CPU. AMD e Intel tienen
    /// pagina de drivers/chipset; el resto cae en Windows Update.
    /// </summary>
    public static DriverUpdateSource ForChipset(string? cpuVendor)
    {
        if (Contains(cpuVendor, "AMD"))
        {
            return AmdChipset;
        }

        if (Contains(cpuVendor, "Intel"))
        {
            return IntelChipset;
        }

        return WindowsUpdate;
    }

    /// <summary>
    /// Fuente de la placa segun el fabricante declarado por SMBIOS. Se
    /// reconoce la marca por nombre normalizado; no se construye una URL por
    /// modelo. Un fabricante desconocido cae en Windows Update.
    /// </summary>
    public static DriverUpdateSource ForBoard(string? manufacturer)
    {
        var normalized = Normalize(manufacturer);
        if (normalized.Length == 0)
        {
            return WindowsUpdate;
        }

        if (normalized.Contains("ASUS", StringComparison.Ordinal))
        {
            return Asus;
        }

        if (normalized.Contains("MICROSTAR", StringComparison.Ordinal) ||
            normalized.StartsWith("MSI", StringComparison.Ordinal))
        {
            return Msi;
        }

        if (normalized.Contains("GIGABYTE", StringComparison.Ordinal))
        {
            return Gigabyte;
        }

        if (normalized.Contains("ASROCK", StringComparison.Ordinal))
        {
            return AsRock;
        }

        if (normalized.Contains("DELL", StringComparison.Ordinal))
        {
            return Dell;
        }

        if (normalized.Contains("HEWLETT", StringComparison.Ordinal) ||
            normalized.Equals("HP", StringComparison.Ordinal) ||
            normalized.StartsWith("HPINC", StringComparison.Ordinal))
        {
            return Hp;
        }

        if (normalized.Contains("LENOVO", StringComparison.Ordinal))
        {
            return Lenovo;
        }

        if (normalized.Contains("ACER", StringComparison.Ordinal))
        {
            return Acer;
        }

        return WindowsUpdate;
    }

    /// <summary>
    /// Fuente de la GPU: NVIDIA, AMD e Intel usan su pagina de drivers
    /// (la misma que el inventario); el resto cae en Windows Update porque no
    /// hay una pagina unica fiable por producto.
    /// </summary>
    public static DriverUpdateSource ForGpu(string? gpuVendor)
    {
        if (IsGpuVendor(gpuVendor))
        {
            return DriverCatalog.ResolveUpdate("Display", gpuVendor);
        }

        return WindowsUpdate;
    }

    private static bool IsGpuVendor(string? vendor)
    {
        return Contains(vendor, "NVIDIA") ||
               Contains(vendor, "AMD") ||
               Contains(vendor, "Advanced Micro Devices") ||
               Contains(vendor, "Intel");
    }

    private static bool Contains(string? value, string token)
    {
        return value is not null &&
               value.Contains(token, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Deja solo letras y digitos en mayusculas: "ASUSTeK COMPUTER INC." y
    /// "ASUSTeK Computer Inc" producen la misma clave de marca.
    /// </summary>
    private static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(value.Length);
        foreach (var character in value)
        {
            if (char.IsLetterOrDigit(character))
            {
                builder.Append(char.ToUpperInvariant(character));
            }
        }

        return builder.ToString();
    }
}
