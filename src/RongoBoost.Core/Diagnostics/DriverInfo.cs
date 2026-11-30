namespace RongoBoost.Core.Diagnostics;

/// <summary>
/// Una fila del inventario de drivers: un paquete del almacen de drivers leido
/// de <c>pnputil /enum-drivers</c> (o de las claves de clase del registro como
/// reserva), el adaptador grafico, o un dispositivo con problema.
///
/// Es solo informacion: el producto no instala, no descarga y no modifica el
/// registro. Los nombres de los campos son el contrato que consume la UI.
/// </summary>
public sealed record DriverInfo
{
    /// <summary>Clase del driver o del dispositivo ("Display", "Net", "MEDIA"...).</summary>
    public string Class { get; init; } = string.Empty;

    /// <summary>
    /// Nombre legible: el adaptador grafico cuando la fila es la GPU, o el
    /// nombre original del INF / la descripcion del dispositivo.
    /// </summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Proveedor declarado por el paquete o por el dispositivo.</summary>
    public string Provider { get; init; } = string.Empty;

    /// <summary>Version declarada, tal como la publica Windows (sin normalizar).</summary>
    public string Version { get; init; } = string.Empty;

    /// <summary>Fecha del driver, si se pudo interpretar; en caso contrario null.</summary>
    public DateTimeOffset? Date { get; init; }

    /// <summary>Nombre publicado del paquete (<c>oemN.inf</c>) o el INF del dispositivo.</summary>
    public string? PublishedName { get; init; }

    /// <summary>La fila describe un dispositivo con problema, no un paquete de driver.</summary>
    public bool IsProblem { get; init; }

    /// <summary>Codigo de problema de Windows (CM_PROB_*), si <c>pnputil</c> lo expone.</summary>
    public int? ProblemCode { get; init; }
}
