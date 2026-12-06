using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;

namespace RongoBoost.Core.Updates;

/// <summary>Resultado de preparar una actualizacion.</summary>
public enum SelfUpdateStatus
{
    /// <summary>Ya esta todo listo para reiniciar.</summary>
    Ready,

    /// <summary>La release no trae el ZIP de esta variante.</summary>
    NoAsset,

    /// <summary>Fallo de red o de escritura al descargar.</summary>
    DownloadFailed,

    /// <summary>El SHA-256 del ZIP no coincide con SHA256SUMS.txt.</summary>
    ChecksumMismatch,

    /// <summary>El ZIP no se pudo descomprimir o no trae el ejecutable.</summary>
    ExtractFailed,

    /// <summary>No se pudo reemplazar el ejecutable en disco.</summary>
    ApplyFailed,
}

/// <summary>Plan de actualizacion: que ZIP y que lista de sumas, de la release.</summary>
public sealed record SelfUpdatePlan(
    string AssetName,
    string AssetUrl,
    string ChecksumsUrl,
    string Variant,
    string Digest = "");

/// <summary>Resultado de descargar y preparar la actualizacion.</summary>
public sealed record SelfUpdateDownload(
    SelfUpdateStatus Status,
    string? ExePath = null,
    string? AssetsDirectory = null,
    string Detail = "")
{
    /// <summary>True si el ejecutable nuevo esta listo para aplicarse.</summary>
    public bool Ready => Status == SelfUpdateStatus.Ready;
}

/// <summary>
/// Autoactualizacion desde la propia release de GitHub: elige el ZIP de la
/// variante instalada, lo descarga, comprueba su SHA-256 contra
/// <c>SHA256SUMS.txt</c>, lo descomprime y sustituye el ejecutable en marcha
/// (renombrarlo esta permitido en Windows) para arrancar el nuevo.
///
/// No hay servidor propio: las URLs salen del JSON de la release.
/// </summary>
public static class SelfUpdateService
{
    /// <summary>Sufijo del ZIP que no necesita .NET instalado.</summary>
    public const string SelfContainedSuffix = "self-contained.zip";

    /// <summary>
    /// Sufijo del ZIP que requiere .NET 10 Desktop. Lleva la version en el
    /// nombre a proposito: un cliente antiguo (1.6 o anterior, sobre .NET 8) no
    /// lo reconocera y no lo instalara, evitando quedarse sin arranque.
    /// </summary>
    public const string FrameworkDependentSuffix = "framework-dependent-net10.zip";

    /// <summary>Nombre de la lista de sumas publicada junto a los ZIP.</summary>
    public const string ChecksumsName = "SHA256SUMS.txt";

    /// <summary>Un ejecutable por encima de este tamano se considera self-contained.</summary>
    public const long SelfContainedThreshold = 20L * 1024 * 1024;

    /// <summary>
    /// Carpeta de descarga y extraccion. Vive bajo LocalAppData del usuario y
    /// el reemplazo solo se acepta desde aqui.
    /// </summary>
    public static string DefaultStagingRoot => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "RongoBoostApp",
        "update",
        "staging");

    // Solo GitHub sirve la actualizacion. Los assets publicados redirigen a
    // release-assets/objects, y el JSON de la release sale de api.github.com.
    private static readonly string[] AllowedUpdateHosts =
    {
        "github.com",
        "api.github.com",
        "objects.githubusercontent.com",
        "release-assets.githubusercontent.com",
    };

    // Nombres de dispositivo reservados por Windows: "CON", "NUL", "COM1"...
    // tambien con extension. Un asset con ese nombre apuntaria a un dispositivo
    // al construir la ruta de staging.
    private static readonly HashSet<string> ReservedDeviceNames = new(
        StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    /// <summary>
    /// True si el nombre del asset es un nombre de archivo simple: sin rutas,
    /// sin separadores, sin caracteres invalidos y sin "." / "..". El nombre
    /// viene del JSON de la release y se usa para construir una ruta de disco.
    /// </summary>
    public static bool IsSafeAssetName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || name is "." or "..")
        {
            return false;
        }

        if (!name.Equals(name.Trim(), StringComparison.Ordinal) ||
            name.EndsWith('.'))
        {
            return false;
        }

        if (name.Contains('/') || name.Contains('\\') ||
            name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            return false;
        }

        var baseName = name.Split('.')[0];
        if (ReservedDeviceNames.Contains(baseName))
        {
            return false;
        }

        return name.Equals(Path.GetFileName(name), StringComparison.Ordinal);
    }

    /// <summary>
    /// True si la URL de descarga es HTTPS, sin credenciales ni puerto raro y
    /// de un host de GitHub. Los assets de github.com deben colgar del
    /// repositorio del producto: una release comprometida no puede desviar la
    /// descarga a otro repositorio ni a un dominio ajeno.
    /// </summary>
    public static bool IsAllowedDownloadUrl(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            !uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) ||
            !uri.IsDefaultPort ||
            !string.IsNullOrEmpty(uri.UserInfo))
        {
            return false;
        }

        if (!AllowedUpdateHosts.Any(host =>
                uri.Host.Equals(host, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        if (uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase))
        {
            return uri.AbsolutePath.StartsWith(
                "/" + GitHubReleaseFeed.RepositorySlug + "/",
                StringComparison.OrdinalIgnoreCase);
        }

        if (uri.Host.Equals("api.github.com", StringComparison.OrdinalIgnoreCase))
        {
            return uri.AbsolutePath.StartsWith(
                "/repos/" + GitHubReleaseFeed.RepositorySlug + "/",
                StringComparison.OrdinalIgnoreCase);
        }

        // release-assets y objects usan rutas opacas propias de GitHub.
        return true;
    }

    /// <summary>
    /// True si el ejecutable parece self-contained por su tamano. La variante
    /// framework-dependent ronda 1 MB y la self-contained supera 100 MB.
    /// </summary>
    public static bool LooksSelfContained(string? exePath)
    {
        try
        {
            return !string.IsNullOrWhiteSpace(exePath) &&
                   File.Exists(exePath) &&
                   new FileInfo(exePath).Length > SelfContainedThreshold;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    /// Elige el ZIP de la variante instalada y la lista de sumas. Devuelve null
    /// si la release no publica alguno de los dos.
    /// </summary>
    public static SelfUpdatePlan? CreatePlan(ReleaseInfo release, string? currentExe)
    {
        ArgumentNullException.ThrowIfNull(release);

        var variant = LooksSelfContained(currentExe)
            ? SelfContainedSuffix
            : FrameworkDependentSuffix;

        var asset = release.Assets.FirstOrDefault(item =>
            item.Name.EndsWith(variant, StringComparison.OrdinalIgnoreCase));
        var sums = release.Assets.FirstOrDefault(item =>
            string.Equals(item.Name, ChecksumsName, StringComparison.OrdinalIgnoreCase));

        if (asset is null || string.IsNullOrWhiteSpace(asset.Url) ||
            !IsSafeAssetName(asset.Name))
        {
            return null;
        }

        var digest = asset.Digest?.Trim() ?? string.Empty;
        var hasDigest = digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase);

        // Hace falta al menos una via de verificacion: el digest de GitHub o la
        // lista de sumas publicada junto al ZIP.
        if (sums is null && !hasDigest)
        {
            return null;
        }

        return new SelfUpdatePlan(asset.Name, asset.Url, sums?.Url ?? string.Empty, variant, digest);
    }

    /// <summary>
    /// Descarga el ZIP y las sumas, verifica el SHA-256 y lo descomprime. No
    /// lanza: cualquier fallo se devuelve como estado.
    /// </summary>
    public static async Task<SelfUpdateDownload> DownloadAsync(
        SelfUpdatePlan plan,
        string stagingRoot,
        IProgress<double>? progress,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(plan);

        if (!IsAllowedDownloadUrl(plan.AssetUrl) ||
            (!string.IsNullOrWhiteSpace(plan.ChecksumsUrl) &&
             !IsAllowedDownloadUrl(plan.ChecksumsUrl)))
        {
            return new SelfUpdateDownload(
                SelfUpdateStatus.DownloadFailed,
                Detail: "La release apunta a una URL de descarga no permitida.");
        }

        if (!IsSafeAssetName(plan.AssetName))
        {
            return new SelfUpdateDownload(
                SelfUpdateStatus.DownloadFailed,
                Detail: "El nombre del asset de la release no es valido.");
        }

        var zipPath = Path.Combine(stagingRoot, plan.AssetName);
        try
        {
            Directory.CreateDirectory(stagingRoot);
            if (File.Exists(zipPath))
            {
                File.Delete(zipPath);
            }
        }
        catch (Exception ex)
        {
            return new SelfUpdateDownload(SelfUpdateStatus.DownloadFailed, Detail: ex.Message);
        }

        using var handler = new HttpClientHandler { AllowAutoRedirect = false };
        using var http = new HttpClient(handler) { Timeout = TimeSpan.FromMinutes(15) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("RongoBoost-SelfUpdate/1.0");

        try
        {
            using var response = await GetWithAllowedRedirectsAsync(http, plan.AssetUrl, ct)
                .ConfigureAwait(false);
            if (response is null)
            {
                return new SelfUpdateDownload(
                    SelfUpdateStatus.DownloadFailed,
                    Detail: "La descarga redirige a una URL no permitida.");
            }

            if (!response.IsSuccessStatusCode)
            {
                return new SelfUpdateDownload(
                    SelfUpdateStatus.DownloadFailed,
                    Detail: $"El servidor respondio {(int)response.StatusCode}.");
            }

            var total = response.Content.Headers.ContentLength ?? 0;
            await using (var source = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))
            await using (var target = File.Create(zipPath))
            {
                var buffer = new byte[81920];
                long read = 0;
                int chunk;
                while ((chunk = await source.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
                {
                    await target.WriteAsync(buffer.AsMemory(0, chunk), ct).ConfigureAwait(false);
                    read += chunk;
                    if (total > 0)
                    {
                        progress?.Report(Math.Min(100d, read * 100d / total));
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
            return new SelfUpdateDownload(SelfUpdateStatus.DownloadFailed, Detail: "Descarga cancelada.");
        }
        catch (Exception ex)
        {
            return new SelfUpdateDownload(SelfUpdateStatus.DownloadFailed, Detail: ex.Message);
        }

        var verified = true;
        if (string.IsNullOrWhiteSpace(plan.Digest))
        {
            string checksums;
            try
            {
                using var sumsResponse = await GetWithAllowedRedirectsAsync(
                        http, plan.ChecksumsUrl, ct)
                    .ConfigureAwait(false);
                if (sumsResponse is null || !sumsResponse.IsSuccessStatusCode)
                {
                    return new SelfUpdateDownload(
                        SelfUpdateStatus.DownloadFailed,
                        Detail: "No se pudo descargar la lista de sumas.");
                }

                checksums = await sumsResponse.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                return new SelfUpdateDownload(SelfUpdateStatus.DownloadFailed, Detail: ex.Message);
            }

            verified = VerifyChecksum(checksums, plan.AssetName, zipPath);
        }
        else
        {
            // GitHub calcula el digest al subir el asset y no cambia: es la via
            // preferente. La lista de sumas queda como respaldo.
            verified = VerifyDigest(plan.Digest, zipPath);
        }

        if (!verified)
        {
            return new SelfUpdateDownload(
                SelfUpdateStatus.ChecksumMismatch,
                Detail: "El SHA-256 del ZIP no coincide con el publicado.");
        }

        var extractRoot = Path.Combine(stagingRoot, "extract");
        try
        {
            if (Directory.Exists(extractRoot))
            {
                Directory.Delete(extractRoot, recursive: true);
            }

            ZipFile.ExtractToDirectory(zipPath, extractRoot, overwriteFiles: true);

            var exe = Directory
                .EnumerateFiles(extractRoot, "*.exe", SearchOption.TopDirectoryOnly)
                .FirstOrDefault();
            if (exe is null)
            {
                return new SelfUpdateDownload(
                    SelfUpdateStatus.ExtractFailed,
                    Detail: "El ZIP no contiene el ejecutable.");
            }

            var assets = Path.Combine(extractRoot, "assets");
            return new SelfUpdateDownload(
                SelfUpdateStatus.Ready,
                ExePath: exe,
                AssetsDirectory: Directory.Exists(assets) ? assets : null,
                Detail: "Descarga verificada.");
        }
        catch (Exception ex)
        {
            return new SelfUpdateDownload(SelfUpdateStatus.ExtractFailed, Detail: ex.Message);
        }
    }

    /// <summary>
    /// Sustituye el ejecutable en marcha por el descargado y arranca el nuevo.
    /// El proceso actual debe cerrarse justo despues. Si algo falla, intenta
    /// dejar el ejecutable anterior en su sitio.
    /// </summary>
    public static bool ApplyAndRestart(string stagedExe, string? stagedAssets, string currentExe)
    {
        if (string.IsNullOrWhiteSpace(stagedExe) || !File.Exists(stagedExe) ||
            string.IsNullOrWhiteSpace(currentExe) || !File.Exists(currentExe))
        {
            return false;
        }

        // Defensa en profundidad: el ejecutable a instalar debe venir de
        // nuestra carpeta de descarga, no de una ruta cualquiera.
        if (!IsUnderDirectory(DefaultStagingRoot, stagedExe) ||
            (!string.IsNullOrWhiteSpace(stagedAssets) &&
             !IsUnderDirectory(DefaultStagingRoot, stagedAssets)))
        {
            return false;
        }

        var backup = currentExe + ".old";
        var moved = false;
        try
        {
            if (File.Exists(backup))
            {
                File.Delete(backup);
            }

            File.Move(currentExe, backup);
            moved = true;
            File.Copy(stagedExe, currentExe, overwrite: false);

            if (!string.IsNullOrWhiteSpace(stagedAssets) && Directory.Exists(stagedAssets))
            {
                CopyDirectory(stagedAssets, Path.Combine(Path.GetDirectoryName(currentExe) ?? ".", "assets"));
            }

            Process.Start(new ProcessStartInfo(currentExe)
            {
                UseShellExecute = true,
                WorkingDirectory = Path.GetDirectoryName(currentExe) ?? ".",
            });
            return true;
        }
        catch (Exception)
        {
            if (moved && !File.Exists(currentExe) && File.Exists(backup))
            {
                try
                {
                    File.Move(backup, currentExe);
                }
                catch (Exception)
                {
                    // Si tampoco se puede restaurar, el .old sigue en disco.
                }
            }

            return false;
        }
    }

    /// <summary>Extrae el hash esperado de un nombre en SHA256SUMS.txt.</summary>
    public static string? ChecksumFor(string? checksums, string assetName)
    {
        if (string.IsNullOrWhiteSpace(checksums) || string.IsNullOrWhiteSpace(assetName))
        {
            return null;
        }

        foreach (var line in checksums.Split('\n'))
        {
            var text = line.Trim();
            if (text.Length == 0)
            {
                continue;
            }

            var parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2 &&
                string.Equals(parts[^1].TrimStart('*'), assetName, StringComparison.OrdinalIgnoreCase))
            {
                return parts[0].ToLowerInvariant();
            }
        }

        return null;
    }

    /// <summary>True si el SHA-256 del archivo coincide con el de la lista.</summary>
    public static bool VerifyChecksum(string? checksums, string assetName, string filePath)
    {
        var expected = ChecksumFor(checksums, assetName);
        if (expected is null || !File.Exists(filePath))
        {
            return false;
        }

        try
        {
            using var stream = File.OpenRead(filePath);
            var hash = SHA256.HashData(stream);
            var actual = Convert.ToHexString(hash).ToLowerInvariant();
            return string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    /// True si el SHA-256 del archivo coincide con el digest que publica GitHub
    /// para el asset (<c>sha256:...</c>). No sustituye a una firma: solo
    /// demuestra que el archivo es el que GitHub almacena.
    /// </summary>
    public static bool VerifyDigest(string? digest, string filePath)
    {
        if (string.IsNullOrWhiteSpace(digest) || !File.Exists(filePath))
        {
            return false;
        }

        const string prefijo = "sha256:";
        var valor = digest.Trim();
        if (!valor.StartsWith(prefijo, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var esperado = valor[prefijo.Length..].Trim().ToLowerInvariant();
        if (esperado.Length != 64)
        {
            return false;
        }

        try
        {
            using var stream = File.OpenRead(filePath);
            var actual = Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
            return string.Equals(actual, esperado, StringComparison.Ordinal);
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>Saltos maximos al seguir redirecciones de descarga.</summary>
    private const int MaxRedirects = 5;

    /// <summary>
    /// GET que sigue redirecciones solo si cada salto sigue permitido. Los
    /// assets de GitHub redirigen a release-assets/objects, de modo que no se
    /// puede desactivar la redireccion sin romper la descarga; se revalida cada
    /// Location. Devuelve null si un salto apunta fuera de la allowlist, si no
    /// hay Location o si se encadenan demasiados saltos.
    /// </summary>
    private static async Task<HttpResponseMessage?> GetWithAllowedRedirectsAsync(
        HttpClient http,
        string url,
        CancellationToken ct)
    {
        var current = url;
        for (var hop = 0; hop <= MaxRedirects; hop++)
        {
            if (!IsAllowedDownloadUrl(current))
            {
                return null;
            }

            var response = await http
                .GetAsync(current, HttpCompletionOption.ResponseHeadersRead, ct)
                .ConfigureAwait(false);

            var status = (int)response.StatusCode;
            if (status is not (301 or 302 or 303 or 307 or 308))
            {
                return response;
            }

            var location = response.Headers.Location;
            response.Dispose();
            if (location is null)
            {
                return null;
            }

            current = location.IsAbsoluteUri
                ? location.ToString()
                : new Uri(new Uri(current, UriKind.Absolute), location).ToString();
        }

        return null;
    }

    private static void CopyDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(source, file);
            var target = Path.Combine(destination, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target) ?? destination);
            File.Copy(file, target, overwrite: true);
        }
    }

    /// <summary>
    /// True si <paramref name="candidate"/> esta dentro de
    /// <paramref name="directory"/>. Comparacion de rutas completas, no de
    /// texto: <c>C:\x\abc</c> no cuela como hijo de <c>C:\x\ab</c>.
    /// </summary>
    private static bool IsUnderDirectory(string directory, string candidate)
    {
        try
        {
            var root = Path.GetFullPath(directory);
            var target = Path.GetFullPath(candidate);
            var prefix = root.EndsWith('\\') ? root : root + "\\";
            return target.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException
            or NotSupportedException
            or PathTooLongException
            or System.Security.SecurityException)
        {
            return false;
        }
    }
}
