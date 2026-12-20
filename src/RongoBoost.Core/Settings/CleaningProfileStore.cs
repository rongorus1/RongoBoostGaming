using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace RongoBoost.Core.Settings;

/// <summary>
/// Almacen propio de perfiles personalizados en
/// <c>%LOCALAPPDATA%\RongoBoostApp\cleaning-profiles.json</c>.
///
/// - Versionado: el documento lleva <c>version</c>; una version distinta de
///   <see cref="SchemaVersion"/> se descarta entera.
/// - Estricto con el formato: <c>UnmappedMemberHandling.Disallow</c> invalida
///   el documento si aparece un campo desconocido, igual que SettingsStore.
/// - Tolerante con el entorno y con datos desconocidos: archivo ausente, vacio,
///   JSON roto, campos de mas o version no admitida devuelven una lista vacia
///   sin lanzar; entradas sueltas invalidas se omiten sin perder las validas;
///   los Ids de grupo desconocidos se conservan para que el resolvedor los
///   omita con aviso al aplicar el perfil.
/// - La escritura es atomica (temporal en la misma carpeta + reemplazo) y de
///   mejor esfuerzo: devuelve false si el disco no permitio escribir.
/// </summary>
public sealed class CleaningProfileStore
{
    /// <summary>Version del formato de archivo que escribe esta build.</summary>
    public const int SchemaVersion = 1;

    /// <summary>Nombre del archivo dentro de la carpeta de datos.</summary>
    public const string FileName = "cleaning-profiles.json";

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
    /// Crea el almacen. Sin ruta usa <see cref="DefaultPath"/>; las pruebas
    /// pasan una ruta temporal para no tocar el perfil del usuario.
    /// </summary>
    public CleaningProfileStore(string? filePath = null)
    {
        _filePath = string.IsNullOrWhiteSpace(filePath) ? DefaultPath : filePath!;
    }

    /// <summary>Carpeta por defecto: <c>%LOCALAPPDATA%\RongoBoostApp</c>.</summary>
    public static string DefaultDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "RongoBoostApp");

    /// <summary>
    /// Ruta por defecto:
    /// <c>%LOCALAPPDATA%\RongoBoostApp\cleaning-profiles.json</c>.
    /// </summary>
    public static string DefaultPath => Path.Combine(DefaultDirectory, FileName);

    /// <summary>Ruta completa del archivo (exista o no).</summary>
    public string FilePath => _filePath;

    /// <summary>
    /// Lee los perfiles personalizados guardados. Nunca lanza: cualquier
    /// problema de disco o de formato devuelve una lista vacia.
    /// </summary>
    public IReadOnlyList<CleaningProfile> Load()
    {
        try
        {
            if (!File.Exists(_filePath))
            {
                return Array.Empty<CleaningProfile>();
            }

            var json = File.ReadAllText(_filePath, Encoding.UTF8);
            if (string.IsNullOrWhiteSpace(json))
            {
                return Array.Empty<CleaningProfile>();
            }

            var document = JsonSerializer.Deserialize<ProfilesDocument>(json, JsonOptions);
            if (document is null ||
                document.Version != SchemaVersion ||
                document.Profiles is null)
            {
                return Array.Empty<CleaningProfile>();
            }

            var result = new List<CleaningProfile>();
            var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var entry in document.Profiles)
            {
                if (result.Count >= CleaningProfileRules.MaxCustomProfiles)
                {
                    break;
                }

                if (entry is null)
                {
                    continue;
                }

                var id = entry.Id?.Trim();
                if (string.IsNullOrWhiteSpace(id) || !seenIds.Add(id))
                {
                    continue;
                }

                var name = CleaningProfileRules.NormalizeName(entry.Name);
                if (CleaningProfileRules.ValidateName(name, result) is not null)
                {
                    // Nombre vacio, reservado, demasiado largo o duplicado.
                    continue;
                }

                var groupIds = CleaningProfileRules.SanitizeGroupIds(entry.GroupIds);
                if (groupIds.Count == 0)
                {
                    continue;
                }

                result.Add(new CleaningProfile
                {
                    Id = id,
                    Name = name,
                    Description = CleaningProfileRules.SanitizeDescription(entry.Description),
                    GroupIds = groupIds,
                    IsBuiltIn = false,
                });
            }

            return result;
        }
        catch (JsonException)
        {
            return Array.Empty<CleaningProfile>();
        }
        catch (IOException)
        {
            return Array.Empty<CleaningProfile>();
        }
        catch (UnauthorizedAccessException)
        {
            return Array.Empty<CleaningProfile>();
        }
        catch (NotSupportedException)
        {
            return Array.Empty<CleaningProfile>();
        }
        catch (ArgumentException)
        {
            return Array.Empty<CleaningProfile>();
        }
    }

    /// <summary>
    /// Guarda los perfiles personalizados indicados (los integrados se
    /// ignoran). Sanea Ids, nombres y descripciones; devuelve false sin lanzar
    /// si no se pudo escribir.
    /// </summary>
    public bool Save(IEnumerable<CleaningProfile> customProfiles)
    {
        ArgumentNullException.ThrowIfNull(customProfiles);

        var temporaryPath = _filePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            var entries = new List<ProfileEntry?>();
            var acceptedNames = new List<CleaningProfile>();
            var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var profile in customProfiles)
            {
                if (entries.Count >= CleaningProfileRules.MaxCustomProfiles)
                {
                    break;
                }

                if (profile is null || profile.IsBuiltIn)
                {
                    continue;
                }

                var id = profile.Id?.Trim();
                if (string.IsNullOrWhiteSpace(id) || !seenIds.Add(id))
                {
                    continue;
                }

                var name = CleaningProfileRules.NormalizeName(profile.Name);
                if (CleaningProfileRules.ValidateName(name, acceptedNames) is not null)
                {
                    continue;
                }

                var groupIds = CleaningProfileRules.SanitizeGroupIds(profile.GroupIds);
                if (groupIds.Count == 0)
                {
                    continue;
                }

                entries.Add(new ProfileEntry
                {
                    Id = id,
                    Name = name,
                    Description = CleaningProfileRules.SanitizeDescription(profile.Description),
                    GroupIds = groupIds.ToList(),
                });
                acceptedNames.Add(profile);
            }

            var directory = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var document = new ProfilesDocument
            {
                Version = SchemaVersion,
                Profiles = entries,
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
            // Un temporal huerfano no debe alterar el resultado del guardado.
        }
        catch (UnauthorizedAccessException)
        {
            // Idem.
        }
    }

    // Forma serializada del archivo. Es privada para que el contrato publico
    // sea CleaningProfile y no el detalle del JSON. Version es anulable a
    // proposito: si el archivo no trae el campo, se rechaza el documento.
    private sealed class ProfilesDocument
    {
        public int? Version { get; set; }

        public List<ProfileEntry?>? Profiles { get; set; }
    }

    private sealed class ProfileEntry
    {
        public string? Id { get; set; }

        public string? Name { get; set; }

        public string? Description { get; set; }

        public List<string>? GroupIds { get; set; }
    }
}
