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
    /// <summary>Modo oscuro del tema; es el valor de fábrica.</summary>
    public const string DarkTheme = "Dark";

    /// <summary>Modo claro del tema.</summary>
    public const string LightTheme = "Light";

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

    /// <summary>
    /// Tema de la interfaz: <see cref="DarkTheme"/> o <see cref="LightTheme"/>.
    /// Cualquier otro valor se normaliza a oscuro al leer el archivo, de modo
    /// que un ajuste manipulado no rompe el arranque.
    /// </summary>
    public string ThemeMode { get; init; } = DarkTheme;

    /// <summary>
    /// Devuelve siempre un tema conocido. Solo "Light" (sin distinguir
    /// mayúsculas) activa el tema claro; el resto, incluido null, es oscuro.
    /// </summary>
    public static string NormalizeThemeMode(string? mode)
    {
        return string.Equals(mode?.Trim(), LightTheme, StringComparison.OrdinalIgnoreCase)
            ? LightTheme
            : DarkTheme;
    }
}
