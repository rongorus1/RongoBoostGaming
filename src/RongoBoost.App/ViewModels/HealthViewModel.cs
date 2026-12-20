using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using RongoBoost.App.Mvvm;
using RongoBoost.Core.Diagnostics;
using RongoBoost.Core.Health;

namespace RongoBoost.App.ViewModels;

/// <summary>
/// Pagina Salud: muestra los ocho comandos oficiales de Microsoft (SFC, DISM,
/// CHKDSK) y permite ejecutarlos uno a uno.
///
/// Reparto de responsabilidades:
/// - El catalogo decide que se puede ejecutar y con que argumentos; aqui no se
///   construye ninguna linea de comandos ni se acepta texto del usuario.
/// - El comando nunca se lanza desde este proceso: <see cref="HealthCommandLauncher"/>
///   inicia el propio ejecutable con <c>--health &lt;id&gt; --result &lt;ruta&gt;</c>
///   y el verbo <c>runas</c>. El proceso elevado revalida el id y escribe un
///   informe JSON; la pagina solo lee ese informe.
/// - Los comandos de reparacion piden confirmacion explicita a traves de
///   <see cref="ConfirmRepair"/>; sin manejador, no se ejecuta nada.
///
/// Todas las esperas son asincronas: la interfaz solo ve estado.
/// </summary>
public sealed class HealthViewModel : PageViewModel
{
    /// <summary>Numero de lineas de salida que conserva el panel de resultado.</summary>
    public const int OutputLineLimit = 20;

    private readonly HealthCommandLauncher _launcher;
    private readonly ObservableCollection<HealthCommandItem> _commands = new();
    private readonly ObservableCollection<string> _outputLines = new();

    private bool _isRunning;
    private string _runningTitle = string.Empty;
    private string? _errorText;
    private bool _needsElevationRetry;
    private string _elevationMessage = string.Empty;
    private bool _hasResult;
    private string _resultTitle = string.Empty;
    private string _exitCodeText = string.Empty;
    private string _durationText = string.Empty;
    private bool _timedOut;
    private string _reportPath = string.Empty;
    private string _logHint = string.Empty;
    private HealthCommandItem? _lastCommand;

    /// <summary>
    /// Crea la pagina. El lanzador se puede sustituir para probar la pagina sin
    /// pedir UAC; por defecto eleva el ejecutable real.
    /// </summary>
    public HealthViewModel(HealthCommandLauncher? launcher = null)
        : base(
            "Salud del sistema",
            "Comandos oficiales de Microsoft · requieren administrador · algunos reparan el sistema",
            "SFC, DISM y CHKDSK son las herramientas que Microsoft documenta para " +
            "comprobar y reparar Windows. La aplicacion no inventa argumentos: " +
            "cada boton ejecuta un id de una lista cerrada en un proceso aparte " +
            "con permisos de administrador.")
    {
        _launcher = launcher ?? new HealthCommandLauncher();

        foreach (var command in HealthCommandCatalog.All)
        {
            _commands.Add(new HealthCommandItem(
                command,
                item => RunAsync(item),
                () => CanRun));
        }

        RetryCommand = new AsyncRelayCommand(RetryAsync, () => CanRetry);
    }

    // -----------------------------------------------------------------
    // Catalogo
    // -----------------------------------------------------------------

    /// <summary>Los ocho comandos del catalogo, en su orden original.</summary>
    public ObservableCollection<HealthCommandItem> Commands => _commands;

    /// <summary>
    /// Confirmacion de los comandos que reparan. La vista la sustituye por un
    /// dialogo modal; por defecto es null y una reparacion no se ejecuta.
    /// </summary>
    public Func<HealthCommandItem, bool>? ConfirmRepair { get; set; }

    // -----------------------------------------------------------------
    // Ejecucion en curso
    // -----------------------------------------------------------------

    /// <summary>True mientras un comando esta en marcha.</summary>
    public bool IsRunning
    {
        get => _isRunning;
        private set
        {
            if (!SetProperty(ref _isRunning, value))
            {
                return;
            }

            OnPropertyChanged(nameof(CanRun));
            OnPropertyChanged(nameof(CanRetry));
            RelayCommand.RaiseCanExecuteChanged();
        }
    }

    /// <summary>True si se puede lanzar un comando (no hay otro en curso).</summary>
    public bool CanRun => !IsRunning;

    /// <summary>Titulo del comando que se esta ejecutando.</summary>
    public string RunningTitle
    {
        get => _runningTitle;
        private set => SetProperty(ref _runningTitle, value);
    }

    // -----------------------------------------------------------------
    // Avisos
    // -----------------------------------------------------------------

    /// <summary>Ultimo error de la pagina, en lenguaje para el usuario.</summary>
    public string? ErrorText
    {
        get => _errorText;
        private set
        {
            if (SetProperty(ref _errorText, value))
            {
                OnPropertyChanged(nameof(HasError));
            }
        }
    }

    /// <summary>True si hay un error que mostrar.</summary>
    public bool HasError => !string.IsNullOrWhiteSpace(ErrorText);

    /// <summary>
    /// True cuando Windows no concedio la elevacion. La pagina ofrece entonces
    /// "Reintentar con UAC" sin haber ejecutado el comando.
    /// </summary>
    public bool NeedsElevationRetry
    {
        get => _needsElevationRetry;
        private set
        {
            if (!SetProperty(ref _needsElevationRetry, value))
            {
                return;
            }

            OnPropertyChanged(nameof(CanRetry));
            RelayCommand.RaiseCanExecuteChanged();
        }
    }

    /// <summary>Motivo por el que el comando necesita administrador.</summary>
    public string ElevationMessage
    {
        get => _elevationMessage;
        private set => SetProperty(ref _elevationMessage, value);
    }

    /// <summary>True si se puede reintentar con UAC el ultimo comando.</summary>
    public bool CanRetry => NeedsElevationRetry && !IsRunning;

    // -----------------------------------------------------------------
    // Resultado
    // -----------------------------------------------------------------

    /// <summary>True si hay un informe que mostrar.</summary>
    public bool HasResult
    {
        get => _hasResult;
        private set => SetProperty(ref _hasResult, value);
    }

    /// <summary>Titulo del comando del que procede el informe.</summary>
    public string ResultTitle
    {
        get => _resultTitle;
        private set => SetProperty(ref _resultTitle, value);
    }

    /// <summary>Codigo de salida del proceso, tal cual; no se interpreta.</summary>
    public string ExitCodeText
    {
        get => _exitCodeText;
        private set => SetProperty(ref _exitCodeText, value);
    }

    /// <summary>Duracion real de la ejecucion, ya formateada.</summary>
    public string DurationText
    {
        get => _durationText;
        private set => SetProperty(ref _durationText, value);
    }

    /// <summary>True si el proceso se termino por agotar el tiempo.</summary>
    public bool TimedOut
    {
        get => _timedOut;
        private set
        {
            if (SetProperty(ref _timedOut, value))
            {
                OnPropertyChanged(nameof(CompletionLabel));
            }
        }
    }

    /// <summary>Resumen del desenlace temporal ("Completado" o "Tiempo agotado").</summary>
    public string CompletionLabel => TimedOut ? "Tiempo agotado" : "Completado";

    /// <summary>Ruta del informe JSON que dejo el ayudante elevado.</summary>
    public string ReportPath
    {
        get => _reportPath;
        private set => SetProperty(ref _reportPath, value);
    }

    /// <summary>Pista del registro completo de la herramienta (CBS.log o dism.log).</summary>
    public string LogHint
    {
        get => _logHint;
        private set => SetProperty(ref _logHint, value);
    }

    /// <summary>Ultimas 20 lineas de la salida capturada por el ayudante.</summary>
    public ObservableCollection<string> OutputLines => _outputLines;

    /// <summary>Reintenta con UAC el ultimo comando.</summary>
    public AsyncRelayCommand RetryCommand { get; }

    // -----------------------------------------------------------------
    // Ejecucion
    // -----------------------------------------------------------------

    private async Task RunAsync(HealthCommandItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        if (!CanRun)
        {
            return;
        }

        // La reparacion exige confirmacion explicita. Si la vista no ha
        // conectado el dialogo, se prefiere no ejecutar antes que improvisar.
        if (item.IsRepair && !ConfirmRepairSafely(item))
        {
            return;
        }

        _lastCommand = item;
        IsRunning = true;
        RunningTitle = item.Title;
        ErrorText = null;
        NeedsElevationRetry = false;
        ElevationMessage = string.Empty;
        HasResult = false;
        _outputLines.Clear();

        try
        {
            var outcome = await _launcher
                .RunAsync(item.Command, CancellationToken.None)
                .ConfigureAwait(true);

            ApplyOutcome(item, outcome);
        }
        catch (Exception ex)
        {
            // Frontera de la interfaz: el comando asincrono nunca deja escapar
            // una excepcion; se convierte en un mensaje.
            ErrorText = "No se pudo completar la operacion: " + ex.Message;
        }
        finally
        {
            IsRunning = false;
        }
    }

    private bool ConfirmRepairSafely(HealthCommandItem item)
    {
        var handler = ConfirmRepair;
        if (handler is null)
        {
            return false;
        }

        try
        {
            return handler(item);
        }
        catch (Exception)
        {
            // Un fallo del dialogo no debe convertirse en una reparacion.
            return false;
        }
    }

    private Task RetryAsync()
    {
        return _lastCommand is null
            ? Task.CompletedTask
            : RunAsync(_lastCommand);
    }

    private void ApplyOutcome(HealthCommandItem item, HealthLaunchOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(outcome);

        if (outcome.RequiresAdministrator)
        {
            NeedsElevationRetry = true;
            ElevationMessage = outcome.Error ?? "El comando necesita privilegios de administrador.";
            return;
        }

        if (outcome.HelperTimedOut)
        {
            ErrorText =
                "El ayudante elevado no termino en el tiempo previsto. Puede seguir " +
                "ejecutandose en segundo plano; si acaba, dejara el informe en " +
                outcome.ResultPath + ".";
            return;
        }

        if (outcome.Result is null)
        {
            ErrorText = outcome.Error ?? "El ayudante no dejo un informe legible.";
            return;
        }

        var result = outcome.Result;
        if (result.RequiresElevation)
        {
            NeedsElevationRetry = true;
            ElevationMessage = result.Lines.Count > 0
                ? result.Lines[0]
                : "El comando necesita privilegios de administrador y no se ejecuto.";
            return;
        }

        ShowResult(item, result, outcome.ResultPath);
    }

    private void ShowResult(HealthCommandItem item, HealthResult result, string reportPath)
    {
        ResultTitle = item.Title;
        ExitCodeText = result.ExitCode.ToString(CultureInfo.InvariantCulture);
        DurationText = FormatDuration(result.DurationMilliseconds);
        TimedOut = result.TimedOut;
        ReportPath = string.IsNullOrWhiteSpace(reportPath) ? "(sin ruta)" : reportPath;
        LogHint = string.IsNullOrWhiteSpace(result.LogHint) ? item.LogHint : result.LogHint;

        _outputLines.Clear();
        var start = Math.Max(0, result.Lines.Count - OutputLineLimit);
        for (var index = start; index < result.Lines.Count; index++)
        {
            _outputLines.Add(result.Lines[index]);
        }

        if (_outputLines.Count == 0)
        {
            _outputLines.Add("(Sin salida registrada.)");
        }

        HasResult = true;
    }

    private static string FormatDuration(long milliseconds)
    {
        var duration = TimeSpan.FromMilliseconds(Math.Max(0, milliseconds));
        if (duration.TotalMinutes >= 1)
        {
            return $"{(int)duration.TotalMinutes} min {duration.Seconds} s";
        }

        return duration.TotalSeconds.ToString("0.#", CultureInfo.CurrentCulture) + " s";
    }
}

/// <summary>
/// Un comando del catalogo, ya preparado para la lista de la pagina: textos,
/// etiqueta de riesgo y su propio comando asincrono.
/// </summary>
public sealed class HealthCommandItem
{
    /// <summary>
    /// Crea la fila a partir del comando inmutable. El delegado de ejecucion lo
    /// aporta el ViewModel; la fila no conoce procesos ni rutas.
    /// </summary>
    public HealthCommandItem(
        HealthCommand command,
        Func<HealthCommandItem, Task> run,
        Func<bool> canRun)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(canRun);

        Command = command;
        RunCommand = new AsyncRelayCommand(() => run(this), canRun);
    }

    /// <summary>Comando original del catalogo.</summary>
    public HealthCommand Command { get; }

    /// <summary>Titulo visible.</summary>
    public string Title => Command.Title;

    /// <summary>Explicacion de que hace y cuanto puede tardar.</summary>
    public string Description => Command.Description;

    /// <summary>True si el comando repara o modifica el sistema.</summary>
    public bool IsRepair => Command.IsRepair;

    /// <summary>Etiqueta de riesgo: "Solo lectura" o "Repara".</summary>
    public string RiskLabel => Command.IsRepair ? "Repara" : "Solo lectura";

    /// <summary>Duracion orientativa, ya formateada.</summary>
    public string DurationText => Command.Estimated <= TimeSpan.Zero
        ? "duracion sin dato"
        : $"~{Command.Estimated.TotalMinutes.ToString("0.#", CultureInfo.CurrentCulture)} min";

    /// <summary>Pista de donde queda el detalle real de la ejecucion.</summary>
    public string LogHint => Command.LogHint;

    /// <summary>Boton "Ejecutar" de esta tarjeta.</summary>
    public AsyncRelayCommand RunCommand { get; }
}

/// <summary>
/// Desenlace de lanzar el ayudante elevado. Es un dato: la pagina decide que
/// mostrar y nunca interpreta la salida del comando.
/// </summary>
public sealed record HealthLaunchOutcome
{
    /// <summary>True si Windows no concedio la elevacion; no se ejecuto nada.</summary>
    public bool RequiresAdministrator { get; init; }

    /// <summary>True si el ayudante no termino dentro del margen de espera.</summary>
    public bool HelperTimedOut { get; init; }

    /// <summary>Codigo de salida del ayudante, si llego a terminar.</summary>
    public int? HelperExitCode { get; init; }

    /// <summary>Informe leido de disco; null si el ayudante no lo dejo.</summary>
    public HealthResult? Result { get; init; }

    /// <summary>Ruta donde se esperaba (o se encontro) el informe.</summary>
    public string ResultPath { get; init; } = string.Empty;

    /// <summary>Motivo legible cuando no hay informe.</summary>
    public string? Error { get; init; }
}

/// <summary>
/// Lanza un comando de salud en el ayudante elevado del propio ejecutable.
///
/// Este proceso nunca ejecuta SFC, DISM ni CHKDSK: solo arranca
/// <c>RongoBoost.exe --health &lt;id&gt; --result &lt;ruta&gt;</c> (o
/// <c>RongoBoost.App.exe</c> en desarrollo) con el verbo <c>runas</c>, espera a
/// que termine y lee el informe JSON con <see cref="HealthResultStore"/>. El id
/// sale del catalogo y la ruta la genera el almacen, asi que por la linea de
/// comandos no viaja nada elegido por el usuario. Cualquier otro anfitrion se
/// rechaza sin pedir elevacion.
///
/// La espera es generosa (35 minutos: el limite interno del motor es 30 mas un
/// margen) pero no mata al ayudante: si se agota, se informa y el proceso
/// elevado puede seguir trabajando.
/// </summary>
public class HealthCommandLauncher
{
    /// <summary>
    /// Margen maximo de espera del ayudante. El motor interno corta a los 30
    /// minutos y escribe su informe; 35 deja sitio para arrancar y cerrar.
    /// </summary>
    public static readonly TimeSpan WaitLimit = TimeSpan.FromMinutes(35);

    private const int ErrorCancelled = 1223;

    private readonly HealthResultStore _store;
    private readonly string? _executablePath;

    /// <summary>
    /// Crea el lanzador. Sin almacen usa la carpeta de salud del producto; sin
    /// ruta usa el ejecutable del proceso actual.
    /// </summary>
    public HealthCommandLauncher(HealthResultStore? store = null, string? executablePath = null)
    {
        _store = store ?? new HealthResultStore();
        _executablePath = string.IsNullOrWhiteSpace(executablePath) ? null : executablePath;
    }

    /// <summary>
    /// Lanza el comando y espera su informe. No lanza por un fallo esperado:
    /// devuelve el motivo en <see cref="HealthLaunchOutcome.Error"/>.
    /// </summary>
    public virtual async Task<HealthLaunchOutcome> RunAsync(
        HealthCommand command,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var executable = _executablePath ?? Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(executable) ||
            !HealthHostIdentity.IsAcceptedExecutable(executable))
        {
            // Desde otro host (por ejemplo, el SelfTest) no hay ayudante que
            // elevar: se informa sin ejecutar nada. Se aceptan tanto el
            // RongoBoost.App.exe de desarrollo como el RongoBoost.exe publicado.
            return new HealthLaunchOutcome
            {
                RequiresAdministrator = true,
                Error =
                    "No se pudo identificar el ejecutable de la aplicacion " +
                    "(RongoBoost.exe o RongoBoost.App.exe) para pedir la elevacion. " +
                    "Abre RongoBoost y reintenta.",
            };
        }

        var resultPath = _store.CreatePath();
        var startInfo = new ProcessStartInfo
        {
            FileName = executable,
            Arguments = "--health " + command.Id + " --result " + Quote(resultPath),
            UseShellExecute = true,
            Verb = "runas",
        };

        Process? process;
        try
        {
            process = Process.Start(startInfo);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorCancelled)
        {
            // 1223 = ERROR_CANCELLED: el usuario cerro el aviso de UAC.
            return new HealthLaunchOutcome
            {
                RequiresAdministrator = true,
                ResultPath = resultPath,
                Error =
                    "Windows no concedio permisos de administrador porque se " +
                    "cerro el aviso de UAC. No se ejecuto ningun comando.",
            };
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            return new HealthLaunchOutcome
            {
                ResultPath = resultPath,
                Error = "No se pudo iniciar el ayudante elevado: " + ex.Message,
            };
        }

        if (process is null)
        {
            return new HealthLaunchOutcome
            {
                ResultPath = resultPath,
                Error = "Windows no devolvio ningun proceso al pedir la elevacion.",
            };
        }

        int exitCode;
        using (process)
        {
            using var limit = new CancellationTokenSource(WaitLimit);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, limit.Token);

            try
            {
                await process.WaitForExitAsync(linked.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                return new HealthLaunchOutcome
                {
                    HelperTimedOut = true,
                    ResultPath = resultPath,
                    Error =
                        "El ayudante no termino en " +
                        WaitLimit.TotalMinutes.ToString("0", CultureInfo.CurrentCulture) +
                        " minutos; puede seguir ejecutandose.",
                };
            }

            exitCode = ReadExitCode(process);
        }

        HealthResult? result;
        try
        {
            result = await Task
                .Run(() => _store.TryLoad(resultPath), ct)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new HealthLaunchOutcome
            {
                HelperExitCode = exitCode,
                ResultPath = resultPath,
                Error = "No se pudo leer el informe del ayudante: " + ex.Message,
            };
        }

        if (result is null)
        {
            return new HealthLaunchOutcome
            {
                HelperExitCode = exitCode,
                ResultPath = resultPath,
                Error =
                    "El ayudante termino con codigo " + exitCode +
                    " sin un informe valido. Revisa si el comando llego a ejecutarse.",
            };
        }

        return new HealthLaunchOutcome
        {
            HelperExitCode = exitCode,
            Result = result,
            ResultPath = resultPath,
        };
    }

    private static int ReadExitCode(Process process)
    {
        try
        {
            return process.ExitCode;
        }
        catch (InvalidOperationException)
        {
            return -1;
        }
    }

    private static string Quote(string value)
    {
        return "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
    }
}
