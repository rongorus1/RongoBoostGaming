using System.Globalization;
using System.Xml.Linq;

namespace RongoBoost.Core.Diagnostics;

/// <summary>
/// Interpreta el XML de <c>pnputil</c> de forma tolerante:
/// - se busca por nombre local, de modo que un espacio de nombres nuevo no
///   rompa la lectura;
/// - un XML malformado, vacio o con otra raiz devuelve <c>false</c> y una lista
///   vacia, nunca una excepcion;
/// - los elementos que falten se quedan en blanco.
///
/// No se interpreta texto localizado: un mensaje como "no se encontro ningun
/// dispositivo" simplemente no contiene elementos <c>Device</c>.
/// </summary>
internal static class PnputilParser
{
    private const string RootName = "PnpUtil";
    private const string DriverName = "Driver";
    private const string DeviceName = "Device";

    /// <summary>
    /// Paquetes de driver de <c>/enum-drivers /format xml</c>. Devuelve false
    /// si la salida no es un XML de pnputil.
    /// </summary>
    public static bool TryParseDrivers(string? xml, out List<DriverInfo> drivers)
    {
        var parsed = new List<DriverInfo>();
        drivers = parsed;

        if (!TryLoad(xml, out var root))
        {
            return false;
        }

        foreach (var element in root!.Elements())
        {
            if (!IsNamed(element, DriverName))
            {
                continue;
            }

            var (version, date) = SplitVersionAndDate(ChildText(element, "DriverVersion"));
            parsed.Add(new DriverInfo
            {
                Class = ChildText(element, "ClassName") ?? "Desconocido",
                Name = ChildText(element, "OriginalName")
                    ?? ChildText(element, "DriverName")
                    ?? string.Empty,
                Provider = ChildText(element, "ProviderName") ?? string.Empty,
                Version = version,
                Date = date,
                PublishedName = (string?)element.Attribute("DriverName"),
            });
        }

        return true;
    }

    /// <summary>
    /// Dispositivos de <c>/enum-devices /problem /format xml</c>. El filtro
    /// <c>/problem</c> ya garantiza que todo <c>Device</c> listado tiene un
    /// problema, asi que <see cref="DriverInfo.IsProblem"/> se marca siempre.
    /// </summary>
    public static bool TryParseProblemDevices(string? xml, out List<DriverInfo> devices)
    {
        var parsed = new List<DriverInfo>();
        devices = parsed;

        if (!TryLoad(xml, out var root))
        {
            return false;
        }

        foreach (var element in root!.Elements())
        {
            if (!IsNamed(element, DeviceName))
            {
                continue;
            }

            parsed.Add(new DriverInfo
            {
                Class = NormalizeClass(ChildText(element, "ClassName")),
                Name = ChildText(element, "DeviceDescription")
                    ?? (string?)element.Attribute("InstanceId")
                    ?? "Dispositivo sin descripcion",
                Provider = ChildText(element, "ManufacturerName") ?? string.Empty,
                PublishedName = ChildText(element, "DriverName"),
                IsProblem = true,
                ProblemCode = FindProblemCode(element),
            });
        }

        return true;
    }

    private static bool TryLoad(string? xml, out XElement? root)
    {
        root = null;
        if (string.IsNullOrWhiteSpace(xml))
        {
            return false;
        }

        try
        {
            var text = xml.TrimStart('\uFEFF');
            var document = XDocument.Parse(text, LoadOptions.None);
            if (document.Root is null || !IsNamed(document.Root, RootName))
            {
                return false;
            }

            root = document.Root;
            return true;
        }
        catch (Exception)
        {
            // XML malformado o con una declaracion inesperada: se degrada.
            return false;
        }
    }

    private static string NormalizeClass(string? className)
    {
        return string.IsNullOrWhiteSpace(className) ||
               className.Equals("Unknown", StringComparison.OrdinalIgnoreCase)
            ? "Desconocido"
            : className.Trim();
    }

    /// <summary>
    /// <c>pnputil</c> publica la version como "MM/dd/yyyy a.b.c.d". Si no hay
    /// fecha reconocible, el texto entero se toma como version.
    /// </summary>
    private static (string Version, DateTimeOffset? Date) SplitVersionAndDate(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return (string.Empty, null);
        }

        var value = text.Trim();
        var space = value.IndexOf(' ');
        if (space > 0)
        {
            var datePart = value[..space];
            var versionPart = value[(space + 1)..].Trim();
            if (versionPart.Length > 0 &&
                versionPart.Any(char.IsAsciiDigit) &&
                DriverDateText.TryParse(datePart) is { } date)
            {
                return (versionPart, date);
            }
        }

        return (value, null);
    }

    /// <summary>
    /// Busca el codigo de problema en los elementos y atributos cuyo nombre lo
    /// mencione. El esquema XML de pnputil no esta documentado campo a campo,
    /// asi que se acepta cualquiera de las variantes habituales.
    /// </summary>
    private static int? FindProblemCode(XElement element)
    {
        foreach (var child in element.Elements())
        {
            if (IsProblemName(child.Name.LocalName) && TryParseCode(child.Value, out var code))
            {
                return code;
            }
        }

        foreach (var attribute in element.Attributes())
        {
            if (IsProblemName(attribute.Name.LocalName) && TryParseCode(attribute.Value, out var code))
            {
                return code;
            }
        }

        return null;
    }

    private static bool IsProblemName(string name)
    {
        return name.Contains("problem", StringComparison.OrdinalIgnoreCase);
    }

    private static bool TryParseCode(string? text, out int code)
    {
        return int.TryParse(text?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out code);
    }

    private static string? ChildText(XElement parent, string localName)
    {
        foreach (var child in parent.Elements())
        {
            if (IsNamed(child, localName))
            {
                var value = child.Value.Trim();
                return value.Length == 0 ? null : value;
            }
        }

        return null;
    }

    private static bool IsNamed(XElement element, string localName)
    {
        return element.Name.LocalName.Equals(localName, StringComparison.OrdinalIgnoreCase);
    }
}
