using System.Text;
using RongoBoost.Core.Settings;
using RongoBoost.Core.Updates;

namespace RongoBoost.SelfTest;

/// <summary>
/// Suite de la capa de ajustes y del contrato de actualizaciones sin interfaz:
/// <see cref="AppSettings"/>/<see cref="SettingsStore"/>,
/// <see cref="UpdateStartupPolicy"/> y <see cref="UpdateCheckCli"/>.
///
/// Todo se prueba sobre archivos temporales propios: nunca se toca
/// <c>%LOCALAPPDATA%</c> ni se sale a la red (el unico feed es un doble en
/// memoria). La suite vive en el SelfTest y no en la aplicacion porque el
/// proyecto de pruebas solo referencia Core.
/// </summary>
[SelfTestSuite]
public static class ShellSuite
{
    private static readonly Version Instalada = new(1, 0, 0);

    /// <inheritdoc />
    public static void Run(Action<string, bool, string?> check)
    {
        ArgumentNullException.ThrowIfNull(check);

        var raiz = Path.Combine(
            Path.GetTempPath(),
            "omega-shell-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(raiz);

        try
        {
            ComprobarAjustes(check, raiz);
            ComprobarPoliticaDeArranque(check);
            ComprobarContratoCli(check, raiz);
        }
        finally
        {
            BorrarArbol(raiz);
        }

        check(
            "Shell: el arbol temporal de la suite queda limpio",
            !Directory.Exists(raiz),
            raiz);
    }

    // ---------------------------------------------------------------------
    // Ajustes: AppSettings + SettingsStore
    // ---------------------------------------------------------------------
    private static void ComprobarAjustes(Action<string, bool, string?> check, string raiz)
    {
        var fabrica = AppSettings.Default;
        check(
            "Ajustes: por defecto se comprueba al iniciar y no hay version omitida",
            fabrica.CheckUpdatesOnStartup && fabrica.SkippedVersion is null,
            $"check={fabrica.CheckUpdatesOnStartup} skipped={fabrica.SkippedVersion ?? "(null)"}");

        check(
            "Ajustes: la ruta por defecto cuelga de RongoBoostApp",
            SettingsStore.DefaultPath.EndsWith(
                Path.Combine("RongoBoostApp", "settings.json"),
                StringComparison.OrdinalIgnoreCase),
            SettingsStore.DefaultPath);

        // Archivo ausente: valores de fabrica, sin lanzar.
        var sinArchivo = new SettingsStore(Path.Combine(raiz, "ausente", "settings.json")).Load();
        check(
            "Ajustes: un archivo ausente da los valores de fabrica sin lanzar",
            sinArchivo.CheckUpdatesOnStartup && sinArchivo.SkippedVersion is null,
            $"check={sinArchivo.CheckUpdatesOnStartup} skipped={sinArchivo.SkippedVersion ?? "(null)"}");

        // Ida y vuelta: ambos campos, incluido el "false" (que no debe
        // confundirse con el valor por defecto de bool).
        var rutaIda = Path.Combine(raiz, "ida", "settings.json");
        var almacenIda = new SettingsStore(rutaIda);
        var original = new AppSettings
        {
            CheckUpdatesOnStartup = false,
            SkippedVersion = "1.4.2",
        };
        var guardado = almacenIda.Save(original);
        var leido = almacenIda.Load();
        check(
            "Ajustes: ida y vuelta conserva la preferencia y la version omitida",
            guardado &&
            File.Exists(rutaIda) &&
            !leido.CheckUpdatesOnStartup &&
            string.Equals(leido.SkippedVersion, "1.4.2", StringComparison.Ordinal),
            $"guardado={guardado} check={leido.CheckUpdatesOnStartup} skipped={leido.SkippedVersion ?? "(null)"}");

        // JSON corrupto.
        var rutaRota = Path.Combine(raiz, "rota", "settings.json");
        Directory.CreateDirectory(Path.GetDirectoryName(rutaRota)!);
        File.WriteAllText(rutaRota, "{ \"checkUpdatesOnStartup\": false, roto...", Utf8SinBom());
        var rotos = new SettingsStore(rutaRota).Load();
        check(
            "Ajustes: un archivo corrupto da los valores de fabrica sin lanzar",
            rotos.CheckUpdatesOnStartup && rotos.SkippedVersion is null,
            $"check={rotos.CheckUpdatesOnStartup}");

        // Campo desconocido: el documento entero se rechaza (UnmappedMemberHandling),
        // no se aplica a medias.
        var rutaDesconocida = Path.Combine(raiz, "desconocida", "settings.json");
        Directory.CreateDirectory(Path.GetDirectoryName(rutaDesconocida)!);
        File.WriteAllText(
            rutaDesconocida,
            "{\"checkUpdatesOnStartup\":false,\"campoDesconocido\":123}",
            Utf8SinBom());
        var conCampoRaro = new SettingsStore(rutaDesconocida).Load();
        check(
            "Ajustes: un campo desconocido invalida el archivo y no se aplica a medias",
            conCampoRaro.CheckUpdatesOnStartup && conCampoRaro.SkippedVersion is null,
            $"check={conCampoRaro.CheckUpdatesOnStartup}");

        // Archivo vacio o solo espacios.
        var rutaVacia = Path.Combine(raiz, "vacia", "settings.json");
        Directory.CreateDirectory(Path.GetDirectoryName(rutaVacia)!);
        File.WriteAllText(rutaVacia, "   \r\n\t", Utf8SinBom());
        var vacios = new SettingsStore(rutaVacia).Load();
        check(
            "Ajustes: un archivo vacio da los valores de fabrica sin lanzar",
            vacios.CheckUpdatesOnStartup && vacios.SkippedVersion is null,
            $"check={vacios.CheckUpdatesOnStartup}");

        // Carpeta que no existe: Save la crea y lo escrito se relee igual.
        var rutaFondo = Path.Combine(raiz, "a", "b", "c", "settings.json");
        var almacenFondo = new SettingsStore(rutaFondo);
        var guardadoFondo = almacenFondo.Save(new AppSettings { CheckUpdatesOnStartup = true });
        var leidoFondo = almacenFondo.Load();
        check(
            "Ajustes: Save crea la carpeta que falta y el valor se relee",
            guardadoFondo &&
            File.Exists(rutaFondo) &&
            leidoFondo.CheckUpdatesOnStartup,
            $"guardado={guardadoFondo} existe={File.Exists(rutaFondo)}");

        // Sin permiso de escritura: el contrato es de mejor esfuerzo. El archivo
        // final de solo lectura hace fallar el reemplazo atomico; Save debe
        // devolver false y no lanzar, y el contenido anterior debe sobrevivir.
        var rutaBloqueada = Path.Combine(raiz, "bloqueada", "settings.json");
        Directory.CreateDirectory(Path.GetDirectoryName(rutaBloqueada)!);
        var almacenBloqueado = new SettingsStore(rutaBloqueada);
        almacenBloqueado.Save(new AppSettings { CheckUpdatesOnStartup = true });

        var lanzo = false;
        var guardadoBloqueado = true;
        try
        {
            File.SetAttributes(rutaBloqueada, FileAttributes.ReadOnly);
            guardadoBloqueado = almacenBloqueado.Save(new AppSettings
            {
                CheckUpdatesOnStartup = false,
                SkippedVersion = "9.9.9",
            });
        }
        catch (Exception)
        {
            lanzo = true;
        }
        finally
        {
            try
            {
                File.SetAttributes(rutaBloqueada, FileAttributes.Normal);
            }
            catch (Exception)
            {
                // La limpieza final tambien sabe quitar el atributo.
            }
        }

        check(
            "Ajustes: save sin permisos devuelve false y no lanza",
            !lanzo && !guardadoBloqueado,
            $"lanzo={lanzo} guardado={guardadoBloqueado}");
        check(
            "Ajustes: un guardado fallido no altera el archivo anterior",
            almacenBloqueado.Load() is { CheckUpdatesOnStartup: true, SkippedVersion: null },
            $"check={almacenBloqueado.Load().CheckUpdatesOnStartup}");
    }

    // ---------------------------------------------------------------------
    // UpdateStartupPolicy: matriz completa del aviso de arranque
    // ---------------------------------------------------------------------
    private static void ComprobarPoliticaDeArranque(Action<string, bool, string?> check)
    {
        var habilitado = new AppSettings();
        var deshabilitado = new AppSettings { CheckUpdatesOnStartup = false };

        check(
            "Politica: ShouldCheck refleja el ajuste del usuario",
            UpdateStartupPolicy.ShouldCheck(habilitado) && !UpdateStartupPolicy.ShouldCheck(deshabilitado),
            $"habilitado={UpdateStartupPolicy.ShouldCheck(habilitado)} " +
            $"deshabilitado={UpdateStartupPolicy.ShouldCheck(deshabilitado)}");

        var disponible = Resultado("v1.2.3", new Version(1, 2, 3));

        // El shell solo muestra el banner si se comprueba y la politica lo
        // permite: esa es la puerta real, no ShouldShowBanner por separado.
        check(
            "Politica: activada y version nueva muestra banner con la version",
            UpdateStartupPolicy.ShouldCheck(habilitado) &&
            UpdateStartupPolicy.ShouldShowBanner(disponible, habilitado) &&
            UpdateStartupPolicy.BannerText(disponible).Contains("v1.2.3", StringComparison.Ordinal),
            UpdateStartupPolicy.BannerText(disponible));

        check(
            "Politica: la version omitida (sin prefijo) no muestra banner",
            !UpdateStartupPolicy.ShouldShowBanner(
                disponible,
                habilitado with { SkippedVersion = "1.2.3" }),
            "banner visible con la version omitida");

        check(
            "Politica: la version omitida con prefijo V y otra caja tampoco muestra banner",
            !UpdateStartupPolicy.ShouldShowBanner(
                disponible,
                habilitado with { SkippedVersion = "V1.2.3" }) &&
            !UpdateStartupPolicy.ShouldShowBanner(
                disponible,
                habilitado with { SkippedVersion = " v1.2.3 " }),
            "banner visible con una variante de la version omitida");

        check(
            "Politica: con la comprobacion desactivada no hay banner",
            !(UpdateStartupPolicy.ShouldCheck(deshabilitado) &&
              UpdateStartupPolicy.ShouldShowBanner(disponible, deshabilitado)),
            "banner con la comprobacion desactivada");

        var alDia = Resultado("v1.0.0", Instalada, UpdateCheckStatus.UpToDate);
        check(
            "Politica: UpToDate no muestra banner",
            !UpdateStartupPolicy.ShouldShowBanner(alDia, habilitado),
            "banner con un resultado al dia");

        var sinRed = new UpdateCheckResult
        {
            Status = UpdateCheckStatus.NetworkError,
            Current = Instalada,
            Detail = "sin conexion (prueba)",
        };
        check(
            "Politica: NetworkError no muestra banner",
            !UpdateStartupPolicy.ShouldShowBanner(sinRed, habilitado),
            "banner con un fallo de red");

        var sinReleases = new UpdateCheckResult
        {
            Status = UpdateCheckStatus.NoReleases,
            Current = Instalada,
            Detail = "HTTP 404 (prueba)",
        };
        check(
            "Politica: NoReleases no muestra banner",
            !UpdateStartupPolicy.ShouldShowBanner(sinReleases, habilitado),
            "banner sin releases");

        var limitado = new UpdateCheckResult
        {
            Status = UpdateCheckStatus.RateLimited,
            Current = Instalada,
            Detail = "HTTP 429 (prueba)",
        };
        var ilegible = new UpdateCheckResult
        {
            Status = UpdateCheckStatus.InvalidResponse,
            Current = Instalada,
            Detail = "JSON roto (prueba)",
        };
        check(
            "Politica: RateLimited e InvalidResponse no muestran banner",
            !UpdateStartupPolicy.ShouldShowBanner(limitado, habilitado) &&
            !UpdateStartupPolicy.ShouldShowBanner(ilegible, habilitado),
            "banner con un resultado no utilizable");

        var sinVersion = new UpdateCheckResult
        {
            Status = UpdateCheckStatus.UpdateAvailable,
            Current = Instalada,
            Detail = "sin version (prueba)",
        };
        check(
            "Politica: sin version conocida no hay banner ni texto",
            !UpdateStartupPolicy.ShouldShowBanner(sinVersion, habilitado) &&
            UpdateStartupPolicy.BannerText(sinVersion).Length == 0,
            UpdateStartupPolicy.BannerText(sinVersion));

        var soloEtiqueta = new UpdateCheckResult
        {
            Status = UpdateCheckStatus.UpdateAvailable,
            Current = Instalada,
            Release = new ReleaseInfo { Tag = "v2.0.0" },
            Detail = "solo etiqueta (prueba)",
        };
        check(
            "Politica: la etiqueta de la release sirve cuando falta Latest",
            UpdateStartupPolicy.ShouldShowBanner(soloEtiqueta, habilitado) &&
            UpdateStartupPolicy.BannerText(soloEtiqueta).Contains("v2.0.0", StringComparison.Ordinal),
            UpdateStartupPolicy.BannerText(soloEtiqueta));

        var omitido = UpdateStartupPolicy.SkipVersion(habilitado, disponible);
        check(
            "Politica: SkipVersion guarda la version sin prefijo y conserva la preferencia",
            string.Equals(omitido.SkippedVersion, "1.2.3", StringComparison.Ordinal) &&
            omitido.CheckUpdatesOnStartup,
            omitido.SkippedVersion ?? "(null)");

        check(
            "Politica: cambiar la preferencia conserva la version omitida",
            UpdateStartupPolicy.WithCheckOnStartup(omitido, false) is
                { CheckUpdatesOnStartup: false, SkippedVersion: "1.2.3" } &&
            UpdateStartupPolicy.DisableChecks(omitido) is
                { CheckUpdatesOnStartup: false, SkippedVersion: "1.2.3" },
            "la version omitida se perdio al cambiar la preferencia");
    }

    // ---------------------------------------------------------------------
    // UpdateCheckCli: contrato del modo --check-updates
    // ---------------------------------------------------------------------
    private static void ComprobarContratoCli(Action<string, bool, string?> check, string raiz)
    {
        check(
            "CLI: IsRequest acepta exactamente el flag y nada mas",
            UpdateCheckCli.IsRequest(new[] { "--check-updates" }) &&
            !UpdateCheckCli.IsRequest(Array.Empty<string>()) &&
            !UpdateCheckCli.IsRequest(new[] { "--check-updates", "--check-updates" }) &&
            !UpdateCheckCli.IsRequest(new[] { "--check-updates", "--execute-plan", "p.json" }) &&
            !UpdateCheckCli.IsRequest(new[] { "--Check-Updates" }) &&
            !UpdateCheckCli.IsRequest(new[] { "--check-updates " }),
            "IsRequest acepta una combinacion que no deberia");

        var alDia = new UpdateCheckResult { Status = UpdateCheckStatus.UpToDate, Current = Instalada };
        var sinReleases = new UpdateCheckResult
        {
            Status = UpdateCheckStatus.NoReleases,
            Current = Instalada,
        };
        check(
            "CLI: ExitCodeFor da 0 al dia y sin releases",
            UpdateCheckCli.ExitCodeFor(alDia) == 0 && UpdateCheckCli.ExitCodeFor(sinReleases) == 0,
            $"{UpdateCheckCli.ExitCodeFor(alDia)} | {UpdateCheckCli.ExitCodeFor(sinReleases)}");

        var disponible = Resultado("v1.2.3", new Version(1, 2, 3));
        check(
            "CLI: ExitCodeFor da 5 con version nueva",
            UpdateCheckCli.ExitCodeFor(disponible) == 5,
            UpdateCheckCli.ExitCodeFor(disponible).ToString(System.Globalization.CultureInfo.InvariantCulture));

        var sinRed = new UpdateCheckResult { Status = UpdateCheckStatus.NetworkError };
        var limitado = new UpdateCheckResult { Status = UpdateCheckStatus.RateLimited };
        var ilegible = new UpdateCheckResult { Status = UpdateCheckStatus.InvalidResponse };
        check(
            "CLI: ExitCodeFor da 3 con cualquier fallo",
            UpdateCheckCli.ExitCodeFor(sinRed) == 3 &&
            UpdateCheckCli.ExitCodeFor(limitado) == 3 &&
            UpdateCheckCli.ExitCodeFor(ilegible) == 3,
            $"{UpdateCheckCli.ExitCodeFor(sinRed)} | {UpdateCheckCli.ExitCodeFor(limitado)} | " +
            $"{UpdateCheckCli.ExitCodeFor(ilegible)}");

        // Describe con el resultado mas pobre posible: sin version instalada,
        // sin release y sin detalle. No debe lanzar y debe seguir siendo util.
        string descripcionVacia;
        var lanzo = false;
        try
        {
            descripcionVacia = UpdateCheckCli.Describe(new UpdateCheckResult());
        }
        catch (Exception)
        {
            descripcionVacia = string.Empty;
            lanzo = true;
        }

        check(
            "CLI: Describe no lanza con un resultado incompleto",
            !lanzo && descripcionVacia.Contains("al día", StringComparison.Ordinal),
            lanzo ? "lanzo" : descripcionVacia);

        string descripcionNueva;
        try
        {
            descripcionNueva = UpdateCheckCli.Describe(new UpdateCheckResult
            {
                Status = UpdateCheckStatus.UpdateAvailable,
                Current = Instalada,
                Latest = new Version(1, 2, 3),
            });
        }
        catch (Exception)
        {
            descripcionNueva = string.Empty;
        }

        check(
            "CLI: Describe de una version nueva sin Release no lanza y dice la version",
            descripcionNueva.Contains("v1.2.3", StringComparison.Ordinal),
            descripcionNueva);

        var todosLosEstados = true;
        foreach (var estado in Enum.GetValues<UpdateCheckStatus>())
        {
            try
            {
                var linea = UpdateCheckCli.Describe(new UpdateCheckResult
                {
                    Status = estado,
                    Current = Instalada,
                });
                if (string.IsNullOrWhiteSpace(linea))
                {
                    todosLosEstados = false;
                }
            }
            catch (Exception)
            {
                todosLosEstados = false;
            }
        }

        check(
            "CLI: Describe cubre todos los estados sin lanzar y con texto",
            todosLosEstados,
            "alguna linea salio vacia o lanzo");

        // Run de punta a punta con un feed en memoria: sin red y con los tres
        // desenlaces del contrato.
        var salidaAlDia = Ejecutar(raiz, "al-dia", new FeedFalso(() => new ReleaseFetch
        {
            StatusCode = 200,
            Body = ReleaseJson("v1.0.0"),
        }));
        check(
            "CLI: Run con la misma version sale 0 y lo dice",
            salidaAlDia.Codigo == 0 &&
            salidaAlDia.Linea.Contains("al día", StringComparison.Ordinal),
            $"{salidaAlDia.Codigo} | {salidaAlDia.Linea}");

        var salidaNueva = Ejecutar(raiz, "nueva", new FeedFalso(() => new ReleaseFetch
        {
            StatusCode = 200,
            Body = ReleaseJson("v9.9.9"),
        }));
        check(
            "CLI: Run con una version nueva sale 5 y la nombra",
            salidaNueva.Codigo == 5 &&
            salidaNueva.Linea.Contains("v9.9.9", StringComparison.Ordinal),
            $"{salidaNueva.Codigo} | {salidaNueva.Linea}");

        var salidaError = Ejecutar(raiz, "error", new FeedFalso(() => new ReleaseFetch
        {
            StatusCode = 0,
            Error = "sin conexion (prueba)",
        }));
        check(
            "CLI: Run con un fallo de red sale 3 y no lanza",
            salidaError.Codigo == 3 &&
            salidaError.Linea.Contains("error", StringComparison.Ordinal),
            $"{salidaError.Codigo} | {salidaError.Linea}");
    }

    private static (int Codigo, string Linea) Ejecutar(string raiz, string nombre, FeedFalso feed)
    {
        var comprobador = new UpdateChecker(
            feed,
            Instalada,
            new UpdateCache(Path.Combine(raiz, nombre + ".json")));

        var salida = new StringWriter();
        var codigo = UpdateCheckCli.Run(comprobador, salida);
        return (codigo, salida.ToString().Trim());
    }

    // ---------------------------------------------------------------------
    // Utilidades de la suite
    // ---------------------------------------------------------------------

    private static UpdateCheckResult Resultado(
        string tag,
        Version latest,
        UpdateCheckStatus status = UpdateCheckStatus.UpdateAvailable)
    {
        return new UpdateCheckResult
        {
            Status = status,
            Current = Instalada,
            Latest = latest,
            Release = new ReleaseInfo
            {
                Tag = tag,
                Name = "Rongo Gaming Boost " + tag,
                ReleaseUrl = "https://example.invalid/releases/tag/" + tag,
            },
            Detail = "resultado de prueba",
        };
    }

    private static string ReleaseJson(string tag)
    {
        return "{"
            + $"\"tag_name\":\"{tag}\","
            + $"\"name\":\"Rongo Gaming Boost {tag}\","
            + "\"body\":\"Notas de prueba\","
            + "\"html_url\":\"https://example.invalid/releases/tag/" + tag + "\","
            + "\"published_at\":\"2026-11-01T10:00:00Z\","
            + "\"draft\":false,"
            + "\"prerelease\":false"
            + "}";
    }

    private static UTF8Encoding Utf8SinBom() => new(encoderShouldEmitUTF8Identifier: false);

    private static void BorrarArbol(string raiz)
    {
        try
        {
            if (!Directory.Exists(raiz))
            {
                return;
            }

            // Un archivo de solo lectura impide borrar su carpeta: se limpia el
            // atributo antes de intentarlo.
            foreach (var archivo in Directory.GetFiles(raiz, "*", SearchOption.AllDirectories))
            {
                try
                {
                    File.SetAttributes(archivo, FileAttributes.Normal);
                }
                catch (Exception)
                {
                    // Si no se puede, Directory.Delete lo informara y se ignora.
                }
            }

            Directory.Delete(raiz, recursive: true);
        }
        catch (Exception)
        {
            // Un residuo en %TEMP% no debe tumbar el SelfTest.
        }
    }

    // Feed en memoria: ninguna comprobacion de esta suite sale a la red.
    private sealed class FeedFalso : IReleaseFeed
    {
        private readonly Func<ReleaseFetch> _respuesta;

        public FeedFalso(Func<ReleaseFetch> respuesta)
        {
            _respuesta = respuesta;
        }

        public Task<ReleaseFetch> GetLatestAsync(CancellationToken ct)
        {
            return Task.FromResult(_respuesta());
        }
    }
}
