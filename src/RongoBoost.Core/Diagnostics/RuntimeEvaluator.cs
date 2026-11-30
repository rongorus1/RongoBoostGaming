using System.Globalization;

namespace RongoBoost.Core.Diagnostics;

/// <summary>
/// Evalua los cinco redistribuibles a partir de <see cref="RuntimeEvidence"/>.
/// Es una funcion pura: no toca el equipo, no lanza y siempre devuelve las
/// mismas cinco filas, en el mismo orden, para que la UI tenga una lista
/// estable. Todo lo que no se pudo comprobar queda como "no detectado" con el
/// motivo explicado en <see cref="RuntimeInfo.Why"/>.
/// </summary>
public static class RuntimeEvaluator
{
    /// <summary>Instalador oficial de VC++ 2015-2022 x64.</summary>
    public const string VcRuntimeX64Url = "https://aka.ms/vc14/vc_redist.x64.exe";

    /// <summary>Instalador oficial de VC++ 2015-2022 x86.</summary>
    public const string VcRuntimeX86Url = "https://aka.ms/vc14/vc_redist.x86.exe";

    /// <summary>Instalador de DirectX heredado (pagina oficial de descarga).</summary>
    public const string DirectXLegacyUrl =
        "https://www.microsoft.com/en-us/download/details.aspx?id=35";

    /// <summary>Pagina oficial de descarga de .NET 8.</summary>
    public const string DotnetDesktop8Url = "https://dotnet.microsoft.com/en-us/download/dotnet/8.0";

    /// <summary>Media Feature Pack para ediciones N de Windows.</summary>
    public const string MediaFeaturePackUrl =
        "https://support.microsoft.com/en-us/windows/experience/platform-variants/media-feature-pack-for-windows-n";

    /// <summary>
    /// Un runtime VC++ anterior a 14.30 es de la era Visual Studio 2019; a
    /// partir de ahi empieza la linea 2015-2022 actual.
    /// </summary>
    public const int VcRuntimeFreshMinor = 30;

    private const string DesktopRuntimeName = "Microsoft.WindowsDesktop.App";

    /// <summary>Evalua la evidencia. Un <c>null</c> se trata como evidencia vacia.</summary>
    public static IReadOnlyList<RuntimeInfo> Evaluate(RuntimeEvidence? evidence)
    {
        var data = evidence ?? new RuntimeEvidence();
        return new List<RuntimeInfo>(5)
        {
            EvaluateVcRuntime(
                isX64: true,
                data.VcRuntimeX64Installed,
                data.VcRuntimeX64Version,
                RuntimeIds.VcRuntimeX64,
                VcRuntimeX64Url),
            EvaluateVcRuntime(
                isX64: false,
                data.VcRuntimeX86Installed,
                data.VcRuntimeX86Version,
                RuntimeIds.VcRuntimeX86,
                VcRuntimeX86Url),
            EvaluateDirectX(data),
            EvaluateDotnetDesktop8(data),
            EvaluateMediaFeaturePack(data),
        };
    }

    private static RuntimeInfo EvaluateVcRuntime(
        bool isX64,
        bool? installed,
        string? version,
        string id,
        string url)
    {
        // El DWORD Installed es la fuente documentada; si falta pero hay
        // Version, se acepta como instalado (tolerancia a cambios de esquema).
        var detected = installed == true || (installed is null && !string.IsNullOrWhiteSpace(version));
        var minor = VcRuntimeMinor(version);
        var outdated = detected && minor is < VcRuntimeFreshMinor;
        var architecture = isX64 ? "x64" : "x86";

        string why;
        if (detected && outdated)
        {
            why = $"Instalado {version}, anterior a 14.30 (Visual Studio 2019). " +
                  "Conviene actualizarlo con el instalador oficial.";
        }
        else if (detected)
        {
            why = $"Instalado {version} (compilado con Visual Studio 2022). " +
                  "Lo necesitan muchos juegos y launchers.";
        }
        else if (installed is false && !string.IsNullOrWhiteSpace(version))
        {
            why = $"El registro conserva {version}, pero marca el runtime {architecture} " +
                  "como no instalado. Muchos juegos no arrancan sin el.";
        }
        else
        {
            why = $"No se encontro el runtime {architecture} de Visual C++ 2015-2022. " +
                  "Muchos juegos y launchers no arrancan sin el.";
        }

        return new RuntimeInfo
        {
            Id = id,
            Name = $"Visual C++ 2015-2022 ({architecture})",
            RequiredForGaming = true,
            Detected = detected,
            Version = string.IsNullOrWhiteSpace(version) ? null : version.Trim(),
            DownloadUrl = url,
            Why = why,
            IsOutdated = outdated,
        };
    }

    private static RuntimeInfo EvaluateDirectX(RuntimeEvidence data)
    {
        var d3dx9 = data.D3dx9Present == true;
        var compiler = data.D3dCompiler47Present == true;
        var detected = d3dx9 && compiler;

        string why;
        if (detected)
        {
            why = "d3dx9_43.dll y d3dcompiler_47.dll presentes en System32 o SysWOW64.";
        }
        else if (!d3dx9)
        {
            why = "Falta d3dx9_43.dll (DirectX 9). Muchos juegos antiguos lo piden al arrancar.";
        }
        else
        {
            why = "Falta d3dcompiler_47.dll (compilador de shaders). Algunos juegos y herramientas lo piden.";
        }

        return new RuntimeInfo
        {
            Id = RuntimeIds.DirectXLegacy,
            Name = "DirectX heredado (d3dx9, d3dcompiler_47)",
            RequiredForGaming = true,
            Detected = detected,
            DownloadUrl = DirectXLegacyUrl,
            Why = why,
        };
    }

    private static RuntimeInfo EvaluateDotnetDesktop8(RuntimeEvidence data)
    {
        var version = HighestDesktopRuntime8(data.DotnetRuntimes);
        var detected = data.DotnetProbeAvailable
            ? version is not null
            : data.DotnetDesktop8InRegistry == true;

        string why;
        if (data.DotnetProbeAvailable && version is not null)
        {
            why = $"{DesktopRuntimeName} 8 detectado ({version}). " +
                  "Lo requieren algunas herramientas y launchers.";
        }
        else if (!data.DotnetProbeAvailable && detected)
        {
            why = "Detectado por el registro (ambas vistas); " +
                  "dotnet --list-runtimes no respondio.";
        }
        else if (!data.DotnetProbeAvailable)
        {
            why = "No hay Microsoft Windows Desktop Runtime 8. " +
                  "No se pudo ejecutar dotnet --list-runtimes ni encontrar la pista del registro.";
        }
        else
        {
            why = "No hay Microsoft Windows Desktop Runtime 8.0.x instalado. " +
                  "Algunos juegos, launchers y herramientas lo requieren.";
        }

        return new RuntimeInfo
        {
            Id = RuntimeIds.DotnetDesktop8,
            Name = "Microsoft Windows Desktop Runtime 8",
            RequiredForGaming = true,
            Detected = detected,
            Version = version,
            DownloadUrl = DotnetDesktop8Url,
            Why = why,
        };
    }

    private static RuntimeInfo EvaluateMediaFeaturePack(RuntimeEvidence data)
    {
        var edition = data.WindowsEditionId?.Trim();
        var known = !string.IsNullOrWhiteSpace(edition);
        var isN = known && IsNEdition(edition!);

        string why;
        if (!known)
        {
            why = "No se pudo leer la edicion de Windows (EditionID); " +
                  "el paquete solo hace falta en ediciones N.";
        }
        else if (isN)
        {
            why = $"Edicion {edition}: Windows N no incluye componentes multimedia. " +
                  "Algunos juegos sin audio o sin video piden este paquete.";
        }
        else
        {
            why = $"Edicion {edition}: no es N, los componentes multimedia ya estan incluidos.";
        }

        return new RuntimeInfo
        {
            Id = RuntimeIds.MediaFeaturePack,
            Name = "Media Feature Pack (ediciones N)",
            RequiredForGaming = false,
            Detected = known && !isN,
            DownloadUrl = MediaFeaturePackUrl,
            Why = why,
        };
    }

    /// <summary>
    /// Ediciones N: el EditionID termina en N ("ProfessionalN", "CoreN") o en
    /// "NEval" en las evaluaciones. Se ignora el sufijo "Evaluation" antes de
    /// mirar la letra.
    /// </summary>
    private static bool IsNEdition(string edition)
    {
        const string evaluation = "Evaluation";
        var value = edition.Trim();
        if (value.EndsWith(evaluation, StringComparison.OrdinalIgnoreCase))
        {
            value = value[..^evaluation.Length].TrimEnd();
        }

        return value.EndsWith("N", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Version mas alta de WindowsDesktop.App de la linea 8.0.x.</summary>
    private static string? HighestDesktopRuntime8(IReadOnlyList<string>? lines)
    {
        if (lines is null)
        {
            return null;
        }

        string? bestText = null;
        Version? best = null;
        foreach (var line in lines)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2 ||
                !parts[0].Equals(DesktopRuntimeName, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!Version.TryParse(parts[1], out var parsed) || parsed.Major != 8)
            {
                continue;
            }

            if (best is null || parsed > best)
            {
                best = parsed;
                bestText = parts[1];
            }
        }

        return bestText;
    }

    /// <summary>Parte menor de una version VC++ del tipo <c>v14.29.37011.0</c>.</summary>
    private static int? VcRuntimeMinor(string? version)
    {
        if (string.IsNullOrWhiteSpace(version))
        {
            return null;
        }

        var parts = version.Trim().TrimStart('v', 'V').Split('.');
        if (parts.Length < 2 ||
            !int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var major) ||
            major != 14 ||
            !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var minor))
        {
            return null;
        }

        return minor;
    }
}
