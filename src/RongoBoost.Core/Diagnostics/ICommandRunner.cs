namespace RongoBoost.Core.Diagnostics;

/// <summary>
/// Ejecuta un programa de consola y devuelve su salida. Es una costura: las
/// pruebas inyectan un doble para no lanzar <c>pnputil</c> ni <c>dotnet</c>.
/// </summary>
public interface ICommandRunner
{
    /// <summary>
    /// Arranca <paramref name="fileName"/> con <paramref name="arguments"/> sin
    /// shell y espera como maximo <paramref name="timeout"/>. No lanza: los
    /// fallos se devuelven en el resultado.
    /// </summary>
    CommandResult Run(string fileName, string arguments, TimeSpan timeout);
}

/// <summary>Resultado crudo de un comando: arranque, codigo y salidas.</summary>
public sealed record CommandResult
{
    /// <summary>El proceso llego a arrancar.</summary>
    public bool Started { get; init; }

    /// <summary>Se agoto el tiempo de espera (la salida puede ser parcial).</summary>
    public bool TimedOut { get; init; }

    /// <summary>Codigo de salida, o -1 si no se pudo ejecutar.</summary>
    public int ExitCode { get; init; } = -1;

    /// <summary>Salida estandar.</summary>
    public string Output { get; init; } = string.Empty;

    /// <summary>Salida de error.</summary>
    public string Error { get; init; } = string.Empty;
}
