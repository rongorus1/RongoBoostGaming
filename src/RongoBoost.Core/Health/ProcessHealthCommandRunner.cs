using System.Diagnostics;
using System.Globalization;
using System.Threading.Channels;
using RongoBoost.Core.Services;

namespace RongoBoost.Core.Health;

/// <summary>
/// Proceso ya arrancado con salida redirigida. Es el punto de inyeccion que
/// permite probar la logica de <see cref="ProcessHealthCommandRunner"/> sin
/// lanzar <c>sfc</c>, <c>dism</c> ni <c>chkdsk</c>.
/// </summary>
public interface IHealthProcess : IDisposable
{
    /// <summary>Lineas de salida y de error, ya divididas, en orden de llegada.</summary>
    IAsyncEnumerable<string> ReadLinesAsync(CancellationToken ct);

    /// <summary>Espera a que termine y devuelve su codigo de salida.</summary>
    Task<int> WaitForExitAsync(CancellationToken ct);

    /// <summary>Termina el proceso y sus hijos.</summary>
    void KillTree();
}

/// <summary>Crea el proceso de un comando de salud. Inyectable para pruebas.</summary>
public interface IHealthProcessFactory
{
    /// <summary>Arranca el proceso descrito por <paramref name="startInfo"/>.</summary>
    IHealthProcess Start(ProcessStartInfo startInfo);
}

/// <summary>
/// Fabrica real: crea un <see cref="Process"/> con la salida redirigida, sin
/// ventana y sin shell. <c>CreateNoWindow</c> solo es efectivo con
/// <c>UseShellExecute=false</c>, que es justo el camino que usa el producto
/// dentro de un proceso ya elevado (el ayudante es WinExe, no abre consola).
/// </summary>
public sealed class SystemHealthProcessFactory : IHealthProcessFactory
{
    /// <inheritdoc />
    public IHealthProcess Start(ProcessStartInfo startInfo)
    {
        ArgumentNullException.ThrowIfNull(startInfo);
        return ProcessHealthCommandRunner.CreateProcess(startInfo);
    }
}

/// <summary>
/// Motor real de ejecucion de comandos de salud.
///
/// - Lista blanca: el id se resuelve en <see cref="HealthCommandCatalog"/>; no
///   se aceptan argumentos del llamador.
/// - Elevacion: si el proceso no es administrador, no se arranca nada y se
///   devuelve <c>RequiresElevation=true</c> con un mensaje claro.
/// - Sin shell y sin ventana: <c>UseShellExecute=false</c>,
///   <c>CreateNoWindow=true</c>, salida y error redirigidos.
/// - Lineas en vivo: cada avance se reporta por <see cref="IProgress{T}"/>; los
///   <c>\r</c> progresivos se convierten en lineas (ver
///   <see cref="HealthLineSplitter"/>).
/// - Cancelacion y tiempo agotado: se termina el arbol de procesos. La
///   cancelacion del llamador se propaga; el tiempo agotado se devuelve como
///   <c>TimedOut=true</c>. El tiempo por comando es configurable con un maximo
///   absoluto de 60 minutos.
///
/// Los codigos de salida no se interpretan: se conservan tal cual.
/// </summary>
public sealed class ProcessHealthCommandRunner : IHealthCommandRunner
{
    /// <summary>Tiempo maximo por defecto de un comando (30 minutos).</summary>
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromMinutes(30);

    /// <summary>Maximo absoluto admitido para el tiempo de un comando (60 minutos).</summary>
    public static readonly TimeSpan MaxTimeout = TimeSpan.FromMinutes(60);

    /// <summary>Numero maximo de lineas conservadas en el resultado.</summary>
    public const int MaxCapturedLines = 5000;

    private readonly IHealthProcessFactory _processFactory;
    private readonly Func<bool> _isElevated;
    private readonly TimeSpan _timeout;

    /// <summary>
    /// Crea el motor. Sin fabrica usa procesos reales; sin comprobacion usa
    /// <see cref="AdminCheck.IsElevated"/>; sin tiempo usa
    /// <see cref="DefaultTimeout"/>, recortado a <see cref="MaxTimeout"/>.
    /// </summary>
    public ProcessHealthCommandRunner(
        IHealthProcessFactory? processFactory = null,
        Func<bool>? isElevated = null,
        TimeSpan? timeout = null)
    {
        _processFactory = processFactory ?? new SystemHealthProcessFactory();
        _isElevated = isElevated ?? AdminCheck.IsElevated;
        _timeout = ClampTimeout(timeout ?? DefaultTimeout);
    }

    /// <summary>Tiempo efectivo por comando.</summary>
    public TimeSpan Timeout => _timeout;

    /// <summary>
    /// Construye el arranque del proceso para un comando del catalogo: ruta
    /// absoluta al ejecutable de Windows, argumentos del catalogo (con las
    /// variables de entorno propias ya expandidas), sin shell y sin ventana.
    /// </summary>
    public static ProcessStartInfo BuildStartInfo(HealthCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);

        return new ProcessStartInfo
        {
            FileName = Path.Combine(Environment.SystemDirectory, ExecutableFor(command.Id)),
            Arguments = Environment.ExpandEnvironmentVariables(command.Arguments),
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
        };
    }

    /// <inheritdoc />
    public async Task<HealthExecution> RunAsync(
        string id,
        IProgress<string>? progress,
        CancellationToken ct)
    {
        if (!HealthCommandCatalog.TryGet(id, out var command))
        {
            throw new ArgumentException(
                $"Comando de salud desconocido: {id}",
                nameof(id));
        }

        ct.ThrowIfCancellationRequested();

        if (command.RequiresAdmin && !_isElevated())
        {
            return new HealthExecution
            {
                CommandId = command.Id,
                ExitCode = -1,
                RequiresElevation = true,
                Duration = TimeSpan.Zero,
                Lines = new[]
                {
                    $"'{command.Title}' necesita privilegios de administrador. " +
                    "Abre RongoBoostApp como administrador o acepta el aviso de " +
                    "UAC y vuelve a intentarlo.",
                },
            };
        }

        var startInfo = BuildStartInfo(command);
        var stopwatch = Stopwatch.StartNew();
        var lines = new List<string>();
        var truncated = false;
        IHealthProcess? process = null;

        try
        {
            process = _processFactory.Start(startInfo);

            using var timeoutSource = new CancellationTokenSource(_timeout);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timeoutSource.Token);

            try
            {
                await foreach (var line in process
                    .ReadLinesAsync(linked.Token)
                    .ConfigureAwait(false))
                {
                    if (lines.Count < MaxCapturedLines)
                    {
                        lines.Add(line);
                    }
                    else
                    {
                        truncated = true;
                    }

                    progress?.Report(line);
                }

                var exitCode = await process.WaitForExitAsync(linked.Token).ConfigureAwait(false);
                stopwatch.Stop();
                AppendTruncationNotice(lines, truncated);

                return new HealthExecution
                {
                    CommandId = command.Id,
                    ExitCode = exitCode,
                    Duration = stopwatch.Elapsed,
                    Lines = lines,
                };
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                // Cancelacion pedida por el llamador: se corta el arbol y se
                // propaga la excepcion estandar.
                process.KillTree();
                throw;
            }
            catch (OperationCanceledException)
            {
                // Se agoto el tiempo propio del comando.
                process.KillTree();
                var exitCode = await TryReadExitCodeAsync(process).ConfigureAwait(false);
                stopwatch.Stop();
                lines.Add(
                    "Tiempo agotado tras " +
                    _timeout.TotalMinutes.ToString("0.#", CultureInfo.InvariantCulture) +
                    " minutos; se termino el proceso.");
                AppendTruncationNotice(lines, truncated);

                return new HealthExecution
                {
                    CommandId = command.Id,
                    ExitCode = exitCode,
                    TimedOut = true,
                    Duration = stopwatch.Elapsed,
                    Lines = lines,
                };
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            stopwatch.Stop();
            AppendTruncationNotice(lines, truncated);
            lines.Add("No se pudo ejecutar el comando: " + ex.Message);

            return new HealthExecution
            {
                CommandId = command.Id,
                ExitCode = -1,
                Duration = stopwatch.Elapsed,
                Lines = lines,
            };
        }
        finally
        {
            process?.Dispose();
        }
    }

    /// <summary>
    /// Crea el proceso real. Expuesto solo para la fabrica por defecto; el tipo
    /// concreto queda privado.
    /// </summary>
    internal static IHealthProcess CreateProcess(ProcessStartInfo startInfo)
    {
        return new SystemHealthProcess(startInfo);
    }

    private static string ExecutableFor(string id)
    {
        if (id.Equals(HealthCommandCatalog.SfcScanNow, StringComparison.Ordinal))
        {
            return "sfc.exe";
        }

        if (id.StartsWith("dism-", StringComparison.Ordinal))
        {
            return "dism.exe";
        }

        if (id.Equals(HealthCommandCatalog.ChkdskScan, StringComparison.Ordinal))
        {
            return "chkdsk.exe";
        }

        if (id.Equals(HealthCommandCatalog.PowerCfgEnergy, StringComparison.Ordinal))
        {
            return "powercfg.exe";
        }

        throw new ArgumentException($"Comando de salud desconocido: {id}", nameof(id));
    }

    private static TimeSpan ClampTimeout(TimeSpan value)
    {
        if (value <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(
                nameof(value),
                value,
                "El tiempo de espera debe ser mayor que cero.");
        }

        return value > MaxTimeout ? MaxTimeout : value;
    }

    private static void AppendTruncationNotice(List<string> lines, bool truncated)
    {
        if (truncated)
        {
            lines.Add($"... salida recortada a {MaxCapturedLines} lineas.");
        }
    }

    private static async Task<int> TryReadExitCodeAsync(IHealthProcess process)
    {
        try
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            return await process.WaitForExitAsync(limit.Token).ConfigureAwait(false);
        }
        catch (Exception)
        {
            return -1;
        }
    }

    /// <summary>
    /// Proceso real. Lee caracteres de stdout y stderr en paralelo, los parte
    /// en lineas con <see cref="HealthLineSplitter"/> y los publica en un canal
    /// sin limite para que el consumidor los vea en cuanto llegan.
    /// </summary>
    private sealed class SystemHealthProcess : IHealthProcess
    {
        private readonly Process _process;
        private readonly Channel<string> _lines = Channel.CreateUnbounded<string>(
            new UnboundedChannelOptions
            {
                SingleReader = true,
                SingleWriter = false,
            });

        private readonly Task _pump;
        private bool _disposed;

        public SystemHealthProcess(ProcessStartInfo startInfo)
        {
            _process = new Process { StartInfo = startInfo };
            if (!_process.Start())
            {
                _process.Dispose();
                throw new InvalidOperationException(
                    $"No se pudo arrancar {startInfo.FileName}.");
            }

            _pump = PumpAsync();
        }

        public IAsyncEnumerable<string> ReadLinesAsync(CancellationToken ct)
        {
            return _lines.Reader.ReadAllAsync(ct);
        }

        public async Task<int> WaitForExitAsync(CancellationToken ct)
        {
            await _process.WaitForExitAsync(ct).ConfigureAwait(false);

            // Esperar al bombeo garantiza que la salida pendiente ya esta en el
            // canal antes de dar la ejecucion por terminada.
            await _pump.ConfigureAwait(false);
            return _process.ExitCode;
        }

        public void KillTree()
        {
            try
            {
                _process.Kill(entireProcessTree: true);
            }
            catch (Exception ex) when (ex is InvalidOperationException
                or NotSupportedException
                or System.ComponentModel.Win32Exception
                or AggregateException)
            {
                // Si ya termino o no se puede terminar, el desenlace sigue
                // siendo "agotado" o "cancelado".
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            try
            {
                _process.Dispose();
            }
            catch (Exception)
            {
                // Cerrar el proceso no debe tapar el resultado.
            }
        }

        private async Task PumpAsync()
        {
            try
            {
                var stdout = PumpReaderAsync(_process.StandardOutput);
                var stderr = PumpReaderAsync(_process.StandardError);
                await Task.WhenAll(stdout, stderr).ConfigureAwait(false);
            }
            finally
            {
                _lines.Writer.TryComplete();
            }
        }

        private async Task PumpReaderAsync(TextReader reader)
        {
            var splitter = new HealthLineSplitter();
            var buffer = new char[512];

            try
            {
                while (true)
                {
                    var read = await reader
                        .ReadAsync(buffer.AsMemory(), CancellationToken.None)
                        .ConfigureAwait(false);
                    if (read <= 0)
                    {
                        break;
                    }

                    foreach (var line in splitter.Push(new string(buffer, 0, read)))
                    {
                        await _lines.Writer
                            .WriteAsync(line, CancellationToken.None)
                            .ConfigureAwait(false);
                    }
                }

                var rest = splitter.Flush();
                if (!string.IsNullOrWhiteSpace(rest))
                {
                    await _lines.Writer
                        .WriteAsync(rest, CancellationToken.None)
                        .ConfigureAwait(false);
                }
            }
            catch (Exception ex) when (ex is IOException
                or ObjectDisposedException
                or InvalidOperationException)
            {
                // El proceso se cerro o se termino: lo pendiente ya no importa.
            }
        }
    }
}
