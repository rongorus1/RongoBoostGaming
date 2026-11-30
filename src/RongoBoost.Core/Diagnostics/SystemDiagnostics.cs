using RongoBoost.Core.Services;

namespace RongoBoost.Core.Diagnostics;

/// <summary>
/// Diagnostico real de dispositivos instalados y redistribuibles. Es de solo
/// lectura: no instala, no descarga y no modifica el registro.
///
/// Fuentes, en este orden:
/// - Inventario: claves de clase del registro
///   (<c>HKLM\SYSTEM\CurrentControlSet\Control\Class\{GUID}\NNNN</c>). Cada
///   subclave con <c>DriverDesc</c> es un dispositivo instalado, igual que en
///   el Administrador de dispositivos. Los paquetes fantasma del DriverStore
///   no tienen entrada de clase, asi que no aparecen.
/// - Dispositivos con problema: <c>pnputil /enum-devices /problem /format xml</c>.
///   No se interpreta texto localizado ni se lee el arbol <c>Enum</c>.
/// - Redistribuibles: registro (VC++), System32/SysWOW64 (DirectX heredado),
///   <c>dotnet --list-runtimes</c> (.NET Desktop 8) y EditionID (ediciones N).
///
/// <c>pnputil /enum-drivers</c> ya no se usa: enumera paquetes, no dispositivos.
///
/// Todas las fuentes se pueden inyectar. Ningun fallo sale hacia arriba: la
/// foto se devuelve parcial con el motivo en <see cref="DiagnosticsSnapshot.Notes"/>.
/// </summary>
public sealed class SystemDiagnostics : ISystemDiagnostics
{
    /// <summary>Tiempo maximo por comando externo.</summary>
    public static readonly TimeSpan CommandTimeout = TimeSpan.FromSeconds(20);

    /// <summary>Argumentos de la enumeracion de dispositivos con problema.</summary>
    public const string PnputilProblemArguments = "/enum-devices /problem /format xml";

    private const string PnputilExecutable = "pnputil";
    private const string DotnetExecutable = "dotnet";
    private const string DotnetListRuntimesArguments = "--list-runtimes";

    private const string ClassRootKey = @"SYSTEM\CurrentControlSet\Control\Class";

    private const string VisualStudioRuntimeKey =
        @"SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes";

    private const string WowVisualStudioRuntimeKey =
        @"SOFTWARE\WOW6432Node\Microsoft\VisualStudio\14.0\VC\Runtimes";

    private const string DotnetSharedFxKey =
        @"SOFTWARE\dotnet\Setup\InstalledVersions\x64\sharedfx\Microsoft.WindowsDesktop.App";

    private const string WowDotnetSharedFxKey =
        @"SOFTWARE\WOW6432Node\dotnet\Setup\InstalledVersions\x64\sharedfx\Microsoft.WindowsDesktop.App";

    private const string CurrentVersionKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";

    private readonly ICommandRunner _commands;
    private readonly IRegistryReader _registry;
    private readonly Func<DateTimeOffset> _clock;

    /// <summary>Servicio real: procesos, registro y reloj del equipo.</summary>
    public SystemDiagnostics()
        : this(null, null, null)
    {
    }

    /// <summary>
    /// Servicio con costuras inyectables. Cualquier argumento nulo usa la
    /// implementacion real, de modo que la construccion nunca falla.
    /// </summary>
    /// <param name="probe">
    /// Sonda del equipo. Se conserva en la firma por compatibilidad, pero el
    /// inventario ya no depende de ella: la fuente de verdad es el registro.
    /// </param>
    /// <param name="commands">Ejecutor de procesos (pnputil, dotnet).</param>
    /// <param name="registry">Lector del registro.</param>
    /// <param name="clock">Reloj de la captura; por defecto la hora local.</param>
    public SystemDiagnostics(
        IEnvironmentProbe? probe,
        ICommandRunner? commands,
        IRegistryReader? registry,
        Func<DateTimeOffset>? clock = null)
    {
        _ = probe;
        _commands = commands ?? new ProcessCommandRunner();
        _registry = registry ?? new WindowsRegistryReader();
        _clock = clock ?? (() => DateTimeOffset.Now);
    }

    /// <inheritdoc />
    public DiagnosticsSnapshot Collect()
    {
        var notes = new List<string>();
        var drivers = new List<DriverInfo>();
        var runtimes = new List<RuntimeInfo>();
        var problemDevicesAvailable = false;
        var capturedAt = DateTimeOffset.Now;

        // Los dispositivos y los redistribuibles son fuentes independientes:
        // un fallo en una no debe impedir la otra.
        try
        {
            drivers.AddRange(CollectDrivers(notes));
            problemDevicesAvailable = AppendProblemDevices(drivers, notes);

            // Los problemas se quedan al final; el resto, por importancia.
            drivers.Sort(CompareDrivers);
        }
        catch (Exception ex)
        {
            notes.Add("El inventario de drivers se interrumpio: " + ex.Message);
        }

        try
        {
            runtimes.AddRange(RuntimeEvaluator.Evaluate(CaptureRuntimeEvidence(notes)));
        }
        catch (Exception ex)
        {
            notes.Add("No se pudieron evaluar los redistribuibles: " + ex.Message);
        }

        try
        {
            capturedAt = _clock();
        }
        catch (Exception)
        {
            capturedAt = DateTimeOffset.Now;
        }

        return new DiagnosticsSnapshot
        {
            Drivers = drivers,
            Runtimes = runtimes,
            ProblemDevicesAvailable = problemDevicesAvailable,
            CapturedAt = capturedAt,
            Notes = notes,
        };
    }

    // -----------------------------------------------------------------
    // Dispositivos instalados (claves de clase)
    // -----------------------------------------------------------------

    private List<DriverInfo> CollectDrivers(List<string> notes)
    {
        var installed = ReadInstalledDevices(notes);
        var unique = Deduplicate(installed, notes);
        return ApplyClassLimit(unique, notes);
    }

    /// <summary>
    /// Recorre <c>Control\Class</c>. Solo se abren las clases de hardware
    /// relevantes; cada subclave con <c>DriverDesc</c> se convierte en una
    /// fila. Un valor ausente queda vacio o null, nunca inventado.
    /// </summary>
    private List<DriverInfo> ReadInstalledDevices(List<string> notes)
    {
        var result = new List<DriverInfo>();

        IReadOnlyList<string> classIds;
        try
        {
            classIds = _registry.GetSubKeyNames(ClassRootKey);
        }
        catch (Exception ex)
        {
            notes.Add("No se pudo enumerar las clases de dispositivo: " + ex.Message);
            return result;
        }

        if (classIds.Count == 0)
        {
            notes.Add("El registro no devolvio clases de dispositivo; el inventario queda vacio.");
            return result;
        }

        var readableClasses = 0;
        var withoutDescription = 0;

        foreach (var classId in classIds)
        {
            if (string.IsNullOrWhiteSpace(classId))
            {
                continue;
            }

            var classKey = ClassRootKey + "\\" + classId;
            var className = ReadString(classKey, "Class")?.Trim();
            if (string.IsNullOrWhiteSpace(className))
            {
                className = DriverCatalog.KnownClassName(classId);
            }

            // Extension, SoftwareComponent, Volume y demas servicio o
            // virtuales se descartan antes de leer sus instancias.
            if (string.IsNullOrWhiteSpace(className) ||
                !DriverCatalog.IsRelevant(className))
            {
                continue;
            }

            IReadOnlyList<string> instances;
            try
            {
                instances = _registry.GetSubKeyNames(classKey);
            }
            catch (Exception ex)
            {
                notes.Add($"No se pudo enumerar la clase {className}: {ex.Message}");
                continue;
            }

            var importance = DriverCatalog.Classify(className) ?? DriverImportance.Low;
            var foundInClass = false;

            foreach (var instance in instances)
            {
                if (string.IsNullOrWhiteSpace(instance))
                {
                    continue;
                }

                var instanceKey = classKey + "\\" + instance;
                var description = ReadString(instanceKey, "DriverDesc")?.Trim();
                if (string.IsNullOrWhiteSpace(description))
                {
                    withoutDescription++;
                    continue;
                }

                var provider = ReadString(instanceKey, "ProviderName")?.Trim() ?? string.Empty;
                var update = DriverCatalog.ResolveUpdate(className, provider);

                result.Add(new DriverInfo
                {
                    Class = className,
                    Name = description,
                    Provider = provider,
                    Version = ReadString(instanceKey, "DriverVersion")?.Trim() ?? string.Empty,
                    Date = DriverDateText.TryParse(ReadString(instanceKey, "DriverDate")),
                    MatchingDeviceId = ReadString(instanceKey, "MatchingDeviceId")?.Trim(),
                    InfPath = ReadString(instanceKey, "InfPath")?.Trim(),
                    Importance = importance,
                    UpdateKind = update.Kind,
                    UpdateUrl = update.Url,
                    UpdateLabel = update.Label,
                });
                foundInClass = true;
            }

            if (foundInClass)
            {
                readableClasses++;
            }
        }

        notes.Add(
            $"Inventario de dispositivos instalados desde el registro: " +
            $"{result.Count} dispositivos en {readableClasses} clases " +
            $"({withoutDescription} subclaves sin DriverDesc).");

        return result;
    }

    /// <summary>
    /// Misma clase + nombre + version = mismo dispositivo. Windows repite la
    /// misma descripcion en varias instancias (HID, USB, teclados virtuales) y
    /// el usuario solo ve una entrada logica en el Administrador de dispositivos.
    /// </summary>
    private static List<DriverInfo> Deduplicate(List<DriverInfo> rows, List<string> notes)
    {
        if (rows.Count == 0)
        {
            return rows;
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var unique = new List<DriverInfo>(rows.Count);

        foreach (var row in rows)
        {
            var key = row.Class + "\u001f" + row.Name + "\u001f" + row.Version;
            if (seen.Add(key))
            {
                unique.Add(row);
            }
        }

        var removed = rows.Count - unique.Count;
        if (removed > 0)
        {
            notes.Add(
                $"Inventario: {removed} filas duplicadas descartadas " +
                "(misma clase, nombre y version).");
        }

        return unique;
    }

    /// <summary>
    /// Tope por clase. La ultima fila conservada de una clase recortada queda
    /// marcada con <see cref="DriverInfo.IsTruncated"/> y el numero de filas
    /// ocultas, para que la UI pueda decir "y N mas".
    /// </summary>
    private static List<DriverInfo> ApplyClassLimit(List<DriverInfo> rows, List<string> notes)
    {
        var result = new List<DriverInfo>(rows.Count);
        var truncatedClasses = 0;

        foreach (var group in rows.GroupBy(row => row.Class, StringComparer.OrdinalIgnoreCase))
        {
            var ordered = group
                .OrderBy(row => row.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(row => row.Version, StringComparer.OrdinalIgnoreCase)
                .ToList();

            var take = Math.Min(DriverCatalog.MaxRowsPerClass, ordered.Count);
            for (var index = 0; index < take; index++)
            {
                var row = ordered[index];
                if (index == take - 1 && ordered.Count > take)
                {
                    row = row with
                    {
                        IsTruncated = true,
                        HiddenCount = ordered.Count - take,
                    };
                    truncatedClasses++;
                }

                result.Add(row);
            }
        }

        if (truncatedClasses > 0)
        {
            notes.Add(
                $"Inventario: {truncatedClasses} clases recortadas a " +
                $"{DriverCatalog.MaxRowsPerClass} filas por clase.");
        }

        return result;
    }

    /// <summary>
    /// Orden del snapshot: dispositivos sanos primero, por importancia, clase y
    /// nombre; los dispositivos con problema se agrupan al final.
    /// </summary>
    private static int CompareDrivers(DriverInfo left, DriverInfo right)
    {
        var byProblem = left.IsProblem.CompareTo(right.IsProblem);
        if (byProblem != 0)
        {
            return byProblem;
        }

        var byImportance = left.Importance.CompareTo(right.Importance);
        if (byImportance != 0)
        {
            return byImportance;
        }

        var byClass = string.Compare(left.Class, right.Class, StringComparison.OrdinalIgnoreCase);
        if (byClass != 0)
        {
            return byClass;
        }

        var byName = string.Compare(left.Name, right.Name, StringComparison.OrdinalIgnoreCase);
        return byName != 0
            ? byName
            : string.Compare(left.Version, right.Version, StringComparison.OrdinalIgnoreCase);
    }

    // -----------------------------------------------------------------
    // Dispositivos con problema
    // -----------------------------------------------------------------

    private bool AppendProblemDevices(List<DriverInfo> drivers, List<string> notes)
    {
        var command = TryRun(PnputilExecutable, PnputilProblemArguments);
        if (!command.Started || command.ExitCode != 0)
        {
            notes.Add(DescribeFailure("pnputil /enum-devices /problem /format xml", command));
            return false;
        }

        if (!PnputilParser.TryParseProblemDevices(command.Output, out var devices))
        {
            notes.Add("pnputil /enum-devices /problem devolvio una salida que no es XML valido.");
            return false;
        }

        foreach (var device in devices)
        {
            drivers.Add(Enrich(device));
        }

        return true;
    }

    /// <summary>
    /// Completa una fila de pnputil con la importancia y la fuente de
    /// actualizacion que ya usan los dispositivos del registro.
    /// </summary>
    private static DriverInfo Enrich(DriverInfo driver)
    {
        var update = DriverCatalog.ResolveUpdate(driver.Class, driver.Provider);
        return driver with
        {
            Importance = DriverCatalog.Classify(driver.Class) ?? driver.Importance,
            UpdateKind = update.Kind,
            UpdateUrl = update.Url,
            UpdateLabel = update.Label,
        };
    }

    // -----------------------------------------------------------------
    // Redistribuibles
    // -----------------------------------------------------------------

    private RuntimeEvidence CaptureRuntimeEvidence(List<string> notes)
    {
        var (vcX64Installed, vcX64Version) = ReadVcRuntime("x64");
        var (vcX86Installed, vcX86Version) = ReadVcRuntime("x86");

        var dotnet = TryRun(DotnetExecutable, DotnetListRuntimesArguments);
        var dotnetAvailable = dotnet.Started && dotnet.ExitCode == 0;
        if (!dotnetAvailable)
        {
            notes.Add(DescribeFailure("dotnet --list-runtimes", dotnet));
        }

        return new RuntimeEvidence
        {
            VcRuntimeX64Installed = vcX64Installed,
            VcRuntimeX64Version = vcX64Version,
            VcRuntimeX86Installed = vcX86Installed,
            VcRuntimeX86Version = vcX86Version,
            D3dx9Present = DirectXFileExists("d3dx9_43.dll", notes),
            D3dCompiler47Present = DirectXFileExists("d3dcompiler_47.dll", notes),
            DotnetRuntimes = dotnetAvailable
                ? SplitLines(dotnet.Output)
                : Array.Empty<string>(),
            DotnetProbeAvailable = dotnetAvailable,
            DotnetDesktop8InRegistry = dotnetAvailable ? null : ReadDotnetDesktop8RegistryHint(),
            WindowsEditionId = ReadString(CurrentVersionKey, "EditionID"),
        };
    }

    /// <summary>
    /// VC++ 2015-2022: DWORD <c>Installed</c> y <c>Version</c> del tipo
    /// <c>v14.xx.yyyyy.0</c>. Se revisan la vista normal y WOW6432Node.
    /// </summary>
    private (bool? Installed, string? Version) ReadVcRuntime(string architecture)
    {
        var primary = ReadVcValue(VisualStudioRuntimeKey + "\\" + architecture);
        var wow = ReadVcValue(WowVisualStudioRuntimeKey + "\\" + architecture);

        if (primary.Installed == 1)
        {
            return (true, primary.Version);
        }

        if (wow.Installed == 1)
        {
            return (true, wow.Version);
        }

        var version = primary.Version ?? wow.Version;
        if (version is not null && primary.Installed is null && wow.Installed is null)
        {
            // Tolerancia: sin el DWORD documentado, la version basta.
            return (true, version);
        }

        return (false, version);
    }

    private (int? Installed, string? Version) ReadVcValue(string key)
    {
        return (ReadInt32(key, "Installed"), ReadString(key, "Version"));
    }

    /// <summary>
    /// Pista secundaria para .NET Desktop 8: nombres de valor que empiezan por
    /// 8.0. en la clave sharedfx, en ambas vistas.
    /// </summary>
    private bool? ReadDotnetDesktop8RegistryHint()
    {
        foreach (var key in new[] { DotnetSharedFxKey, WowDotnetSharedFxKey })
        {
            IReadOnlyList<string> names;
            try
            {
                names = _registry.GetValueNames(key);
            }
            catch (Exception)
            {
                continue;
            }

            if (names.Any(name => name.StartsWith("8.0.", StringComparison.Ordinal)))
            {
                return true;
            }
        }

        return false;
    }

    private bool? DirectXFileExists(string fileName, List<string> notes)
    {
        try
        {
            var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            if (string.IsNullOrWhiteSpace(windows))
            {
                windows = @"C:\Windows";
            }

            var system32 = Path.Combine(windows, "System32", fileName);
            var sysWow64 = Path.Combine(windows, "SysWOW64", fileName);
            return File.Exists(system32) || File.Exists(sysWow64);
        }
        catch (Exception ex)
        {
            notes.Add($"No se pudo comprobar {fileName}: {ex.Message}");
            return null;
        }
    }

    // -----------------------------------------------------------------
    // Utilidades tolerantes
    // -----------------------------------------------------------------

    private CommandResult TryRun(string fileName, string arguments)
    {
        try
        {
            return _commands.Run(fileName, arguments, CommandTimeout);
        }
        catch (Exception ex)
        {
            return new CommandResult
            {
                Started = false,
                Error = ex.Message,
            };
        }
    }

    private string? ReadString(string subKey, string valueName)
    {
        try
        {
            return _registry.ReadString(subKey, valueName);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private int? ReadInt32(string subKey, string valueName)
    {
        try
        {
            return _registry.ReadInt32(subKey, valueName);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static string DescribeFailure(string what, CommandResult command)
    {
        if (!command.Started)
        {
            return $"{what} no se pudo ejecutar: {FirstLine(command.Error)}";
        }

        if (command.TimedOut)
        {
            return $"{what} agoto el tiempo de espera ({CommandTimeout.TotalSeconds:0} s).";
        }

        return command.ExitCode != 0
            ? $"{what} devolvio el codigo {command.ExitCode}: {FirstLine(command.Error)}"
            : $"{what} devolvio una salida que no es XML valido.";
    }

    private static string FirstLine(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return "sin detalle";
        }

        var line = text.Replace("\r", string.Empty, StringComparison.Ordinal)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .FirstOrDefault();
        return string.IsNullOrWhiteSpace(line) ? "sin detalle" : line;
    }

    private static IReadOnlyList<string> SplitLines(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return Array.Empty<string>();
        }

        return text
            .Replace("\r", string.Empty, StringComparison.Ordinal)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }
}
