namespace RongoBoost.Core.Health;

/// <summary>Peticion valida del modo salud de la linea de comandos.</summary>
public sealed record HealthCliRequest
{
    /// <summary>Id del comando; ya validado contra el catalogo.</summary>
    public required string CommandId { get; init; }

    /// <summary>Ruta del informe JSON. Debe caer bajo la carpeta de salud.</summary>
    public required string ResultPath { get; init; }

    /// <summary>Ruta opcional del registro en vivo; null si no se pidio.</summary>
    public string? LogPath { get; init; }
}

/// <summary>Desenlace de interpretar una peticion de salud.</summary>
public enum HealthCliStatus
{
    /// <summary>No hay ningun argumento de salud: la app sigue su curso normal.</summary>
    None,

    /// <summary>Peticion completa y valida.</summary>
    Valid,

    /// <summary>Hay argumentos de salud pero no forman una peticion valida.</summary>
    Invalid,
}

/// <summary>Resultado del analisis de argumentos, con el motivo si es invalido.</summary>
public sealed record HealthCliParseResult(
    HealthCliStatus Status,
    HealthCliRequest? Request = null,
    string? Error = null)
{
    /// <summary>No se pidio salud.</summary>
    public static HealthCliParseResult NoRequest() => new(HealthCliStatus.None);

    /// <summary>Peticion valida lista para ejecutar.</summary>
    public static HealthCliParseResult Valid(HealthCliRequest request)
    {
        return new(HealthCliStatus.Valid, request);
    }

    /// <summary>Peticion mal formada; el mensaje explica que falta o sobra.</summary>
    public static HealthCliParseResult Invalid(string error)
    {
        return new(HealthCliStatus.Invalid, Error: error);
    }
}

/// <summary>
/// Interpreta el modo salud:
/// <code>RongoBoost.App.exe --health &lt;id&gt; --result &lt;ruta&gt; [--log &lt;ruta&gt;]</code>
///
/// Deliberadamente estricto: el id debe existir en
/// <see cref="HealthCommandCatalog"/> (lista blanca), <c>--result</c> es
/// obligatorio, no se admiten duplicados ni argumentos desconocidos. Los
/// argumentos del comando jamas vienen de aqui: salen del catalogo.
///
/// Vive en Core para poder probarse sin referencia a la aplicacion WPF; el
/// parser del ejecutable delega en este al ver <c>--health</c>.
/// </summary>
public static class HealthCliParser
{
    /// <summary>Argumento que precede al id del comando.</summary>
    public const string HealthArgument = "--health";

    /// <summary>Argumento que precede a la ruta del informe.</summary>
    public const string ResultArgument = "--result";

    /// <summary>Argumento que precede a la ruta del registro en vivo.</summary>
    public const string LogArgument = "--log";

    /// <summary>
    /// Analiza los argumentos del proceso. Sin argumentos devuelve
    /// <see cref="HealthCliStatus.None"/>; con argumentos exige una peticion
    /// completa.
    /// </summary>
    public static HealthCliParseResult Parse(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);

        if (args.Count == 0)
        {
            return HealthCliParseResult.NoRequest();
        }

        string? id = null;
        string? resultPath = null;
        string? logPath = null;

        for (var index = 0; index < args.Count; index++)
        {
            var argument = args[index];

            switch (argument)
            {
                case HealthArgument:
                    if (id is not null)
                    {
                        return HealthCliParseResult.Invalid(
                            $"{HealthArgument} aparece mas de una vez.");
                    }

                    if (index + 1 >= args.Count || IsOption(args[index + 1]))
                    {
                        return HealthCliParseResult.Invalid(
                            $"{HealthArgument} necesita un id de comando.");
                    }

                    id = args[++index];
                    break;

                case ResultArgument:
                    if (resultPath is not null)
                    {
                        return HealthCliParseResult.Invalid(
                            $"{ResultArgument} aparece mas de una vez.");
                    }

                    if (index + 1 >= args.Count || IsOption(args[index + 1]))
                    {
                        return HealthCliParseResult.Invalid(
                            $"{ResultArgument} necesita una ruta de informe.");
                    }

                    resultPath = args[++index];
                    break;

                case LogArgument:
                    if (logPath is not null)
                    {
                        return HealthCliParseResult.Invalid(
                            $"{LogArgument} aparece mas de una vez.");
                    }

                    if (index + 1 >= args.Count || IsOption(args[index + 1]))
                    {
                        return HealthCliParseResult.Invalid(
                            $"{LogArgument} necesita una ruta de registro.");
                    }

                    logPath = args[++index];
                    break;

                default:
                    return HealthCliParseResult.Invalid(
                        $"Argumento no reconocido: {argument}");
            }
        }

        if (string.IsNullOrWhiteSpace(id))
        {
            return HealthCliParseResult.Invalid($"Falta {HealthArgument} <id>.");
        }

        if (string.IsNullOrWhiteSpace(resultPath))
        {
            return HealthCliParseResult.Invalid($"Falta {ResultArgument} <ruta>.");
        }

        if (!HealthCommandCatalog.TryGet(id, out var command))
        {
            return HealthCliParseResult.Invalid(
                $"Comando de salud desconocido: {id}. Los ids validos son " +
                string.Join(", ", HealthCommandCatalog.All.Select(item => item.Id)) + ".");
        }

        return HealthCliParseResult.Valid(new HealthCliRequest
        {
            CommandId = command.Id,
            ResultPath = resultPath,
            LogPath = string.IsNullOrWhiteSpace(logPath) ? null : logPath,
        });
    }

    private static bool IsOption(string value)
    {
        return value.StartsWith("--", StringComparison.Ordinal);
    }
}
