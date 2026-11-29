namespace RongoBoost.Core.Models;

/// <summary>
/// Una entrada concreta de un grupo de limpieza: una ruta con su forma de
/// actuar, sus exclusiones y su antiguedad minima. Un grupo puede mezclar
/// entradas de distinto <see cref="GroupKind"/> (script: cada elemento de
/// <c>-Items</c>), que es justo lo que el modelo antiguo no representaba.
/// Es solo un dato: no sabe medir, borrar ni decidir.
/// </summary>
public sealed record GroupEntry
{
    /// <summary>Ruta absoluta o patron (segun <see cref="Kind"/>).</summary>
    public required string Path { get; init; }

    /// <summary>Forma de actuar sobre esta entrada.</summary>
    public GroupKind Kind { get; init; } = GroupKind.FolderContents;

    /// <summary>
    /// Nombres de hijos que se conservan dentro de la ruta
    /// (p. ej. CBS.log, opencode).
    /// </summary>
    public IReadOnlyList<string> Excludes { get; init; } = Array.Empty<string>();

    /// <summary>
    /// Antiguedad minima en dias para tocar un elemento (0 = sin filtro).
    /// </summary>
    public int MinAgeDays { get; init; }

    /// <summary>
    /// Si el barrido desciende por subcarpetas. Por defecto, no.
    /// - <see cref="GroupKind.File"/>: el <see cref="Filter"/> se busca
    ///   recursivamente bajo <see cref="Path"/> (script: <c>I-Arch -Recurse</c>).
    /// - <see cref="GroupKind.Pattern"/>: el glob de <see cref="Path"/> puede
    ///   atravesar separadores; por defecto <c>*</c> casa con un solo segmento
    ///   (equivale a <c>I-DirPat</c> sin recursion).
    /// - <see cref="GroupKind.SearchDirectory"/>: busca el nombre en todo el
    ///   subarbol; se marca para dejarlo explicito.
    /// - Resto de modos: sin efecto.
    /// </summary>
    public bool Recursive { get; init; }

    /// <summary>
    /// Patron de nombre, segun <see cref="Kind"/>:
    /// - <see cref="GroupKind.File"/>: glob de archivo dentro de <see cref="Path"/>
    ///   (p. ej. <c>*.exe</c>).
    /// - <see cref="GroupKind.SearchDirectory"/>: nombre exacto de la carpeta a
    ///   buscar debajo de <see cref="Path"/> (p. ej. <c>post-processing</c>).
    /// - Resto de modos: null (el patron, si lo hay, va en <see cref="Path"/>).
    /// </summary>
    public string? Filter { get; init; }

    /// <summary>
    /// Nota de comportamiento adicional para el analisis (no sustituye a
    /// <see cref="Recursive"/> ni a <see cref="Filter"/>).
    /// </summary>
    public string? Note { get; init; }
}
