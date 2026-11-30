namespace RongoBoost.Core.Settings;

/// <summary>
/// Almacén de <see cref="AppSettings"/>. La interfaz trabaja contra esta
/// abstracción para que las pruebas puedan usar una implementación en memoria
/// y para que ninguna vista dependa del archivo real.
///
/// Contrato:
/// - <see cref="Load"/> nunca lanza: archivo ausente, ilegible o con contenido
///   inesperado producen <see cref="AppSettings.Default"/>.
/// - <see cref="Save"/> es de mejor esfuerzo: devuelve false si el disco no
///   permitió escribir y no propaga la excepción.
/// </summary>
public interface ISettingsStore
{
    /// <summary>Lee los ajustes guardados; si no hay, devuelve los de fábrica.</summary>
    AppSettings Load();

    /// <summary>Guarda los ajustes. Devuelve false si no se pudo escribir.</summary>
    bool Save(AppSettings settings);
}
