namespace RongoBoost.Core.Settings;

/// <summary>
/// Ajustes de usuario que se conservan entre ejecuciones. Son deliberadamente
/// pocos: solo lo que la persona decide y el producto debe recordar. El resto
/// del estado (selección de grupos, tamaño de ventana) es de cada sesión.
///
/// Es un registro inmutable: cada cambio produce una copia con <c>with</c>, de
/// modo que un guardado a medias no deja un objeto incoherente en memoria.
/// </summary>
public sealed record AppSettings
{
    /// <summary>Valores de fábrica: comprobar actualizaciones sí, nada omitido.</summary>
    public static AppSettings Default { get; } = new();

    /// <summary>
    /// Comprobar actualizaciones al abrir la interfaz. Activado por defecto: es
    /// la única conexión de red del producto y el usuario puede desactivarla.
    /// </summary>
    public bool CheckUpdatesOnStartup { get; init; } = true;

    /// <summary>
    /// Versión que el usuario pidió no volver a ver en el aviso de arranque
    /// ("Ahora no"). Se guarda sin el prefijo "v" ("1.2.3").
    /// </summary>
    public string? SkippedVersion { get; init; }
}
