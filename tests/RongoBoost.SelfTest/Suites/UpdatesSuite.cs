using System.Net;
using System.Net.Http;
using System.Text;
using RongoBoost.Core.Updates;

namespace RongoBoost.SelfTest;

/// <summary>
/// Suite de la capa de actualizaciones: SemVer, decision de version, mapeo de
/// respuestas HTTP y cache en disco.
///
/// Ninguna comprobacion sale a la red: todos los caminos HTTP usan un
/// <see cref="HttpMessageHandler"/> falso, y la ultima comprobacion verifica que
/// el numero de solicitudes atendidas coincide con el esperado. La cache se
/// escribe en una carpeta temporal propia, nunca en el perfil del usuario.
/// </summary>
[SelfTestSuite]
public static class UpdatesSuite
{
    // Numero de solicitudes HTTP que hacen las comprobaciones de esta suite.
    // Cada escenario en linea construye su propio manejador falso y pide una
    // sola vez; el 304 con cache se comprueba dos veces sobre la misma
    // solicitud. Si alguien anade un escenario, esta cifra debe subir: es la
    // prueba de que todas las peticiones pasaron por el manejador falso.
    private const int SolicitudesEsperadas = 21;

    private static readonly Version VersionInstalada = new(1, 0, 0);

    /// <inheritdoc />
    public static void Run(Action<string, bool, string?> check)
    {
        ArgumentNullException.ThrowIfNull(check);

        ComprobarSemVer(check);

        var raiz = Path.Combine(
            Path.GetTempPath(),
            "omega-updates-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(raiz);

        var contador = new ContadorSolicitudes();
        try
        {
            ComprobarFeed(check, contador, raiz);
            ComprobarCache(check, raiz);

            check(
                "Update: las solicitudes de la suite las atendio el manejador falso (ninguna salio a la red)",
                contador.Total == SolicitudesEsperadas,
                $"solicitudes={contador.Total}, esperadas={SolicitudesEsperadas}");
        }
        finally
        {
            BorrarCarpeta(raiz);
        }
    }

    // ---------------------------------------------------------------------
    // SemVer: parseo y precedencia
    // ---------------------------------------------------------------------
    private static void ComprobarSemVer(Action<string, bool, string?> check)
    {
        var tieneNueva = SemVer.TryParse("1.10.0", out var nueva);
        var tieneAnterior = SemVer.TryParse("1.9.0", out var anterior);
        var mayor = tieneNueva && tieneAnterior;
        check(
            "SemVer: 1.10.0 es posterior a 1.9.0 (compara numeros, no cadenas)",
            mayor && nueva.CompareTo(anterior) > 0 && nueva > anterior,
            mayor ? $"{nueva} vs {anterior}" : "no se pudieron interpretar");

        var tieneAlfa = SemVer.TryParse("1.0.0-alpha", out var alfa);
        var tieneEstable = SemVer.TryParse("1.0.0", out var estable);
        var prerelease = tieneAlfa && tieneEstable;
        check(
            "SemVer: 1.0.0-alpha es anterior a 1.0.0",
            prerelease && alfa.CompareTo(estable) < 0 && alfa < estable,
            prerelease ? $"{alfa} vs {estable}" : "no se pudieron interpretar");

        var tieneConstruida = SemVer.TryParse("1.2.3+build", out var construida);
        var tieneLimpia = SemVer.TryParse("1.2.3", out var limpia);
        var conBuild = tieneConstruida && tieneLimpia;
        check(
            "SemVer: 1.2.3+build equivale a 1.2.3 (los metadatos no deciden)",
            conBuild &&
            construida.CompareTo(limpia) == 0 &&
            construida.Equals(limpia) &&
            construida == limpia &&
            construida.BuildMetadata == "build",
            conBuild ? $"{construida} vs {limpia}" : "no se pudieron interpretar");

        var tienePrefijo = SemVer.TryParse("v2.0.0", out var conPrefijo);
        var tienePrefijoMayuscula = SemVer.TryParse("V2.0.0", out var conPrefijoMayuscula);
        var conV = tienePrefijo && tienePrefijoMayuscula;
        check(
            "SemVer: el prefijo v o V se elimina antes de interpretar",
            conV &&
            conPrefijo.Major == 2 &&
            conPrefijo.Minor == 0 &&
            conPrefijo.Patch == 0 &&
            conPrefijo.ToString() == "2.0.0" &&
            conPrefijoMayuscula == conPrefijo,
            conV ? conPrefijo.ToString() : "no se pudo interpretar");

        var escalera = new[]
        {
            "1.0.0-alpha",
            "1.0.0-alpha.1",
            "1.0.0-alpha.beta",
            "1.0.0-beta",
            "1.0.0-beta.2",
            "1.0.0-beta.11",
            "1.0.0-rc.1",
            "1.0.0",
        };
        var ordenada = true;
        for (var indice = 1; indice < escalera.Length; indice++)
        {
            if (!SemVer.TryParse(escalera[indice - 1], out var previa) ||
                !SemVer.TryParse(escalera[indice], out var siguiente) ||
                previa.CompareTo(siguiente) >= 0)
            {
                ordenada = false;
                break;
            }
        }

        check(
            "SemVer: la precedencia de sufijos sigue el ejemplo de la especificacion 2.0",
            ordenada,
            string.Join(" < ", escalera));

        string?[] invalidas =
        {
            null,
            string.Empty,
            "   ",
            "1",
            "1.2",
            "1.2.3.4",
            "01.2.3",
            "1.02.3",
            "1.2.03",
            "1.2.3-",
            "1.2.3+",
            "1.2.3-alpha..1",
            "1.2.3-alpha_1",
            "1.2.3-01",
            "1.2.3-beta+",
            "-1.2.3",
            "v",
            "abc",
            "1.2.x",
        };
        var rechazadasSinLanzar = true;
        foreach (var texto in invalidas)
        {
            try
            {
                if (SemVer.TryParse(texto, out _))
                {
                    rechazadasSinLanzar = false;
                    break;
                }
            }
            catch (Exception)
            {
                rechazadasSinLanzar = false;
                break;
            }
        }

        var ceroValido = SemVer.TryParse("1.2.3-0", out var cero);
        check(
            "SemVer: las entradas invalidas se rechazan sin lanzar y '1.2.3-0' es valida",
            rechazadasSinLanzar && ceroValido && cero.ToString() == "1.2.3-0",
            rechazadasSinLanzar ? "1.2.3-0 no se acepto" : "alguna entrada invalida paso o lanzo");

        var sinParche = SemVer.FromVersion(new Version(1, 2));
        var conRevision = SemVer.FromVersion(new Version(1, 2, 3, 4));
        check(
            "SemVer: FromVersion completa los componentes que faltan e ignora la revision",
            sinParche.ToString() == "1.2.0" && conRevision.ToString() == "1.2.3",
            $"{sinParche} | {conRevision}");

        var conSufijo = SemVer.TryParse("1.2.3-beta.2", out var beta);
        check(
            "SemVer: ToVersion devuelve la parte numerica y conserva el sufijo en ToString",
            conSufijo &&
            beta.ToVersion() == new Version(1, 2, 3) &&
            beta.ToString() == "1.2.3-beta.2",
            conSufijo ? beta.ToString() : "no se pudo interpretar");
    }

    // ---------------------------------------------------------------------
    // Feed y decision de version
    // ---------------------------------------------------------------------
    private static void ComprobarFeed(
        Action<string, bool, string?> check,
        ContadorSolicitudes contador,
        string raiz)
    {
        // 200 con una release posterior: hay actualizacion.
        var nueva = ComprobarEscenario(
            contador,
            raiz,
            "nueva",
            (_, _) => Task.FromResult(Respuesta(200, ReleaseJson("v1.1.0"))));
        check(
            "Update: una release mas nueva da UpdateAvailable con sus datos",
            nueva.Status == UpdateCheckStatus.UpdateAvailable &&
            nueva.Current == VersionInstalada &&
            nueva.Latest == new Version(1, 1, 0) &&
            nueva.Release is { Tag: "v1.1.0" } &&
            !string.IsNullOrWhiteSpace(nueva.Release.Notes) &&
            !string.IsNullOrWhiteSpace(nueva.Release.ReleaseUrl) &&
            nueva.Release.PublishedAt is not null &&
            !string.IsNullOrWhiteSpace(nueva.Detail),
            Describir(nueva));

        // 200 con la misma version: al dia.
        var misma = ComprobarEscenario(
            contador,
            raiz,
            "misma",
            (_, _) => Task.FromResult(Respuesta(200, ReleaseJson("v1.0.0"))));
        check(
            "Update: la misma version da UpToDate",
            misma.Status == UpdateCheckStatus.UpToDate &&
            misma.Latest == VersionInstalada &&
            misma.Release is not null,
            Describir(misma));

        // 200 con una version anterior a la instalada: al dia.
        var vieja = ComprobarEscenario(
            contador,
            raiz,
            "vieja",
            (_, _) => Task.FromResult(Respuesta(200, ReleaseJson("v0.9.0"))));
        check(
            "Update: una release anterior a la instalada da UpToDate",
            vieja.Status == UpdateCheckStatus.UpToDate,
            Describir(vieja));

        // El numero se compara numericamente: 1.10.0 supera a 1.9.0.
        var numerica = ComprobarEscenario(
            contador,
            raiz,
            "numerica",
            (_, _) => Task.FromResult(Respuesta(200, ReleaseJson("v1.10.0"))),
            new Version(1, 9, 0));
        check(
            "Update: 1.10.0 se ofrece sobre 1.9.0 (no es comparacion de cadenas)",
            numerica.Status == UpdateCheckStatus.UpdateAvailable &&
            numerica.Latest == new Version(1, 10, 0),
            Describir(numerica));

        // 404: no hay releases publicadas (ni repo), nunca excepcion.
        var sinReleases = ComprobarEscenario(
            contador,
            raiz,
            "sin-releases",
            (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound)));
        check(
            "Update: un 404 da NoReleases sin lanzar excepcion",
            sinReleases.Status == UpdateCheckStatus.NoReleases &&
            sinReleases.Release is null &&
            !string.IsNullOrWhiteSpace(sinReleases.Detail),
            Describir(sinReleases));

        var limitado403 = ComprobarEscenario(
            contador,
            raiz,
            "limite-403",
            (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden)));
        check(
            "Update: un 403 da RateLimited",
            limitado403.Status == UpdateCheckStatus.RateLimited &&
            !string.IsNullOrWhiteSpace(limitado403.Detail),
            Describir(limitado403));

        var limitado429 = ComprobarEscenario(
            contador,
            raiz,
            "limite-429",
            (_, _) => Task.FromResult(new HttpResponseMessage((HttpStatusCode)429)));
        check(
            "Update: un 429 da RateLimited",
            limitado429.Status == UpdateCheckStatus.RateLimited,
            Describir(limitado429));

        // 200 con JSON roto: respuesta no utilizable.
        var roto = ComprobarEscenario(
            contador,
            raiz,
            "json-roto",
            (_, _) => Task.FromResult(Respuesta(200, "{ esto no es json")));
        check(
            "Update: un 200 con JSON roto da InvalidResponse",
            roto.Status == UpdateCheckStatus.InvalidResponse,
            Describir(roto));

        // 200 sin tag_name: no se puede decidir.
        var sinTag = ComprobarEscenario(
            contador,
            raiz,
            "sin-tag",
            (_, _) => Task.FromResult(Respuesta(200, "{\"name\":\"sin etiqueta\"}")));
        check(
            "Update: un 200 sin tag_name da InvalidResponse",
            sinTag.Status == UpdateCheckStatus.InvalidResponse &&
            sinTag.Latest is null,
            Describir(sinTag));

        var tagRaro = ComprobarEscenario(
            contador,
            raiz,
            "tag-raro",
            (_, _) => Task.FromResult(Respuesta(200, ReleaseJson("nightly"))));
        check(
            "Update: un tag_name que no es SemVer da InvalidResponse",
            tagRaro.Status == UpdateCheckStatus.InvalidResponse,
            Describir(tagRaro));

        // Excepcion de red: se describe, no se propaga.
        var sinRed = ComprobarEscenario(
            contador,
            raiz,
            "sin-red",
            (_, _) => Task.FromException<HttpResponseMessage>(
                new HttpRequestException("sin conexion (prueba)")));
        check(
            "Update: una excepcion de red da NetworkError con detalle y sin propagarla",
            sinRed.Status == UpdateCheckStatus.NetworkError &&
            sinRed.Release is null &&
            sinRed.Detail.Contains("sin conexion", StringComparison.Ordinal),
            Describir(sinRed));

        var caida = ComprobarEscenario(
            contador,
            raiz,
            "caida-500",
            (_, _) => Task.FromResult(
                new HttpResponseMessage(HttpStatusCode.InternalServerError)));
        check(
            "Update: un 500 se informa como NetworkError",
            caida.Status == UpdateCheckStatus.NetworkError,
            Describir(caida));

        // Cabeceras obligatorias de la API de GitHub.
        var cabeceras = CrearEscenario(
            contador,
            raiz,
            "cabeceras",
            (_, _) => Task.FromResult(Respuesta(200, ReleaseJson("v1.1.0"))));
        var cabecerasResultado = Comprobar(cabeceras.Checker);
        check(
            "Update: la peticion usa el endpoint y las tres cabeceras exigidas",
            cabecerasResultado.Status == UpdateCheckStatus.UpdateAvailable &&
            string.Equals(
                cabeceras.Handler.LastUri?.AbsoluteUri,
                GitHubReleaseFeed.LatestReleaseUrl,
                StringComparison.Ordinal) &&
            string.Equals(
                cabeceras.Handler.LastUserAgent,
                GitHubReleaseFeed.UserAgent,
                StringComparison.Ordinal) &&
            string.Equals(
                cabeceras.Handler.LastAccept,
                GitHubReleaseFeed.ApiAccept,
                StringComparison.Ordinal) &&
            string.Equals(
                cabeceras.Handler.LastApiVersion,
                GitHubReleaseFeed.ApiVersion,
                StringComparison.Ordinal),
            $"{cabeceras.Handler.LastUri} | UA={cabeceras.Handler.LastUserAgent} | " +
            $"Accept={cabeceras.Handler.LastAccept} | Version={cabeceras.Handler.LastApiVersion}");

        // La marca de prerelease no decide, pero se conserva para la interfaz.
        var pre = ComprobarEscenario(
            contador,
            raiz,
            "prerelease",
            (_, _) => Task.FromResult(Respuesta(200, ReleaseJson("v1.0.0", prerelease: true))));
        check(
            "Update: la marca prerelease se conserva en ReleaseInfo",
            pre.Release is { IsPrerelease: true } &&
            pre.Status == UpdateCheckStatus.UpToDate,
            Describir(pre));

        // 304 sin cache: no hay nada que reutilizar.
        var sinCache304 = ComprobarEscenario(
            contador,
            raiz,
            "304-sin-cache",
            (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotModified)));
        check(
            "Update: un 304 sin cache da InvalidResponse (el 304 no trae cuerpo)",
            sinCache304.Status == UpdateCheckStatus.InvalidResponse,
            Describir(sinCache304));

        // 304 con cache: se reutiliza y se envia If-None-Match.
        var cache304 = new UpdateCache(Path.Combine(raiz, "304-con-cache.json"));
        cache304.Save(new CachedRelease
        {
            Release = new ReleaseInfo
            {
                Tag = "v1.1.0",
                Name = "Release v1.1.0",
                Notes = "Notas",
                ReleaseUrl = "https://example.invalid/v1.1.0",
                PublishedAt = new DateTimeOffset(2026, 11, 1, 10, 0, 0, TimeSpan.Zero),
                Assets = new[]
                {
                    new ReleaseAsset
                    {
                        Name = "RongoBoost-1.1.0-win-x64-framework-dependent-net10.zip",
                        Url = "https://github.com/rongorus1/RongoBoostGaming/releases/download/v1.1.0/fd.zip",
                        Size = 1_600_000,
                        Digest = "sha256:" + new string('a', 64),
                    },
                },
            },
            FetchedAt = DateTimeOffset.UtcNow,
            ETag = "\"etag-cache\"",
        });
        var handler304 = new FakeHandler(
            (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotModified)),
            contador.Sumar);
        var resultado304 = Comprobar(CrearComprobador(handler304, cache304));
        check(
            "Update: un 304 con cache reutiliza la release, sus assets y envia If-None-Match",
            resultado304.Status == UpdateCheckStatus.UpdateAvailable &&
            resultado304.Release is { Tag: "v1.1.0" } &&
            resultado304.Release.Assets.Count == 1 &&
            SelfUpdateService.CreatePlan(resultado304.Release, currentExe: null)?.AssetName ==
                "RongoBoost-1.1.0-win-x64-framework-dependent-net10.zip" &&
            string.Equals(handler304.LastIfNoneMatch, "\"etag-cache\"", StringComparison.Ordinal),
            $"{Describir(resultado304)} | If-None-Match={handler304.LastIfNoneMatch}");

        // CheckFresh: ignora ETag y cache. Es el camino del boton Actualizar,
        // que debe ver los assets recien subidos aunque la cache sea vieja.
        var cacheFresca = new UpdateCache(Path.Combine(raiz, "fresh-cache.json"));
        cacheFresca.Save(new CachedRelease
        {
            Release = new ReleaseInfo { Tag = "v1.2.0", Name = "Release v1.2.0" },
            FetchedAt = DateTimeOffset.UtcNow,
            ETag = "\"etag-fresco\"",
        });
        var handlerFresco = new FakeHandler(
            (_, _) => Task.FromResult(Respuesta(200, ReleaseJson("v1.4.0"))),
            contador.Sumar);
        var fresco = new UpdateChecker(
            new GitHubReleaseFeed(new HttpClient(handlerFresco), TimeSpan.FromSeconds(5)),
            VersionInstalada,
            cacheFresca)
            .CheckFreshAsync(CancellationToken.None)
            .GetAwaiter()
            .GetResult();
        check(
            "Update: CheckFresh ignora el ETag de la cache",
            fresco.Status == UpdateCheckStatus.UpdateAvailable &&
            fresco.Release is { Tag: "v1.4.0" } &&
            string.IsNullOrEmpty(handlerFresco.LastIfNoneMatch),
            $"{Describir(fresco)} | If-None-Match={handlerFresco.LastIfNoneMatch ?? "(null)"}");

        // CheckFresh sin ETag no reutiliza la cache si la red falla: el boton
        // Actualizar debe saber que no pudo comprobar, no fingir una release.
        var cacheFallo = new UpdateCache(Path.Combine(raiz, "fresh-fail.json"));
        cacheFallo.Save(new CachedRelease
        {
            Release = new ReleaseInfo { Tag = "v1.2.0", Name = "Release v1.2.0" },
            FetchedAt = DateTimeOffset.UtcNow,
            ETag = "\"etag-fallo\"",
        });
        var handlerFallo = new FakeHandler(
            (_, _) => Task.FromException<HttpResponseMessage>(
                new HttpRequestException("sin conexion (prueba)")),
            contador.Sumar);
        var frescoFallo = new UpdateChecker(
            new GitHubReleaseFeed(new HttpClient(handlerFallo), TimeSpan.FromSeconds(5)),
            VersionInstalada,
            cacheFallo)
            .CheckFreshAsync(CancellationToken.None)
            .GetAwaiter()
            .GetResult();
        check(
            "Update: CheckFresh no reutiliza la cache si falla la red",
            frescoFallo.Status == UpdateCheckStatus.NetworkError &&
            frescoFallo.Release is null,
            Describir(frescoFallo));

        // Fallo de red con cache reciente: NetworkError con la ultima conocida.
        var cacheReciente = new UpdateCache(Path.Combine(raiz, "red-cache-reciente.json"));
        cacheReciente.Save(new CachedRelease
        {
            Release = new ReleaseInfo { Tag = "v1.2.0", Name = "Release v1.2.0" },
            FetchedAt = DateTimeOffset.UtcNow,
            ETag = "\"etag-reciente\"",
        });
        var redConCache = ComprobarEscenario(
            contador,
            raiz,
            "red-cache-reciente-uso",
            (_, _) => Task.FromException<HttpResponseMessage>(
                new HttpRequestException("sin conexion (prueba)")),
            cache: cacheReciente);
        check(
            "Update: un fallo de red con cache reciente devuelve NetworkError y la ultima release",
            redConCache.Status == UpdateCheckStatus.NetworkError &&
            redConCache.Release is { Tag: "v1.2.0" } &&
            redConCache.Latest == new Version(1, 2, 0) &&
            redConCache.Detail.Contains("Ultima version conocida", StringComparison.Ordinal),
            Describir(redConCache));

        // Cache caducada: no se muestra como si fuera una comprobacion valida.
        var cacheVieja = new UpdateCache(Path.Combine(raiz, "red-cache-vieja.json"));
        cacheVieja.Save(new CachedRelease
        {
            Release = new ReleaseInfo { Tag = "v1.3.0", Name = "Release v1.3.0" },
            FetchedAt = DateTimeOffset.UtcNow.AddDays(-10),
            ETag = "\"etag-viejo\"",
        });
        var redSinCacheUtil = ComprobarEscenario(
            contador,
            raiz,
            "red-cache-vieja-uso",
            (_, _) => Task.FromException<HttpResponseMessage>(
                new HttpRequestException("sin conexion (prueba)")),
            cache: cacheVieja);
        check(
            "Update: una cache de mas de 7 dias no se usa como respaldo",
            redSinCacheUtil.Status == UpdateCheckStatus.NetworkError &&
            redSinCacheUtil.Release is null,
            Describir(redSinCacheUtil));

        // Timeout propio del feed (100 ms), sin tocar la red.
        var handlerLento = new FakeHandler(
            async (_, ct) =>
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, ct);
                throw new InvalidOperationException("no deberia llegar aqui");
            },
            contador.Sumar);
        var feedLento = new GitHubReleaseFeed(
            new HttpClient(handlerLento),
            TimeSpan.FromMilliseconds(100));
        var lento = new UpdateChecker(
            feedLento,
            VersionInstalada,
            new UpdateCache(Path.Combine(raiz, "timeout.json")))
            .CheckAsync(CancellationToken.None)
            .GetAwaiter()
            .GetResult();
        check(
            "Update: el timeout del feed se informa como NetworkError",
            lento.Status == UpdateCheckStatus.NetworkError &&
            lento.Detail.Contains("Tiempo de espera", StringComparison.Ordinal),
            Describir(lento));
    }

    // ---------------------------------------------------------------------
    // Cache en disco
    // ---------------------------------------------------------------------
    private static void ComprobarCache(Action<string, bool, string?> check, string raiz)
    {
        var ruta = Path.Combine(raiz, "cache", "update-cache.json");
        var cache = new UpdateCache(ruta);
        var publicado = new DateTimeOffset(2026, 11, 1, 10, 30, 0, TimeSpan.Zero);
        var copia = new CachedRelease
        {
            Release = new ReleaseInfo
            {
                Tag = "v1.4.2",
                Name = "RongoBoost 1.4.2",
                Notes = "Correcciones",
                ReleaseUrl = "https://github.com/rongorus1/RongoBoostGaming/releases/tag/v1.4.2",
                PublishedAt = publicado,
                IsPrerelease = false,
                Assets = new[]
                {
                    new ReleaseAsset
                    {
                        Name = "RongoBoost-1.4.2-win-x64-self-contained.zip",
                        Url = "https://github.com/rongorus1/RongoBoostGaming/releases/download/v1.4.2/sc.zip",
                        Size = 60_000_000,
                        Digest = "sha256:" + new string('b', 64),
                    },
                },
            },
            FetchedAt = new DateTimeOffset(2026, 11, 29, 18, 0, 0, TimeSpan.Zero),
            ETag = "\"etag-abc\"",
        };

        var guardado = cache.Save(copia);
        var leido = cache.Load();
        check(
            "Cache: escribe y relee la release con su ETag y su fecha",
            guardado &&
            leido is not null &&
            leido.Release.Tag == "v1.4.2" &&
            leido.Release.Name == copia.Release.Name &&
            leido.Release.Notes == copia.Release.Notes &&
            leido.Release.ReleaseUrl == copia.Release.ReleaseUrl &&
            leido.Release.PublishedAt == publicado &&
            leido.Release.IsPrerelease == copia.Release.IsPrerelease &&
            leido.Release.Assets.Count == 1 &&
            leido.Release.Assets[0].Name == "RongoBoost-1.4.2-win-x64-self-contained.zip" &&
            leido.Release.Assets[0].Url == copia.Release.Assets[0].Url &&
            leido.Release.Assets[0].Size == copia.Release.Assets[0].Size &&
            leido.Release.Assets[0].Digest == copia.Release.Assets[0].Digest &&
            leido.ETag == "\"etag-abc\"" &&
            leido.FetchedAt == copia.FetchedAt,
            leido is null ? "no se pudo releer" : $"{leido.Release.Tag} | {leido.ETag}");

        check(
            "Cache: la escritura es atomica y no deja archivos temporales",
            File.Exists(ruta) &&
            Directory.GetFiles(Path.GetDirectoryName(ruta)!, "*.tmp").Length == 0,
            string.Join(",", Directory.GetFiles(Path.GetDirectoryName(ruta)!, "*.tmp")));

        var ausente = new UpdateCache(Path.Combine(raiz, "cache", "no-existe.json")).Load();
        check(
            "Cache: un archivo ausente devuelve null sin lanzar",
            ausente is null,
            "habia una cache donde no debia");

        var rutaRota = Path.Combine(raiz, "cache", "roto.json");
        File.WriteAllText(rutaRota, "{ \"tag\": \"v1.0.0\", roto...", new UTF8Encoding(false));
        var roto = new UpdateCache(rutaRota).Load();
        check(
            "Cache: un archivo corrupto devuelve null sin lanzar",
            roto is null,
            roto is null ? null : roto.Release.Tag);

        var rutaSinTag = Path.Combine(raiz, "cache", "sin-tag.json");
        File.WriteAllText(
            rutaSinTag,
            "{\"etag\":\"x\",\"fetchedAt\":\"2026-11-29T18:00:00+00:00\"}",
            new UTF8Encoding(false));
        var sinTag = new UpdateCache(rutaSinTag).Load();
        check(
            "Cache: un JSON valido sin etiqueta se descarta",
            sinTag is null,
            sinTag is null ? null : sinTag.Release.Tag);

        var rutaFondo = Path.Combine(raiz, "a", "b", "c", "update-cache.json");
        var fondo = new UpdateCache(rutaFondo).Save(copia);
        check(
            "Cache: Save crea la carpeta que falta",
            fondo && File.Exists(rutaFondo),
            rutaFondo);

        check(
            "Cache: la ruta por defecto cuelga de RongoBoostApp",
            UpdateCache.DefaultPath.EndsWith(
                Path.Combine("RongoBoostApp", "update-cache.json"),
                StringComparison.OrdinalIgnoreCase),
            UpdateCache.DefaultPath);
    }

    // ---------------------------------------------------------------------
    // Utilidades de la suite
    // ---------------------------------------------------------------------

    // Crea un escenario aislado: manejador falso, cliente, feed y comprobador.
    private static Escenario CrearEscenario(
        ContadorSolicitudes contador,
        string raiz,
        string nombre,
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder,
        Version? actual = null,
        UpdateCache? cache = null)
    {
        var handler = new FakeHandler(responder, contador.Sumar);
        var cliente = new HttpClient(handler);
        var feed = new GitHubReleaseFeed(cliente, TimeSpan.FromSeconds(5));
        var comprobador = new UpdateChecker(
            feed,
            actual ?? VersionInstalada,
            cache ?? new UpdateCache(Path.Combine(raiz, nombre + ".json")));
        return new Escenario(comprobador, handler);
    }

    private static UpdateChecker CrearComprobador(FakeHandler handler, UpdateCache cache)
    {
        var feed = new GitHubReleaseFeed(new HttpClient(handler), TimeSpan.FromSeconds(5));
        return new UpdateChecker(feed, VersionInstalada, cache);
    }

    private static UpdateCheckResult ComprobarEscenario(
        ContadorSolicitudes contador,
        string raiz,
        string nombre,
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder,
        Version? actual = null,
        UpdateCache? cache = null)
    {
        var escenario = CrearEscenario(contador, raiz, nombre, responder, actual, cache);
        return Comprobar(escenario.Checker);
    }

    private static UpdateCheckResult Comprobar(UpdateChecker comprobador)
    {
        return comprobador.CheckAsync(CancellationToken.None).GetAwaiter().GetResult();
    }

    private static HttpResponseMessage Respuesta(int codigo, string cuerpo)
    {
        return new HttpResponseMessage((HttpStatusCode)codigo)
        {
            Content = new StringContent(cuerpo, Encoding.UTF8, "application/json"),
        };
    }

    // JSON minimo con la forma que devuelve GitHub para una release.
    private static string ReleaseJson(string tag, bool prerelease = false)
    {
        return "{"
            + $"\"tag_name\":\"{tag}\","
            + $"\"name\":\"RongoBoost {tag}\","
            + $"\"body\":\"Notas de la version {tag}\","
            + "\"html_url\":\"https://github.com/rongorus1/RongoBoostGaming/releases/tag/" + tag + "\","
            + "\"published_at\":\"2026-11-01T10:00:00Z\","
            + "\"draft\":false,"
            + "\"prerelease\":" + (prerelease ? "true" : "false")
            + "}";
    }

    private static string Describir(UpdateCheckResult resultado)
    {
        return $"{resultado.Status} | detail={resultado.Detail} | release={resultado.Release?.Tag ?? "(null)"}";
    }

    private static void BorrarCarpeta(string raiz)
    {
        try
        {
            if (Directory.Exists(raiz))
            {
                Directory.Delete(raiz, recursive: true);
            }
        }
        catch (Exception)
        {
            // Un residuo en %TEMP% no debe tumbar el SelfTest.
        }
    }

    // Contador compartido: cada solicitud atendida por un manejador falso suma
    // uno. Sirve para demostrar que la suite no hace peticiones reales.
    private sealed class ContadorSolicitudes
    {
        public int Total { get; private set; }

        public void Sumar()
        {
            Total++;
        }
    }

    private sealed record Escenario(UpdateChecker Checker, FakeHandler Handler);

    // Manejador HTTP falso: responde con lo que diga la funcion y guarda las
    // cabeceras de la ultima peticion para poder comprobarlas.
    private sealed class FakeHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _responder;
        private readonly Action _alEnviar;

        public FakeHandler(
            Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder,
            Action alEnviar)
        {
            _responder = responder;
            _alEnviar = alEnviar;
        }

        public int Calls { get; private set; }

        public Uri? LastUri { get; private set; }

        public string? LastUserAgent { get; private set; }

        public string? LastAccept { get; private set; }

        public string? LastApiVersion { get; private set; }

        public string? LastIfNoneMatch { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Calls++;
            _alEnviar();
            LastUri = request.RequestUri;
            LastUserAgent = LeerCabecera(request, "User-Agent");
            LastAccept = LeerCabecera(request, "Accept");
            LastApiVersion = LeerCabecera(request, "X-GitHub-Api-Version");
            LastIfNoneMatch = LeerCabecera(request, "If-None-Match");
            return _responder(request, cancellationToken);
        }

        private static string? LeerCabecera(HttpRequestMessage request, string nombre)
        {
            return request.Headers.TryGetValues(nombre, out var valores)
                ? string.Join(",", valores)
                : null;
        }
    }
}
