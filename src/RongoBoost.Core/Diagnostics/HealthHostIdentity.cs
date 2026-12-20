namespace RongoBoost.Core.Diagnostics;

/// <summary>
/// Reconoce si un ejecutable puede actuar como anfitrion del modo Salud.
///
/// En desarrollo el proceso es <c>RongoBoost.App.exe</c>; el publish lo
/// distribuye renombrado como <c>RongoBoost.exe</c>. Cualquier otro proceso
/// (SelfTest, dotnet u otro anfitrion) se rechaza para no pedir UAC con un
/// binario que no ejecutaria el ayudante de salud.
/// </summary>
public static class HealthHostIdentity
{
    /// <summary>Nombre del ejecutable en desarrollo y en el build normal.</summary>
    public const string DevelopmentExecutableName = "RongoBoost.App";

    /// <summary>Nombre del artefacto publicado en <c>dist</c>.</summary>
    public const string PublishedExecutableName = "RongoBoost";

    /// <summary>
    /// True si la ruta o el nombre de archivo corresponde a <c>RongoBoost.exe</c>
    /// o a <c>RongoBoost.App.exe</c>, sin distinguir mayusculas.
    /// </summary>
    public static bool IsAcceptedExecutable(string? executablePath)
    {
        if (string.IsNullOrWhiteSpace(executablePath))
        {
            return false;
        }

        string fileName;
        try
        {
            fileName = Path.GetFileName(executablePath.Trim());
        }
        catch (Exception ex) when (ex is ArgumentException or PathTooLongException or NotSupportedException)
        {
            return false;
        }

        if (!Path.GetExtension(fileName).Equals(".exe", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var name = Path.GetFileNameWithoutExtension(fileName);
        return string.Equals(name, DevelopmentExecutableName, StringComparison.OrdinalIgnoreCase) ||
               string.Equals(name, PublishedExecutableName, StringComparison.OrdinalIgnoreCase);
    }
}
