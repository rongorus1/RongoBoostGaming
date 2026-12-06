using System.Security.Cryptography;
using RongoBoost.Core.Updates;

namespace RongoBoost.SelfTest;

/// <summary>
/// Pruebas del autoactualizador: eleccion del paquete segun la variante
/// instalada, verificacion del SHA-256 y lectura de los adjuntos de la release.
/// No hay red ni se toca el ejecutable en marcha.
/// </summary>
[SelfTestSuite]
public static class SelfUpdateSuite
{
    public static void Run(Action<string, bool, string?> check)
    {
        void Check(string name, bool condition, string? detail = null) =>
            check(name, condition, detail);
        var release = new ReleaseInfo
        {
            Tag = "v9.9.9",
            Assets = new[]
            {
                new ReleaseAsset
                {
                    Name = "RongoBoost-9.9.9-win-x64-self-contained.zip",
                    Url = "https://github.com/rongorus1/RongoBoostGaming/releases/download/v9.9.9/sc.zip",
                    Size = 67_000_000,
                },
                new ReleaseAsset
                {
                    Name = "RongoBoost-9.9.9-win-x64-framework-dependent-net10.zip",
                    Url = "https://github.com/rongorus1/RongoBoostGaming/releases/download/v9.9.9/fd.zip",
                    Size = 1_600_000,
                },
                new ReleaseAsset
                {
                    Name = "SHA256SUMS.txt",
                    Url = "https://github.com/rongorus1/RongoBoostGaming/releases/download/v9.9.9/SHA256SUMS.txt",
                },
            },
        };

        var planFd = SelfUpdateService.CreatePlan(release, currentExe: null);
        Check(
            "selfupdate: sin ejecutable asume framework-dependent",
            planFd is not null &&
            planFd.Variant == SelfUpdateService.FrameworkDependentSuffix &&
            planFd.AssetUrl.EndsWith("/fd.zip", StringComparison.Ordinal) &&
            planFd.ChecksumsUrl.EndsWith("SHA256SUMS.txt", StringComparison.Ordinal),
            planFd?.AssetName);

        var big = Path.Combine(Path.GetTempPath(), "rongo-su-" + Guid.NewGuid().ToString("N") + ".bin");
        using (var stream = File.Create(big))
        {
            stream.SetLength(SelfUpdateService.SelfContainedThreshold + 4096);
        }

        var planSc = SelfUpdateService.CreatePlan(release, big);
        Check(
            "selfupdate: un ejecutable grande elige self-contained",
            planSc is not null && planSc.Variant == SelfUpdateService.SelfContainedSuffix,
            planSc?.AssetName);
        Check(
            "selfupdate: LooksSelfContained distingue por tamano",
            SelfUpdateService.LooksSelfContained(big) && !SelfUpdateService.LooksSelfContained(null));
        File.Delete(big);

        var sinSumas = release with
        {
            Assets = release.Assets.Where(asset => asset.Name != SelfUpdateService.ChecksumsName).ToArray(),
        };
        Check("selfupdate: sin SHA256SUMS no hay plan", SelfUpdateService.CreatePlan(sinSumas, null) is null);

        var soloSc = release with
        {
            Assets = release.Assets
                .Where(asset => !asset.Name.Contains("framework-dependent", StringComparison.Ordinal))
                .ToArray(),
        };
        Check(
            "selfupdate: sin el paquete de su variante no hay plan",
            SelfUpdateService.CreatePlan(soloSc, null) is null);

        const string sums =
            "ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789  RongoBoost-9.9.9-win-x64-framework-dependent-net10.zip\n" +
            "1111111111111111111111111111111111111111111111111111111111111111  otro.zip\n";
        Check(
            "selfupdate: ChecksumFor encuentra el archivo",
            string.Equals(
                SelfUpdateService.ChecksumFor(sums, "RongoBoost-9.9.9-win-x64-framework-dependent-net10.zip"),
                "abcdef0123456789abcdef0123456789abcdef0123456789abcdef0123456789",
                StringComparison.Ordinal));
        Check(
            "selfupdate: ChecksumFor ignora nombres ajenos",
            SelfUpdateService.ChecksumFor(sums, "nada.zip") is null);

        var file = Path.Combine(Path.GetTempPath(), "rongo-sha-" + Guid.NewGuid().ToString("N") + ".bin");
        File.WriteAllText(file, "rongo");
        var real = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file))).ToLowerInvariant();
        Check(
            "selfupdate: VerifyChecksum acepta el hash correcto",
            SelfUpdateService.VerifyChecksum($"{real}  archivo.bin", "archivo.bin", file));
        Check(
            "selfupdate: VerifyChecksum rechaza otro hash",
            !SelfUpdateService.VerifyChecksum(new string('0', 64) + "  archivo.bin", "archivo.bin", file));
        Check(
            "selfupdate: VerifyDigest acepta el digest de GitHub",
            SelfUpdateService.VerifyDigest("sha256:" + real.ToUpperInvariant(), file));
        Check(
            "selfupdate: VerifyDigest rechaza un digest falso",
            !SelfUpdateService.VerifyDigest("sha256:" + new string('0', 64), file) &&
            !SelfUpdateService.VerifyDigest("md5:abc", file) &&
            !SelfUpdateService.VerifyDigest(null, file));
        File.Delete(file);

        var json = """
        {
          "tag_name": "v9.9.9",
          "name": "Prueba",
          "html_url": "https://github.com/rongorus1/RongoBoostGaming/releases/tag/v9.9.9",
          "prerelease": false,
          "assets": [
            { "name": "RongoBoost-9.9.9-win-x64-self-contained.zip", "browser_download_url": "https://github.com/x/sc.zip", "size": 67000000 },
            { "name": "RongoBoost-9.9.9-win-x64-framework-dependent-net10.zip", "browser_download_url": "https://github.com/x/fd.zip", "size": 1500000, "digest": "sha256:aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa" },
            { "name": "SHA256SUMS.txt", "browser_download_url": "https://github.com/x/SHA256SUMS.txt", "size": 227 }
          ]
        }
        """;
        var checker = new UpdateChecker(new FakeFeed(json), new Version(1, 0, 0));
        var result = checker.CheckAsync(CancellationToken.None).GetAwaiter().GetResult();
        Check(
            "selfupdate: la release expone sus adjuntos",
            result.Release is not null &&
            result.Release.Assets.Count == 3 &&
            result.Release.Assets[0].Size == 67_000_000 &&
            result.Release.Assets.All(asset => asset.Url.StartsWith("https://", StringComparison.Ordinal)),
            result.Release is null ? "sin release" : result.Release.Assets.Count.ToString());

        var planFromJson = SelfUpdateService.CreatePlan(result.Release!, currentExe: null);
        Check(
            "selfupdate: el plan sale del JSON de GitHub",
            planFromJson is not null &&
            planFromJson.AssetUrl == "https://github.com/x/fd.zip" &&
            planFromJson.ChecksumsUrl == "https://github.com/x/SHA256SUMS.txt" &&
            planFromJson.Digest.StartsWith("sha256:", StringComparison.Ordinal),
            planFromJson?.AssetName);

        // Sin lista de sumas pero con digest: el plan sigue siendo valido.
        var soloDigest = result.Release! with
        {
            Assets = result.Release!.Assets
                .Where(asset => asset.Name != SelfUpdateService.ChecksumsName)
                .ToArray(),
        };
        var planDigest = SelfUpdateService.CreatePlan(soloDigest, currentExe: null);
        Check(
            "selfupdate: el digest de GitHub sustituye a la lista de sumas",
            planDigest is not null &&
            planDigest.ChecksumsUrl.Length == 0 &&
            planDigest.Digest.StartsWith("sha256:", StringComparison.Ordinal),
            planDigest?.Digest);
    }

    private sealed class FakeFeed : IReleaseFeed
    {
        private readonly string _body;

        public FakeFeed(string body) => _body = body;

        public Task<ReleaseFetch> GetLatestAsync(CancellationToken ct) =>
            Task.FromResult(new ReleaseFetch { StatusCode = 200, Body = _body });
    }
}
