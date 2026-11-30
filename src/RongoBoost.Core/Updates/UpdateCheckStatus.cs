namespace RongoBoost.Core.Updates;

/// <summary>
/// Resultado posible de una comprobacion de actualizaciones. Nunca se lanza una
/// excepcion por un fallo de red o de formato: el fallo se describe con uno de
/// estos estados y un detalle legible.
/// </summary>
public enum UpdateCheckStatus
{
    /// <summary>La version instalada es igual o mas reciente que la publicada.</summary>
    UpToDate,

    /// <summary>Hay una release publicada con una version posterior.</summary>
    UpdateAvailable,

    /// <summary>El repositorio no tiene releases publicadas (HTTP 404).</summary>
    NoReleases,

    /// <summary>GitHub limito las peticiones (HTTP 403 o 429).</summary>
    RateLimited,

    /// <summary>No se pudo hablar con el servicio (sin red, timeout, HTTP 5xx...).</summary>
    NetworkError,

    /// <summary>El servicio respondio, pero el cuerpo no es una release utilizable.</summary>
    InvalidResponse,
}
