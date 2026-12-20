using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace RongoBoost.Core.WindowsUpdate;

/// <summary>
/// Lectura de eventos XML de Windows Update tal y como los devuelve
/// <c>wevtutil qe System ... /f:xml</c>. Acepta varios &lt;Event&gt; en
/// secuencia (sin raiz) o un documento con raiz.
/// </summary>
public static class WindowsUpdateEventLogParser
{
    private static readonly Regex KbRegex = new(@"KB\d{6,8}", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>Extrae los KB del texto, normalizados y sin duplicados.</summary>
    public static IReadOnlyList<string> ExtractKbIds(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return Array.Empty<string>();
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<string>();
        foreach (Match match in KbRegex.Matches(text))
        {
            var value = match.Value.ToUpperInvariant();
            if (seen.Add(value))
            {
                result.Add(value);
            }
        }

        return result;
    }

    /// <summary>
    /// Interpreta el XML de eventos. Un documento invalido o un evento sin
    /// datos utiles se ignoran sin lanzar: la deteccion degrada, no revienta.
    /// </summary>
    public static IReadOnlyList<WindowsUpdateEvent> ParseXml(string? xml)
    {
        return TryParseXml(xml, out var events) ? events : Array.Empty<WindowsUpdateEvent>();
    }

    /// <summary>
    /// Interpreta el XML distinguiendo el documento valido (incluido vacio o
    /// sin eventos: true) del documento no interpretable (roto, truncado o que
    /// no tiene forma de eventos: false). Un evento individual sin datos utiles
    /// se ignora sin invalidar el documento.
    /// </summary>
    public static bool TryParseXml(string? xml, out IReadOnlyList<WindowsUpdateEvent> events)
    {
        events = Array.Empty<WindowsUpdateEvent>();
        if (xml is null)
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(xml))
        {
            return true;
        }

        try
        {
            var cleaned = Regex.Replace(
                xml,
                @"<\?xml[^>]*\?>",
                string.Empty,
                RegexOptions.IgnoreCase);
            if (string.IsNullOrWhiteSpace(cleaned))
            {
                return true;
            }

            var document = XDocument.Parse("<Events>" + cleaned + "</Events>");
            var root = document.Root;
            if (root is null)
            {
                return false;
            }

            foreach (var node in root.Nodes())
            {
                switch (node)
                {
                    case XText text when !string.IsNullOrWhiteSpace(text.Value):
                        return false;
                    case XElement element when
                        !element.Name.LocalName.Equals("Event", StringComparison.Ordinal) &&
                        !element.Name.LocalName.Equals("Events", StringComparison.Ordinal):
                        return false;
                }
            }

            var parsedEvents = new List<WindowsUpdateEvent>();
            foreach (var element in document.Descendants())
            {
                if (!element.Name.LocalName.Equals("Event", StringComparison.Ordinal))
                {
                    continue;
                }

                var parsed = ParseEvent(element);
                if (parsed is not null)
                {
                    parsedEvents.Add(parsed);
                }
            }

            events = parsedEvents;
            return true;
        }
        catch (XmlException)
        {
            return false;
        }
    }

    private static WindowsUpdateEvent? ParseEvent(XElement element)
    {
        var system = element.Elements()
            .FirstOrDefault(child => child.Name.LocalName.Equals("System", StringComparison.Ordinal));
        if (system is null)
        {
            return null;
        }

        var idText = system.Elements()
            .FirstOrDefault(child => child.Name.LocalName.Equals("EventID", StringComparison.Ordinal))
            ?.Value
            .Trim();
        if (!int.TryParse(idText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) ||
            id is not (19 or 20 or 43))
        {
            return null;
        }

        var timeCreated = system.Elements()
            .FirstOrDefault(child => child.Name.LocalName.Equals("TimeCreated", StringComparison.Ordinal));
        var timeText = timeCreated?.Attribute("SystemTime")?.Value;
        if (!DateTimeOffset.TryParse(
                timeText,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out var timestamp))
        {
            return null;
        }

        var data = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var eventData = element.Elements()
            .FirstOrDefault(child => child.Name.LocalName.Equals("EventData", StringComparison.Ordinal));
        if (eventData is not null)
        {
            foreach (var item in eventData.Elements()
                .Where(child => child.Name.LocalName.Equals("Data", StringComparison.Ordinal)))
            {
                var name = item.Attribute("Name")?.Value;
                if (!string.IsNullOrWhiteSpace(name) && !data.ContainsKey(name))
                {
                    data[name] = item.Value.Trim();
                }
            }
        }

        data.TryGetValue("updateTitle", out var title);
        data.TryGetValue("updateGuid", out var guid);

        uint? errorCode = null;
        if (id == 20 && data.TryGetValue("errorCode", out var errorText) &&
            WindowsUpdateErrorCatalog.TryParseCode(errorText, out var code))
        {
            errorCode = code;
        }

        return new WindowsUpdateEvent
        {
            Kind = (WindowsUpdateEventKind)id,
            TimestampUtc = timestamp.ToUniversalTime(),
            Title = title ?? string.Empty,
            KbIds = ExtractKbIds(title),
            UpdateGuid = string.IsNullOrWhiteSpace(guid) ? null : guid,
            ErrorCode = errorCode,
            Source = WindowsUpdateEventSource.EventLog,
        };
    }
}

/// <summary>
/// Lectura de <c>ReportingEvents.log</c> (TSV de Windows Update). Cada linea
/// con AGENT_INSTALLING_STARTED / SUCCEEDED / FAILED se traduce al evento
/// equivalente 43 / 19 / 20. Las lineas ajenas o rotas se ignoran.
/// </summary>
public static class ReportingEventsParser
{
    /// <summary>Interpreta el contenido completo del archivo.</summary>
    public static IReadOnlyList<WindowsUpdateEvent> Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return Array.Empty<WindowsUpdateEvent>();
        }

        var events = new List<WindowsUpdateEvent>();
        using var reader = new StringReader(text);
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            var parsed = ParseLine(line);
            if (parsed is not null)
            {
                events.Add(parsed);
            }
        }

        return events;
    }

    private static WindowsUpdateEvent? ParseLine(string line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return null;
        }

        var fields = line.Split('\t');
        if (fields.Length < 13)
        {
            return null;
        }

        var tag = fields[4];
        WindowsUpdateEventKind kind;
        if (tag.Contains("[AGENT_INSTALLING_STARTED]", StringComparison.OrdinalIgnoreCase))
        {
            kind = WindowsUpdateEventKind.Started;
        }
        else if (tag.Contains("[AGENT_INSTALLING_SUCCEEDED]", StringComparison.OrdinalIgnoreCase))
        {
            kind = WindowsUpdateEventKind.Installed;
        }
        else if (tag.Contains("[AGENT_INSTALLING_FAILED]", StringComparison.OrdinalIgnoreCase))
        {
            kind = WindowsUpdateEventKind.Failed;
        }
        else
        {
            return null;
        }

        if (!TryParseTimestamp(fields[1], out var timestamp))
        {
            return null;
        }

        uint? errorCode = null;
        if (kind == WindowsUpdateEventKind.Failed &&
            WindowsUpdateErrorCatalog.TryParseCode(fields[8], out var code))
        {
            errorCode = code;
        }

        var message = fields[12].Trim();
        var updateGuid = fields[6].Trim();

        return new WindowsUpdateEvent
        {
            Kind = kind,
            TimestampUtc = timestamp.ToUniversalTime(),
            Title = message,
            KbIds = WindowsUpdateEventLogParser.ExtractKbIds(message),
            UpdateGuid = string.IsNullOrWhiteSpace(updateGuid) ? null : updateGuid,
            ErrorCode = errorCode,
            Source = WindowsUpdateEventSource.ReportingEvents,
        };
    }

    /// <summary>
    /// Formato de ReportingEvents.log: <c>yyyy-MM-dd HH:mm:ss:fffzzz</c>
    /// (p. ej. 2026-12-16 20:17:26:741-0500).
    /// </summary>
    public static bool TryParseTimestamp(string? text, out DateTimeOffset value)
    {
        value = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var trimmed = text.Trim();
        if (trimmed.Length < 28)
        {
            return false;
        }

        var offsetText = trimmed[^5..];
        if ((offsetText[0] != '+' && offsetText[0] != '-') ||
            !int.TryParse(offsetText.AsSpan(1, 2), NumberStyles.None, CultureInfo.InvariantCulture, out var hours) ||
            !int.TryParse(offsetText.AsSpan(3, 2), NumberStyles.None, CultureInfo.InvariantCulture, out var minutes) ||
            hours > 14 || minutes > 59)
        {
            return false;
        }

        var main = trimmed[..^5];
        if (!DateTime.TryParseExact(
                main,
                "yyyy-MM-dd HH:mm:ss:fff",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var local))
        {
            return false;
        }

        var offset = new TimeSpan(hours, minutes, 0);
        if (offsetText[0] == '-')
        {
            offset = offset.Negate();
        }

        value = new DateTimeOffset(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), offset);
        return true;
    }
}

/// <summary>
/// Combina eventos de varias fuentes quitando duplicados: el registro de
/// eventos y ReportingEvents.log describen el mismo intento con instantes
/// practicamente identicos. Se conserva el primero (preferencia EventLog).
/// </summary>
public static class WindowsUpdateHistory
{
    /// <summary>Ventana maxima para considerar dos eventos el mismo intento.</summary>
    public static readonly TimeSpan DuplicateWindow = TimeSpan.FromSeconds(2);

    /// <summary>Ordena por fecha y elimina intentos duplicados entre fuentes.</summary>
    public static IReadOnlyList<WindowsUpdateEvent> Merge(IEnumerable<WindowsUpdateEvent>? events)
    {
        if (events is null)
        {
            return Array.Empty<WindowsUpdateEvent>();
        }

        var ordered = events
            .Where(item => item is not null)
            .OrderBy(item => item.TimestampUtc)
            .ThenBy(item => item.Source == WindowsUpdateEventSource.EventLog ? 0 : 1)
            .ToList();

        var kept = new List<WindowsUpdateEvent>();
        foreach (var candidate in ordered)
        {
            var duplicate = false;
            for (var index = kept.Count - 1; index >= 0; index--)
            {
                var existing = kept[index];
                if ((candidate.TimestampUtc - existing.TimestampUtc).Duration() > DuplicateWindow)
                {
                    break;
                }

                if (IsSameAttempt(existing, candidate))
                {
                    duplicate = true;
                    break;
                }
            }

            if (!duplicate)
            {
                kept.Add(candidate);
            }
        }

        return kept;
    }

    private static bool IsSameAttempt(WindowsUpdateEvent left, WindowsUpdateEvent right)
    {
        if (left.Kind != right.Kind || left.ErrorCode != right.ErrorCode)
        {
            return false;
        }

        if (left.KbIds.Count > 0 || right.KbIds.Count > 0)
        {
            return left.KbIds
                .OrderBy(value => value, StringComparer.OrdinalIgnoreCase)
                .SequenceEqual(
                    right.KbIds.OrderBy(value => value, StringComparer.OrdinalIgnoreCase),
                    StringComparer.OrdinalIgnoreCase);
        }

        return string.Equals(
            left.Title.Trim(),
            right.Title.Trim(),
            StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>Estados CBS de los paquetes de servicing.</summary>
public static class WindowsUpdatePackageStates
{
    /// <summary>Bit de paquete instalado (0x40).</summary>
    public const int Installed = 0x40;

    /// <summary>Paquete pendiente de instalar (0x20).</summary>
    public const int InstallPending = 0x20;

    /// <summary>Paquete pendiente de desinstalar (0x10).</summary>
    public const int UninstallPending = 0x10;

    /// <summary>
    /// Un paquete esta en estado anomalo si existe (state distinto de 0) y
    /// tiene bits distintos de "Installed". 64 es el estado sano; 32 o 112
    /// (Installed + Install Pending + Uninstall Pending) son anomalos.
    /// </summary>
    public static bool IsAnomalous(int state)
    {
        return state != 0 && (state & ~Installed) != 0;
    }

    /// <summary>Describe los bits conocidos de un estado CBS.</summary>
    public static string Describe(int state)
    {
        if (state == 0)
        {
            return "Ausente";
        }

        var parts = new List<string>();
        if ((state & Installed) != 0)
        {
            parts.Add("Installed");
        }

        if ((state & InstallPending) != 0)
        {
            parts.Add("Install Pending");
        }

        if ((state & UninstallPending) != 0)
        {
            parts.Add("Uninstall Pending");
        }

        if ((state & 0x08) != 0)
        {
            parts.Add("Staged");
        }

        if ((state & 0x04) != 0)
        {
            parts.Add("Resolved");
        }

        if ((state & 0x02) != 0)
        {
            parts.Add("Uninstall Requested");
        }

        if ((state & 0x01) != 0)
        {
            parts.Add("Absent");
        }

        if ((state & 0x80) != 0)
        {
            parts.Add("Permanent");
        }

        return parts.Count == 0 ? $"Desconocido ({state})" : string.Join(" + ", parts);
    }

    /// <summary>Extrae la version tras el separador ~~ del nombre del paquete.</summary>
    public static string? ExtractVersion(string? packageName)
    {
        if (string.IsNullOrWhiteSpace(packageName))
        {
            return null;
        }

        var index = packageName.LastIndexOf("~~", StringComparison.Ordinal);
        if (index < 0 || index + 2 >= packageName.Length)
        {
            return null;
        }

        var version = packageName[(index + 2)..].Trim();
        return version.Length == 0 ? null : version;
    }
}

/// <summary>Utilidades para la linea CSI (F) del CbsPersist.</summary>
public static class WindowsUpdateCsiEvidence
{
    private static readonly Regex ComponentVersionRegex =
        new(@"(?<![0-9])10\.0\.\d+\.\d+(?![0-9])", RegexOptions.Compiled);

    private static readonly Regex TlcRegex =
        new(@"'([^']+_[0-9a-fA-F]{16})'", RegexOptions.Compiled);

    /// <summary>True si la linea parece un fallo CSI: contiene CSI y (F).</summary>
    public static bool IsCsiFaultLine(string? line)
    {
        return !string.IsNullOrWhiteSpace(line) &&
            line.Contains("CSI", StringComparison.Ordinal) &&
            line.Contains("(F)", StringComparison.Ordinal);
    }

    /// <summary>Version de componente, p. ej. 10.0.26100.9974.</summary>
    public static string? ExtractComponentVersion(string? line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return null;
        }

        var match = ComponentVersionRegex.Match(line);
        return match.Success ? match.Value : null;
    }

    /// <summary>Identidad TLC entre comillas, si aparece.</summary>
    public static string? ExtractTlcIdentity(string? line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return null;
        }

        var match = TlcRegex.Match(line);
        return match.Success ? match.Groups[1].Value : null;
    }
}
