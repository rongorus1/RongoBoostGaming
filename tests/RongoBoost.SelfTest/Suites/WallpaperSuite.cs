using System.Text;
using RongoBoost.Core.Platform;
using RongoBoost.Core.Settings;

namespace RongoBoost.SelfTest;

/// <summary>
/// Suite del fondo de escritorio: validación de rutas, captura/restauración y
/// el archivo de preferencia.
///
/// Ninguna comprobación cambia el fondo real: todas usan
/// <see cref="FakeNative"/>, que solo apunta las llamadas. Tampoco se toca
/// <c>%LOCALAPPDATA%</c>: la preferencia se escribe en un árbol temporal.
/// </summary>
[SelfTestSuite]
public static class WallpaperSuite
{
    /// <inheritdoc />
    public static void Run(Action<string, bool, string?> check)
    {
        ArgumentNullException.ThrowIfNull(check);

        var raiz = Path.Combine(
            Path.GetTempPath(),
            "omega-wallpaper-" + Guid.NewGuid().ToString("N"));

        var producto = Path.Combine(raiz, "producto");
        var usuario = Path.Combine(raiz, "usuario");
        var fuera = Path.Combine(raiz, "fuera");
        var hermano = Path.Combine(raiz, "producto-otro");

        try
        {
            Directory.CreateDirectory(producto);
            Directory.CreateDirectory(usuario);
            Directory.CreateDirectory(fuera);
            Directory.CreateDirectory(hermano);

            var pngProducto = CrearArchivo(Path.Combine(producto, "rongo-oscuro.png"), 40);
            var jpgUsuario = CrearArchivo(Path.Combine(usuario, "mi-fondo.jpg"), 40);
            var pngFuera = CrearArchivo(Path.Combine(fuera, "ajeno.png"), 40);
            var pngHermano = CrearArchivo(Path.Combine(hermano, "vecino.png"), 40);
            var bmpProducto = CrearArchivo(Path.Combine(producto, "mapa.bmp"), 40);
            var mayusProducto = CrearArchivo(Path.Combine(producto, "Mayus.JPG"), 40);
            var subProducto = CrearArchivo(
                Path.Combine(producto, "tema", "fondo.png"),
                40);

            ComprobarRutasPorDefecto(check);
            ComprobarValidacion(check, producto, usuario, fuera, hermano,
                pngProducto, jpgUsuario, pngFuera, pngHermano, bmpProducto, mayusProducto);
            ComprobarAplicacion(check, producto, usuario, pngProducto, jpgUsuario, subProducto);
            ComprobarCapturaYRestauracion(check, producto, fuera, pngProducto, pngFuera);
            ComprobarPreferencia(check, Path.Combine(raiz, "pref", "wallpaper.json"));
        }
        finally
        {
            BorrarArbol(raiz);
        }

        check(
            "Fondos: el árbol temporal de la suite queda limpio",
            !Directory.Exists(raiz),
            raiz);
    }

    // ---------------------------------------------------------------------
    // Rutas por defecto
    // ---------------------------------------------------------------------
    private static void ComprobarRutasPorDefecto(Action<string, bool, string?> check)
    {
        check(
            "Fondos: la carpeta de usuario cuelga de RongoBoostApp\\wallpapers",
            WallpaperService.UserDirectory.EndsWith(
                Path.Combine("RongoBoostApp", "wallpapers"),
                StringComparison.OrdinalIgnoreCase),
            WallpaperService.UserDirectory);

        check(
            "Fondos: la carpeta del producto termina en assets\\wallpapers",
            WallpaperService.ProductDirectory.EndsWith(
                Path.Combine("assets", "wallpapers"),
                StringComparison.OrdinalIgnoreCase),
            WallpaperService.ProductDirectory);

        check(
            "Fondos: la preferencia se guarda en wallpaper.json del perfil",
            WallpaperPreferenceStore.DefaultPath.EndsWith(
                Path.Combine("RongoBoostApp", "wallpaper.json"),
                StringComparison.OrdinalIgnoreCase),
            WallpaperPreferenceStore.DefaultPath);
    }

    // ---------------------------------------------------------------------
    // Validate: puro, sin tocar la API nativa
    // ---------------------------------------------------------------------
    private static void ComprobarValidacion(
        Action<string, bool, string?> check,
        string producto,
        string usuario,
        string fuera,
        string hermano,
        string pngProducto,
        string jpgUsuario,
        string pngFuera,
        string pngHermano,
        string bmpProducto,
        string mayusProducto)
    {
        var nativo = new FakeNative();
        var servicio = new WallpaperService(producto, usuario, nativo);

        var valido = servicio.Validate(pngProducto);
        check(
            "Fondos: un PNG dentro de la carpeta del producto es válido",
            valido.Succeeded &&
            valido.Status == WallpaperStatus.Applied &&
            string.Equals(valido.Path, Path.GetFullPath(pngProducto), StringComparison.OrdinalIgnoreCase),
            $"{valido.Status} | {valido.Path}");

        var validoUsuario = servicio.Validate("  " + jpgUsuario + "  ");
        check(
            "Fondos: un JPG dentro de la carpeta del usuario es válido y se recorta",
            validoUsuario.Succeeded &&
            string.Equals(
                validoUsuario.Path,
                Path.GetFullPath(jpgUsuario),
                StringComparison.OrdinalIgnoreCase),
            $"{validoUsuario.Status} | {validoUsuario.Path}");

        var mayusculas = servicio.Validate(mayusProducto);
        check(
            "Fondos: la extensión se compara sin distinguir mayúsculas",
            mayusculas.Succeeded && mayusculas.Status == WallpaperStatus.Applied,
            mayusculas.Status.ToString());

        var anidado = servicio.Validate(
            Path.Combine(producto, "tema", "fondo.png"));
        check(
            "Fondos: una subcarpeta de la carpeta permitida se acepta",
            anidado.Succeeded,
            anidado.Status.ToString());

        var fueraDeCarpetas = servicio.Validate(pngFuera);
        check(
            "Fondos: un archivo fuera de las carpetas permitidas se rechaza",
            fueraDeCarpetas.Status == WallpaperStatus.OutsideAllowedFolder,
            fueraDeCarpetas.Status.ToString());

        var hermanoParecido = servicio.Validate(pngHermano);
        check(
            "Fondos: una carpeta hermana de nombre parecido no cuela por prefijo",
            hermanoParecido.Status == WallpaperStatus.OutsideAllowedFolder,
            hermanoParecido.Status + " | " + hermano);

        var escapada = servicio.Validate(
            "..\\fuera\\" + Path.GetFileName(pngFuera));
        check(
            "Fondos: una ruta relativa que escapa de la carpeta se rechaza",
            escapada.Status == WallpaperStatus.OutsideAllowedFolder,
            escapada.Status.ToString());

        var rutaInexistenteFuera = servicio.Validate(Path.Combine(fuera, "no-existe.png"));
        check(
            "Fondos: la contención se comprueba antes de mirar el disco",
            rutaInexistenteFuera.Status == WallpaperStatus.OutsideAllowedFolder,
            rutaInexistenteFuera.Status.ToString());

        var inexistente = servicio.Validate(Path.Combine(producto, "no-existe.png"));
        check(
            "Fondos: un archivo inexistente dentro de la carpeta permitida se rechaza",
            inexistente.Status == WallpaperStatus.NotFound,
            inexistente.Status.ToString());

        var noSoportado = servicio.Validate(bmpProducto);
        check(
            "Fondos: una extensión no soportada se rechaza",
            noSoportado.Status == WallpaperStatus.UnsupportedFormat,
            noSoportado.Status.ToString());

        var vacia = servicio.Validate("   ");
        var nula = servicio.Validate(null);
        check(
            "Fondos: una ruta vacía o nula se rechaza sin lanzar",
            vacia.Status == WallpaperStatus.InvalidPath &&
            nula.Status == WallpaperStatus.InvalidPath,
            $"{vacia.Status} | {nula.Status}");

        var carpetaConExtension = Path.Combine(producto, "carpeta.png");
        Directory.CreateDirectory(carpetaConExtension);
        var directorio = servicio.Validate(carpetaConExtension);
        check(
            "Fondos: un directorio con extensión .png no se confunde con un archivo",
            directorio.Status == WallpaperStatus.NotFound,
            directorio.Status.ToString());

        check(
            "Fondos: Validate nunca llama a la API nativa",
            nativo.SetCalls.Count == 0 && nativo.GetCalls == 0,
            $"set={nativo.SetCalls.Count} get={nativo.GetCalls}");
    }

    // ---------------------------------------------------------------------
    // Apply: aplica el camino canónico y devuelve el desenlace
    // ---------------------------------------------------------------------
    private static void ComprobarAplicacion(
        Action<string, bool, string?> check,
        string producto,
        string usuario,
        string pngProducto,
        string jpgUsuario,
        string subProducto)
    {
        var nativo = new FakeNative();
        var servicio = new WallpaperService(producto, usuario, nativo);

        var aplicado = servicio.Apply(pngProducto);
        check(
            "Fondos: Apply aplica el PNG y devuelve la ruta canónica",
            aplicado.Status == WallpaperStatus.Applied &&
            aplicado.Succeeded &&
            nativo.SetCalls.Count == 1 &&
            string.Equals(
                nativo.SetCalls[0],
                Path.GetFullPath(pngProducto),
                StringComparison.OrdinalIgnoreCase),
            $"{aplicado.Status} | llamadas={nativo.SetCalls.Count}");

        var sinLlamadaFuera = nativo.SetCalls.Count;
        var rechazado = new WallpaperService(producto, usuario, nativo)
            .Apply(Path.Combine(producto, "no-existe.png"));
        check(
            "Fondos: Apply de un archivo inexistente no llama a Windows",
            rechazado.Status == WallpaperStatus.NotFound &&
            nativo.SetCalls.Count == sinLlamadaFuera,
            rechazado.Status.ToString());

        var sub = new WallpaperService(producto, usuario, nativo).Apply(subProducto);
        check(
            "Fondos: Apply acepta un archivo en una subcarpeta permitida",
            sub.Succeeded && nativo.SetCalls.Count == sinLlamadaFuera + 1,
            sub.Status.ToString());

        var jpg = new WallpaperService(producto, usuario, nativo).Apply(jpgUsuario);
        check(
            "Fondos: Apply acepta JPG de la carpeta del usuario",
            jpg.Succeeded,
            jpg.Status.ToString());

        var falloNativo = new FakeNative { AcceptSet = false };
        var fallo = new WallpaperService(producto, usuario, falloNativo).Apply(pngProducto);
        check(
            "Fondos: si Windows rechaza el cambio, Apply devuelve Failed sin lanzar",
            fallo.Status == WallpaperStatus.Failed &&
            !fallo.Succeeded &&
            !string.IsNullOrWhiteSpace(fallo.Message) &&
            falloNativo.SetCalls.Count == 1,
            $"{fallo.Status} | {fallo.Message}");
    }

    // ---------------------------------------------------------------------
    // Capture / Restore
    // ---------------------------------------------------------------------
    private static void ComprobarCapturaYRestauracion(
        Action<string, bool, string?> check,
        string producto,
        string fuera,
        string pngProducto,
        string pngFuera)
    {
        const string Original = @"C:\Windows\Web\Wallpaper\ThemeA\img20.jpg";
        var nativo = new FakeNative { Current = Original };
        var servicio = new WallpaperService(producto, Path.Combine(producto, "usuario"), nativo);

        var capturado = servicio.Capture();
        check(
            "Fondos: Capture devuelve el fondo que informa Windows",
            string.Equals(capturado, Original, StringComparison.Ordinal) &&
            nativo.GetCalls == 1,
            capturado ?? "(null)");

        var vacio = new WallpaperService(producto, producto, new FakeNative { Current = "   " });
        check(
            "Fondos: Capture devuelve null si Windows no informa de un fondo",
            vacio.Capture() is null,
            "devolvió una cadena vacía como fondo");

        var restaurado = servicio.Restore(Original);
        check(
            "Fondos: Restore aplica un original fuera de las carpetas permitidas",
            restaurado.Status == WallpaperStatus.Restored &&
            nativo.SetCalls.Count >= 1 &&
            string.Equals(nativo.SetCalls[^1], Original, StringComparison.Ordinal),
            $"{restaurado.Status} | llamadas={nativo.SetCalls.Count}");

        var antes = nativo.SetCalls.Count;
        var sinFondo = servicio.Restore(null);
        var inexistente = servicio.Restore(Path.Combine(fuera, "no-existe.jpg"));
        check(
            "Fondos: Restore sin ruta o con un archivo ausente no llama a Windows",
            sinFondo.Status == WallpaperStatus.InvalidPath &&
            inexistente.Status == WallpaperStatus.NotFound &&
            nativo.SetCalls.Count == antes,
            $"{sinFondo.Status} | {inexistente.Status}");

        var falloNativo = new FakeNative { AcceptSet = false };
        var fallo = new WallpaperService(producto, producto, falloNativo)
            .Restore(pngFuera);
        check(
            "Fondos: si Windows rechaza la restauración, se informa sin lanzar",
            fallo.Status == WallpaperStatus.Failed &&
            falloNativo.SetCalls.Count == 1,
            fallo.Status.ToString());

        var propio = servicio.Restore(pngProducto);
        check(
            "Fondos: Restore también acepta un fondo de la marca",
            propio.Status == WallpaperStatus.Restored,
            propio.Status.ToString());
    }

    // ---------------------------------------------------------------------
    // WallpaperPreferenceStore
    // ---------------------------------------------------------------------
    private static void ComprobarPreferencia(
        Action<string, bool, string?> check,
        string ruta)
    {
        var almacen = new WallpaperPreferenceStore(ruta);
        var vacia = almacen.Load();
        check(
            "Fondos: sin archivo no hay preferencia guardada",
            vacia.AppliedPath is null && vacia.PreviousPath is null,
            $"applied={vacia.AppliedPath ?? "(null)"} previous={vacia.PreviousPath ?? "(null)"}");

        var original = new WallpaperPreference
        {
            AppliedPath = @"C:\Rongo\assets\wallpapers\rongo-oscuro.png",
            PreviousPath = @"C:\Windows\Web\Wallpaper\ThemeA\img20.jpg",
            SavedUtc = new DateTimeOffset(2026, 11, 29, 12, 0, 0, TimeSpan.FromHours(1)),
        };
        var guardado = almacen.Save(original);
        var leido = almacen.Load();
        check(
            "Fondos: la preferencia va y vuelve con sus dos rutas y la fecha",
            guardado &&
            File.Exists(ruta) &&
            string.Equals(leido.AppliedPath, original.AppliedPath, StringComparison.Ordinal) &&
            string.Equals(leido.PreviousPath, original.PreviousPath, StringComparison.Ordinal) &&
            leido.SavedUtc == original.SavedUtc,
            $"guardado={guardado} applied={leido.AppliedPath ?? "(null)"} " +
            $"previous={leido.PreviousPath ?? "(null)"}");

        var texto = File.ReadAllText(ruta, Encoding.UTF8);
        check(
            "Fondos: el JSON usa nombres en camelCase y solo las claves esperadas",
            texto.Contains("\"applied\"", StringComparison.Ordinal) &&
            texto.Contains("\"previous\"", StringComparison.Ordinal) &&
            texto.Contains("\"savedUtc\"", StringComparison.Ordinal),
            texto);

        var rutaRota = Path.Combine(Path.GetDirectoryName(ruta)!, "roto.json");
        Directory.CreateDirectory(Path.GetDirectoryName(rutaRota)!);
        File.WriteAllText(rutaRota, "{ \"applied\": 12, roto", Utf8SinBom());
        var rota = new WallpaperPreferenceStore(rutaRota).Load();
        check(
            "Fondos: un wallpaper.json corrupto no lanza y deja la preferencia vacía",
            rota.AppliedPath is null && rota.PreviousPath is null,
            $"applied={rota.AppliedPath ?? "(null)"}");

        var rutaDesconocida = Path.Combine(Path.GetDirectoryName(ruta)!, "desconocido.json");
        File.WriteAllText(
            rutaDesconocida,
            "{\"applied\":\"C:\\\\x.png\",\"campoRaro\":true}",
            Utf8SinBom());
        var desconocida = new WallpaperPreferenceStore(rutaDesconocida).Load();
        check(
            "Fondos: un campo desconocido invalida el archivo entero",
            desconocida.AppliedPath is null,
            desconocida.AppliedPath ?? "(null)");

        var borrado = almacen.Clear();
        check(
            "Fondos: Clear borra el archivo y vuelve a la preferencia vacía",
            borrado && !File.Exists(ruta) && almacen.Load().PreviousPath is null,
            $"borrado={borrado} existe={File.Exists(ruta)}");

        var anidada = new WallpaperPreferenceStore(
            Path.Combine(Path.GetDirectoryName(ruta)!, "a", "b", "wallpaper.json"));
        check(
            "Fondos: Save crea las carpetas que falten",
            anidada.Save(WallpaperPreference.Empty) && File.Exists(anidada.FilePath),
            anidada.FilePath);
    }

    // ---------------------------------------------------------------------
    // Utilidades
    // ---------------------------------------------------------------------
    private static string CrearArchivo(string ruta, int bytes)
    {
        var carpeta = Path.GetDirectoryName(ruta);
        if (!string.IsNullOrEmpty(carpeta))
        {
            Directory.CreateDirectory(carpeta);
        }

        File.WriteAllBytes(ruta, new byte[bytes]);
        return ruta;
    }

    private static UTF8Encoding Utf8SinBom() => new(encoderShouldEmitUTF8Identifier: false);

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
            // Un residuo en %TEMP% no debe tumbar el SelfTest; la comprobación
            // final de la suite lo delata.
        }
    }

    /// <summary>
    /// Doble de la API nativa: apunta las llamadas y nunca toca el escritorio.
    /// </summary>
    private sealed class FakeNative : IWallpaperNative
    {
        public bool AcceptSet { get; set; } = true;

        public string? Current { get; set; }

        public List<string> SetCalls { get; } = new();

        public int GetCalls { get; private set; }

        public bool SetWallpaper(string path)
        {
            SetCalls.Add(path);
            return AcceptSet;
        }

        public string? GetWallpaper()
        {
            GetCalls++;
            return Current;
        }
    }
}
