namespace RongoBoost.Core.Services;

/// <summary>
/// Una comprobacion de software de trabajo: un Id y las rutas conocidas que
/// lo delatan. Basta con que exista una ruta para considerarlo detectado.
/// Es solo un dato: permite inyectar sondas sinteticas en los tests.
/// </summary>
public sealed record WorkSoftwareProbe
{
    /// <summary>Id de deteccion, alineado con <c>GroupDefinition.RequiresDetection</c>.</summary>
    public required string Id { get; init; }

    /// <summary>Rutas conocidas donde vive el software. Cualquiera sirve.</summary>
    public IReadOnlyList<string> Paths { get; init; } = Array.Empty<string>();
}

/// <summary>
/// Detecta software de trabajo por rutas conocidas. No consulta el registro,
/// no lanza procesos y no usa paquetes externos: solo comprueba si existen
/// carpetas (o archivos) tipicos.
///
/// Mapeo con el catalogo (18 grupos, 12 Ids):
/// - <c>vscode</c>       → trabajo_vscode, op_vscode
/// - <c>visualstudio</c> → trabajo_vs, op_nuget
/// - <c>jetbrains</c>    → trabajo_jetbrains, op_jetbrains
/// - <c>dev</c>          → trabajo_build (caches .gradle/.m2/pnpm/.cargo)
/// - <c>python</c>       → trabajo_python, op_pip
/// - <c>ollama</c>       → trabajo_ollama
/// - <c>docker</c>       → trabajo_docker
/// - <c>adobe</c>        → trabajo_adobe, op_adobe_media
/// - <c>resolve</c>      → trabajo_resolve, op_resolve
/// - <c>office</c>       → trabajo_ofimatica
/// - <c>node</c>         → op_npm
/// - <c>capcut</c>       → op_capcut
///
/// Los ids <c>dev</c> y <c>office</c> no estaban en la lista de sondas de
/// T5; se anaden aqui porque el catalogo los exige y se detectan igual, con
/// rutas conocidas (caches de compilacion y carpeta de Office).
/// </summary>
public sealed class WorkSoftwareDetector
{
    private readonly IReadOnlyList<WorkSoftwareProbe> _probes;

    /// <summary>Detector con las sondas del producto.</summary>
    public WorkSoftwareDetector()
        : this(CreateDefaultProbes())
    {
    }

    /// <summary>Detector con sondas propias (tests o diagnostico).</summary>
    public WorkSoftwareDetector(IReadOnlyList<WorkSoftwareProbe> probes)
    {
        ArgumentNullException.ThrowIfNull(probes);
        _probes = probes;
    }

    /// <summary>Sondas configuradas, en orden de evaluacion.</summary>
    public IReadOnlyList<WorkSoftwareProbe> Probes => _probes;

    /// <summary>
    /// Ids detectados en este equipo, sin duplicados y en el orden de las
    /// sondas. Lista vacia si no hay nada instalado.
    /// </summary>
    public IReadOnlyList<string> Detect()
    {
        var detected = new List<string>();
        foreach (var probe in _probes)
        {
            if (string.IsNullOrWhiteSpace(probe.Id) || !AnyPathExists(probe.Paths))
            {
                continue;
            }

            if (!detected.Contains(probe.Id, StringComparer.OrdinalIgnoreCase))
            {
                detected.Add(probe.Id);
            }
        }

        return detected;
    }

    /// <summary>Indica si un Id concreto esta detectado (sin distinguir mayusculas).</summary>
    public bool IsDetected(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return false;
        }

        foreach (var probe in _probes)
        {
            if (probe.Id.Equals(id, StringComparison.OrdinalIgnoreCase) && AnyPathExists(probe.Paths))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Sondas por defecto. Las bases vacias (carpeta especial no disponible)
    /// se descartan para no comprobar rutas relativas al directorio actual.
    /// </summary>
    public static IReadOnlyList<WorkSoftwareProbe> CreateDefaultProbes()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        return new[]
        {
            new WorkSoftwareProbe
            {
                Id = "vscode",
                Paths = ExistingPaths(
                    Combine(localAppData, "Programs", "Microsoft VS Code"),
                    Combine(programFiles, "Microsoft VS Code")),
            },
            new WorkSoftwareProbe
            {
                Id = "visualstudio",
                Paths = ExistingPaths(Combine(programFiles, "Microsoft Visual Studio")),
            },
            new WorkSoftwareProbe
            {
                Id = "jetbrains",
                Paths = ExistingPaths(Combine(localAppData, "JetBrains")),
            },
            new WorkSoftwareProbe
            {
                Id = "adobe",
                Paths = ExistingPaths(Combine(programFiles, "Adobe")),
            },
            new WorkSoftwareProbe
            {
                Id = "resolve",
                Paths = ExistingPaths(Combine(programFiles, "Blackmagic Design")),
            },
            new WorkSoftwareProbe
            {
                Id = "capcut",
                Paths = ExistingPaths(Combine(localAppData, "CapCut")),
            },
            new WorkSoftwareProbe
            {
                Id = "python",
                Paths = ExistingPaths(
                    Combine(localAppData, "Programs", "Python"),
                    Combine(userProfile, "miniconda3"),
                    Combine(userProfile, "anaconda3"),
                    Combine(userProfile, ".conda")),
            },
            new WorkSoftwareProbe
            {
                Id = "node",
                Paths = ExistingPaths(Combine(programFiles, "nodejs")),
            },
            new WorkSoftwareProbe
            {
                Id = "ollama",
                Paths = ExistingPaths(
                    Combine(localAppData, "Programs", "Ollama"),
                    Combine(userProfile, ".ollama")),
            },
            new WorkSoftwareProbe
            {
                Id = "docker",
                Paths = ExistingPaths(
                    Combine(programFiles, "Docker"),
                    Combine(localAppData, "Docker", "wsl")),
            },
            new WorkSoftwareProbe
            {
                Id = "dev",
                Paths = ExistingPaths(
                    Combine(userProfile, ".gradle"),
                    Combine(userProfile, ".m2"),
                    Combine(userProfile, ".cargo"),
                    Combine(localAppData, "pnpm")),
            },
            new WorkSoftwareProbe
            {
                Id = "office",
                Paths = ExistingPaths(
                    Combine(programFiles, "Microsoft Office"),
                    Combine(programFilesX86, "Microsoft Office")),
            },
        };
    }

    private static bool AnyPathExists(IReadOnlyList<string> paths)
    {
        foreach (var path in paths)
        {
            if (PathExists(path))
            {
                return true;
            }
        }

        return false;
    }

    private static bool PathExists(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        try
        {
            return Directory.Exists(path) || File.Exists(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
            or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    private static string? Combine(string? root, params string[] parts)
    {
        if (string.IsNullOrWhiteSpace(root))
        {
            return null;
        }

        var path = root;
        foreach (var part in parts)
        {
            path = Path.Combine(path, part);
        }

        return path;
    }

    private static IReadOnlyList<string> ExistingPaths(params string?[] paths)
    {
        var result = new List<string>(paths.Length);
        foreach (var path in paths)
        {
            if (!string.IsNullOrWhiteSpace(path))
            {
                result.Add(path);
            }
        }

        return result;
    }
}
