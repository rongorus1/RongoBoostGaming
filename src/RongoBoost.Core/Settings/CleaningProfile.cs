namespace RongoBoost.Core.Settings;

/// <summary>
/// Perfil de limpieza: un conjunto nombrado de Ids de grupo del catalogo.
/// Es solo un dato: no mide, no marca casillas por si mismo y nunca ejecuta
/// nada. Los perfiles integrados viven en <see cref="CleaningProfilePresets"/>;
/// los personalizados se guardan con <see cref="CleaningProfileStore"/>.
/// </summary>
public sealed record CleaningProfile
{
    /// <summary>Id estable del perfil integrado Esencial.</summary>
    public const string EsencialId = "esencial";

    /// <summary>Id estable del perfil integrado Gaming.</summary>
    public const string GamingId = "gaming";

    /// <summary>Id estable del perfil integrado Streaming.</summary>
    public const string StreamingId = "streaming";

    /// <summary>Id estable del perfil integrado Personalizado.</summary>
    public const string PersonalizadoId = "personalizado";

    /// <summary>Identificador estable del perfil (sin espacios).</summary>
    public required string Id { get; init; }

    /// <summary>Nombre visible para el usuario.</summary>
    public required string Name { get; init; }

    /// <summary>Descripcion breve de que grupos incluye.</summary>
    public string Description { get; init; } = string.Empty;

    /// <summary>
    /// Ids de grupo del catalogo que marca el perfil. Pueden venir de un
    /// archivo manipulado: <see cref="CleaningProfileResolver"/> omite los
    /// desconocidos o no seleccionables con aviso.
    /// </summary>
    public IReadOnlyList<string> GroupIds { get; init; } = Array.Empty<string>();

    /// <summary>True para los cuatro perfiles integrados; nunca se persisten.</summary>
    public bool IsBuiltIn { get; init; }

    /// <summary>
    /// True solo en el perfil integrado "Personalizado": no fija grupos, deja
    /// la seleccion actual como esta para que el usuario la guarde o elija
    /// uno de sus perfiles personalizados.
    /// </summary>
    public bool KeepsSelection { get; init; }
}
