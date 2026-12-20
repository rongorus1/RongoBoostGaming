using System.Globalization;

namespace RongoBoost.Core.WindowsUpdate;

/// <summary>
/// Evalua los prerrequisitos de la reparacion con los datos disponibles.
/// Regla de honestidad: un dato ausente (null) produce
/// <see cref="UpdatePrerequisiteStatus.Unknown"/>, nunca un supuesto.
/// </summary>
public static class UpdatePrerequisitesEvaluator
{
    /// <summary>Espacio libre recomendado en el disco del sistema (10 GB).</summary>
    public const long RecommendedFreeBytes = 10L * 1024 * 1024 * 1024;

    /// <summary>Por debajo de este espacio libre el paso de espacio falla (2 GB).</summary>
    public const long CriticalFreeBytes = 2L * 1024 * 1024 * 1024;

    /// <summary>Evalua los prerrequisitos en orden fijo.</summary>
    public static WindowsUpdatePrerequisiteReport Evaluate(WindowsUpdateSystemFacts? facts)
    {
        facts ??= new WindowsUpdateSystemFacts();
        var items = new List<UpdatePrerequisiteItem>
        {
            EvaluateSpace(facts),
            EvaluateServicingStack(facts),
            EvaluateWinRe(facts),
            EvaluatePendingReboot(facts),
            EvaluateServices(facts),
            EvaluateCache(facts),
        };

        return new WindowsUpdatePrerequisiteReport { Items = items };
    }

    private static UpdatePrerequisiteItem EvaluateSpace(WindowsUpdateSystemFacts facts)
    {
        if (facts.SystemDriveFreeBytes is not long free)
        {
            return new UpdatePrerequisiteItem
            {
                Id = "space",
                Title = "Espacio libre en el disco del sistema",
                Status = UpdatePrerequisiteStatus.Unknown,
                Detail = "Sin datos: no se pudo leer el espacio libre.",
            };
        }

        var detail = FormatBytes(free) + " libres";
        if (facts.SystemDriveTotalBytes is long total && total > 0)
        {
            detail += " de " + FormatBytes(total);
        }

        detail += $" (recomendado: {FormatBytes(RecommendedFreeBytes)}).";

        UpdatePrerequisiteStatus status;
        if (free < CriticalFreeBytes)
        {
            status = UpdatePrerequisiteStatus.Missing;
            detail += " Libera espacio antes de continuar.";
        }
        else if (free < RecommendedFreeBytes)
        {
            status = UpdatePrerequisiteStatus.Warning;
            detail += " Conviene liberar espacio antes de aplicar actualizaciones.";
        }
        else
        {
            status = UpdatePrerequisiteStatus.Ok;
        }

        return new UpdatePrerequisiteItem
        {
            Id = "space",
            Title = "Espacio libre en el disco del sistema",
            Status = status,
            Detail = detail,
        };
    }

    private static UpdatePrerequisiteItem EvaluateServicingStack(WindowsUpdateSystemFacts facts)
    {
        const string title = "Servicing stack frente al minimo de la KB";

        if (string.IsNullOrWhiteSpace(facts.ServicingStackVersion))
        {
            return new UpdatePrerequisiteItem
            {
                Id = "servicing-stack",
                Title = title,
                Status = UpdatePrerequisiteStatus.Unknown,
                Detail = "Sin datos: no se pudo leer la version del servicing stack.",
            };
        }

        if (string.IsNullOrWhiteSpace(facts.RequiredServicingStackVersion))
        {
            return new UpdatePrerequisiteItem
            {
                Id = "servicing-stack",
                Title = title,
                Status = UpdatePrerequisiteStatus.Unknown,
                Detail =
                    $"Version detectada: {facts.ServicingStackVersion}. Sin minimo de la KB " +
                    "para contrastar (no se consulta red ni catalogo local).",
            };
        }

        if (!TryCompareVersions(
                facts.ServicingStackVersion,
                facts.RequiredServicingStackVersion,
                out var comparison))
        {
            return new UpdatePrerequisiteItem
            {
                Id = "servicing-stack",
                Title = title,
                Status = UpdatePrerequisiteStatus.Unknown,
                Detail =
                    $"Version detectada: {facts.ServicingStackVersion}; minimo de la KB: " +
                    $"{facts.RequiredServicingStackVersion}. Formato no comparable.",
            };
        }

        return new UpdatePrerequisiteItem
        {
            Id = "servicing-stack",
            Title = title,
            Status = comparison >= 0
                ? UpdatePrerequisiteStatus.Ok
                : UpdatePrerequisiteStatus.Missing,
            Detail =
                $"Version detectada: {facts.ServicingStackVersion}; minimo de la KB: " +
                $"{facts.RequiredServicingStackVersion}.",
        };
    }

    private static UpdatePrerequisiteItem EvaluateWinRe(WindowsUpdateSystemFacts facts)
    {
        const string title = "Entorno de recuperacion (WinRE)";

        return facts.WinRePresent switch
        {
            true => new UpdatePrerequisiteItem
            {
                Id = "winre",
                Title = title,
                Status = UpdatePrerequisiteStatus.Ok,
                Detail = "WinRE presente (Winre.wim o ReAgent.xml localizado).",
            },
            false => new UpdatePrerequisiteItem
            {
                Id = "winre",
                Title = title,
                Status = UpdatePrerequisiteStatus.Missing,
                Detail =
                    "No se detecto WinRE; algunos pasos de nivel 3 pueden no estar " +
                    "disponibles.",
            },
            _ => new UpdatePrerequisiteItem
            {
                Id = "winre",
                Title = title,
                Status = UpdatePrerequisiteStatus.Unknown,
                Detail = "Sin datos: no se pudo comprobar WinRE.",
            },
        };
    }

    private static UpdatePrerequisiteItem EvaluatePendingReboot(WindowsUpdateSystemFacts facts)
    {
        const string title = "Reinicios pendientes";

        return facts.PendingReboot switch
        {
            true => new UpdatePrerequisiteItem
            {
                Id = "reboot",
                Title = title,
                Status = UpdatePrerequisiteStatus.Warning,
                Detail = "Hay un reinicio pendiente; reinicia antes de reparar.",
            },
            false => new UpdatePrerequisiteItem
            {
                Id = "reboot",
                Title = title,
                Status = UpdatePrerequisiteStatus.Ok,
                Detail = "Sin reinicio pendiente conocido.",
            },
            _ => new UpdatePrerequisiteItem
            {
                Id = "reboot",
                Title = title,
                Status = UpdatePrerequisiteStatus.Unknown,
                Detail = "Sin datos: no se pudo comprobar si hay reinicio pendiente.",
            },
        };
    }

    private static UpdatePrerequisiteItem EvaluateServices(WindowsUpdateSystemFacts facts)
    {
        const string title = "Servicios de Windows Update";
        var services = facts.UpdateServices;

        if (services is null || services.Count == 0)
        {
            return new UpdatePrerequisiteItem
            {
                Id = "services",
                Title = title,
                Status = UpdatePrerequisiteStatus.Unknown,
                Detail = "Sin datos: no se pudo consultar el estado de wuauserv, bits y cryptsvc.",
            };
        }

        var byName = new Dictionary<string, WindowsUpdateServiceState>(
            StringComparer.OrdinalIgnoreCase);
        foreach (var service in services)
        {
            if (!string.IsNullOrWhiteSpace(service.Name) &&
                !byName.ContainsKey(service.Name))
            {
                byName[service.Name] = service;
            }
        }

        var parts = new List<string>();
        var anyStopped = false;
        var anyUnknownOrMissing = false;
        var required = UpdateRepairStepCatalog.UpdateServices;
        foreach (var name in required)
        {
            if (!byName.TryGetValue(name, out var service))
            {
                anyUnknownOrMissing = true;
                parts.Add($"{name}: sin datos");
                continue;
            }

            var state = service.Running switch
            {
                true => "en ejecucion",
                false => "detenido",
                _ => "sin datos",
            };

            if (service.Running == false)
            {
                anyStopped = true;
            }
            else if (service.Running is null)
            {
                anyUnknownOrMissing = true;
            }

            parts.Add($"{service.Name}: {state}");
        }

        // Servicios extra informados por el llamador: se muestran sin alterar
        // la regla de los tres obligatorios.
        foreach (var service in services)
        {
            if (string.IsNullOrWhiteSpace(service.Name) ||
                required.Contains(service.Name, StringComparer.OrdinalIgnoreCase) ||
                !byName.TryGetValue(service.Name, out var known) ||
                !ReferenceEquals(known, service))
            {
                continue;
            }

            var state = service.Running switch
            {
                true => "en ejecucion",
                false => "detenido",
                _ => "sin datos",
            };

            if (service.Running == false)
            {
                anyStopped = true;
            }
            else if (service.Running is null)
            {
                anyUnknownOrMissing = true;
            }

            parts.Add($"{service.Name}: {state}");
        }

        var status = anyStopped
            ? UpdatePrerequisiteStatus.Warning
            : anyUnknownOrMissing
                ? UpdatePrerequisiteStatus.Unknown
                : UpdatePrerequisiteStatus.Ok;

        var detail = string.Join("; ", parts) + ".";
        if (anyStopped)
        {
            detail += " El paso de caché del nivel 1 los reinicia.";
        }
        else if (anyUnknownOrMissing)
        {
            detail += " Faltan datos de algún servicio obligatorio (wuauserv, bits y cryptsvc).";
        }

        return new UpdatePrerequisiteItem
        {
            Id = "services",
            Title = title,
            Status = status,
            Detail = detail,
        };
    }

    private static UpdatePrerequisiteItem EvaluateCache(WindowsUpdateSystemFacts facts)
    {
        const string title = "Tamano de la cache de Windows Update";

        if (facts.SoftwareDistributionBytes is null && facts.Catroot2Bytes is null)
        {
            return new UpdatePrerequisiteItem
            {
                Id = "cache",
                Title = title,
                Status = UpdatePrerequisiteStatus.Unknown,
                Detail = "Sin datos: no se pudo medir SoftwareDistribution ni catroot2.",
            };
        }

        var parts = new List<string>();
        if (facts.SoftwareDistributionBytes is long sd)
        {
            parts.Add($"SoftwareDistribution: {FormatBytes(sd)}");
        }

        if (facts.Catroot2Bytes is long cr)
        {
            parts.Add($"catroot2: {FormatBytes(cr)}");
        }

        return new UpdatePrerequisiteItem
        {
            Id = "cache",
            Title = title,
            Status = UpdatePrerequisiteStatus.Ok,
            Detail = string.Join("; ", parts) + ".",
        };
    }

    /// <summary>Formatea bytes en GB o MB con cultura invariante.</summary>
    public static string FormatBytes(long bytes)
    {
        const double Gb = 1024d * 1024d * 1024d;
        const double Mb = 1024d * 1024d;

        if (bytes >= Gb)
        {
            return (bytes / Gb).ToString("0.#", CultureInfo.InvariantCulture) + " GB";
        }

        return (bytes / Mb).ToString("0.#", CultureInfo.InvariantCulture) + " MB";
    }

    /// <summary>Compara versiones numericas separadas por puntos.</summary>
    public static bool TryCompareVersions(string left, string right, out int comparison)
    {
        comparison = 0;
        if (!TryParseVersion(left, out var a) || !TryParseVersion(right, out var b))
        {
            return false;
        }

        var length = Math.Max(a.Length, b.Length);
        for (var index = 0; index < length; index++)
        {
            var x = index < a.Length ? a[index] : 0;
            var y = index < b.Length ? b[index] : 0;
            if (x != y)
            {
                comparison = x < y ? -1 : 1;
                return true;
            }
        }

        comparison = 0;
        return true;
    }

    private static bool TryParseVersion(string text, out int[] parts)
    {
        parts = Array.Empty<int>();
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var tokens = text.Trim().Split('.');
        var parsed = new List<int>();
        foreach (var token in tokens)
        {
            if (!int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out var value))
            {
                return false;
            }

            parsed.Add(value);
        }

        parts = parsed.ToArray();
        return parsed.Count > 0;
    }
}
