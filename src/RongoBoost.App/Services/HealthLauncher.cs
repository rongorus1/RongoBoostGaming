using System.IO;
using System.Text;
using RongoBoost.Core.Health;

namespace RongoBoost.App.Services;

/// <summary>
/// Ejecuta el modo salud de la línea de comandos sin abrir ventana ni consola:
/// valida la ruta del informe, lanza el comando de la lista blanca y deja un
/// JSON con el resultado, incluso cuando falta elevación.
///
/// La ruta se revalida aquí, en el proceso elevado, antes de escribir: no se
/// confía en lo que llegó por la línea de comandos. El registro en vivo
/// (<c>--log</c>) queda bajo la misma carpeta permitida.
///
/// La salida del comando no se interpreta: el informe conserva el código de
/// salida y las líneas; la UI decide qué mostrar.
/// </summary>
public static class HealthLauncher
{
    /// <summary>Informe escrito y comando ejecutado con su propio código.</summary>
    public const int Success = 0;

    /// <summary>Petición, id o ruta no válidos; no se ejecutó nada.</summary>
    public const int InvalidRequest = 2;

    /// <summary>Fallo inesperado al ejecutar o al escribir el informe.</summary>
    public const int Failure = 3;

    /// <summary>
    /// El comando necesita administrador y el proceso no está elevado. Se
    /// escribe igualmente el informe con <c>RequiresElevation=true</c>.
    /// </summary>
    public const int ElevationRequired = 4;

    /// <summary>Se agotó el tiempo y se terminó el árbol de procesos.</summary>
    public const int TimeoutExitCode = 124;

    /// <summary>
    /// Ejecuta la petición con el motor real y el almacén por defecto. Nunca
    /// lanza: devuelve el código de salida del proceso.
    /// </summary>
    public static int Run(HealthCliRequest request)
    {
        return Run(
            request,
            new ProcessHealthCommandRunner(),
            new HealthResultStore(),
            CancellationToken.None);
    }

    /// <summary>
    /// Variante inyectable (motor y almacén) para pruebas y para reutilizar el
    /// mismo camino desde la aplicación.
    /// </summary>
    public static int Run(
        HealthCliRequest request,
        IHealthCommandRunner runner,
        HealthResultStore store,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(runner);
        ArgumentNullException.ThrowIfNull(store);

        if (!HealthCommandCatalog.TryGet(request.CommandId, out var command))
        {
            return InvalidRequest;
        }

        // Se comprueba antes de ejecutar: una ruta prohibida no debe llegar a
        // lanzar un comando que luego no se pueda registrar.
        if (!store.TryResolvePath(request.ResultPath, out var resolvedResult))
        {
            return InvalidRequest;
        }

        // Un informe de otra ejecucion no debe parecer el de esta: se borra
        // antes de lanzar el comando. Se usa la ruta ya normalizada, no el
        // texto original del argumento.
        try
        {
            if (File.Exists(resolvedResult))
            {
                File.Delete(resolvedResult);
            }
        }
        catch (Exception)
        {
            // Si el archivo previo no se puede reemplazar, no hay donde dejar
            // el informe: se trata como peticion invalida, no como fallo interno.
            return InvalidRequest;
        }

        string? logPath = null;
        if (!string.IsNullOrWhiteSpace(request.LogPath) &&
            !HealthPaths.TryResolve(
                store.RootDirectory,
                request.LogPath,
                requireGuidName: false,
                out logPath))
        {
            return InvalidRequest;
        }

        StreamWriter? log = null;
        try
        {
            IProgress<string>? progress = null;
            if (logPath is not null)
            {
                log = OpenLog(logPath);
                progress = new LogProgress(log);
            }

            HealthExecution execution;
            try
            {
                execution = runner
                    .RunAsync(command.Id, progress, ct)
                    .GetAwaiter()
                    .GetResult();
            }
            catch (OperationCanceledException)
            {
                execution = new HealthExecution
                {
                    CommandId = command.Id,
                    ExitCode = -1,
                    Lines = new[] { "Ejecucion cancelada por el usuario." },
                };
            }

            var result = HealthResult.FromExecution(command, execution);
            store.Save(result, resolvedResult);

            return MapExitCode(execution);
        }
        catch (Exception)
        {
            // Ruta no escribible, disco lleno o fallo interno: no hay informe
            // válido y la app lo distingue por el código.
            return Failure;
        }
        finally
        {
            log?.Dispose();
        }
    }

    private static int MapExitCode(HealthExecution execution)
    {
        if (execution.RequiresElevation)
        {
            return ElevationRequired;
        }

        if (execution.TimedOut)
        {
            return TimeoutExitCode;
        }

        if (execution.ExitCode < 0)
        {
            return Failure;
        }

        return execution.ExitCode;
    }

    private static StreamWriter OpenLog(string path)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        // Añadir, no truncar: si se reintenta el comando, se conserva el rastro
        // anterior.
        var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read);
        return new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false))
        {
            AutoFlush = true,
        };
    }

    /// <summary>
    /// Progreso síncrono y serializado: escribe cada línea en el registro en
    /// cuanto llega, sin depender del contexto de sincronización de WPF.
    /// </summary>
    private sealed class LogProgress : IProgress<string>
    {
        private readonly object _gate = new();
        private readonly StreamWriter _writer;

        public LogProgress(StreamWriter writer)
        {
            _writer = writer;
        }

        public void Report(string value)
        {
            lock (_gate)
            {
                try
                {
                    _writer.WriteLine(value);
                }
                catch (Exception ex) when (ex is IOException or ObjectDisposedException)
                {
                    // El registro es auxiliar: si falla, el comando continúa y
                    // el informe sigue siendo válido.
                }
            }
        }
    }
}
