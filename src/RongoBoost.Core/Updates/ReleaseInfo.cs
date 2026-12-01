namespace RongoBoost.Core.Updates;

/// <summary>
/// Datos de una release de GitHub que la interfaz puede mostrar. Las cadenas
/// nunca son null: si la respuesta no trae el campo, quedan vacias. Los campos
/// son solo informativos salvo <see cref="Tag"/>, que es el que se interpreta
/// como version para decidir si hay actualizacion.
/// </summary>
public sealed record ReleaseInfo
{
    /// <summary>Etiqueta de la release, por ejemplo "v1.2.3".</summary>
    public string Tag { get; init; } = string.Empty;

    /// <summary>Titulo visible de la release.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Notas de la release en Markdown (campo "body" de GitHub).</summary>
    public string Notes { get; init; } = string.Empty;

    /// <summary>Enlace a la pagina de la release.</summary>
    public string ReleaseUrl { get; init; } = string.Empty;

    /// <summary>Fecha de publicacion, si GitHub la informa.</summary>
    public DateTimeOffset? PublishedAt { get; init; }

    /// <summary>
    /// Marca de prerelease de GitHub. Se conserva para la interfaz; la
    /// decision de actualizar depende solo de <see cref="Tag"/>.
    /// </summary>
    public bool IsPrerelease { get; init; }

    /// <summary>
    /// Archivos adjuntos de la release. El actualizador elige el ZIP de su
    /// variante y la lista de sumas; nunca descarga de otro sitio.
    /// </summary>
    public IReadOnlyList<ReleaseAsset> Assets { get; init; } = Array.Empty<ReleaseAsset>();
}
