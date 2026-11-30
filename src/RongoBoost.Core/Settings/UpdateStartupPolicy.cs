using RongoBoost.Core.Updates;

namespace RongoBoost.Core.Settings;

/// <summary>
/// Reglas del aviso de actualización, sin interfaz ni E/S. Vive en Core para
/// poder probarse con un <see cref="UpdateCheckResult"/> construido a mano:
/// decidir si se comprueba, si se muestra el banner y qué se guarda cuando el
/// usuario responde ("Ahora no" / "Desactivar").
///
/// El banner solo aparece con <see cref="UpdateCheckStatus.UpdateAvailable"/> y
/// una versión conocida que no sea la que el usuario ya omitió. Cualquier fallo
/// de red o de formato deja el arranque intacto: no hay banner ni mensaje.
/// </summary>
public static class UpdateStartupPolicy
{
    /// <summary>Prefijo visible de una versión en la interfaz.</summary>
    public const string VersionPrefix = "v";

    /// <summary>True si el usuario permite comprobar actualizaciones al arrancar.</summary>
    public static bool ShouldCheck(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return settings.CheckUpdatesOnStartup;
    }

    /// <summary>
    /// True si hay una versión nueva publicada y no es la que el usuario pidió
    /// no volver a ver. Un fallo de red nunca produce banner.
    /// </summary>
    public static bool ShouldShowBanner(UpdateCheckResult result, AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(settings);

        if (result.Status != UpdateCheckStatus.UpdateAvailable)
        {
            return false;
        }

        var version = VersionLabel(result);
        return !string.IsNullOrEmpty(version) && !IsSkipped(version, settings);
    }

    /// <summary>
    /// Versión de la release sin prefijo ("1.2.3"), o null si el resultado no
    /// trae una versión utilizable.
    /// </summary>
    public static string? VersionLabel(UpdateCheckResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        var version = NormalizeVersion(result.Latest?.ToString());
        return version ?? NormalizeVersion(result.Release?.Tag);
    }

    /// <summary>
    /// Texto del banner, por ejemplo "Hay una versión nueva: v1.2.3". Devuelve
    /// cadena vacía si el resultado no trae versión.
    /// </summary>
    public static string BannerText(UpdateCheckResult result)
    {
        var version = VersionLabel(result);
        return string.IsNullOrEmpty(version)
            ? string.Empty
            : $"Hay una versión nueva: {VersionPrefix}{version}";
    }

    /// <summary>
    /// True si <paramref name="settings"/> ya omitió esa versión. La comparación
    /// ignora el prefijo "v" y las mayúsculas, para que "1.2.3" y "V1.2.3"
    /// cuenten como la misma.
    /// </summary>
    public static bool IsSkipped(string? version, AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var normalized = NormalizeVersion(version);
        var skipped = NormalizeVersion(settings.SkippedVersion);
        return normalized is not null &&
            skipped is not null &&
            string.Equals(normalized, skipped, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>"Ahora no": guarda la versión omitida conservando el resto.</summary>
    public static AppSettings SkipVersion(AppSettings settings, UpdateCheckResult result)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(result);

        return settings with { SkippedVersion = VersionLabel(result) };
    }

    /// <summary>"Desactivar": deja de comprobar al arrancar.</summary>
    public static AppSettings DisableChecks(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return settings with { CheckUpdatesOnStartup = false };
    }

    /// <summary>Cambia la preferencia de comprobación conservando el resto.</summary>
    public static AppSettings WithCheckOnStartup(AppSettings settings, bool enabled)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return settings with { CheckUpdatesOnStartup = enabled };
    }

    /// <summary>
    /// Normaliza una versión para comparar o mostrar: recorta espacios y quita
    /// un único prefijo "v" o "V". Devuelve null si queda vacía.
    /// </summary>
    public static string? NormalizeVersion(string? version)
    {
        if (string.IsNullOrWhiteSpace(version))
        {
            return null;
        }

        var trimmed = version.Trim();
        if (trimmed.Length > 1 && (trimmed[0] == 'v' || trimmed[0] == 'V'))
        {
            trimmed = trimmed[1..];
        }

        return trimmed.Length == 0 ? null : trimmed;
    }
}
