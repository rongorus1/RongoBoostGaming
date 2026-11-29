using System.Globalization;

namespace RongoBoost.App.Services;

/// <summary>
/// Da formato legible a un tamano en bytes para la interfaz. Es solo
/// presentacion: no redondea los datos, solo el texto que se muestra.
///
/// Se usa la cultura actual para el separador decimal (es-ES: coma) y se
/// conserva un decimal por debajo de 10 unidades para que "1,4 GB" no se
/// confunda con "1 GB".
/// </summary>
public static class SizeFormatter
{
    private const double Kb = 1024d;
    private const double Mb = Kb * 1024d;
    private const double Gb = Mb * 1024d;

    /// <summary>Texto corto: "0 B", "912 KB", "48,3 MB", "12,4 GB".</summary>
    public static string Format(long bytes)
    {
        if (bytes <= 0)
        {
            return "0 B";
        }

        if (bytes >= Gb)
        {
            return Number(bytes / Gb) + " GB";
        }

        if (bytes >= Mb)
        {
            return Number(bytes / Mb) + " MB";
        }

        if (bytes >= Kb)
        {
            return Number(bytes / Kb) + " KB";
        }

        return bytes.ToString(CultureInfo.CurrentCulture) + " B";
    }

    private static string Number(double value)
    {
        return value.ToString(value < 10d ? "0.#" : "0", CultureInfo.CurrentCulture);
    }
}
