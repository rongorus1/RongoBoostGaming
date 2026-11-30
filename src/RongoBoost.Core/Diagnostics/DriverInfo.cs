namespace RongoBoost.Core.Diagnostics;

/// <summary>
/// Una fila del inventario: un dispositivo instalado leido de las claves de
/// clase del registro (<c>Control\Class\{GUID}\NNNN</c>) o un dispositivo con
/// problema que publica <c>pnputil /enum-devices /problem</c>.
///
/// No representa paquetes del DriverStore: los paquetes fantasma no tienen
/// entrada de clase y no aparecen en el Administrador de dispositivos.
///
/// Es solo informacion: el producto no instala, no descarga y no modifica el
/// registro. Los nombres de los campos son el contrato que consume la UI.
/// </summary>
public sealed record DriverInfo
{
    /// <summary>Clase del dispositivo ("Display", "Net", "MEDIA"...).</summary>
    public string Class { get; init; } = string.Empty;

    /// <summary>Nombre legible del dispositivo (<c>DriverDesc</c>).</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>
    /// Proveedor declarado (<c>ProviderName</c>); cadena vacia si el
    /// dispositivo no lo publica. No se inventa un fabricante.
    /// </summary>
    public string Provider { get; init; } = string.Empty;

    /// <summary>Version declarada, tal como la publica Windows (sin normalizar).</summary>
    public string Version { get; init; } = string.Empty;

    /// <summary>Fecha del driver, si se pudo interpretar; en caso contrario null.</summary>
    public DateTimeOffset? Date { get; init; }

    /// <summary>Identificador de hardware que empareja el dispositivo, si existe.</summary>
    public string? MatchingDeviceId { get; init; }

    /// <summary>INF que instalo el dispositivo (<c>oemN.inf</c>), si existe.</summary>
    public string? InfPath { get; init; }

    /// <summary>Nombre publicado del paquete (<c>oemN.inf</c>), si lo expone pnputil.</summary>
    public string? PublishedName { get; init; }

    /// <summary>Importancia para el rendimiento, decidida por clase.</summary>
    public DriverImportance Importance { get; init; } = DriverImportance.Low;

    /// <summary>Origen de la actualizacion recomendada.</summary>
    public DriverUpdateKind UpdateKind { get; init; } = DriverUpdateKind.WindowsUpdate;

    /// <summary>URL de la actualizacion; nunca vacia (Windows Update por defecto).</summary>
    public string UpdateUrl { get; init; } = DriverUpdateSources.WindowsUpdateUrl;

    /// <summary>Etiqueta de la accion de actualizacion.</summary>
    public string UpdateLabel { get; init; } = DriverUpdateSources.WindowsUpdateLabel;

    /// <summary>
    /// True en la ultima fila mostrada de una clase recortada: hay
    /// <see cref="HiddenCount"/> dispositivos mas de esa clase.
    /// </summary>
    public bool IsTruncated { get; init; }

    /// <summary>Filas de la misma clase que no se devolvieron por el tope.</summary>
    public int HiddenCount { get; init; }

    /// <summary>La fila describe un dispositivo con problema, no un dispositivo sano.</summary>
    public bool IsProblem { get; init; }

    /// <summary>Codigo de problema de Windows (CM_PROB_*), si <c>pnputil</c> lo expone.</summary>
    public int? ProblemCode { get; init; }
}
