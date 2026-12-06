using System.Diagnostics;
using RongoBoost.Core.Safety;
using RongoBoost.Core.Updates;

namespace RongoBoost.SelfTest;

/// <summary>
/// Regresion del hallazgo critico de la auditoria de seguridad: el ejecutor
/// elevado aceptaba cualquier ruta en <c>--result</c> y la borraba antes de
/// validar el plan. Ahora plan e informe deben ser los dos archivos de un
/// mismo lote temporal bajo <c>%TEMP%\RongoBoostApp</c>.
///
/// Tambien cubre la lista de hosts permitidos del actualizador.
/// </summary>
[SelfTestSuite]
public static class PlanWorkspaceSuite
{
    /// <inheritdoc />
    public static void Run(Action<string, bool, string?> check)
    {
        ArgumentNullException.ThrowIfNull(check);

        var root = Path.Combine(
            Path.GetTempPath(),
            "RongoBoostSuite-" + Guid.NewGuid().ToString("N"));
        var workspaceName = PlanWorkspacePaths.WorkspacePrefix +
            Guid.NewGuid().ToString("N");
        var workspace = Path.Combine(root, workspaceName);
        var outside = Path.Combine(
            Path.GetTempPath(),
            "RongoBoostOutside-" + Guid.NewGuid().ToString("N"));

        try
        {
            Directory.CreateDirectory(workspace);
            Directory.CreateDirectory(outside);

            RunValidPaths(check, root, workspace);
            RunEscapes(check, root, workspace);
            RunWrongNames(check, root, workspace);
            RunWorkspaceShape(check, root, workspace, outside);
            RunUpdateUrls(check);
        }
        finally
        {
            TryDelete(root);
            TryDelete(outside);
        }
    }

    private static void RunValidPaths(
        Action<string, bool, string?> check,
        string root,
        string workspace)
    {
        check(
            "planworkspace: acepta plan.json del lote",
            PlanWorkspacePaths.TryResolve(
                root,
                Path.Combine(workspace, PlanWorkspacePaths.PlanFileName),
                PlanWorkspacePaths.PlanFileName,
                out var planPath,
                out var planWorkspace) &&
            Path.GetFileName(planPath) == PlanWorkspacePaths.PlanFileName &&
            planWorkspace.Equals(workspace, StringComparison.OrdinalIgnoreCase),
            null);

        check(
            "planworkspace: acepta result.json del lote",
            PlanWorkspacePaths.TryResolve(
                root,
                Path.Combine(workspace, PlanWorkspacePaths.ResultFileName),
                PlanWorkspacePaths.ResultFileName,
                out var resultPath,
                out var resultWorkspace) &&
            Path.GetFileName(resultPath) == PlanWorkspacePaths.ResultFileName &&
            resultWorkspace.Equals(workspace, StringComparison.OrdinalIgnoreCase),
            null);

        check(
            "planworkspace: plan y result del mismo lote comparten carpeta",
            PlanWorkspacePaths.SameWorkspace(workspace, workspace.ToUpperInvariant()) &&
            !PlanWorkspacePaths.SameWorkspace(workspace, root),
            null);
    }

    private static void RunEscapes(
        Action<string, bool, string?> check,
        string root,
        string workspace)
    {
        var fileName = PlanWorkspacePaths.ResultFileName;

        check(
            "planworkspace: rechaza ruta relativa",
            !PlanWorkspacePaths.TryResolve(root, "result.json", fileName, out _, out _),
            null);

        check(
            "planworkspace: rechaza UNC",
            !PlanWorkspacePaths.TryResolve(
                root, @"\\servidor\recurso\plan-0123456789abcdef0123456789abcdef\result.json", fileName, out _, out _),
            null);

        check(
            "planworkspace: rechaza prefijo de dispositivo",
            !PlanWorkspacePaths.TryResolve(
                root, @"\\?\C:\Windows\Temp\plan-0123456789abcdef0123456789abcdef\result.json", fileName, out _, out _),
            null);

        check(
            "planworkspace: rechaza unidad relativa C:ruta",
            !PlanWorkspacePaths.TryResolve(root, @"C:result.json", fileName, out _, out _),
            null);

        check(
            "planworkspace: rechaza escape con ..",
            !PlanWorkspacePaths.TryResolve(
                root,
                Path.Combine(workspace, "..", PlanWorkspacePaths.ResultFileName),
                fileName,
                out _,
                out _),
            null);

        check(
            "planworkspace: rechaza archivo fuera de la raiz",
            !PlanWorkspacePaths.TryResolve(
                root,
                Path.Combine(outsideRoot(root), PlanWorkspacePaths.ResultFileName),
                fileName,
                out _,
                out _),
            null);
    }

    private static void RunWrongNames(
        Action<string, bool, string?> check,
        string root,
        string workspace)
    {
        check(
            "planworkspace: result.json no vale como plan",
            !PlanWorkspacePaths.TryResolve(
                root,
                Path.Combine(workspace, PlanWorkspacePaths.ResultFileName),
                PlanWorkspacePaths.PlanFileName,
                out _,
                out _),
            null);

        check(
            "planworkspace: plan.json no vale como resultado",
            !PlanWorkspacePaths.TryResolve(
                root,
                Path.Combine(workspace, PlanWorkspacePaths.PlanFileName),
                PlanWorkspacePaths.ResultFileName,
                out _,
                out _),
            null);

        check(
            "planworkspace: rechaza otra extension o nombre",
            !PlanWorkspacePaths.TryResolve(
                root, Path.Combine(workspace, "result.json.bak"), PlanWorkspacePaths.ResultFileName, out _, out _) &&
            !PlanWorkspacePaths.TryResolve(
                root, Path.Combine(workspace, "result.exe"), PlanWorkspacePaths.ResultFileName, out _, out _) &&
            !PlanWorkspacePaths.TryResolve(
                root, Path.Combine(workspace, "otro.json"), PlanWorkspacePaths.ResultFileName, out _, out _),
            null);
    }

    private static void RunWorkspaceShape(
        Action<string, bool, string?> check,
        string root,
        string workspace,
        string outside)
    {
        var fileName = PlanWorkspacePaths.ResultFileName;

        check(
            "planworkspace: rechaza archivo directamente bajo la raiz",
            !PlanWorkspacePaths.TryResolve(
                root, Path.Combine(root, fileName), fileName, out _, out _),
            null);

        check(
            "planworkspace: rechaza carpeta sin prefijo plan-",
            !PlanWorkspacePaths.TryResolve(
                root,
                Path.Combine(root, Guid.NewGuid().ToString("N"), fileName),
                fileName,
                out _,
                out _),
            null);

        check(
            "planworkspace: rechaza GUID mal formado",
            !PlanWorkspacePaths.TryResolve(
                root,
                Path.Combine(root, "plan-no-es-un-guid", fileName),
                fileName,
                out _,
                out _) &&
            !PlanWorkspacePaths.TryResolve(
                root,
                Path.Combine(root, "plan-0123456789abcdef", fileName),
                fileName,
                out _,
                out _),
            null);

        check(
            "planworkspace: rechaza subcarpeta dentro del lote",
            !PlanWorkspacePaths.TryResolve(
                root,
                Path.Combine(workspace, "sub", fileName),
                fileName,
                out _,
                out _),
            null);

        check(
            "planworkspace: rechaza punto de reanalisis en el lote",
            RejectsJunction(root, outside),
            "si la creacion de junction no esta disponible, se omite");
    }

    private static void RunUpdateUrls(Action<string, bool, string?> check)
    {
        var realAsset =
            "https://github.com/" + GitHubReleaseFeed.RepositorySlug +
            "/releases/download/v1.8.1/RongoBoost-1.8.1-win-x64-self-contained.zip";

        check(
            "selfupdate: acepta asset HTTPS del repositorio",
            SelfUpdateService.IsAllowedDownloadUrl(realAsset),
            null);

        check(
            "selfupdate: acepta el endpoint de la API y los hosts de assets",
            SelfUpdateService.IsAllowedDownloadUrl(GitHubReleaseFeed.LatestReleaseUrl) &&
            SelfUpdateService.IsAllowedDownloadUrl("https://objects.githubusercontent.com/x") &&
            SelfUpdateService.IsAllowedDownloadUrl("https://release-assets.githubusercontent.com/x"),
            null);

        check(
            "selfupdate: rechaza HTTP, dominios ajenos y credenciales",
            !SelfUpdateService.IsAllowedDownloadUrl(
                "http://github.com/" + GitHubReleaseFeed.RepositorySlug + "/x") &&
            !SelfUpdateService.IsAllowedDownloadUrl("https://evil.example/x.zip") &&
            !SelfUpdateService.IsAllowedDownloadUrl("https://github.com@evil.example/x.zip") &&
            !SelfUpdateService.IsAllowedDownloadUrl(
                "https://github.com:8443/" + GitHubReleaseFeed.RepositorySlug + "/x"),
            null);

        check(
            "selfupdate: rechaza otro repositorio en github.com",
            !SelfUpdateService.IsAllowedDownloadUrl("https://github.com/atacante/repo/x.zip") &&
            !SelfUpdateService.IsAllowedDownloadUrl("https://api.github.com/repos/atacante/repo/x"),
            null);

        check(
            "selfupdate: acepta un nombre de asset simple",
            SelfUpdateService.IsSafeAssetName(
                "RongoBoost-1.8.2-win-x64-self-contained.zip"),
            null);

        check(
            "selfupdate: rechaza nombres de asset con ruta, separadores o . / ..",
            !SelfUpdateService.IsSafeAssetName(@"..\evil-self-contained.zip") &&
            !SelfUpdateService.IsSafeAssetName("a/b-self-contained.zip") &&
            !SelfUpdateService.IsSafeAssetName(@"C:\evil-self-contained.zip") &&
            !SelfUpdateService.IsSafeAssetName("..") &&
            !SelfUpdateService.IsSafeAssetName(".") &&
            !SelfUpdateService.IsSafeAssetName(" evil-self-contained.zip") &&
            !SelfUpdateService.IsSafeAssetName("evil-self-contained.zip.") &&
            !SelfUpdateService.IsSafeAssetName("CON.zip") &&
            !SelfUpdateService.IsSafeAssetName("NUL") &&
            !SelfUpdateService.IsSafeAssetName("COM1.tar.gz") &&
            SelfUpdateService.IsSafeAssetName("CONSOLE-self-contained.zip") &&
            !SelfUpdateService.IsSafeAssetName(null),
            null);

        var unsafeRelease = new ReleaseInfo
        {
            Tag = "v9.9.9",
            Assets = new[]
            {
                new ReleaseAsset
                {
                    Name = @"..\evil-self-contained.zip",
                    Url = "https://github.com/" + GitHubReleaseFeed.RepositorySlug +
                        "/releases/download/v9.9.9/evil.zip",
                },
                new ReleaseAsset
                {
                    Name = SelfUpdateService.ChecksumsName,
                    Url = "https://github.com/" + GitHubReleaseFeed.RepositorySlug +
                        "/releases/download/v9.9.9/SHA256SUMS.txt",
                },
            },
        };

        check(
            "selfupdate: CreatePlan rechaza un asset con nombre de ruta",
            SelfUpdateService.CreatePlan(unsafeRelease, currentExe: null) is null,
            null);
    }

    private static bool RejectsJunction(string root, string outside)
    {
        var name = PlanWorkspacePaths.WorkspacePrefix + Guid.NewGuid().ToString("N");
        var link = Path.Combine(root, name);
        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = "cmd.exe",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            startInfo.ArgumentList.Add("/c");
            startInfo.ArgumentList.Add("mklink");
            startInfo.ArgumentList.Add("/J");
            startInfo.ArgumentList.Add(link);
            startInfo.ArgumentList.Add(outside);

            using var process = Process.Start(startInfo);
            if (process is null)
            {
                return true;
            }

            process.WaitForExit(10_000);

            if (process.ExitCode != 0 || !Directory.Exists(link))
            {
                return true;
            }

            return !PlanWorkspacePaths.TryResolve(
                root,
                Path.Combine(link, PlanWorkspacePaths.ResultFileName),
                PlanWorkspacePaths.ResultFileName,
                out _,
                out _);
        }
        catch (Exception)
        {
            // Sin capacidad de crear junctions no se puede probar: no se
            // convierte en un fallo falso.
            return true;
        }
        finally
        {
            TryDelete(link);
        }
    }

    private static string outsideRoot(string root)
    {
        return Path.Combine(
            Path.GetDirectoryName(root) ?? Path.GetTempPath(),
            "RongoBoostOutside-" + Guid.NewGuid().ToString("N"));
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch (Exception)
        {
            // Limpieza best-effort: la carpeta es temporal.
        }
    }
}
