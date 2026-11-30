using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using RongoBoost.Core.Settings;

namespace RongoBoost.Core.Platform;

/// <summary>Desenlace de una petición de fondo de escritorio.</summary>
public enum WallpaperStatus
{
    /// <summary>El fondo indicado se aplicó.</summary>
    Applied,

    /// <summary>Se volvió a aplicar un fondo anterior.</summary>
    Restored,

    /// <summary>La ruta está vacía o no se puede interpretar.</summary>
    InvalidPath,

    /// <summary>El formato no es .png ni .jpg.</summary>
    UnsupportedFormat,

    /// <summary>La ruta queda fuera de las carpetas de fondos del producto.</summary>
    OutsideAllowedFolder,

    /// <summary>El archivo no existe.</summary>
    NotFound,

    /// <summary>El sistema no permite cambiar el fondo en este momento.</summary>
    Failed,
}

/// <summary>
/// Resultado de <see cref="WallpaperService.Apply"/> o
/// <see cref="WallpaperService.Restore"/>. Es un valor: no se lanza nunca, el
/// fallo se describe con <see cref="Status"/> y <see cref="Message"/>.
/// </summary>
public sealed record WallpaperResult(WallpaperStatus Status, string? Path = null, string? Message = null)
{
    /// <summary>True si el fondo quedó aplicado.</summary>
    public bool Succeeded => Status is WallpaperStatus.Applied or WallpaperStatus.Restored;
}

/// <summary>
/// Llamadas nativas de escritorio. Existe como interfaz para que las pruebas
/// puedan comprobar la validación sin tocar el fondo real del equipo.
/// </summary>
public interface IWallpaperNative
{
    /// <summary>Aplica el archivo como fondo. Devuelve false si el sistema lo rechaza.</summary>
    bool SetWallpaper(string path);

    /// <summary>Ruta del fondo actual, o null si el sistema no la da.</summary>
    string? GetWallpaper();
}

/// <summary>
/// Cambia y lee el fondo del escritorio con <c>user32!SystemParametersInfo</c>.
/// No escribe el registro a mano y no toca ningún otro ajuste del sistema.
///
/// Contrato:
/// - Ningún método lanza: un fallo nativo o una ruta inválida se devuelven
///   como <see cref="WallpaperResult"/>.
/// - <see cref="Apply"/> solo acepta .png/.jpg dentro de las carpetas de fondos
///   del producto (assets del ejecutable y <c>%LOCALAPPDATA%\RongoBoostApp\wallpapers</c>).
///   Así una ruta manipulada no puede apuntar a cualquier archivo del disco.
/// - <see cref="Restore"/> solo exige que el archivo exista: el fondo anterior
///   del usuario puede vivir en <c>C:\Windows\Web</c> u otra carpeta del sistema
///   y debe poder recuperarse tal cual quedó.
/// </summary>
public sealed class WallpaperService
{
    private const int MaxProductSearchDepth = 8;

    private readonly IWallpaperNative _native;

    /// <summary>
    /// Crea el servicio. Sin argumentos usa las carpetas del producto y la API
    /// real de Windows; las pruebas inyectan carpetas temporales y un doble.
    /// </summary>
    public WallpaperService(
        string? productDirectory = null,
        string? userDirectory = null,
        IWallpaperNative? native = null)
    {
        var product = NormalizeDirectory(productDirectory) ?? ProductDirectory;
        var user = NormalizeDirectory(userDirectory) ?? UserDirectory;

        AllowedDirectories = new[] { product, user };
        _native = native ?? new User32WallpaperNative();
    }

    /// <summary>
    /// Carpeta <c>assets\wallpapers</c> del producto. Se busca junto al
    /// ejecutable y, si no está (ejecución desde <c>bin</c> en desarrollo), en
    /// los directorios padre hasta <see cref="MaxProductSearchDepth"/> niveles.
    /// </summary>
    public static string ProductDirectory
    {
        get
        {
            try
            {
                var current = new DirectoryInfo(AppContext.BaseDirectory);
                for (var depth = 0; current is not null && depth < MaxProductSearchDepth; depth++)
                {
                    var candidate = Path.Combine(current.FullName, "assets", "wallpapers");
                    if (Directory.Exists(candidate))
                    {
                        return Path.GetFullPath(candidate);
                    }

                    current = current.Parent;
                }

                return Path.Combine(AppContext.BaseDirectory, "assets", "wallpapers");
            }
            catch (Exception)
            {
                return Path.Combine(AppContext.BaseDirectory, "assets", "wallpapers");
            }
        }
    }

    /// <summary>
    /// Carpeta de fondos propios del usuario:
    /// <c>%LOCALAPPDATA%\RongoBoostApp\wallpapers</c>.
    /// </summary>
    public static string UserDirectory => Path.Combine(
        SettingsStore.DefaultDirectory,
        "wallpapers");

    /// <summary>Carpetas desde las que <see cref="Apply"/> acepta archivos.</summary>
    public IReadOnlyList<string> AllowedDirectories { get; }

    /// <summary>
    /// Comprueba una ruta sin aplicar nada: sirve a la interfaz para saber si
    /// un fondo se puede ofrecer y a las pruebas para fijar el contrato.
    /// </summary>
    public WallpaperResult Validate(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return new WallpaperResult(
                WallpaperStatus.InvalidPath,
                Message: "No se indicó ningún archivo.");
        }

        var canonical = TryCanonicalize(path);
        if (canonical is null)
        {
            return new WallpaperResult(
                WallpaperStatus.InvalidPath,
                Message: "La ruta del fondo no es válida.");
        }

        // La contención se comprueba antes de mirar el disco: una ruta de fuera
        // nunca llega a consultarse.
        if (!IsUnderAllowedFolder(canonical))
        {
            return new WallpaperResult(
                WallpaperStatus.OutsideAllowedFolder,
                canonical,
                "El fondo debe estar en la carpeta de fondos del producto.");
        }

        var extension = Path.GetExtension(canonical);
        if (!IsSupportedExtension(extension))
        {
            return new WallpaperResult(
                WallpaperStatus.UnsupportedFormat,
                canonical,
                "Solo se admiten fondos .png o .jpg.");
        }

        try
        {
            if (!File.Exists(canonical))
            {
                return new WallpaperResult(
                    WallpaperStatus.NotFound,
                    canonical,
                    "El archivo del fondo ya no existe.");
            }

            // Un enlace dentro de la carpeta permitida podria apuntar fuera:
            // se exige un archivo real, no un punto de reanalisis.
            if ((File.GetAttributes(canonical) & FileAttributes.ReparsePoint) != 0)
            {
                return new WallpaperResult(
                    WallpaperStatus.InvalidPath,
                    canonical,
                    "El fondo debe ser un archivo real, no un enlace.");
            }
        }
        catch (Exception)
        {
            return new WallpaperResult(
                WallpaperStatus.NotFound,
                canonical,
                "No se pudo comprobar el archivo del fondo.");
        }

        return new WallpaperResult(WallpaperStatus.Applied, canonical);
    }

    /// <summary>
    /// Aplica un fondo validado. Devuelve <see cref="WallpaperStatus.Applied"/>
    /// solo si Windows aceptó el cambio.
    /// </summary>
    public WallpaperResult Apply(string? path)
    {
        var validation = Validate(path);
        if (validation.Status != WallpaperStatus.Applied || validation.Path is null)
        {
            return validation;
        }

        return SetAndDescribe(validation.Path, WallpaperStatus.Applied, "Fondo aplicado.");
    }

    /// <summary>
    /// Lee el fondo actual para poder restaurarlo después. Devuelve null si el
    /// sistema no lo expone; no lanza.
    /// </summary>
    public string? Capture()
    {
        if (!TryEnterPlatform(out _))
        {
            return null;
        }

        try
        {
            var current = _native.GetWallpaper();
            return string.IsNullOrWhiteSpace(current) ? null : current.Trim();
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// Vuelve a aplicar un fondo anterior. No exige que esté en las carpetas del
    /// producto (el original del usuario suele estar en Windows\Web), solo que
    /// el archivo exista.
    /// </summary>
    public WallpaperResult Restore(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return new WallpaperResult(
                WallpaperStatus.InvalidPath,
                Message: "No hay un fondo anterior guardado.");
        }

        var canonical = TryCanonicalize(path);
        if (canonical is null)
        {
            return new WallpaperResult(
                WallpaperStatus.InvalidPath,
                Message: "La ruta del fondo anterior no es válida.");
        }

        try
        {
            if (!File.Exists(canonical))
            {
                return new WallpaperResult(
                    WallpaperStatus.NotFound,
                    canonical,
                    "El fondo anterior ya no está en el disco.");
            }
        }
        catch (Exception)
        {
            return new WallpaperResult(
                WallpaperStatus.NotFound,
                canonical,
                "No se pudo comprobar el fondo anterior.");
        }

        return SetAndDescribe(canonical, WallpaperStatus.Restored, "Fondo anterior restaurado.");
    }

    private WallpaperResult SetAndDescribe(string path, WallpaperStatus success, string successMessage)
    {
        if (!TryEnterPlatform(out var unavailable))
        {
            return new WallpaperResult(WallpaperStatus.Failed, path, unavailable);
        }

        try
        {
            if (!_native.SetWallpaper(path))
            {
                return new WallpaperResult(
                    WallpaperStatus.Failed,
                    path,
                    "Windows no aplicó el fondo. Puede que otro programa lo esté controlando.");
            }
        }
        catch (Exception)
        {
            return new WallpaperResult(
                WallpaperStatus.Failed,
                path,
                "No se pudo cambiar el fondo del escritorio.");
        }

        return new WallpaperResult(success, path, successMessage);
    }

    private static bool TryEnterPlatform(out string message)
    {
        if (OperatingSystem.IsWindows())
        {
            message = string.Empty;
            return true;
        }

        message = "El fondo de escritorio solo se puede cambiar en Windows.";
        return false;
    }

    private bool IsUnderAllowedFolder(string canonical)
    {
        foreach (var allowed in AllowedDirectories)
        {
            if (canonical.Equals(allowed, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var prefix = allowed.EndsWith(Path.DirectorySeparatorChar)
                ? allowed
                : allowed + Path.DirectorySeparatorChar;

            if (canonical.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsSupportedExtension(string extension)
    {
        return extension.Equals(".png", StringComparison.OrdinalIgnoreCase) ||
            extension.Equals(".jpg", StringComparison.OrdinalIgnoreCase);
    }

    private static string? TryCanonicalize(string path)
    {
        try
        {
            var full = Path.GetFullPath(path.Trim());
            var canonical = full.TrimEnd(
                Path.DirectorySeparatorChar,
                Path.AltDirectorySeparatorChar);

            return canonical.Length == 0 ? null : canonical;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static string? NormalizeDirectory(string? directory)
    {
        if (string.IsNullOrWhiteSpace(directory))
        {
            return null;
        }

        try
        {
            return Path.GetFullPath(directory.Trim()).TrimEnd(
                Path.DirectorySeparatorChar,
                Path.AltDirectorySeparatorChar);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// Implementación real: dos llamadas a <c>SystemParametersInfo</c>, sin
    /// escribir el registro a mano.
    /// </summary>
    private sealed class User32WallpaperNative : IWallpaperNative
    {
        // 0x0014 = SPI_SETDESKWALLPAPER, 0x0073 = SPI_GETDESKWALLPAPER.
        private const uint SpiSetDeskWallpaper = 0x0014;
        private const uint SpiGetDeskWallpaper = 0x0073;

        // 0x01 = SPIF_UPDATEINIFILE, 0x02 = SPIF_SENDCHANGE.
        private const uint SpifUpdateIniFile = 0x01;
        private const uint SpifSendChange = 0x02;

        private const int MaxWallpaperPath = 1024;

        public bool SetWallpaper(string path)
        {
            return SystemParametersInfo(
                SpiSetDeskWallpaper,
                0,
                path,
                SpifUpdateIniFile | SpifSendChange);
        }

        public string? GetWallpaper()
        {
            var buffer = new StringBuilder(MaxWallpaperPath);
            if (!SystemParametersInfo(SpiGetDeskWallpaper, MaxWallpaperPath, buffer, 0))
            {
                return null;
            }

            return buffer.ToString();
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SystemParametersInfo(
            uint uiAction,
            uint uiParam,
            string pvParam,
            uint fWinIni);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SystemParametersInfo(
            uint uiAction,
            uint uiParam,
            StringBuilder pvParam,
            uint fWinIni);
    }
}

/// <summary>
/// Fondo aplicado y fondo anterior, tal como se guardan en
/// <c>%LOCALAPPDATA%\RongoBoostApp\wallpaper.json</c>. Son solo rutas: el
/// archivo original no se copia ni se modifica.
/// </summary>
public sealed record WallpaperPreference
{
    /// <summary>Valor vacío: no hay ningún fondo aplicado por el producto.</summary>
    public static WallpaperPreference Empty { get; } = new();

    /// <summary>Fondo de marca que aplicó el usuario; null si no hay ninguno.</summary>
    public string? AppliedPath { get; init; }

    /// <summary>Fondo que había antes, para poder restaurarlo; null si no se capturó.</summary>
    public string? PreviousPath { get; init; }

    /// <summary>Instante en que se guardó la última preferencia.</summary>
    public DateTimeOffset? SavedUtc { get; init; }
}

/// <summary>
/// Almacén de <see cref="WallpaperPreference"/> en
/// <c>%LOCALAPPDATA%\RongoBoostApp\wallpaper.json</c>.
///
/// Se usa un archivo propio y no <c>settings.json</c> porque
/// <see cref="AppSettings"/> no expone campos de fondo y su JSON es estricto:
/// añadir propiedades allí rompería los ajustes de versiones anteriores.
///
/// Igual que <see cref="SettingsStore"/>: lectura tolerante (archivo ausente,
/// vacío o roto dan <see cref="WallpaperPreference.Empty"/>), escritura atómica
/// y de mejor esfuerzo (devuelve false sin lanzar).
/// </summary>
public sealed class WallpaperPreferenceStore
{
    private static readonly UTF8Encoding Utf8WithoutBom = new(encoderShouldEmitUTF8Identifier: false);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly string _filePath;

    /// <summary>
    /// Crea el almacén. Sin ruta usa <see cref="DefaultPath"/>; las pruebas
    /// pasan una ruta temporal para no tocar el perfil del usuario.
    /// </summary>
    public WallpaperPreferenceStore(string? filePath = null)
    {
        _filePath = string.IsNullOrWhiteSpace(filePath) ? DefaultPath : filePath!;
    }

    /// <summary>Ruta por defecto: <c>%LOCALAPPDATA%\RongoBoostApp\wallpaper.json</c>.</summary>
    public static string DefaultPath => Path.Combine(
        SettingsStore.DefaultDirectory,
        "wallpaper.json");

    /// <summary>Ruta completa del archivo (exista o no).</summary>
    public string FilePath => _filePath;

    /// <summary>Lee la preferencia guardada; si no hay, devuelve la vacía.</summary>
    public WallpaperPreference Load()
    {
        try
        {
            if (!File.Exists(_filePath))
            {
                return WallpaperPreference.Empty;
            }

            var json = File.ReadAllText(_filePath, Encoding.UTF8);
            if (string.IsNullOrWhiteSpace(json))
            {
                return WallpaperPreference.Empty;
            }

            var document = JsonSerializer.Deserialize<PreferenceDocument>(json, JsonOptions);
            if (document is null)
            {
                return WallpaperPreference.Empty;
            }

            return new WallpaperPreference
            {
                AppliedPath = Text(document.Applied),
                PreviousPath = Text(document.Previous),
                SavedUtc = document.SavedUtc,
            };
        }
        catch (JsonException)
        {
            return WallpaperPreference.Empty;
        }
        catch (IOException)
        {
            return WallpaperPreference.Empty;
        }
        catch (UnauthorizedAccessException)
        {
            return WallpaperPreference.Empty;
        }
        catch (NotSupportedException)
        {
            return WallpaperPreference.Empty;
        }
        catch (ArgumentException)
        {
            return WallpaperPreference.Empty;
        }
    }

    /// <summary>Guarda la preferencia. Devuelve false si no se pudo escribir.</summary>
    public bool Save(WallpaperPreference preference)
    {
        ArgumentNullException.ThrowIfNull(preference);

        var temporaryPath = _filePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            var directory = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var document = new PreferenceDocument
            {
                Applied = Text(preference.AppliedPath),
                Previous = Text(preference.PreviousPath),
                SavedUtc = preference.SavedUtc,
            };

            var json = JsonSerializer.Serialize(document, JsonOptions);
            File.WriteAllText(temporaryPath, json, Utf8WithoutBom);
            File.Move(temporaryPath, _filePath, overwrite: true);
            return true;
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
        catch (NotSupportedException)
        {
            return false;
        }
        catch (ArgumentException)
        {
            return false;
        }
        finally
        {
            TryDelete(temporaryPath);
        }
    }

    /// <summary>
    /// Borra la preferencia (tras restaurar el fondo anterior). No lanza: un
    /// archivo ausente o bloqueado deja el resultado en false.
    /// </summary>
    public bool Clear()
    {
        try
        {
            if (!File.Exists(_filePath))
            {
                return true;
            }

            File.Delete(_filePath);
            return true;
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static string? Text(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
            // Un temporal huérfano no debe alterar el resultado del guardado.
        }
        catch (UnauthorizedAccessException)
        {
            // Idem.
        }
    }

    // Forma serializada del archivo; privada para que el contrato público sea
    // WallpaperPreference y no el detalle del JSON.
    private sealed class PreferenceDocument
    {
        public string? Applied { get; set; }

        public string? Previous { get; set; }

        public DateTimeOffset? SavedUtc { get; set; }
    }
}
