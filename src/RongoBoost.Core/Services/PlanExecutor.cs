using System.Globalization;
using System.Text;
using System.Text.Json;
using RongoBoost.Core.Models;

namespace RongoBoost.Core.Services;

/// <summary>
/// Aplica un plan ya validado: delega el borrado en <see cref="Cleaner"/>,
/// escribe el registro de la pasada, anade una fila al historial y guarda el
/// informe (<see cref="CleanReport"/>) como JSON en la ruta de resultado.
///
/// Reglas:
/// - Solo se ejecutan los grupos de <c>groups</c> cuyo Id figura en el plan;
///   el plan nunca aporta rutas, asi que no puede ampliar el catalogo.
/// - <see cref="CleanPlan.DryRun"/> y <see cref="CleanPlan.AllowProtected"/>
///   mandan sobre las opciones recibidas: el plan es el contrato.
/// - Cada ruta se revalida en <see cref="Cleaner"/> con <see cref="Safety.PathGuard"/>;
///   aqui no se confia en ningun inventario previo.
/// - Fase profunda (opt-in en <see cref="DeepCleanOptions"/>): si el plan
///   incluye un grupo con servicios, se paran antes de limpiar y se arrancan
///   despues; Windows.old puede prepararse con takeown/icacls antes de borrar
///   su contenido; DISM se ejecuta al final y solo si su grupo esta en el plan.
/// - En <see cref="CleanPlan.DryRun"/> no se para ningun servicio, no se toma
///   propiedad de nada y no se ejecuta DISM.
/// - Un fallo al registrar (log o historial) no interrumpe ni deshace la
///   limpieza; un fallo al escribir el informe de resultado si se propaga,
///   porque es el canal de vuelta hacia la app.
/// </summary>
public sealed class PlanExecutor
{
    private const double BytesPerGb = 1024d * 1024d * 1024d;
    private const string WindowsOldGroupId = "windows_old";

    private static readonly UTF8Encoding Utf8SinBom = new(encoderShouldEmitUTF8Identifier: false);
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    private readonly Cleaner _cleaner;
    private readonly IServiceControl _serviceControl;
    private readonly IDeepCleanService _deepClean;

    /// <summary>
    /// Crea el ejecutor con el limpiador y los servicios indicados. Sin
    /// argumentos usa los del producto; las pruebas inyectan dobles.
    /// </summary>
    public PlanExecutor(
        Cleaner? cleaner = null,
        IServiceControl? serviceControl = null,
        IDeepCleanService? deepClean = null)
    {
        _cleaner = cleaner ?? new Cleaner();
        _serviceControl = serviceControl ?? new ServiceControl();
        _deepClean = deepClean ?? new DeepCleanService();
    }

    /// <summary>
    /// Ejecuta el plan sobre los grupos indicados y devuelve el informe.
    /// </summary>
    /// <param name="plan">Plan validado que define modo y seleccion.</param>
    /// <param name="groups">Grupos resueltos por el validador.</param>
    /// <param name="options">Opciones base; DryRun y AllowProtected salen del plan.</param>
    /// <param name="resultPath">Ruta del informe JSON; null no escribe informe.</param>
    /// <param name="logDirectory">Carpeta del registro; null no registra.</param>
    /// <param name="historyPath">CSV de historial; null no anade fila.</param>
    /// <param name="freeBeforeGb">Espacio libre antes, en GB (dato de la app).</param>
    /// <param name="freeAfterGb">Espacio libre despues, en GB (dato de la app).</param>
    /// <param name="deepClean">
    /// Opciones de la fase profunda; null equivale a no ejecutar DISM ni tomar
    /// propiedad de Windows.old (los servicios del plan si se gestionan).
    /// </param>
    public CleanReport Execute(
        CleanPlan plan,
        IReadOnlyList<GroupDefinition> groups,
        CleanOptions? options = null,
        string? resultPath = null,
        string? logDirectory = null,
        string? historyPath = null,
        double freeBeforeGb = 0,
        double freeAfterGb = 0,
        DeepCleanOptions? deepClean = null)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(groups);

        var selected = SelectGroups(plan, groups);
        var effective = (options ?? new CleanOptions()) with
        {
            DryRun = plan.DryRun,
            AllowProtected = plan.AllowProtected,
        };

        var deepOptions = deepClean ?? new DeepCleanOptions();
        CleanReport report;

        if (plan.DryRun)
        {
            // Una simulacion no para servicios ni toca permisos ni ejecuta DISM.
            report = _cleaner.Clean(selected, effective);
        }
        else
        {
            var services = CollectServices(selected, effective);

            // 1. Parar servicios antes de tocar sus carpetas.
            var servicesStopped = StopServices(services);

            // 2. Preparar Windows.old (solo si el plan lo permite y se pidio).
            var ownership = TakeOwnershipForWindowsOld(plan, selected, deepOptions);

            // 3. Limpieza normal (cada ruta se revalida en Cleaner).
            report = _cleaner.Clean(selected, effective);

            // 4. Arrancar los servicios que se intentaron parar, aunque el
            //    parada fallara: arrancar uno ya en marcha no tiene efecto.
            var servicesStarted = StartServices(services);

            // 5. DISM al final, solo si su grupo esta seleccionado.
            var dism = RunDismIfRequested(plan, selected, deepOptions);

            var outcome = new DeepCleanOutcome
            {
                ServicesStopped = servicesStopped,
                ServicesStarted = servicesStarted,
                Ownership = ownership,
                Dism = dism,
            };

            if (!outcome.IsEmpty)
            {
                report = report with { DeepClean = outcome };
            }
        }

        WriteLog(logDirectory, plan, report, freeBeforeGb, freeAfterGb);
        WriteHistory(historyPath, plan, report, freeBeforeGb, freeAfterGb);

        if (!string.IsNullOrWhiteSpace(resultPath))
        {
            WriteReport(report, resultPath!);
        }

        return report;
    }

    /// <summary>
    /// Servicios declarados por los grupos que de verdad se van a ejecutar,
    /// sin duplicados y en el orden del plan. Los grupos vetados (Trabajo, o
    /// Importante sin permiso) no aportan servicios.
    /// </summary>
    private static List<string> CollectServices(
        IReadOnlyList<GroupDefinition> groups,
        CleanOptions options)
    {
        var services = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var group in groups)
        {
            if (group.Risk == RiskLevel.Work)
            {
                continue;
            }

            if (group.Risk == RiskLevel.Important && !options.AllowProtected)
            {
                continue;
            }

            foreach (var raw in group.Services)
            {
                if (string.IsNullOrWhiteSpace(raw))
                {
                    continue;
                }

                var name = raw.Trim();
                if (seen.Add(name))
                {
                    services.Add(name);
                }
            }
        }

        return services;
    }

    private IReadOnlyList<ServiceControlResult> StopServices(IReadOnlyList<string> services)
    {
        if (services.Count == 0)
        {
            return Array.Empty<ServiceControlResult>();
        }

        try
        {
            return _serviceControl.Stop(services.ToArray());
        }
        catch (Exception ex)
        {
            return FailedServices(services, "no se pudo parar", ex);
        }
    }

    private IReadOnlyList<ServiceControlResult> StartServices(IReadOnlyList<string> services)
    {
        if (services.Count == 0)
        {
            return Array.Empty<ServiceControlResult>();
        }

        try
        {
            return _serviceControl.Start(services.ToArray());
        }
        catch (Exception ex)
        {
            return FailedServices(services, "no se pudo arrancar", ex);
        }
    }

    private static IReadOnlyList<ServiceControlResult> FailedServices(
        IReadOnlyList<string> services,
        string prefix,
        Exception ex)
    {
        return services
            .Select(name => new ServiceControlResult
            {
                ServiceName = name,
                Status = ServiceOperationStatus.Failed,
                Message = $"{prefix}: {ex.Message}",
            })
            .ToArray();
    }

    /// <summary>
    /// Prepara Windows.old (takeown + icacls) antes de borrar su contenido.
    /// Solo actua si se pidio, el plan trae <see cref="CleanPlan.AllowProtected"/>
    /// y el grupo esta en la seleccion.
    /// </summary>
    private IReadOnlyList<TakeOwnershipResult> TakeOwnershipForWindowsOld(
        CleanPlan plan,
        IReadOnlyList<GroupDefinition> groups,
        DeepCleanOptions options)
    {
        if (!options.TakeOwnershipForWindowsOld || !plan.AllowProtected)
        {
            return Array.Empty<TakeOwnershipResult>();
        }

        var results = new List<TakeOwnershipResult>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var group in groups)
        {
            if (!string.Equals(group.Id, WindowsOldGroupId, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            foreach (var entry in group.Entries)
            {
                if (string.IsNullOrWhiteSpace(entry.Path) || !seen.Add(entry.Path))
                {
                    continue;
                }

                try
                {
                    results.Add(_deepClean.TakeOwnership(entry.Path, options.Timeout));
                }
                catch (Exception ex)
                {
                    results.Add(new TakeOwnershipResult
                    {
                        Path = entry.Path,
                        Message = "error inesperado: " + ex.Message,
                    });
                }
            }
        }

        return results;
    }

    /// <summary>
    /// DISM solo si se pidio, el plan lo permite y el grupo
    /// <see cref="GroupKind.DeepComponent"/> esta seleccionado.
    /// </summary>
    private DismResult? RunDismIfRequested(
        CleanPlan plan,
        IReadOnlyList<GroupDefinition> groups,
        DeepCleanOptions options)
    {
        if (!options.RunDism ||
            !plan.AllowProtected ||
            !groups.Any(group => group.Kind == GroupKind.DeepComponent))
        {
            return null;
        }

        try
        {
            return _deepClean.RunDism(options.Timeout);
        }
        catch (Exception ex)
        {
            return new DismResult { Message = "error inesperado: " + ex.Message };
        }
    }

    /// <summary>
    /// Grupos del plan presentes en la lista recibida, sin duplicados y en el
    /// orden del plan. Un Id que no venga resuelto no se inventa.
    /// </summary>
    private static List<GroupDefinition> SelectGroups(
        CleanPlan plan,
        IReadOnlyList<GroupDefinition> groups)
    {
        var wanted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in plan.GroupIds ?? Array.Empty<string>())
        {
            if (!string.IsNullOrWhiteSpace(raw))
            {
                wanted.Add(raw.Trim());
            }
        }

        var selected = new List<GroupDefinition>();
        if (wanted.Count == 0)
        {
            return selected;
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var group in groups)
        {
            if (group is null || !wanted.Contains(group.Id) || !seen.Add(group.Id))
            {
                continue;
            }

            selected.Add(group);
        }

        return selected;
    }

    /// <summary>Informe JSON con sangria, en UTF-8 sin BOM.</summary>
    private static void WriteReport(CleanReport report, string resultPath)
    {
        var json = JsonSerializer.Serialize(
            report,
            new JsonSerializerOptions { WriteIndented = true });

        var directory = System.IO.Path.GetDirectoryName(resultPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        try
        {
            File.WriteAllText(resultPath, json, Utf8SinBom);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
            or System.Security.SecurityException)
        {
            throw new IOException(
                $"No se pudo escribir el resultado del plan: {resultPath}",
                ex);
        }
    }

    /// <summary>Registro de la pasada; cualquier fallo se ignora.</summary>
    private static void WriteLog(
        string? logDirectory,
        CleanPlan plan,
        CleanReport report,
        double freeBeforeGb,
        double freeAfterGb)
    {
        if (string.IsNullOrWhiteSpace(logDirectory))
        {
            return;
        }

        try
        {
            using var log = new RunLog(logDirectory);
            log.WriteLine("== RongoBoost: ejecucion de plan ==");
            log.WriteLine(
                "Plan",
                $"version={plan.Version} dryRun={plan.DryRun} " +
                $"allowProtected={plan.AllowProtected} ids={plan.GroupIds?.Length ?? 0}");
            log.WriteLine(
                "Disco",
                $"libreAntesGB={Number(freeBeforeGb)} libreDespuesGB={Number(freeAfterGb)}");
            log.WriteLine(
                "Totales",
                $"grupos={report.Results.Count} ok={report.OkCount} " +
                $"protegidos={report.ProtectedCount} omitidos={report.SkippedCount} " +
                $"liberadoBytes={report.TotalFreedBytes} " +
                $"duracionMs={report.Duration.TotalMilliseconds.ToString("0", Invariant)}");

            if (report.DeepClean is { } deep)
            {
                log.WriteLine(
                    "Profundo",
                    $"parados={deep.ServicesStopped.Count} " +
                    $"iniciados={deep.ServicesStarted.Count} " +
                    $"propiedad={deep.Ownership.Count} " +
                    $"dism={(deep.Dism is null ? "no" : deep.Dism.Succeeded ? "ok" : "fallo")}");

                foreach (var service in deep.ServicesStopped)
                {
                    log.WriteLine(
                        $"[{service.Status}] stop {service.ServiceName}",
                        service.Message ?? string.Empty);
                }

                foreach (var service in deep.ServicesStarted)
                {
                    log.WriteLine(
                        $"[{service.Status}] start {service.ServiceName}",
                        service.Message ?? string.Empty);
                }

                foreach (var ownership in deep.Ownership)
                {
                    log.WriteLine(
                        $"[propiedad={(ownership.Succeeded ? "ok" : "fallo")}] {ownership.Path}",
                        ownership.Message ?? string.Empty);
                }

                if (deep.Dism is { } dism)
                {
                    log.WriteLine(
                        $"[dism={(dism.Succeeded ? "ok" : "fallo")}] componentes",
                        $"exit={dism.ExitCode} " +
                        $"duracionMs={dism.Duration.TotalMilliseconds.ToString("0", Invariant)}" +
                        (string.IsNullOrWhiteSpace(dism.Message) ? string.Empty : " msg=" + dism.Message));
                }
            }

            foreach (var result in report.Results)
            {
                log.WriteLine(
                    $"[{result.Status}] {result.GroupId}",
                    $"freed={result.FreedBytes} deleted={result.DeletedCount} " +
                    $"failed={result.FailedCount} skipped={result.SkippedCount}" +
                    (string.IsNullOrWhiteSpace(result.Message) ? string.Empty : " msg=" + result.Message));
            }

            log.WriteLine("Fin de la ejecucion");
        }
        catch (Exception)
        {
            // El registro es trazabilidad: su fallo no afecta al resultado.
        }
    }

    /// <summary>Fila del historial; cualquier fallo se ignora.</summary>
    private static void WriteHistory(
        string? historyPath,
        CleanPlan plan,
        CleanReport report,
        double freeBeforeGb,
        double freeAfterGb)
    {
        if (string.IsNullOrWhiteSpace(historyPath))
        {
            return;
        }

        try
        {
            new HistoryStore(historyPath).Append(new HistoryEntry
            {
                Timestamp = DateTime.Now,
                DryRun = plan.DryRun,
                FreeBeforeGb = freeBeforeGb,
                FreeAfterGb = freeAfterGb,
                FreedGb = Math.Round(report.TotalFreedBytes / BytesPerGb, 3),
                Groups = report.Results.Count,
            });
        }
        catch (Exception)
        {
            // El historial es informativo: su fallo no afecta al resultado.
        }
    }

    private static string Number(double value)
    {
        return Math.Round(value, 3).ToString("0.###", Invariant);
    }
}
