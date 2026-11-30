using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace RongoBoost.Core.Settings;

/// <summary>
/// Almacén de ajustes en <c>%LOCALAPPDATA%\RongoBoostApp\settings.json</c>.
///
/// - El JSON es estricto al escribir y al leer: <c>UnmappedMemberHandling.Disallow</c>
///   hace que un campo desconocido invalide el documento en vez de ignorarse.
///   Así un archivo manipulado no puede colar propiedades que el producto no
///   conoce y el contenido siempre se puede auditar.
/// - La lectura es tolerante con el entorno, no con el formato: archivo
///   ausente, vacío, JSON roto, campos desconocidos o valores incoherentes
///   producen <see cref="AppSettings.Default"/> sin lanzar.
/// - La escritura es atómica: primero un temporal en la misma carpeta, luego
///   <see cref="File.Move(string, string, bool)"/> sobre el archivo final. Un
///   corte de luz nunca deja un JSON a medias.
/// - <see cref="Save"/> es de mejor esfuerzo: devuelve false si el disco no
///   permitió escribir, porque no guardar un ajuste no debe tumbar la app.
/// </summary>
public sealed class SettingsStore : ISettingsStore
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
    public SettingsStore(string? filePath = null)
    {
        _filePath = string.IsNullOrWhiteSpace(filePath) ? DefaultPath : filePath!;
    }

    /// <summary>Carpeta por defecto: <c>%LOCALAPPDATA%\RongoBoostApp</c>.</summary>
    public static string DefaultDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "RongoBoostApp");

    /// <summary>Ruta por defecto: <c>%LOCALAPPDATA%\RongoBoostApp\settings.json</c>.</summary>
    public static string DefaultPath => Path.Combine(DefaultDirectory, "settings.json");

    /// <summary>Ruta completa del archivo (exista o no).</summary>
    public string FilePath => _filePath;

    /// <inheritdoc />
    public AppSettings Load()
    {
        try
        {
            if (!File.Exists(_filePath))
            {
                return AppSettings.Default;
            }

            var json = File.ReadAllText(_filePath, Encoding.UTF8);
            if (string.IsNullOrWhiteSpace(json))
            {
                return AppSettings.Default;
            }

            var document = JsonSerializer.Deserialize<SettingsDocument>(json, JsonOptions);
            if (document is null)
            {
                return AppSettings.Default;
            }

            var skipped = document.SkippedVersion?.Trim();
            return new AppSettings
            {
                CheckUpdatesOnStartup = document.CheckUpdatesOnStartup ?? true,
                SkippedVersion = string.IsNullOrEmpty(skipped) ? null : skipped,
                ThemeMode = AppSettings.NormalizeThemeMode(document.ThemeMode),
            };
        }
        catch (JsonException)
        {
            // JSON roto, raíz que no es un objeto o campo desconocido.
            return AppSettings.Default;
        }
        catch (IOException)
        {
            return AppSettings.Default;
        }
        catch (UnauthorizedAccessException)
        {
            return AppSettings.Default;
        }
        catch (NotSupportedException)
        {
            return AppSettings.Default;
        }
        catch (ArgumentException)
        {
            return AppSettings.Default;
        }
    }

    /// <inheritdoc />
    public bool Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var temporaryPath = _filePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            var directory = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var document = new SettingsDocument
            {
                CheckUpdatesOnStartup = settings.CheckUpdatesOnStartup,
                SkippedVersion = string.IsNullOrWhiteSpace(settings.SkippedVersion)
                    ? null
                    : settings.SkippedVersion.Trim(),
                ThemeMode = AppSettings.NormalizeThemeMode(settings.ThemeMode),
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

    // Forma serializada del archivo. Es privada para que el contrato público
    // sea AppSettings y no el detalle del JSON. CheckUpdatesOnStartup es
    // anulable a propósito: si el archivo no trae el campo, se conserva el
    // valor de fábrica (true) en lugar del false por defecto de bool.
    private sealed class SettingsDocument
    {
        public bool? CheckUpdatesOnStartup { get; set; }

        public string? SkippedVersion { get; set; }

        public string? ThemeMode { get; set; }
    }
}
