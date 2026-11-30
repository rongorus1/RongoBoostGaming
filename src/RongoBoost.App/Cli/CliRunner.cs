using System.IO;
using RongoBoost.App.Services;
using RongoBoost.Core.Models;
using RongoBoost.Core.Services;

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

    /// <summary>
    /// Ejecuta la petición ya interpretada. Devuelve el código de salida del
    /// proceso; nunca lanza.
    /// </summary>
    public static int Run(CliParseResult request)
    {
        ArgumentNullException.ThrowIfNull(request);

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

    private static int Run(CliOptions options)
    {
        try
        {
            // Un informe viejo no debe parecer el de esta ejecución: si el
            // proceso falla, el archivo no existe y la app lo distingue.
            TryDeleteStaleResult(options.ResultPath);

            var plan = PlanSerializer.Load(options.PlanPath);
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
                resultPath: options.ResultPath,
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
