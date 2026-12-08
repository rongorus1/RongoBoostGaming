using System.Globalization;
using System.Text.Json;

namespace RongoBoost.Core.Updates;

/// <summary>
/// Comprueba si la version instalada esta al dia comparandola con la ultima
/// release de GitHub. No hace HTTP por si mismo: recibe un
/// <see cref="IReleaseFeed"/> y se apoya en <see cref="SemVer"/> para comparar.
///
/// Reglas de decision:
/// - La comparacion es SemVer numerico, nunca de cadenas: "1.10.0" es posterior
///   a "1.9.0" y "1.0.0-alpha" es anterior a "1.0.0".
/// - El prefijo "v" se elimina al interpretar la etiqueta.
/// - Las marcas <c>draft</c> y <c>prerelease</c> no participan en la decision
///   (el endpoint de "ultima release" de GitHub ya las excluye); solo se
///   conservan en <see cref="ReleaseInfo.IsPrerelease"/> para la interfaz.
/// - 404 es <see cref="UpdateCheckStatus.NoReleases"/>; 403 y 429 son
///   <see cref="UpdateCheckStatus.RateLimited"/>; un 200 ilegible o sin
///   <c>tag_name</c> es <see cref="UpdateCheckStatus.InvalidResponse"/>.
/// - Cualquier fallo de transporte acaba en
///   <see cref="UpdateCheckStatus.NetworkError"/>: nunca se propaga una
///   excepcion de red (la cancelacion pedida por el llamador si se propaga).
/// - Si la red falla y hay una cache de menos de <see cref="MaxCacheAge"/>, el
///   resultado sigue siendo <see cref="UpdateCheckStatus.NetworkError"/> pero
///   lleva <see cref="UpdateCheckResult.Release"/> relleno, para que la interfaz
///   pueda mostrar la ultima version conocida sin inventar datos.
/// </summary>
public sealed class UpdateChecker
{
    /// <summary>Antiguedad maxima de la cache que se acepta como respaldo.</summary>
    public static readonly TimeSpan MaxCacheAge = TimeSpan.FromDays(7);

    private readonly IReleaseFeed _feed;
    private readonly Version _current;
    private readonly SemVer _currentVersion;
    private readonly UpdateCache _cache;

    /// <summary>
    /// Crea el comprobador.
    /// </summary>
    /// <param name="feed">Origen de la ultima release (real o falso en pruebas).</param>
    /// <param name="current">Version instalada.</param>
    /// <param name="cache">
    /// Cache en disco; sin valor usa la del perfil del usuario. Las pruebas deben
    /// pasar una ruta temporal.
    /// </param>
    public UpdateChecker(IReleaseFeed feed, Version current, UpdateCache? cache = null)
    {
        _feed = feed ?? throw new ArgumentNullException(nameof(feed));
        _current = current ?? throw new ArgumentNullException(nameof(current));
        _currentVersion = SemVer.FromVersion(current);
        _cache = cache ?? new UpdateCache();
    }

    /// <summary>
    /// Consulta la ultima release y decide el estado. No lanza por fallos de red,
    /// HTTP o formato; solo propaga <see cref="OperationCanceledException"/> si
    /// <paramref name="ct"/> fue cancelado por el llamador.
    /// </summary>
    /// <param name="ct">Cancelacion del llamador.</param>
    public Task<UpdateCheckResult> CheckAsync(CancellationToken ct)
    {
        return CheckCoreAsync(ct, forceRefresh: false);
    }

    /// <summary>
    /// Consulta la ultima release ignorando la cache y el ETag. Se usa al pulsar
    /// "Actualizar": una release cacheada mientras se subian sus assets puede no
    /// traer el paquete de la variante, y el aviso debe funcionar al primer
    /// intento. No lanza por fallos de red, HTTP o formato.
    /// </summary>
    /// <param name="ct">Cancelacion del llamador.</param>
    public Task<UpdateCheckResult> CheckFreshAsync(CancellationToken ct)
    {
        return CheckCoreAsync(ct, forceRefresh: true);
    }

    private async Task<UpdateCheckResult> CheckCoreAsync(CancellationToken ct, bool forceRefresh)
    {
        var cached = forceRefresh ? null : _cache.Load();

        // Peticion condicional: si el feed es el de GitHub, se le pasa el ETag de
        // la cache. Las fuentes de prueba lo ignoran.
        if (_feed is GitHubReleaseFeed github)
        {
            github.ETag = forceRefresh ? null : cached?.ETag;
        }

        ReleaseFetch fetch;
        try
        {
            fetch = await _feed.GetLatestAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return FromNetworkError(Describe(ex), cached);
        }

        if (fetch is null)
        {
            return FromNetworkError("La fuente de releases devolvio una respuesta nula.", cached);
        }

        if (fetch.NotModified)
        {
            return FromNotModified(cached);
        }

        if (!string.IsNullOrWhiteSpace(fetch.Error))
        {
            return FromNetworkError(fetch.Error.Trim(), cached);
        }

        switch (fetch.StatusCode)
        {
            case 200:
                return FromBody(fetch.Body);

            case 404:
                return NoReleases();

            case 403:
            case 429:
                return RateLimited();

            default:
                // 5xx es un fallo transitorio del servicio; el resto de codigos
                // inesperados se tratan como respuesta no utilizable.
                return fetch.StatusCode >= 500
                    ? FromNetworkError($"GitHub respondio HTTP {fetch.StatusCode}.", cached)
                    : Invalid($"Respuesta HTTP inesperada ({fetch.StatusCode}).");
        }
    }

    // 200: se interpreta el JSON, se valida la etiqueta y se guarda la cache.
    private UpdateCheckResult FromBody(string? body)
    {
        if (!TryParseRelease(body, out var release, out var error))
        {
            return Invalid(error);
        }

        if (!SemVer.TryParse(release.Tag, out var latest))
        {
            return Invalid($"La etiqueta '{release.Tag}' no es una version SemVer valida.");
        }

        _cache.Save(new CachedRelease
        {
            Release = release,
            FetchedAt = DateTimeOffset.UtcNow,
            ETag = ResponseETag(),
        });

        return Success(release, latest, string.Empty);
    }

    // 304: no hay cuerpo, pero el ETag confirma que la cache sigue siendo la
    // ultima release publicada. Se recalcula con ella y se refresca la fecha.
    private UpdateCheckResult FromNotModified(CachedRelease? cached)
    {
        if (cached is null)
        {
            return Invalid("GitHub respondio 304 (no modificado) sin una cache local utilizable.");
        }

        if (!SemVer.TryParse(cached.Release.Tag, out var latest))
        {
            return Invalid($"La release en cache ('{cached.Release.Tag}') no es una version SemVer valida.");
        }

        _cache.Save(new CachedRelease
        {
            Release = cached.Release,
            FetchedAt = DateTimeOffset.UtcNow,
            ETag = ResponseETag() ?? cached.ETag,
        });

        return Success(cached.Release, latest, " (sin cambios desde la ultima consulta)");
    }

    private UpdateCheckResult Success(ReleaseInfo release, SemVer latest, string suffix)
    {
        var available = latest.CompareTo(_currentVersion) > 0;
        var detail = available
            ? $"Hay una actualizacion disponible: {release.Tag}."
            : $"No hay actualizaciones: instalada {_current}, publicada {release.Tag}.";

        return new UpdateCheckResult
        {
            Status = available ? UpdateCheckStatus.UpdateAvailable : UpdateCheckStatus.UpToDate,
            Current = _current,
            Latest = latest.ToVersion(),
            Release = release,
            Detail = detail + suffix,
        };
    }

    private UpdateCheckResult FromNetworkError(string reason, CachedRelease? cached)
    {
        var now = DateTimeOffset.UtcNow;
        if (cached is not null && IsFresh(cached, now))
        {
            var latest = SemVer.TryParse(cached.Release.Tag, out var parsed) ? parsed.ToVersion() : null;
            return new UpdateCheckResult
            {
                Status = UpdateCheckStatus.NetworkError,
                Current = _current,
                Latest = latest,
                Release = cached.Release,
                Detail =
                    $"No se pudo comprobar la actualizacion ({reason}). " +
                    $"Ultima version conocida: {cached.Release.Tag}.",
            };
        }

        return new UpdateCheckResult
        {
            Status = UpdateCheckStatus.NetworkError,
            Current = _current,
            Detail = $"No se pudo comprobar la actualizacion: {reason}.",
        };
    }

    private UpdateCheckResult NoReleases()
    {
        return new UpdateCheckResult
        {
            Status = UpdateCheckStatus.NoReleases,
            Current = _current,
            Detail = "El repositorio no tiene releases publicadas (o no existe): HTTP 404.",
        };
    }

    private UpdateCheckResult RateLimited()
    {
        return new UpdateCheckResult
        {
            Status = UpdateCheckStatus.RateLimited,
            Current = _current,
            Detail = "GitHub limito las peticiones (HTTP 403/429); se puede reintentar mas tarde.",
        };
    }

    private UpdateCheckResult Invalid(string detail)
    {
        return new UpdateCheckResult
        {
            Status = UpdateCheckStatus.InvalidResponse,
            Current = _current,
            Detail = detail,
        };
    }

    // La cache solo vale como respaldo si no es futura ni mas vieja que el limite.
    private static bool IsFresh(CachedRelease cached, DateTimeOffset now)
    {
        var age = now - cached.FetchedAt;
        return age <= MaxCacheAge && age >= TimeSpan.FromDays(-1);
    }

    private string? ResponseETag()
    {
        return _feed is GitHubReleaseFeed github ? github.LastETag : null;
    }

    private static string Describe(Exception exception)
    {
        var message = exception.Message?.Trim();
        return string.IsNullOrEmpty(message) ? exception.GetType().Name : message;
    }

    // Interpreta el JSON de la API de releases. Un cuerpo vacio, roto o sin
    // tag_name utilizable se rechaza con un motivo legible.
    private static bool TryParseRelease(string? body, out ReleaseInfo release, out string error)
    {
        release = new ReleaseInfo();

        if (string.IsNullOrWhiteSpace(body))
        {
            error = "La respuesta llego vacia.";
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                error = "La respuesta no es un objeto JSON.";
                return false;
            }

            if (!root.TryGetProperty("tag_name", out var tag) ||
                tag.ValueKind != JsonValueKind.String ||
                string.IsNullOrWhiteSpace(tag.GetString()))
            {
                error = "La respuesta no trae un tag_name utilizable.";
                return false;
            }

            release = new ReleaseInfo
            {
                Tag = (tag.GetString() ?? string.Empty).Trim(),
                Name = StringField(root, "name"),
                Notes = StringField(root, "body"),
                ReleaseUrl = StringField(root, "html_url"),
                PublishedAt = DateField(root, "published_at"),
                IsPrerelease = BoolField(root, "prerelease"),
                Assets = AssetList(root),
            };
            error = string.Empty;
            return true;
        }
        catch (JsonException)
        {
            error = "El cuerpo de la release no es JSON valido.";
            return false;
        }
    }

    private static string StringField(JsonElement root, string name)
    {
        return root.TryGetProperty(name, out var element) && element.ValueKind == JsonValueKind.String
            ? element.GetString() ?? string.Empty
            : string.Empty;
    }

    private static IReadOnlyList<ReleaseAsset> AssetList(JsonElement root)
    {
        if (!root.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array)
        {
            return Array.Empty<ReleaseAsset>();
        }

        var list = new List<ReleaseAsset>();
        foreach (var item in assets.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var name = StringField(item, "name");
            var url = StringField(item, "browser_download_url");
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(url))
            {
                continue;
            }

            list.Add(new ReleaseAsset
            {
                Name = name.Trim(),
                Url = url.Trim(),
                Size = item.TryGetProperty("size", out var size) && size.ValueKind == JsonValueKind.Number
                    && size.TryGetInt64(out var bytes)
                    ? bytes
                    : 0L,
                Digest = StringField(item, "digest"),
            });
        }

        return list;
    }

    private static bool BoolField(JsonElement root, string name)
    {
        return root.TryGetProperty(name, out var element) && element.ValueKind == JsonValueKind.True;
    }

    private static DateTimeOffset? DateField(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var element) || element.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        return DateTimeOffset.TryParse(
            element.GetString(),
            CultureInfo.InvariantCulture,
            DateTimeStyles.RoundtripKind,
            out var value)
            ? value
            : null;
    }
}
