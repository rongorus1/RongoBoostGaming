using System.Globalization;
using RongoBoost.Core.Updates;

namespace RongoBoost.Core.Settings;

/// <summary>
/// Contrato de <c>RongoBoost.App.exe --check-updates</c>: comprueba la última
/// release sin abrir ventana y deja una sola línea con el estado y la versión.
///
/// Códigos de salida:
/// - 0: la versión instalada es la última (o no hay releases publicadas contra
///   las que comparar, que es el mismo desenlace para el usuario).
/// - 5: hay una versión publicada posterior.
/// - 3: no se pudo comprobar (red, límite de peticiones o respuesta ilegible).
///
/// Vive en Core, junto al resto del contrato de la comprobación, para probarse
/// sin referencia a WPF: el analizador de argumentos de la app solo confirma que
/// <c>--check-updates</c> llega y delega aquí.
/// </summary>
public static class UpdateCheckCli
{
    /// <summary>Argumento que pide la comprobación sin ventana.</summary>
    public const string Argument = "--check-updates";

    /// <summary>Salida cuando no hay nada más reciente que instalar.</summary>
    public const int UpToDateExitCode = 0;

    /// <summary>Salida cuando hay una release posterior a la instalada.</summary>
    public const int UpdateAvailableExitCode = 5;

    /// <summary>Salida cuando la consulta no se pudo completar.</summary>
    public const int ErrorExitCode = 3;

    /// <summary>
    /// Tiempo máximo de la consulta. Algo mayor que el de la interfaz (6 s)
    /// porque aquí nadie espera a una ventana y conviene agotar el reintento
    /// interno del cliente HTTP.
    /// </summary>
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(10);

    /// <summary>
    /// True solo si los argumentos son exactamente <c>--check-updates</c>. Es
    /// deliberadamente estricto: mezclar este modo con un plan o con
    /// <c>--health</c> es un error, no una preferencia.
    /// </summary>
    public static bool IsRequest(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        return args.Count == 1 && string.Equals(args[0], Argument, StringComparison.Ordinal);
    }

    /// <summary>Código de salida que corresponde al resultado.</summary>
    public static int ExitCodeFor(UpdateCheckResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        return result.Status switch
        {
            UpdateCheckStatus.UpToDate => UpToDateExitCode,
            UpdateCheckStatus.NoReleases => UpToDateExitCode,
            UpdateCheckStatus.UpdateAvailable => UpdateAvailableExitCode,
            _ => ErrorExitCode,
        };
    }

    /// <summary>
    /// Línea única con el estado y las versiones. Se usa tanto en la salida del
    /// proceso como en las pruebas, para que el texto no se duplique.
    /// </summary>
    public static string Describe(UpdateCheckResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        var current = DescribeVersion(result.Current);
        var latest = UpdateStartupPolicy.VersionLabel(result);

        return result.Status switch
        {
            UpdateCheckStatus.UpToDate => string.Create(
                CultureInfo.InvariantCulture,
                $"al día: {current} (última publicada: {latest ?? current})"),
            UpdateCheckStatus.NoReleases => string.Create(
                CultureInfo.InvariantCulture,
                $"al día: {current} (no hay releases publicadas)"),
            UpdateCheckStatus.UpdateAvailable => string.Create(
                CultureInfo.InvariantCulture,
                $"versión nueva: {UpdateStartupPolicy.VersionPrefix}{latest} (instalada: {current})"),
            _ => string.Create(
                CultureInfo.InvariantCulture,
                $"error: no se pudo comprobar la actualización. {result.Detail}"),
        };
    }

    /// <summary>
    /// Ejecuta la comprobación de forma síncrona (se llama al arrancar, antes de
    /// crear la interfaz) e imprime una línea. Nunca lanza: un fallo de red o un
    /// tiempo agotado acaban en <see cref="ErrorExitCode"/>.
    /// </summary>
    /// <param name="checker">Comprobador ya construido con su fuente de releases.</param>
    /// <param name="output">Destino de la línea; por defecto, la consola.</param>
    /// <param name="timeout">Tiempo máximo; por defecto, <see cref="DefaultTimeout"/>.</param>
    public static int Run(UpdateChecker checker, TextWriter? output = null, TimeSpan? timeout = null)
    {
        ArgumentNullException.ThrowIfNull(checker);

        var writer = output ?? Console.Out;
        var limit = timeout ?? DefaultTimeout;
        if (limit <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(timeout), "El tiempo máximo debe ser positivo.");
        }

        try
        {
            // Task.Run evita depender del contexto de sincronización del
            // llamador: aquí se corre antes de que exista hilo de interfaz.
            using var cancellation = new CancellationTokenSource(limit);
            var result = Task
                .Run(() => checker.CheckAsync(cancellation.Token), cancellation.Token)
                .GetAwaiter()
                .GetResult();

            writer.WriteLine(Describe(result));
            return ExitCodeFor(result);
        }
        catch (Exception exception)
        {
            var detail = string.IsNullOrWhiteSpace(exception.Message)
                ? exception.GetType().Name
                : exception.Message.Trim();
            writer.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"error: no se pudo comprobar la actualización. {detail}"));
            return ErrorExitCode;
        }
    }

    private static string DescribeVersion(Version? version)
    {
        return version is null ? "desconocida" : version.ToString(3);
    }
}
