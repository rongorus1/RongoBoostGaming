using System.Globalization;
using System.Net;

namespace RongoBoost.Core.Updates;

/// <summary>
/// Consulta la ultima release publicada en GitHub. La API exige una cabecera
/// <c>User-Agent</c> (sin ella responde 403) y conviene fijar la version del
/// contrato con <c>X-GitHub-Api-Version</c>.
///
/// - El <see cref="HttpClient"/> se inyecta, de modo que las pruebas pueden
///   usar un <see cref="HttpMessageHandler"/> falso sin tocar la red.
/// - El tiempo maximo de espera es de 10 s por defecto y se combina con el
///   <see cref="CancellationToken"/> del llamador.
/// - Ningun fallo se propaga como excepcion (salvo la cancelacion pedida por el
///   llamador): se devuelve un <see cref="ReleaseFetch"/> con
///   <see cref="ReleaseFetch.Error"/> relleno y codigo 0.
/// - <see cref="ETag"/> es opcional: si se rellena, la peticion lleva
///   <c>If-None-Match</c> y un 304 llega como <see cref="ReleaseFetch.NotModified"/>.
///   El 304 no ahorra cuota de forma garantizada: el llamador debe saber
///   responder sin cuerpo.
/// </summary>
public sealed class GitHubReleaseFeed : IReleaseFeed
{
    /// <summary>Repositorio del producto: dueno y nombre, sin barras.</summary>
    public const string RepositorySlug = "rongorus1/RongoBoostGaming";

    /// <summary>Endpoint de la ultima release del repositorio del producto.</summary>
    public const string LatestReleaseUrl =
        "https://api.github.com/repos/" + RepositorySlug + "/releases/latest";

    /// <summary>Cabecera <c>Accept</c> que pide el formato JSON actual de GitHub.</summary>
    public const string ApiAccept = "application/vnd.github+json";

    /// <summary>Version del contrato de la API de GitHub.</summary>
    public const string ApiVersion = "2026-03-10";

    /// <summary>Tiempo maximo de espera por defecto.</summary>
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(10);

    private readonly HttpClient _http;
    private readonly TimeSpan _timeout;
    private string? _lastETag;

    /// <summary>
    /// Crea el feed sobre un cliente ya configurado. El cliente no se libera
    /// aqui: su ciclo de vida pertenece al llamador.
    /// </summary>
    /// <param name="http">Cliente HTTP, real o con un manejador falso.</param>
    /// <param name="timeout">Tiempo maximo por peticion; 10 s si se omite.</param>
    public GitHubReleaseFeed(HttpClient http, TimeSpan? timeout = null)
    {
        _http = http ?? throw new ArgumentNullException(nameof(http));
        _timeout = timeout ?? DefaultTimeout;
        if (_timeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(
                nameof(timeout),
                "El tiempo maximo de espera debe ser positivo.");
        }
    }

    /// <summary>Cabecera <c>User-Agent</c> que envia el producto.</summary>
    public static string UserAgent { get; } = string.Create(
        CultureInfo.InvariantCulture,
        $"{ProductInfo.ShortName}/{typeof(GitHubReleaseFeed).Assembly.GetName().Version?.ToString(3) ?? "1.0.0"}");

    /// <summary>
    /// ETag que se enviara en <c>If-None-Match</c>. Lo rellena
    /// <see cref="UpdateChecker"/> con la cache en disco; las fuentes de prueba
    /// pueden ignorarlo.
    /// </summary>
    public string? ETag { get; set; }

    /// <summary>Ultimo ETag recibido en una respuesta; null si no hubo.</summary>
    public string? LastETag => _lastETag;

    /// <inheritdoc />
    public async Task<ReleaseFetch> GetLatestAsync(CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(_timeout);

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, LatestReleaseUrl);
            request.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
            request.Headers.TryAddWithoutValidation("Accept", ApiAccept);
            request.Headers.TryAddWithoutValidation("X-GitHub-Api-Version", ApiVersion);
            if (!string.IsNullOrWhiteSpace(ETag))
            {
                request.Headers.TryAddWithoutValidation("If-None-Match", ETag);
            }

            using var response = await _http
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token)
                .ConfigureAwait(false);

            var etag = response.Headers.ETag?.Tag;
            if (!string.IsNullOrWhiteSpace(etag))
            {
                _lastETag = etag;
            }

            var statusCode = (int)response.StatusCode;
            if (response.StatusCode == HttpStatusCode.NotModified)
            {
                return new ReleaseFetch { StatusCode = statusCode, NotModified = true };
            }

            string? body = null;
            if (response.StatusCode == HttpStatusCode.OK)
            {
                body = await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);
            }

            return new ReleaseFetch { StatusCode = statusCode, Body = body };
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // La cancelacion es del llamador: no es un fallo de red y se propaga.
            throw;
        }
        catch (Exception ex)
        {
            return new ReleaseFetch { StatusCode = 0, Error = Describe(ex) };
        }
    }

    // Mensaje estable para logs: distingue el timeout del resto de fallos y
    // evita detalles vacios.
    private string Describe(Exception exception)
    {
        if (exception is OperationCanceledException)
        {
            return string.Create(
                CultureInfo.InvariantCulture,
                $"Tiempo de espera agotado al consultar GitHub ({_timeout.TotalSeconds:0.###} s).");
        }

        var message = exception.Message?.Trim();
        return string.IsNullOrEmpty(message)
            ? $"Fallo de red sin detalle ({exception.GetType().Name})."
            : $"Fallo de red: {message}";
    }
}
