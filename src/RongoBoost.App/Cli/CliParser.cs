namespace RongoBoost.App.Cli;

/// <summary>
/// Argumentos aceptados por el modo elevado del propio ejecutable:
/// <code>RongoBoost.App.exe --execute-plan "&lt;plan&gt;" --result "&lt;informe&gt;" [--deep-dism] [--takeown]</code>
///
/// Es el contrato fijo que construye
/// <c>RongoBoost.Core.Services.ElevationLauncher</c>. No se admiten rutas
/// sueltas: el plan (y solo el plan) decide qué se toca.
/// </summary>
public sealed record CliOptions
{
    /// <summary>Ruta del plan JSON ya serializado por la app.</summary>
    public required string PlanPath { get; init; }

    /// <summary>Ruta donde el ejecutor deja el informe <c>CleanReport</c> en JSON.</summary>
    public required string ResultPath { get; init; }

    /// <summary>Ejecuta DISM (componentes) al terminar, si el plan lo permite.</summary>
    public bool DeepDism { get; init; }

    /// <summary>Toma propiedad de Windows.old antes de borrar, si el plan lo permite.</summary>
    public bool TakeOwnership { get; init; }
}

/// <summary>Desenlace de interpretar la línea de comandos.</summary>
public enum CliParseStatus
{
    /// <summary>Sin argumentos: hay que arrancar la interfaz normal.</summary>
    None,

    /// <summary>Petición de ejecución completa y válida.</summary>
    Valid,

    /// <summary>Hay argumentos pero no forman una petición válida.</summary>
    Invalid,
}

/// <summary>Resultado del análisis de argumentos, con el motivo si es inválido.</summary>
public sealed record CliParseResult(
    CliParseStatus Status,
    CliOptions? Options = null,
    string? Error = null)
{
    /// <summary>No se pidió ejecución: toca mostrar la interfaz.</summary>
    public static CliParseResult NoRequest() => new(CliParseStatus.None);

    /// <summary>Petición válida lista para ejecutar.</summary>
    public static CliParseResult Valid(CliOptions options) => new(CliParseStatus.Valid, options);

    /// <summary>Petición mal formada; el mensaje explica qué falta o sobra.</summary>
    public static CliParseResult Invalid(string error) => new(CliParseStatus.Invalid, Error: error);
}

/// <summary>
/// Interpreta los argumentos del modo CLI. Deliberadamente estricto:
/// cualquier token desconocido, una ruta ausente o un argumento duplicado se
/// rechazan en lugar de adivinarse.
/// </summary>
public static class CliParser
{
    /// <summary>Argumento que precede a la ruta del plan.</summary>
    public const string PlanArgument = "--execute-plan";

    /// <summary>Argumento que precede a la ruta del informe de resultado.</summary>
    public const string ResultArgument = "--result";

    /// <summary>Activa DISM en la fase profunda.</summary>
    public const string DeepDismArgument = "--deep-dism";

    /// <summary>Activa takeown/icacls sobre Windows.old.</summary>
    public const string TakeOwnershipArgument = "--takeown";

    /// <summary>
    /// Analiza los argumentos del proceso. Sin argumentos devuelve
    /// <see cref="CliParseStatus.None"/>; con argumentos exige una petición
    /// completa.
    /// </summary>
    public static CliParseResult Parse(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);

        if (args.Count == 0)
        {
            return CliParseResult.NoRequest();
        }

        string? planPath = null;
        string? resultPath = null;
        var deepDism = false;
        var takeOwnership = false;

        for (var index = 0; index < args.Count; index++)
        {
            var argument = args[index];

            switch (argument)
            {
                case PlanArgument:
                    if (planPath is not null)
                    {
                        return CliParseResult.Invalid($"{PlanArgument} aparece mas de una vez.");
                    }

                    if (index + 1 >= args.Count || IsOption(args[index + 1]))
                    {
                        return CliParseResult.Invalid($"{PlanArgument} necesita una ruta de plan.");
                    }

                    planPath = args[++index];
                    break;

                case ResultArgument:
                    if (resultPath is not null)
                    {
                        return CliParseResult.Invalid($"{ResultArgument} aparece mas de una vez.");
                    }

                    if (index + 1 >= args.Count || IsOption(args[index + 1]))
                    {
                        return CliParseResult.Invalid($"{ResultArgument} necesita una ruta de informe.");
                    }

                    resultPath = args[++index];
                    break;

                case DeepDismArgument:
                    deepDism = true;
                    break;

                case TakeOwnershipArgument:
                    takeOwnership = true;
                    break;

                default:
                    return CliParseResult.Invalid($"Argumento no reconocido: {argument}");
            }
        }

        if (string.IsNullOrWhiteSpace(planPath))
        {
            return CliParseResult.Invalid($"Falta {PlanArgument}.");
        }

        if (string.IsNullOrWhiteSpace(resultPath))
        {
            return CliParseResult.Invalid($"Falta {ResultArgument}.");
        }

        return CliParseResult.Valid(new CliOptions
        {
            PlanPath = planPath,
            ResultPath = resultPath,
            DeepDism = deepDism,
            TakeOwnership = takeOwnership,
        });
    }

    private static bool IsOption(string value)
    {
        return value.StartsWith("--", StringComparison.Ordinal);
    }
}
