namespace RongoBoost.Core.Updates;

/// <summary>
/// Fuente de la ultima release publicada. La interfaz permite inyectar una
/// implementacion falsa en las pruebas y mantener <see cref="UpdateChecker"/>
/// libre de HTTP.
/// </summary>
public interface IReleaseFeed
{
    /// <summary>
    /// Pide la ultima release. No debe lanzar por fallos de red ni por codigos
    /// HTTP no exitosos: los describe en <see cref="ReleaseFetch"/>.
    /// </summary>
    /// <param name="ct">Cancelacion del llamador.</param>
    Task<ReleaseFetch> GetLatestAsync(CancellationToken ct);
}
