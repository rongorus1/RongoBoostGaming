using RongoBoost.Core.Health;
using RongoBoost.Core.Settings;
using RongoBoost.Core.WindowsUpdate;

namespace RongoBoost.App.Cli;

/// <summary>
/// Argumentos aceptados por el modo elevado del propio ejecutable:
/// <code>RongoBoost.App.exe --execute-plan "&lt;plan&gt;" --result "&lt;informe&gt;" [--deep-dism] [--takeown]</code>
///
/// Es el contrato fijo que construye
/// <c>RongoBoost.Core.Services.ElevationLauncher</c>. No se admiten rutas
/// sueltas: el plan (y solo el plan) decide qué se toca.
///
/// Tambien se admiten dos modos que no tocan nada del equipo:
/// - Salud, que delega en <see cref="HealthCliParser"/>:
///   <code>RongoBoost.App.exe --health &lt;id&gt; --result &lt;ruta&gt; [--log &lt;ruta&gt;]</code>
/// - Comprobacion de version, que delega en <see cref="UpdateCheckCli"/>:
///   <code>RongoBoost.App.exe --check-updates</code>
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
    string? Error = null,
    HealthCliRequest? Health = null,
    bool CheckUpdates = false,
    WindowsUpdateCliRequest? WindowsUpdateRepair = null)
{
    /// <summary>No se pidió ejecución: toca mostrar la interfaz.</summary>
    public static CliParseResult NoRequest() => new(CliParseStatus.None);

    /// <summary>Petición válida lista para ejecutar.</summary>
    public static CliParseResult Valid(CliOptions options) => new(CliParseStatus.Valid, options);

    /// <summary>Petición de salud válida, ya resuelta contra el catálogo.</summary>
    public static CliParseResult ValidHealth(HealthCliRequest request) =>
        new(CliParseStatus.Valid, Health: request);

    /// <summary>
    /// Petición válida de comprobación de versión. No lleva opciones ni rutas:
    /// el contrato completo vive en <see cref="UpdateCheckCli"/>.
    /// </summary>
    public static CliParseResult ValidCheckUpdates() =>
        new(CliParseStatus.Valid, CheckUpdates: true);

    /// <summary>
    /// Petición válida de reparación de Windows Update. El contrato completo
    /// (lista blanca de ids y rutas permitidas) vive en
    /// <see cref="WindowsUpdateCliParser"/>.
    /// </summary>
    public static CliParseResult ValidWindowsUpdateRepair(WindowsUpdateCliRequest request) =>
        new(CliParseStatus.Valid, WindowsUpdateRepair: request);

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

        // La comprobacion de version va primero y es exclusiva: cualquier otro
        // argumento la vuelve ambigua y se rechaza entera (exit 2), sin ejecutar
        // ni comprobar nada. En particular no puede combinarse con un plan ni
        // con --health.
        if (args.Contains(UpdateCheckCli.Argument, StringComparer.Ordinal))
        {
            return UpdateCheckCli.IsRequest(args)
                ? CliParseResult.ValidCheckUpdates()
                : CliParseResult.Invalid(
                    $"{UpdateCheckCli.Argument} no se combina con otros argumentos.");
        }

        // La reparacion de Windows Update tiene su propio contrato estricto
        // (lista blanca de pasos y rutas bajo windows-update). Se detecta antes
        // que salud para no mezclar modos.
        if (args.Contains(WindowsUpdateCliParser.RepairArgument, StringComparer.Ordinal))
        {
            var repair = WindowsUpdateCliParser.Parse(args);
            return repair.Status switch
            {
                WindowsUpdateCliStatus.Valid => CliParseResult.ValidWindowsUpdateRepair(repair.Request!),
                WindowsUpdateCliStatus.None => CliParseResult.NoRequest(),
                _ => CliParseResult.Invalid(
                    repair.Error ?? "Solicitud de reparación de Windows Update no válida."),
            };
        }

        // El modo salud tiene su propio contrato y su propia lista blanca. Se
        // detecta primero para no mezclarlo con la ejecucion de un plan.
        if (args.Contains(HealthCliParser.HealthArgument, StringComparer.Ordinal))
        {
            var health = HealthCliParser.Parse(args);
            return health.Status switch
            {
                HealthCliStatus.Valid => CliParseResult.ValidHealth(health.Request!),
                HealthCliStatus.None => CliParseResult.NoRequest(),
                _ => CliParseResult.Invalid(
                    health.Error ?? "Solicitud de salud no valida."),
            };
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
