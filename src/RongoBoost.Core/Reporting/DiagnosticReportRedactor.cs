using System.Collections;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

namespace RongoBoost.Core.Reporting;

/// <summary>
/// Redacción de datos personales en el informe. No se limita a sustituir una
/// ruta concreta: sustituye variantes de la ruta del perfil (con <c>\</c> o
/// <c>/</c>, con prefijo <c>\\?\</c>, sin distinguir mayúsculas), carpetas de
/// usuarios de cualquier unidad (<c>C:\Users\Nombre</c>), el nombre de usuario
/// y el nombre del equipo como palabras completas. Además recorre
/// recursivamente todas las cadenas del documento (listas, objetos anidados y
/// líneas de salud) para que ningún campo quede sin redactar.
/// </summary>
public static class DiagnosticReportRedactor
{
    /// <summary>Marcador que sustituye al nombre del equipo.</summary>
    public const string MachinePlaceholder = "[equipo]";

    /// <summary>Marcador que sustituye al nombre de usuario.</summary>
    public const string UserPlaceholder = "[usuario]";

    /// <summary>Marcador que sustituye a las rutas personales.</summary>
    public const string PathPlaceholder = "%USERPROFILE%";

    private static readonly Regex UserDirectoryPattern = new(
        @"(?<![A-Za-z0-9_.\-])(?:\\\\\?\\|//\?/)?[A-Za-z]:[\\/]+Users[\\/]+[^\\/\r\n\t""'<>|?*:;,\)\]]+",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// Redacta un texto según las opciones de privacidad. Solo se redacta la
    /// categoría que esté oculta: si <see cref="DiagnosticReportOptions.IncludeUserName"/>
    /// es true, el nombre de usuario se conserva.
    /// </summary>
    public static string RedactText(
        string? text,
        DiagnosticReportOptions options,
        string? machineName = null,
        string? userName = null,
        string? userProfilePath = null)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (string.IsNullOrEmpty(text))
        {
            return text ?? string.Empty;
        }

        var result = text;

        if (!options.IncludePersonalPaths)
        {
            result = RedactPaths(result, userProfilePath);
        }

        if (!options.IncludeUserName && !string.IsNullOrWhiteSpace(userName))
        {
            result = ReplaceToken(result, userName.Trim(), UserPlaceholder);
        }

        if (!options.IncludeMachineName && !string.IsNullOrWhiteSpace(machineName))
        {
            result = ReplaceToken(result, machineName.Trim(), MachinePlaceholder);
        }

        return result;
    }

    /// <summary>
    /// Aplica la redacción a todas las cadenas del documento: propiedades de
    /// texto, elementos de listas de texto y objetos anidados. Los objetos del
    /// documento son mutables precisamente para este recorrido.
    /// </summary>
    internal static void RedactDocument(
        DiagnosticReportDocument document,
        DiagnosticReportOptions options,
        string? machineName,
        string? userName,
        string? userProfilePath)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(options);

        if (options.IncludeMachineName && options.IncludeUserName && options.IncludePersonalPaths)
        {
            return;
        }

        RedactObject(document, options, machineName, userName, userProfilePath);
    }

    private static void RedactObject(
        object instance,
        DiagnosticReportOptions options,
        string? machineName,
        string? userName,
        string? userProfilePath)
    {
        foreach (var property in instance.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!property.CanRead || property.GetIndexParameters().Length != 0)
            {
                continue;
            }

            var value = property.GetValue(instance);
            switch (value)
            {
                case null:
                    break;

                case string text when property.CanWrite:
                {
                    var redacted = RedactText(text, options, machineName, userName, userProfilePath);
                    if (!string.Equals(redacted, text, StringComparison.Ordinal))
                    {
                        property.SetValue(instance, redacted);
                    }

                    break;
                }

                case IList list:
                {
                    for (var i = 0; i < list.Count; i++)
                    {
                        var item = list[i];
                        if (item is string itemText)
                        {
                            var redacted = RedactText(itemText, options, machineName, userName, userProfilePath);
                            if (!string.Equals(redacted, itemText, StringComparison.Ordinal))
                            {
                                list[i] = redacted;
                            }
                        }
                        else if (item is not null && IsNestedObject(item.GetType()))
                        {
                            RedactObject(item, options, machineName, userName, userProfilePath);
                        }
                    }

                    break;
                }

                default:
                {
                    if (IsNestedObject(value.GetType()))
                    {
                        RedactObject(value, options, machineName, userName, userProfilePath);
                    }

                    break;
                }
            }
        }
    }

    private static bool IsNestedObject(Type type)
    {
        return type.IsClass &&
               type != typeof(string) &&
               !typeof(IEnumerable).IsAssignableFrom(type);
    }

    private static string RedactPaths(string input, string? userProfilePath)
    {
        var result = input;
        var profile = NormalizeProfilePath(userProfilePath);

        if (profile is not null)
        {
            foreach (var variant in BuildPathVariants(profile))
            {
                result = ReplacePathPrefix(result, variant, PathPlaceholder);
            }
        }

        // Cualquier carpeta de usuarios de cualquier unidad, aunque no coincida
        // con el perfil inyectado (p. ej. textos con otra ruta personal).
        return UserDirectoryPattern.Replace(result, PathPlaceholder);
    }

    private static string? NormalizeProfilePath(string? profilePath)
    {
        if (string.IsNullOrWhiteSpace(profilePath))
        {
            return null;
        }

        var trimmed = profilePath.Trim();
        if (trimmed.StartsWith(@"\\?\", StringComparison.Ordinal))
        {
            trimmed = trimmed[4..];
        }

        trimmed = trimmed.TrimEnd('\\', '/');
        if (trimmed.Length < 4)
        {
            // "C:" o "C:\" no son un perfil: redactar una unidad entera
            // ocultaría rutas del sistema sin relación con datos personales.
            return null;
        }

        if (trimmed.Length >= 2 && trimmed[1] == ':')
        {
            var rest = trimmed[2..].TrimStart('\\', '/');
            return rest.Length == 0 ? null : trimmed;
        }

        return trimmed;
    }

    private static IReadOnlyList<string> BuildPathVariants(string profile)
    {
        var variants = new List<string>(4) { profile };

        var forward = profile.Replace('\\', '/');
        if (!forward.Equals(profile, StringComparison.OrdinalIgnoreCase))
        {
            variants.Add(forward);
            variants.Add(@"\\?\" + forward);
        }

        variants.Add(@"\\?\" + profile);

        // Primero las variantes más largas (\\?\...) para no dejar prefijos sueltos.
        return variants
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(static variant => variant.Length)
            .ToArray();
    }

    private static string ReplacePathPrefix(string input, string path, string replacement)
    {
        var builder = new StringBuilder(input.Length);
        var index = 0;

        while (index < input.Length)
        {
            var found = input.IndexOf(path, index, StringComparison.OrdinalIgnoreCase);
            if (found < 0)
            {
                builder.Append(input, index, input.Length - index);
                break;
            }

            var end = found + path.Length;
            var beforeOk = found == 0 || !IsPathTokenChar(input[found - 1]);
            var afterOk = end >= input.Length || !IsPathTokenChar(input[end]);

            if (beforeOk && afterOk)
            {
                builder.Append(input, index, found - index);
                builder.Append(replacement);
                index = end;
            }
            else
            {
                builder.Append(input, index, end - index);
                index = end;
            }
        }

        return builder.ToString();
    }

    private static string ReplaceToken(string input, string token, string replacement)
    {
        if (token.Length == 0)
        {
            return input;
        }

        var builder = new StringBuilder(input.Length);
        var index = 0;

        while (index < input.Length)
        {
            var found = input.IndexOf(token, index, StringComparison.OrdinalIgnoreCase);
            if (found < 0)
            {
                builder.Append(input, index, input.Length - index);
                break;
            }

            var end = found + token.Length;
            var beforeOk = found == 0 || !IsWordChar(input[found - 1]);
            var afterOk = end >= input.Length || !IsWordChar(input[end]);

            if (beforeOk && afterOk)
            {
                builder.Append(input, index, found - index);
                builder.Append(replacement);
                index = end;
            }
            else
            {
                builder.Append(input, index, end - index);
                index = end;
            }
        }

        return builder.ToString();
    }

    private static bool IsWordChar(char value)
    {
        return char.IsLetterOrDigit(value) || value == '_';
    }

    private static bool IsPathTokenChar(char value)
    {
        return char.IsLetterOrDigit(value) || value is '_' or '-' or '.';
    }
}
