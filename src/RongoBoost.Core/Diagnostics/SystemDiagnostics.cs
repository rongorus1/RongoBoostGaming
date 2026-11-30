using RongoBoost.Core.Models;
using RongoBoost.Core.Services;

namespace RongoBoost.Core.Diagnostics;

/// <summary>
/// Diagnostico real de drivers y redistribuibles. Es de solo lectura: no
/// instala, no descarga y no modifica el registro.
///
/// Fuentes, en este orden:
/// - Drivers: <c>pnputil /enum-drivers /format xml</c>; si falla o no encaja,
///   las claves de clase del registro (Display, Media, Net).
/// - GPU: <see cref="EnvironmentProbe.CaptureDevice"/> para adaptador y
///   proveedor, y la clase Display del registro para version y fecha.
/// - Dispositivos con problema: <c>pnputil /enum-devices /problem /format xml</c>.
///   No se interpreta texto localizado ni se lee el arbol <c>Enum</c>.
/// - Redistribuibles: registro (VC++), System32/SysWOW64 (DirectX heredado),
///   <c>dotnet --list-runtimes</c> (.NET Desktop 8) y EditionID (ediciones N).
///
/// Todas las fuentes se pueden inyectar. Ningun fallo sale hacia arriba: la
/// foto se devuelve parcial con el motivo en <see cref="DiagnosticsSnapshot.Notes"/>.
/// </summary>
public sealed class SystemDiagnostics : ISystemDiagnostics
{
    /// <summary>Tiempo maximo por comando externo.</summary>
    public static readonly TimeSpan CommandTimeout = TimeSpan.FromSeconds(20);

    /// <summary>Argumentos de la enumeracion de paquetes de driver.</summary>
    public const string PnputilDriversArguments = "/enum-drivers /format xml";

    /// <summary>Argumentos de la enumeracion de dispositivos con problema.</summary>
    public const string PnputilProblemArguments = "/enum-devices /problem /format xml";

    private const string PnputilExecutable = "pnputil";
    private const string DotnetExecutable = "dotnet";
    private const string DotnetListRuntimesArguments = "--list-runtimes";

    private const string DisplayClassName = "Display";
    private const string DisplayClassGuid = "4d36e968-e325-11ce-bfc1-08002be10318";
    private const string MediaClassGuid = "4d36e96c-e325-11ce-bfc1-08002be10318";
    private const string NetClassGuid = "4d36e972-e325-11ce-bfc1-08002be10318";

    private const string ClassKeyPrefix = @"SYSTEM\CurrentControlSet\Control\Class\";

    private const string VisualStudioRuntimeKey =
        @"SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes";

    private const string WowVisualStudioRuntimeKey =
        @"SOFTWARE\WOW6432Node\Microsoft\VisualStudio\14.0\VC\Runtimes";

    private const string DotnetSharedFxKey =
        @"SOFTWARE\dotnet\Setup\InstalledVersions\x64\sharedfx\Microsoft.WindowsDesktop.App";

    private const string WowDotnetSharedFxKey =
        @"SOFTWARE\WOW6432Node\dotnet\Setup\InstalledVersions\x64\sharedfx\Microsoft.WindowsDesktop.App";

    private const string CurrentVersionKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";

    /// <summary>
    /// Clases de reserva si <c>pnputil</c> no responde. Los nombres de valor
    /// (DriverVersion, DriverDate, DriverDesc, ProviderName) no estan
    /// documentados y Microsoft avisa de que pueden cambiar: se leen de forma
    /// tolerante y la fila se omite si no hay nada util.
    /// </summary>
    private static readonly (string ClassName, string Guid)[] FallbackClasses =
    {
        (DisplayClassName, DisplayClassGuid),
        ("Media", MediaClassGuid),
        ("Net", NetClassGuid),
    };

    private readonly IEnvironmentProbe _probe;
    private readonly ICommandRunner _commands;
    private readonly IRegistryReader _registry;
    private readonly Func<DateTimeOffset> _clock;

    /// <summary>Servicio real: sonda de entorno, procesos, registro y reloj.</summary>
    public SystemDiagnostics()
        : this(null, null, null)
    {
    }

    /// <summary>
    /// Servicio con costuras inyectables. Cualquier argumento nulo usa la
    /// implementacion real, de modo que la construccion nunca falla.
    /// </summary>
    /// <param name="probe">Sonda del equipo (adaptador grafico y proveedor).</param>
    /// <param name="commands">Ejecutor de procesos (pnputil, dotnet).</param>
    /// <param name="registry">Lector del registro.</param>
    /// <param name="clock">Reloj de la captura; por defecto la hora local.</param>
    public SystemDiagnostics(
        IEnvironmentProbe? probe,
        ICommandRunner? commands,
        IRegistryReader? registry,
        Func<DateTimeOffset>? clock = null)
    {
        _probe = probe ?? new EnvironmentProbe();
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

        // Los drivers y los redistribuibles son fuentes independientes: un
        // fallo en una no debe impedir la otra.
        try
        {
            var device = CaptureDevice(notes);
            drivers.AddRange(CollectDrivers(device, notes));
            problemDevicesAvailable = AppendProblemDevices(drivers, notes);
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
    // Drivers
    // -----------------------------------------------------------------

    private List<DriverInfo> CollectDrivers(DeviceInfo device, List<string> notes)
    {
        var result = new List<DriverInfo>();
        var packages = CollectDriverPackages(notes);
        var gpu = BuildGpuDriver(device, notes);

        if (gpu is not null)
        {
            result.Add(gpu);
        }

        foreach (var package in packages)
        {
            // La clase Display se representa una sola vez: con el adaptador
            // real (nombre legible y version del registro) cuando DXGI lo
            // identifica. Si no, se conservan las filas de la enumeracion.
            if (gpu is not null &&
                package.Class.Equals(DisplayClassName, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            result.Add(package);
        }

        return result;
    }

    private List<DriverInfo> CollectDriverPackages(List<string> notes)
    {
        var command = TryRun(PnputilExecutable, PnputilDriversArguments);
        if (command.Started &&
            command.ExitCode == 0 &&
            PnputilParser.TryParseDrivers(command.Output, out var parsed))
        {
            if (parsed.Count > 0)
            {
                return parsed;
            }

            notes.Add("pnputil no enumero ningun paquete de driver; se consulta el registro.");
        }
        else
        {
            notes.Add(DescribeFailure("pnputil /enum-drivers /format xml", command));
        }

        var fallback = new List<DriverInfo>();
        foreach (var (className, classGuid) in FallbackClasses)
        {
            fallback.AddRange(ReadClassEntries(className, classGuid, notes));
        }

        notes.Add(fallback.Count > 0
            ? $"Inventario de drivers desde el registro ({fallback.Count} entradas de Display, Media y Net)."
            : "Tampoco se pudo leer el inventario de drivers desde el registro.");

        return fallback;
    }

    /// <summary>
    /// Entradas de una clase del registro: subclaves numericas (0000, 0001...)
    /// con DriverDesc, ProviderName, DriverVersion y DriverDate.
    /// </summary>
    private List<DriverInfo> ReadClassEntries(string className, string classGuid, List<string> notes)
    {
        var entries = new List<DriverInfo>();
        var classKey = ClassKeyPrefix + "{" + classGuid + "}";

        IReadOnlyList<string> subKeys;
        try
        {
            subKeys = _registry.GetSubKeyNames(classKey);
        }
        catch (Exception ex)
        {
            notes.Add($"No se pudo enumerar la clase {className}: {ex.Message}");
            return entries;
        }

        foreach (var subKey in subKeys)
        {
            if (string.IsNullOrWhiteSpace(subKey) || !subKey.All(char.IsAsciiDigit))
            {
                continue;
            }

            var instanceKey = classKey + "\\" + subKey;
            var description = ReadString(instanceKey, "DriverDesc");
            var version = ReadString(instanceKey, "DriverVersion");
            if (string.IsNullOrWhiteSpace(description) && string.IsNullOrWhiteSpace(version))
            {
                continue;
            }

            entries.Add(new DriverInfo
            {
                Class = className,
                Name = description ?? string.Empty,
                Provider = ReadString(instanceKey, "ProviderName") ?? string.Empty,
                Version = version ?? string.Empty,
                Date = DriverDateText.TryParse(ReadString(instanceKey, "DriverDate")),
            });
        }

        return entries;
    }

    private DriverInfo? BuildGpuDriver(DeviceInfo device, List<string> notes)
    {
        var name = device.GpuName?.Trim();
        if (string.IsNullOrWhiteSpace(name) ||
            name.Equals("Desconocido", StringComparison.OrdinalIgnoreCase))
        {
            notes.Add(
                "No se identifico el adaptador grafico (DXGI); la clase Display " +
                "se informa tal como la enumera Windows.");
            return null;
        }

        var display = FindDisplayDriver(name, notes);
        if (display is null)
        {
            notes.Add(
                "No se encontro la entrada de la clase Display en el registro; " +
                "la GPU se informa sin version ni fecha.");
        }

        return new DriverInfo
        {
            Class = DisplayClassName,
            Name = name,
            Provider = string.IsNullOrWhiteSpace(device.GpuVendor)
                ? "Desconocido"
                : device.GpuVendor.Trim(),
            Version = display?.Version ?? string.Empty,
            Date = display?.Date,
        };
    }

    private DriverInfo? FindDisplayDriver(string adapterName, List<string> notes)
    {
        var candidates = ReadClassEntries(DisplayClassName, DisplayClassGuid, notes)
            .Where(candidate => candidate.Name.Length > 0)
            .ToList();

        if (candidates.Count == 0)
        {
            return null;
        }

        var exact = candidates.FirstOrDefault(candidate =>
            candidate.Name.Equals(adapterName, StringComparison.OrdinalIgnoreCase));
        if (exact is not null)
        {
            return exact;
        }

        var relaxed = candidates.FirstOrDefault(candidate =>
            candidate.Name.Contains(adapterName, StringComparison.OrdinalIgnoreCase) ||
            adapterName.Contains(candidate.Name, StringComparison.OrdinalIgnoreCase));
        if (relaxed is not null)
        {
            return relaxed;
        }

        return candidates.FirstOrDefault(candidate => !string.IsNullOrWhiteSpace(candidate.Version));
    }

    private DeviceInfo CaptureDevice(List<string> notes)
    {
        try
        {
            // Probe() reutiliza EnvironmentProbe.CaptureDevice() por dentro: la
            // misma fuente de adaptador y proveedor que el resto del producto.
            return _probe.Probe()?.Device ?? new DeviceInfo();
        }
        catch (Exception ex)
        {
            notes.Add("No se pudo leer el adaptador grafico: " + ex.Message);
            return new DeviceInfo();
        }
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

        drivers.AddRange(devices);
        return true;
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
