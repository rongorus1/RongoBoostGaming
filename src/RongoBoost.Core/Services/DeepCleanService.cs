using RongoBoost.Core.Models;
using RongoBoost.Core.Safety;

namespace RongoBoost.Core.Services;

/// <summary>
/// Contrato de la fase profunda: DISM sobre el almacen de componentes y
/// preparacion de una carpeta protegida (Windows.old) para poder borrarla.
/// Existe para que el ejecutor reciba un doble en las pruebas.
/// </summary>
public interface IDeepCleanService
{
    /// <summary>Ejecuta la limpieza de componentes de DISM con el tiempo indicado.</summary>
    DismResult RunDism(TimeSpan timeout);

    /// <summary>Toma propiedad y concede permisos sobre la ruta indicada.</summary>
    TakeOwnershipResult TakeOwnership(string path, TimeSpan timeout);
}

/// <summary>
/// Operaciones profundas de Windows, sin paquetes: <c>dism.exe</c>,
/// <c>takeown.exe</c> e <c>icacls.exe</c>, siempre en ventana oculta, sin shell
/// y con salida capturada.
///
/// Reglas:
/// - Nunca lanza: cada operacion devuelve su resultado como dato.
/// - DISM usa exactamente <c>/Online /Cleanup-Image /StartComponentCleanup</c>.
/// - <see cref="TakeOwnership(string, TimeSpan)"/> solo actua dentro de las
///   raices permitidas y nunca sobre una ruta vetada; se comprueba con
///   <see cref="PathGuard"/> antes de invocar nada.
/// - Los argumentos se construyen en metodos puros y testeables; el SelfTest
///   no ejecuta ninguna de estas herramientas.
/// </summary>
public sealed class DeepCleanService : IDeepCleanService
{
    /// <summary>Tiempo de espera por defecto de DISM (tarda 10-30 minutos).</summary>
    public static readonly TimeSpan DefaultDismTimeout = TimeSpan.FromMinutes(30);

    /// <summary>Tiempo de espera por defecto de takeown/icacls.</summary>
    public static readonly TimeSpan DefaultOwnershipTimeout = TimeSpan.FromMinutes(5);

    private const string DismFileName = "dism.exe";
    private const string TakeOwnFileName = "takeown.exe";
    private const string IcaclsFileName = "icacls.exe";

    // Grupo de administradores locales, por SID: no depende del idioma.
    private const string AdministratorsSid = "*S-1-5-32-544";

    private const int MaxOutputChars = 2000;

    private readonly PathGuard _guard;

    /// <summary>
    /// Crea el servicio. Sin argumentos usa la guarda del producto; las
    /// pruebas pueden inyectar una.
    /// </summary>
    public DeepCleanService(PathGuard? guard = null)
    {
        _guard = guard ?? PathGuard.CreateDefault();
    }

    /// <summary>Argumentos exactos de la limpieza de componentes de DISM.</summary>
    public static string BuildDismArguments()
    {
        return "/Online /Cleanup-Image /StartComponentCleanup";
    }

    /// <summary>
    /// Argumentos de <c>takeown</c>: toma propiedad recursiva de la ruta y
    /// responde "y" a la pregunta de confirmacion.
    /// </summary>
    public static string BuildTakeOwnArguments(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return $"/f \"{path.Trim()}\" /r /d y";
    }

    /// <summary>
    /// Argumentos de <c>icacls</c>: concede control total al grupo de
    /// administradores, en todo el arbol, sin parar por errores y en silencio.
    /// </summary>
    public static string BuildIcaclsArguments(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return $"\"{path.Trim()}\" /grant \"{AdministratorsSid}:F\" /t /c /q";
    }

    /// <inheritdoc />
    public DismResult RunDism(TimeSpan timeout)
    {
        var effective = timeout > TimeSpan.Zero ? timeout : DefaultDismTimeout;
        var run = ProcessRunner.Run(DismFileName, BuildDismArguments(), effective);

        return new DismResult
        {
            Started = run.Launched,
            TimedOut = run.TimedOut,
            ExitCode = run.ExitCode,
            Duration = run.Duration,
            Output = tail(run.Output, run.Error),
            Message = run.Launched ? null : run.Error,
        };

        static string tail(string output, string error)
        {
            var combined = (output + "\n" + error).Trim();
            return combined.Length <= MaxOutputChars
                ? combined
                : combined[^MaxOutputChars..];
        }
    }

    /// <summary>Toma propiedad de la ruta con el tiempo de espera por defecto.</summary>
    public TakeOwnershipResult TakeOwnership(string path)
    {
        return TakeOwnership(path, DefaultOwnershipTimeout);
    }

    /// <inheritdoc />
    public TakeOwnershipResult TakeOwnership(string path, TimeSpan timeout)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return new TakeOwnershipResult
            {
                Path = path ?? string.Empty,
                Message = "ruta vacia",
            };
        }

        var target = path.Trim();
        if (!_guard.IsUnderAllowedRoot(target) || _guard.IsBlocked(target))
        {
            return new TakeOwnershipResult
            {
                Path = target,
                Message = "ruta fuera de las raices permitidas o vetada",
            };
        }

        var effective = timeout > TimeSpan.Zero ? timeout : DefaultOwnershipTimeout;

        var takeOwn = ProcessRunner.Run(
            TakeOwnFileName,
            BuildTakeOwnArguments(target),
            effective);

        if (!takeOwn.Launched || takeOwn.TimedOut)
        {
            return new TakeOwnershipResult
            {
                Path = target,
                Started = takeOwn.Launched,
                TimedOut = takeOwn.TimedOut,
                TakeOwnExitCode = takeOwn.ExitCode,
                Message = takeOwn.TimedOut
                    ? "takeown agoto el tiempo de espera"
                    : "no se pudo ejecutar takeown" +
                        (string.IsNullOrWhiteSpace(takeOwn.Error) ? string.Empty : ": " + takeOwn.Error),
            };
        }

        var icacls = ProcessRunner.Run(
            IcaclsFileName,
            BuildIcaclsArguments(target),
            effective);

        return new TakeOwnershipResult
        {
            Path = target,
            Started = true,
            TimedOut = icacls.TimedOut,
            TakeOwnExitCode = takeOwn.ExitCode,
            IcaclsExitCode = icacls.ExitCode,
            Message = icacls.Launched
                ? null
                : "no se pudo ejecutar icacls" +
                    (string.IsNullOrWhiteSpace(icacls.Error) ? string.Empty : ": " + icacls.Error),
        };
    }
}
