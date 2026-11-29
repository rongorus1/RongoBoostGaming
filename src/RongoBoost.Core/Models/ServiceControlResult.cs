namespace RongoBoost.Core.Models;

/// <summary>
/// Desenlace de una operacion sobre un servicio de Windows. <see cref="Ok"/>
/// significa que la accion se aplico (un servicio ya detenido al parar cuenta
/// como <see cref="NotRunning"/>, no como error).
/// </summary>
public enum ServiceOperationStatus
{
    /// <summary>La accion termino correctamente.</summary>
    Ok,

    /// <summary>La accion fallo (acceso denegado, servicio inexistente, tiempo agotado).</summary>
    Failed,

    /// <summary>El servicio ya estaba detenido: no habia nada que parar.</summary>
    NotRunning,
}

/// <summary>
/// Resultado de una accion sobre un servicio concreto. Es solo un dato: no
/// sabe parar ni arrancar servicios.
/// </summary>
public sealed record ServiceControlResult
{
    /// <summary>Nombre corto del servicio (p. ej. <c>wuauserv</c>).</summary>
    public required string ServiceName { get; init; }

    /// <summary>Desenlace de la accion. Por defecto, fallo: nunca se finge exito.</summary>
    public ServiceOperationStatus Status { get; init; } = ServiceOperationStatus.Failed;

    /// <summary>Codigo de salida de <c>sc.exe</c>; -1 si no se pudo ejecutar.</summary>
    public int ExitCode { get; init; } = -1;

    /// <summary>Detalle para el informe, si hace falta.</summary>
    public string? Message { get; init; }

    /// <summary>True solo si la accion se aplico correctamente.</summary>
    public bool Succeeded => Status == ServiceOperationStatus.Ok;
}
