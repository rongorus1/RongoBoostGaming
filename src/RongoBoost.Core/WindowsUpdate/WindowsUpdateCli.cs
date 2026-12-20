namespace RongoBoost.Core.WindowsUpdate;

/// <summary>Petición válida del modo reparación de Windows Update por CLI.</summary>
public sealed record WindowsUpdateCliRequest
{
    /// <summary>Id del paso; ya validado contra la lista blanca ejecutable.</summary>
    public required string StepId { get; init; }

    /// <summary>Ruta del resultado JSON; bajo la carpeta de Windows Update.</summary>
    public required string ResultPath { get; init; }

    /// <summary>Ruta opcional del registro .log; null si no se pidió.</summary>
    public string? LogPath { get; init; }

    /// <summary>Si true, solo muestra los comandos sin ejecutar nada.</summary>
    public bool DryRun { get; init; }
}

/// <summary>Desenlace de interpretar una petición de reparación por CLI.</summary>
public enum WindowsUpdateCliStatus
{
    /// <summary>No hay argumentos de este modo.</summary>
    None,

    /// <summary>Petición completa y válida.</summary>
    Valid,

    /// <summary>Hay argumentos pero no forman una petición válida.</summary>
    Invalid,
}

/// <summary>Resultado del análisis de argumentos, con el motivo si es inválido.</summary>
public sealed record WindowsUpdateCliParseResult(
    WindowsUpdateCliStatus Status,
    WindowsUpdateCliRequest? Request = null,
    string? Error = null)
{
    /// <summary>No se pidió este modo.</summary>
    public static WindowsUpdateCliParseResult NoRequest() => new(WindowsUpdateCliStatus.None);

    /// <summary>Petición válida lista para ejecutar.</summary>
    public static WindowsUpdateCliParseResult Valid(WindowsUpdateCliRequest request) =>
        new(WindowsUpdateCliStatus.Valid, request);

    /// <summary>Petición mal formada; el mensaje explica qué falta o sobra.</summary>
    public static WindowsUpdateCliParseResult Invalid(string error) =>
        new(WindowsUpdateCliStatus.Invalid, Error: error);
}

/// <summary>
/// Interpreta el modo reparación de Windows Update:
/// <code>
/// RongoBoost.App.exe --wu-repair &lt;id&gt; --result &lt;ruta-guid.json&gt;
///                  [--log &lt;ruta.log&gt;] [--dry-run]
/// </code>
/// Deliberadamente estricto: el id debe estar en la lista blanca ejecutable
/// (las guías no se lanzan), no se admiten rutas libres (resultado GUID y log
/// .log directamente bajo <c>%LOCALAPPDATA%\RongoBoostApp\windows-update</c>),
/// ni duplicados ni argumentos desconocidos. Los comandos salen siempre del
/// catálogo, nunca de la línea de comandos.
/// </summary>
public static class WindowsUpdateCliParser
{
    /// <summary>Argumento que precede al id del paso.</summary>
    public const string RepairArgument = "--wu-repair";

    /// <summary>Argumento que precede a la ruta del resultado JSON.</summary>
    public const string ResultArgument = "--result";

    /// <summary>Argumento que precede a la ruta del registro .log.</summary>
    public const string LogArgument = "--log";

    /// <summary>Bandera que pide simulación sin efectos.</summary>
    public const string DryRunArgument = "--dry-run";

    /// <summary>Analiza los argumentos del proceso.</summary>
    public static WindowsUpdateCliParseResult Parse(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);

        if (args.Count == 0)
        {
            return WindowsUpdateCliParseResult.NoRequest();
        }

        string? stepId = null;
        string? resultPath = null;
        string? logPath = null;
        var dryRun = false;

        for (var index = 0; index < args.Count; index++)
        {
            var argument = args[index];

            switch (argument)
            {
                case RepairArgument:
                    if (stepId is not null)
                    {
                        return WindowsUpdateCliParseResult.Invalid(
                            $"{RepairArgument} aparece mas de una vez.");
                    }

                    if (index + 1 >= args.Count || IsOption(args[index + 1]))
                    {
                        return WindowsUpdateCliParseResult.Invalid(
                            $"{RepairArgument} necesita un id de paso.");
                    }

                    stepId = args[++index];
                    break;

                case ResultArgument:
                    if (resultPath is not null)
                    {
                        return WindowsUpdateCliParseResult.Invalid(
                            $"{ResultArgument} aparece mas de una vez.");
                    }

                    if (index + 1 >= args.Count || IsOption(args[index + 1]))
                    {
                        return WindowsUpdateCliParseResult.Invalid(
                            $"{ResultArgument} necesita una ruta de resultado.");
                    }

                    resultPath = args[++index];
                    break;

                case LogArgument:
                    if (logPath is not null)
                    {
                        return WindowsUpdateCliParseResult.Invalid(
                            $"{LogArgument} aparece mas de una vez.");
                    }

                    if (index + 1 >= args.Count || IsOption(args[index + 1]))
                    {
                        return WindowsUpdateCliParseResult.Invalid(
                            $"{LogArgument} necesita una ruta de registro.");
                    }

                    logPath = args[++index];
                    break;

                case DryRunArgument:
                    if (dryRun)
                    {
                        return WindowsUpdateCliParseResult.Invalid(
                            $"{DryRunArgument} aparece mas de una vez.");
                    }

                    dryRun = true;
                    break;

                default:
                    return WindowsUpdateCliParseResult.Invalid(
                        $"Argumento no reconocido: {argument}");
            }
        }

        if (string.IsNullOrWhiteSpace(stepId))
        {
            return WindowsUpdateCliParseResult.Invalid($"Falta {RepairArgument} <id>.");
        }

        if (string.IsNullOrWhiteSpace(resultPath))
        {
            return WindowsUpdateCliParseResult.Invalid($"Falta {ResultArgument} <ruta>.");
        }

        if (!string.Equals(stepId, stepId.Trim(), StringComparison.Ordinal))
        {
            return WindowsUpdateCliParseResult.Invalid(
                $"Id de paso no valido (espacios alrededor): {stepId}");
        }

        if (!UpdateRepairStepCatalog.TryGetExecutable(stepId, out var step))
        {
            return WindowsUpdateCliParseResult.Invalid(
                $"Paso desconocido o no ejecutable: {stepId}. Los ids validos son " +
                string.Join(", ", UpdateRepairStepCatalog.ExecutableIds) + ".");
        }

        if (!WindowsUpdatePaths.TryResolveResultPath(
                WindowsUpdatePaths.DefaultRoot,
                resultPath,
                out var resolvedResult))
        {
            return WindowsUpdateCliParseResult.Invalid(
                "La ruta del resultado no esta permitida: solo se admite un JSON con " +
                "nombre GUID dentro de " + WindowsUpdatePaths.DefaultRoot + ".");
        }

        string? resolvedLog = null;
        if (!string.IsNullOrWhiteSpace(logPath) &&
            !WindowsUpdatePaths.TryResolveLogPath(
                WindowsUpdatePaths.DefaultRoot,
                logPath,
                out resolvedLog))
        {
            return WindowsUpdateCliParseResult.Invalid(
                "La ruta del registro no esta permitida: solo se admite un .log con " +
                "nombre seguro dentro de " + WindowsUpdatePaths.DefaultRoot + ".");
        }

        return WindowsUpdateCliParseResult.Valid(new WindowsUpdateCliRequest
        {
            StepId = step.Id,
            ResultPath = resolvedResult,
            LogPath = resolvedLog,
            DryRun = dryRun,
        });
    }

    private static bool IsOption(string value)
    {
        return value.StartsWith("--", StringComparison.Ordinal);
    }
}
