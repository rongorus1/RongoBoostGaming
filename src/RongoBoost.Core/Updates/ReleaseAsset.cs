namespace RongoBoost.Core.Updates;

/// <summary>
/// Un archivo adjunto de la release (ZIP o lista de sumas). La URL apunta al
/// alojamiento de GitHub; el producto no usa ningun otro servidor.
/// </summary>
public sealed record ReleaseAsset
{
    /// <summary>Nombre del archivo, por ejemplo el ZIP de una variante.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>URL de descarga directa publicada por GitHub.</summary>
    public string Url { get; init; } = string.Empty;

    /// <summary>Tamano declarado en bytes; 0 si no se informo.</summary>
    public long Size { get; init; }

    /// <summary>
    /// Digest calculado por GitHub al subir el archivo, con formato
    /// <c>sha256:&lt;64 hex&gt;</c>. Es inmutable y sirve para verificar la
    /// descarga; no es una firma ni autentica al autor. Vacio en assets
    /// antiguos (anteriores a junio de 2025).
    /// </summary>
    public string Digest { get; init; } = string.Empty;
}
