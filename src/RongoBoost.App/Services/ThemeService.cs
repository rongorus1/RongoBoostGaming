using System.Windows;
using RongoBoost.Core.Settings;

namespace RongoBoost.App.Services;

/// <summary>
/// Cambia el tema visual en caliente sustituyendo el diccionario fusionado de
/// <c>App.xaml</c>. No hay que reiniciar ni recrear la ventana: todos los
/// pinceles se consumen con <c>DynamicResource</c>, así que al reemplazar el
/// diccionario WPF vuelve a resolver cada referencia y repinta.
///
/// Hay exactamente un diccionario de tema entre los fusionados de la
/// aplicación; su <c>Source</c> termina en <c>Theme.Dark.xaml</c> o
/// <c>Theme.Light.xaml</c>. Los estilos (<c>Styles.xaml</c>) no se tocan.
/// </summary>
public sealed class ThemeService
{
    /// <summary>Modo oscuro; es el valor persistido por defecto.</summary>
    public const string Dark = "Dark";

    /// <summary>Modo claro.</summary>
    public const string Light = "Light";

    private const string DarkFile = "Theme.Dark.xaml";
    private const string LightFile = "Theme.Light.xaml";

    private ThemeService(string current)
    {
        Current = current;
    }

    /// <summary>Tema aplicado ahora mismo: <see cref="Dark"/> o <see cref="Light"/>.</summary>
    public string Current { get; private set; }

    /// <summary>
    /// Crea el servicio con el tema persistido en los ajustes. Un ajuste
    /// ausente, ilegible o desconocido cae en <see cref="Dark"/>, igual que
    /// <see cref="SettingsStore"/>; aquí se repite la normalización para que
    /// la decisión no dependa de quién llamó.
    /// </summary>
    /// <param name="settingsStore">Almacén de ajustes; null usa el tema oscuro.</param>
    public static ThemeService FromSettings(ISettingsStore? settingsStore)
    {
        var mode = Dark;
        if (settingsStore is not null)
        {
            try
            {
                mode = settingsStore.Load().ThemeMode;
            }
            catch (Exception)
            {
                // Un almacén que lanza no debe impedir arrancar con el tema oscuro.
                mode = Dark;
            }
        }

        return new ThemeService(Normalize(mode));
    }

    /// <summary>
    /// Aplica el tema indicado sustituyendo el diccionario fusionado. Devuelve
    /// false si la aplicación no tiene recursos o si no encuentra el
    /// diccionario del tema; en ese caso no cambia <see cref="Current"/>.
    /// </summary>
    /// <param name="mode">"Dark" o "Light"; cualquier otro valor se trata como oscuro.</param>
    public bool Apply(string mode)
    {
        var target = Normalize(mode);
        var dictionaries = Application.Current?.Resources?.MergedDictionaries;
        if (dictionaries is null)
        {
            return false;
        }

        for (var index = 0; index < dictionaries.Count; index++)
        {
            var source = dictionaries[index].Source?.OriginalString;
            if (string.IsNullOrEmpty(source))
            {
                continue;
            }

            var found = source.EndsWith(DarkFile, StringComparison.OrdinalIgnoreCase)
                ? DarkFile
                : source.EndsWith(LightFile, StringComparison.OrdinalIgnoreCase)
                    ? LightFile
                    : null;

            if (found is null)
            {
                continue;
            }

            Current = target;
            var desired = string.Equals(target, Light, StringComparison.Ordinal)
                ? LightFile
                : DarkFile;

            if (string.Equals(found, desired, StringComparison.OrdinalIgnoreCase))
            {
                // Ya está el tema pedido: no se recarga para no parpadear.
                TitleBarTheme.Apply(string.Equals(target, Dark, StringComparison.Ordinal));
                return true;
            }

            // Se conserva el prefijo del Source (relativo o pack://) y solo se
            // cambia el nombre del archivo, así funciona igual en desarrollo y
            // en el ejecutable publicado.
            var prefix = source[..^found.Length];
            dictionaries[index] = new ResourceDictionary
            {
                Source = new Uri(prefix + desired, UriKind.RelativeOrAbsolute),
            };
            TitleBarTheme.Apply(string.Equals(target, Dark, StringComparison.Ordinal));
            return true;
        }

        return false;
    }

    private static string Normalize(string? mode)
    {
        return string.Equals(mode?.Trim(), Light, StringComparison.OrdinalIgnoreCase)
            ? Light
            : Dark;
    }
}
