namespace RongoBoost.Core.Updates;

/// <summary>
/// Respuesta cruda de un servicio de releases. El cuerpo no se interpreta aqui:
/// esa tarea es de <see cref="UpdateChecker"/>, que conoce el formato JSON de
/// GitHub. Un error de transporte se representa con
/// <see cref="StatusCode"/> 0 y <see cref="Error"/> relleno, nunca con una
/// excepcion.
/// </summary>
public sealed record ReleaseFetch
{
    /// <summary>Codigo HTTP de la respuesta; 0 si no hubo respuesta.</summary>
    public int StatusCode { get; init; }

    /// <summary>Cuerpo de la respuesta cuando el codigo es 200.</summary>
    public string? Body { get; init; }

    /// <summary>Descripcion del fallo de transporte, si lo hubo.</summary>
    public string? Error { get; init; }

    /// <summary>True si el servidor respondio 304 (no modificado).</summary>
    public bool NotModified { get; init; }
}
