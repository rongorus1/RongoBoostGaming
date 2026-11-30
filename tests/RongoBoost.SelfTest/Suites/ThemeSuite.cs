using System.Text;
using RongoBoost.Core.Settings;

namespace RongoBoost.SelfTest;

/// <summary>
/// Suite del ajuste de tema (<see cref="AppSettings.ThemeMode"/> y su
/// persistencia en <see cref="SettingsStore"/>).
///
/// Solo cubre Core: el cambio en caliente vive en la aplicacion WPF y necesita
/// una ventana real. Aqui se fija el contrato que hace posible ese cambio:
/// valor de fabrica oscuro, ida y vuelta del modo claro y caida segura a
/// oscuro ante valores desconocidos, archivos corruptos o campos de mas.
/// Todo se prueba sobre archivos temporales propios; nunca se toca el perfil
/// del usuario.
/// </summary>
[SelfTestSuite]
public static class ThemeSuite
{
    /// <inheritdoc />
    public static void Run(Action<string, bool, string?> check)
    {
        ArgumentNullException.ThrowIfNull(check);

        var raiz = Path.Combine(
            Path.GetTempPath(),
            "omega-theme-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(raiz);

        try
        {
            ComprobarValoresDeFabrica(check);
            ComprobarIdaYVuelta(check, raiz);
            ComprobarValorInvalido(check, raiz);
            ComprobarArchivoCorrupto(check, raiz);
            ComprobarCampoDesconocido(check, raiz);
        }
        finally
        {
            BorrarArbol(raiz);
        }

        check(
            "Tema: el arbol temporal de la suite queda limpio",
            !Directory.Exists(raiz),
            raiz);
    }

    private static void ComprobarValoresDeFabrica(Action<string, bool, string?> check)
    {
        var fabrica = new AppSettings();
        check(
            "Tema: AppSettings nace en modo oscuro",
            string.Equals(fabrica.ThemeMode, AppSettings.DarkTheme, StringComparison.Ordinal) &&
            string.Equals(AppSettings.Default.ThemeMode, "Dark", StringComparison.Ordinal),
            $"theme={fabrica.ThemeMode} default={AppSettings.Default.ThemeMode}");

        check(
            "Tema: solo Light (sin distinguir mayusculas) deja de ser oscuro",
            AppSettings.NormalizeThemeMode(null) == AppSettings.DarkTheme &&
            AppSettings.NormalizeThemeMode(string.Empty) == AppSettings.DarkTheme &&
            AppSettings.NormalizeThemeMode("Light") == AppSettings.LightTheme &&
            AppSettings.NormalizeThemeMode("  light  ") == AppSettings.LightTheme &&
            AppSettings.NormalizeThemeMode("Dark") == AppSettings.DarkTheme &&
            AppSettings.NormalizeThemeMode("Sepia") == AppSettings.DarkTheme,
            "normalizacion inesperada");
    }

    private static void ComprobarIdaYVuelta(Action<string, bool, string?> check, string raiz)
    {
        var ruta = Path.Combine(raiz, "ida", "settings.json");
        var almacen = new SettingsStore(ruta);

        var guardado = almacen.Save(new AppSettings
        {
            CheckUpdatesOnStartup = false,
            SkippedVersion = "1.4.2",
            ThemeMode = AppSettings.LightTheme,
        });
        var leido = almacen.Load();
        check(
            "Tema: ida y vuelta conserva el modo claro sin perder otros ajustes",
            guardado &&
            string.Equals(leido.ThemeMode, AppSettings.LightTheme, StringComparison.Ordinal) &&
            !leido.CheckUpdatesOnStartup &&
            string.Equals(leido.SkippedVersion, "1.4.2", StringComparison.Ordinal),
            $"guardado={guardado} theme={leido.ThemeMode} check={leido.CheckUpdatesOnStartup}");

        var json = File.Exists(ruta) ? File.ReadAllText(ruta, Encoding.UTF8) : string.Empty;
        check(
            "Tema: el archivo guarda el campo themeMode con el nombre esperado",
            json.Contains("\"themeMode\": \"Light\"", StringComparison.Ordinal),
            json);

        var vuelta = almacen.Load() with { ThemeMode = AppSettings.DarkTheme };
        var guardadoVuelta = almacen.Save(vuelta);
        var releido = almacen.Load();
        check(
            "Tema: se puede volver al modo oscuro y el archivo lo refleja",
            guardadoVuelta &&
            string.Equals(releido.ThemeMode, AppSettings.DarkTheme, StringComparison.Ordinal),
            $"guardado={guardadoVuelta} theme={releido.ThemeMode}");
    }

    private static void ComprobarValorInvalido(Action<string, bool, string?> check, string raiz)
    {
        // Valor conocido por el JSON pero no por el producto: se guarda tal
        // cual llega (el archivo lo escribio otro), y al leer cae a oscuro.
        var ruta = Path.Combine(raiz, "invalido", "settings.json");
        Directory.CreateDirectory(Path.GetDirectoryName(ruta)!);
        File.WriteAllText(
            ruta,
            "{\"checkUpdatesOnStartup\":false,\"themeMode\":\"Sepia\"}",
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

        var leido = new SettingsStore(ruta).Load();
        check(
            "Tema: un valor desconocido persistido se lee como oscuro sin lanzar",
            string.Equals(leido.ThemeMode, AppSettings.DarkTheme, StringComparison.Ordinal) &&
            !leido.CheckUpdatesOnStartup,
            $"theme={leido.ThemeMode}");

        // Al guardar tambien se normaliza: un AppSettings construido a mano con
        // un modo raro no llega al disco.
        var rutaGuardado = Path.Combine(raiz, "invalido-guardado", "settings.json");
        var almacen = new SettingsStore(rutaGuardado);
        var guardado = almacen.Save(new AppSettings { ThemeMode = "Sepia" });
        var json = File.Exists(rutaGuardado)
            ? File.ReadAllText(rutaGuardado, Encoding.UTF8)
            : string.Empty;
        check(
            "Tema: al guardar, un modo desconocido se normaliza a oscuro",
            guardado &&
            json.Contains("\"themeMode\": \"Dark\"", StringComparison.Ordinal) &&
            string.Equals(almacen.Load().ThemeMode, AppSettings.DarkTheme, StringComparison.Ordinal),
            json);
    }

    private static void ComprobarArchivoCorrupto(Action<string, bool, string?> check, string raiz)
    {
        var ruta = Path.Combine(raiz, "roto", "settings.json");
        Directory.CreateDirectory(Path.GetDirectoryName(ruta)!);
        File.WriteAllText(
            ruta,
            "{\"themeMode\":\"Light\", roto...",
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

        var leido = new SettingsStore(ruta).Load();
        check(
            "Tema: un archivo corrupto arranca en oscuro sin lanzar",
            string.Equals(leido.ThemeMode, AppSettings.DarkTheme, StringComparison.Ordinal) &&
            leido.CheckUpdatesOnStartup,
            $"theme={leido.ThemeMode}");
    }

    private static void ComprobarCampoDesconocido(Action<string, bool, string?> check, string raiz)
    {
        var ruta = Path.Combine(raiz, "desconocido", "settings.json");
        Directory.CreateDirectory(Path.GetDirectoryName(ruta)!);
        File.WriteAllText(
            ruta,
            "{\"themeMode\":\"Light\",\"campoDesconocido\":123}",
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

        var leido = new SettingsStore(ruta).Load();
        check(
            "Tema: un campo desconocido invalida el archivo entero, no solo su valor",
            string.Equals(leido.ThemeMode, AppSettings.DarkTheme, StringComparison.Ordinal) &&
            leido.CheckUpdatesOnStartup,
            $"theme={leido.ThemeMode}");
    }

    private static void BorrarArbol(string raiz)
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
}
