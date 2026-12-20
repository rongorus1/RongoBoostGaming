using System.IO;
using System.Net.Http;
using RongoBoost.App.Services;
using RongoBoost.Core.Models;
using RongoBoost.Core.Safety;
using RongoBoost.Core.Services;
using RongoBoost.Core.Settings;
using RongoBoost.Core.Updates;

namespace RongoBoost.App.Cli;

/// <summary>
/// Ejecuta una petición de la línea de comandos sin abrir ninguna ventana.
///
/// Modo plan, contrato de salida:
/// - 0: plan válido y ejecutado; el informe JSON está en <c>--result</c>.
/// - 2: argumentos o plan inválidos (formato o validación); no se tocó nada.
/// - 3: error inesperado al ejecutar o al escribir el informe.
///
/// Modo salud (<c>--health &lt;id&gt; --result &lt;ruta&gt;</c>):
/// - sale con el código de salida del comando cuando llega a ejecutarse;
/// - 4 si el comando necesita administrador y el proceso no está elevado;
/// - 124 si se agotó el tiempo;
/// - 2 y 3 como arriba.
///
/// Modo comprobación (<c>--check-updates</c>): delega en
/// <see cref="UpdateCheckCli"/>, que deja una línea y fija el código
/// (0 al día o sin releases, 5 versión nueva, 3 error). No abre ventana ni
/// escribe archivos.
///
/// El historial no se escribe aquí: el ejecutor no puede medir el espacio
/// libre de después mientras corre, y la app sin privilegios sí puede hacerlo
/// justo al terminar el proceso elevado. La app añade la fila del historial.
/// El registro de la pasada sí se escribe, porque solo existe durante la
/// ejecución.
/// </summary>
public static class CliRunner
{
    /// <summary>Todo correcto; el informe existe.</summary>
    public const int Success = 0;

    /// <summary>Argumentos o plan inválidos; no se ejecutó ningún borrado.</summary>
    public const int InvalidPlan = 2;

    /// <summary>Fallo inesperado durante la ejecución.</summary>
    public const int Failure = 3;

    // Un solo HttpClient para todo el proceso, como en la interfaz: este modo
    // hace una petición y termina. El User-Agent del producto se fija aquí y
    // GitHubReleaseFeed lo repite en cada petición; no se envía token alguno
    // (el endpoint público de releases no lo necesita).
    private static readonly HttpClient SharedHttp = CreateHttpClient();

    /// <summary>
    /// Ejecuta la petición ya interpretada. Devuelve el código de salida del
    /// proceso; nunca lanza.
    /// </summary>
    public static int Run(CliParseResult request)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.Status == CliParseStatus.Valid && request.CheckUpdates)
        {
            return RunUpdateCheck();
        }

        if (request.Status == CliParseStatus.Valid && request.WindowsUpdateRepair is not null)
        {
            return WindowsUpdateRepairLauncher.Run(request.WindowsUpdateRepair);
        }

        if (request.Status == CliParseStatus.Valid && request.Health is not null)
        {
            return HealthLauncher.Run(request.Health);
        }

        if (request.Status == CliParseStatus.Invalid)
        {
            return InvalidPlan;
        }

        if (request.Status != CliParseStatus.Valid || request.Options is null)
        {
            return Failure;
        }

        return Run(request.Options);
    }

    private static int RunUpdateCheck()
    {
        try
        {
            var feed = new GitHubReleaseFeed(SharedHttp, UpdateCheckCli.DefaultTimeout);
            var checker = new UpdateChecker(feed, CurrentVersion);

            // UpdateCheckCli escribe la línea y traduce el resultado a código de
            // salida (0/5/3). Nunca propaga: un fallo acaba en 3 con su motivo.
            return UpdateCheckCli.Run(checker, Console.Out);
        }
        catch (Exception)
        {
            // Construir el cliente o el comprobador no debería fallar; si pasa,
            // el modo sigue prometiendo un código en vez de una excepción.
            try
            {
                Console.Out.WriteLine(
                    "error: no se pudo comprobar la actualización. Fallo interno.");
            }
            catch (Exception)
            {
                // Sin consola utilizable no hay nada más que hacer.
            }

            return UpdateCheckCli.ErrorExitCode;
        }
    }

    private static Version CurrentVersion =>
        typeof(CliRunner).Assembly.GetName().Version ?? new Version(1, 0, 0);

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient
        {
            Timeout = GitHubReleaseFeed.DefaultTimeout,
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd(GitHubReleaseFeed.UserAgent);
        return client;
    }

    private static int Run(CliOptions options)
    {
        try
        {
            // El plan y el informe deben ser exactamente los dos archivos del
            // mismo lote temporal. Se valida ANTES de borrar nada: un --result
            // arbitrario no puede convertir al proceso elevado en un borrador
            // de rutas del sistema. Ver PlanWorkspacePaths.
            if (!PlanWorkspacePaths.TryResolve(
                    options.PlanPath,
                    PlanWorkspacePaths.PlanFileName,
                    out var planPath,
                    out var planWorkspace) ||
                !PlanWorkspacePaths.TryResolve(
                    options.ResultPath,
                    PlanWorkspacePaths.ResultFileName,
                    out var resultPath,
                    out var resultWorkspace) ||
                !PlanWorkspacePaths.SameWorkspace(planWorkspace, resultWorkspace))
            {
                return InvalidPlan;
            }

            // Un informe viejo no debe parecer el de esta ejecución: si el
            // proceso falla, el archivo no existe y la app lo distingue.
            TryDeleteStaleResult(resultPath);

            var plan = PlanSerializer.Load(planPath);
            var validation = new PlanValidator().Validate(plan);
            if (!validation.IsValid)
            {
                return InvalidPlan;
            }

            var executor = new PlanExecutor();
            var deepClean = new DeepCleanOptions
            {
                RunDism = options.DeepDism,
                TakeOwnershipForWindowsOld = options.TakeOwnership,
            };

            executor.Execute(
                plan,
                validation.Groups,
                options: new CleanOptions(),
                resultPath: resultPath,
                logDirectory: RunLog.DefaultDirectory,
                historyPath: null,
                freeBeforeGb: 0,
                freeAfterGb: 0,
                deepClean: deepClean);

            return Success;
        }
        catch (PlanFormatException)
        {
            // Plan ilegible, vacío, con campos no permitidos o demasiado grande.
            return InvalidPlan;
        }
        catch (Exception)
        {
            // Fallo al escribir el informe, al ejecutar o al resolver rutas.
            return Failure;
        }
    }

    private static void TryDeleteStaleResult(string resultPath)
    {
        try
        {
            if (File.Exists(resultPath))
            {
                File.Delete(resultPath);
            }
        }
        catch (Exception)
        {
            // Si no se puede borrar, la ejecución seguirá y sobrescribirá el
            // informe al terminar; un informe viejo no altera el resultado.
        }
    }
}
