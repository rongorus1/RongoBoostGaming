namespace RongoBoost.Core.Health;

/// <summary>
/// Ejecuta un comando de salud por id. Implementado por
/// <see cref="ProcessHealthCommandRunner"/> (proceso real) y por dobles de
/// prueba que no arrancan nada.
/// </summary>
public interface IHealthCommandRunner
{
    /// <summary>
    /// Ejecuta el comando de la lista blanca. Informa cada linea por
    /// <paramref name="progress"/> en cuanto se recibe. Respeta
    /// <paramref name="ct"/>: al cancelar, termina el arbol de procesos y
    /// propaga <see cref="OperationCanceledException"/>.
    /// </summary>
    /// <param name="id">Id del catalogo; uno desconocido es un error de uso.</param>
    /// <param name="progress">Receptor opcional de lineas en vivo.</param>
    /// <param name="ct">Cancelacion pedida por el llamador.</param>
    Task<HealthExecution> RunAsync(string id, IProgress<string>? progress, CancellationToken ct);
}
