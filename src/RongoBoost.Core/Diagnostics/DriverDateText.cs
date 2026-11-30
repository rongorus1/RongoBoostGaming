using System.Globalization;

namespace RongoBoost.Core.Diagnostics;

/// <summary>
/// Interpreta las fechas de driver que publica Windows, sin fiarse de un
/// unico formato: el valor <c>DriverDate</c> del registro aparece como
/// <c>MM-dd-yyyy</c>, pero depende de la version y de la configuracion regional
/// del equipo. Tambien acepta el formato de <c>pnputil</c> (<c>MM/dd/yyyy</c>)
/// por si se reutiliza con otra fuente.
///
/// El orden de patrones da prioridad al formato de Windows (mes primero); los
/// valores ambiguos se resuelven igual que en el visor de dispositivos.
/// </summary>
internal static class DriverDateText
{
    private static readonly string[] Formats =
    {
        "M/d/yyyy",
        "MM/dd/yyyy",
        "M/d/yyyy H:mm:ss",
        "M/d/yyyy h:mm:ss tt",
        "M-d-yyyy",
        "MM-dd-yyyy",
        "yyyy-MM-dd",
        "yyyy/MM/dd",
        "yyyy-MM-ddTHH:mm:ss",
        "d/M/yyyy",
        "dd/MM/yyyy",
        "d-M-yyyy",
        "dd-MM-yyyy",
    };

    /// <summary>Fecha local de calendario, o null si el texto no encaja.</summary>
    public static DateTimeOffset? TryParse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var value = text.Trim();
        foreach (var format in Formats)
        {
            if (DateTime.TryParseExact(
                value,
                format,
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var parsed))
            {
                return ToOffset(parsed);
            }
        }

        return DateTime.TryParse(
            value,
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out var loose)
            ? ToOffset(loose)
            : null;
    }

    private static DateTimeOffset ToOffset(DateTime value)
    {
        var local = DateTime.SpecifyKind(value, DateTimeKind.Unspecified);
        return new DateTimeOffset(local, TimeZoneInfo.Local.GetUtcOffset(local));
    }
}
