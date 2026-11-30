namespace RongoBoost.Core.Diagnostics;

/// <summary>
/// Importancia de un dispositivo instalado para el rendimiento en juegos.
/// Se decide por clase de dispositivo, nunca por el nombre del producto.
/// El orden del enum es el orden de presentacion: de mas a menos importante.
/// </summary>
public enum DriverImportance
{
    /// <summary>GPU, controladora de almacenamiento o adaptador SCSI.</summary>
    Critical,

    /// <summary>Red, audio, Bluetooth, lectores de tarjeta y USB.</summary>
    High,

    /// <summary>HID, raton, teclado, camara, monitor y bateria.</summary>
    Medium,

    /// <summary>Impresora, puertos, modem, IrDA e imagen.</summary>
    Low,
}

/// <summary>Origen de la actualizacion de un driver.</summary>
public enum DriverUpdateKind
{
    /// <summary>Pagina oficial del fabricante.</summary>
    Vendor,

    /// <summary>Windows Update, sin pagina unica por producto.</summary>
    WindowsUpdate,
}

/// <summary>
/// Actualizacion recomendada para una fila del inventario. La URL nunca esta
/// vacia: cuando no hay pagina de fabricante fiable se usa Windows Update.
/// </summary>
public sealed record DriverUpdateSource(DriverUpdateKind Kind, string Url, string Label);

/// <summary>
/// Constantes de Windows Update. <c>ms-settings:windowsupdate</c> abre la
/// pagina de actualizaciones del sistema; no descarga nada por si misma.
/// </summary>
public static class DriverUpdateSources
{
    /// <summary>Protocolo de configuracion que abre Windows Update.</summary>
    public const string WindowsUpdateUrl = "ms-settings:windowsupdate";

    /// <summary>Etiqueta mostrada para la accion de Windows Update.</summary>
    public const string WindowsUpdateLabel = "Buscar en Windows Update";
}
