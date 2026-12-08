using System.Text;
using System.Text.Json;

namespace RongoBoost.Core.Updates;

/// <summary>
/// Ultima release conocida, con la fecha en que se obtuvo y el ETag de la
/// respuesta. <see cref="FetchedAt"/> permite decidir si la copia es lo bastante
/// reciente como para mostrarla cuando la red falla.
/// </summary>
public sealed record CachedRelease
{
    /// <summary>Release tal como llego de GitHub.</summary>
    public ReleaseInfo Release { get; init; } = new();

    /// <summary>Momento UTC en que se guardo la copia.</summary>
    public DateTimeOffset FetchedAt { get; init; }

    /// <summary>ETag de la respuesta, para peticiones condicionales.</summary>
    public string? ETag { get; init; }
}

/// <summary>
/// Cache en disco de la ultima release conocida, en
/// <c>%LOCALAPPDATA%\RongoBoostApp\update-cache.json</c>.
///
/// - La escritura es atomica: se vuelca a un temporal en la misma carpeta y se
///   mueve encima del archivo final con <see cref="File.Move(string, string, bool)"/>,
///   de modo que nunca queda un JSON a medias.
/// - La lectura es tolerante: archivo ausente, vacio, JSON roto o campos
///   incoherentes devuelven null sin lanzar.
/// - <see cref="Save"/> es de mejor esfuerzo: un fallo de disco no debe romper
///   la comprobacion de actualizaciones, asi que devuelve false en vez de
///   lanzar.
/// </summary>
public sealed class UpdateCache
{
    private static readonly UTF8Encoding Utf8WithoutBom = new(encoderShouldEmitUTF8Identifier: false);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly string _filePath;

    /// <summary>
    /// Crea la cache. Sin ruta usa <see cref="DefaultPath"/>; las pruebas pueden
    /// pasar una ruta temporal para no tocar el perfil del usuario.
    /// </summary>
    public UpdateCache(string? filePath = null)
    {
        _filePath = string.IsNullOrWhiteSpace(filePath) ? DefaultPath : filePath!;
    }

    /// <summary>Ruta por defecto: <c>%LOCALAPPDATA%\RongoBoostApp\update-cache.json</c>.</summary>
    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "RongoBoostApp",
        "update-cache.json");

    /// <summary>Ruta completa del archivo (exista o no).</summary>
    public string FilePath => _filePath;

    /// <summary>
    /// Lee la copia guardada. Devuelve null si no existe, si el JSON no se puede
    /// interpretar o si no trae una etiqueta utilizable. Nunca lanza.
    /// </summary>
    public CachedRelease? Load()
    {
        try
        {
            if (!File.Exists(_filePath))
            {
                return null;
            }

            var json = File.ReadAllText(_filePath, Encoding.UTF8);
            if (string.IsNullOrWhiteSpace(json))
            {
                return null;
            }

            var document = JsonSerializer.Deserialize<CacheDocument>(json, JsonOptions);
            if (document is null || string.IsNullOrWhiteSpace(document.Tag))
            {
                return null;
            }

            return new CachedRelease
            {
                Release = new ReleaseInfo
                {
                    Tag = document.Tag.Trim(),
                    Name = document.Name ?? string.Empty,
                    Notes = document.Notes ?? string.Empty,
                    ReleaseUrl = document.ReleaseUrl ?? string.Empty,
                    PublishedAt = document.PublishedAt,
                    IsPrerelease = document.Prerelease,
                    Assets = document.Assets is null
                        ? Array.Empty<ReleaseAsset>()
                        : document.Assets
                            .Where(asset => asset is not null &&
                                !string.IsNullOrWhiteSpace(asset.Name))
                            .Select(asset => new ReleaseAsset
                            {
                                Name = asset.Name!.Trim(),
                                Url = asset.Url ?? string.Empty,
                                Size = asset.Size,
                                Digest = asset.Digest ?? string.Empty,
                            })
                            .ToArray(),
                },
                FetchedAt = document.FetchedAt,
                ETag = document.Etag,
            };
        }
        catch (JsonException)
        {
            return null;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
        catch (NotSupportedException)
        {
            return null;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    /// <summary>
    /// Guarda la copia de forma atomica. Devuelve true si el archivo quedo
    /// escrito; false si el disco no lo permitio (la cache es opcional).
    /// </summary>
    public bool Save(CachedRelease snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        var temporaryPath = _filePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            var directory = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var document = new CacheDocument
            {
                Etag = snapshot.ETag,
                FetchedAt = snapshot.FetchedAt,
                Tag = snapshot.Release.Tag,
                Name = snapshot.Release.Name,
                Notes = snapshot.Release.Notes,
                ReleaseUrl = snapshot.Release.ReleaseUrl,
                PublishedAt = snapshot.Release.PublishedAt,
                Prerelease = snapshot.Release.IsPrerelease,
                Assets = snapshot.Release.Assets
                    .Select(asset => new CacheAsset
                    {
                        Name = asset.Name,
                        Url = asset.Url,
                        Size = asset.Size,
                        Digest = asset.Digest,
                    })
                    .ToList(),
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
            // Un temporal huerfano no debe afectar al resultado.
        }
        catch (UnauthorizedAccessException)
        {
            // Idem.
        }
    }

    // Forma serializada del archivo. Es privada para que el contrato publico de
    // la cache sea CachedRelease y no el detalle del JSON.
    private sealed class CacheDocument
    {
        public string? Etag { get; set; }

        public DateTimeOffset FetchedAt { get; set; }

        public string? Tag { get; set; }

        public string? Name { get; set; }

        public string? Notes { get; set; }

        public string? ReleaseUrl { get; set; }

        public DateTimeOffset? PublishedAt { get; set; }

        public bool Prerelease { get; set; }

        // Los assets se guardan para que un 304 (o un 429 con cache reciente)
        // siga teniendo el paquete de la variante: sin ellos, el aviso muestra
        // la version nueva pero no puede ofrecer "Actualizar".
        public List<CacheAsset>? Assets { get; set; }
    }

    private sealed class CacheAsset
    {
        public string? Name { get; set; }

        public string? Url { get; set; }

        public long Size { get; set; }

        public string? Digest { get; set; }
    }
}
