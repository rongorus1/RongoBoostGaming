using RongoBoost.Core.Models;
using RongoBoost.Core.Services;

namespace RongoBoost.Core.Diagnostics;

/// <summary>
/// Diagnostico real de dispositivos instalados y redistribuibles. Es de solo
/// lectura: no instala, no descarga y no modifica el registro.
///
/// Fuentes, en este orden:
/// - Hardware: CPU desde <c>HARDWARE\DESCRIPTION\System\CentralProcessor\0</c>,
///   placa y chasis desde SMBIOS y GPU desde DXGI (via <see cref="IEnvironmentProbe"/>),
///   con el driver Display como respaldo de la GPU.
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

    private const string ProcessorKey =
        @"HARDWARE\DESCRIPTION\System\CentralProcessor\0";

    private readonly IEnvironmentProbe _probe;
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
    /// Sonda del equipo. Aporta la placa y la GPU; el inventario sigue leyendo
    /// el registro como fuente de verdad.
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
        _probe = probe ?? new EnvironmentProbe();
        _commands = commands ?? new ProcessCommandRunner();
        _registry = registry ?? new WindowsRegistryReader();
        _clock = clock ?? (() => DateTimeOffset.Now);
    }

    /// <inheritdoc />
    public DiagnosticsSnapshot Collect()
    {
        var notes = new List<string>();
        var allDrivers = new List<DriverInfo>();
        var reviews = new List<DriverReview>();
        var runtimes = new List<RuntimeInfo>();
        var problemDevicesAvailable = false;

        // El reloj se resuelve antes que nada: los reviews por antiguedad
        // dependen de el y un fallo del reloj no debe invalidar la captura.
        DateTimeOffset capturedAt;
        try
        {
            capturedAt = _clock();
        }
        catch (Exception)
        {
            capturedAt = DateTimeOffset.Now;
        }

        // Los dispositivos y los redistribuibles son fuentes independientes:
        // un fallo en una no debe impedir la otra.
        try
        {
            allDrivers.AddRange(CollectDrivers(notes));
            problemDevicesAvailable = AppendProblemDevices(allDrivers, notes);

            // Los reviews se calculan sobre la lista completa (instalados y
            // dispositivos con problema) antes del tope por clase, para que no
            // se pierdan las filas que la UI oculta con "y N mas".
            reviews.AddRange(DriverReviewPolicy.Build(allDrivers, capturedAt));
        }
        catch (Exception ex)
        {
            notes.Add("El inventario de drivers se interrumpio: " + ex.Message);
        }

        // El hardware y los consejos usan la lista completa: el tope de 12 por
        // clase es solo una decision de presentacion.
        var hardware = BuildHardware(allDrivers);
        AddHardwareNotes(hardware, notes);

        List<DriverInfo> shown;
        try
        {
            shown = ApplyClassLimit(allDrivers, notes);
            shown.Sort(CompareDrivers);
        }
        catch (Exception ex)
        {
            notes.Add("No se pudo aplicar el tope por clase: " + ex.Message);
            shown = allDrivers;
            shown.Sort(CompareDrivers);
        }

        try
        {
            runtimes.AddRange(RuntimeEvaluator.Evaluate(CaptureRuntimeEvidence(notes)));
        }
        catch (Exception ex)
        {
            notes.Add("No se pudieron evaluar los redistribuibles: " + ex.Message);
        }

        return new DiagnosticsSnapshot
        {
            Drivers = shown,
            Runtimes = runtimes,
            Hardware = hardware,
            Advice = HardwareAdvicePolicy.Build(hardware, allDrivers),
            Reviews = reviews,
            ProblemDeviceCount = allDrivers.Count(driver => driver.IsProblem),
            TotalDriverCount = allDrivers.Count(driver => !driver.IsProblem),
            ProblemDevicesAvailable = problemDevicesAvailable,
            CapturedAt = capturedAt,
            Notes = notes,
        };
    }

    // -----------------------------------------------------------------
    // Dispositivos instalados (claves de clase)
    // -----------------------------------------------------------------

    /// <summary>
    /// Lee los dispositivos instalados y los deduplica. Devuelve la lista
    /// completa, sin tope: <see cref="Collect"/> calcula los reviews sobre ella
    /// y despues aplica el recorte por clase para lo que se muestra.
    /// </summary>
    private List<DriverInfo> CollectDrivers(List<string> notes)
    {
        var installed = ReadInstalledDevices(notes);
        return Deduplicate(installed, notes);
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
    // Hardware (CPU, placa y GPU)
    // -----------------------------------------------------------------

    /// <summary>
    /// Compone el hardware identificado. La CPU se lee del registro; placa,
    /// chasis y GPU vienen de la sonda. Si la GPU no se identifica por DXGI se
    /// usa el primer driver Display sano del inventario como respaldo.
    /// Nunca lanza: cada fuente degrada a "Desconocido".
    /// </summary>
    private HardwareInfo BuildHardware(IReadOnlyList<DriverInfo> drivers)
    {
        var cpuName = ReadString(ProcessorKey, "ProcessorNameString")?.Trim();
        var vendorIdentifier = ReadString(ProcessorKey, "VendorIdentifier")?.Trim();
        var cpuVendor = MapCpuVendor(vendorIdentifier);
        var cpuMhz = ReadInt32(ProcessorKey, "~MHz") ?? 0;

        DeviceInfo device;
        try
        {
            device = _probe.Probe().Device ?? new DeviceInfo();
        }
        catch (Exception)
        {
            device = new DeviceInfo();
        }

        var gpuName = IsUnknownText(device.GpuName) ? null : device.GpuName.Trim();
        var gpuVendor = IsUnknownText(device.GpuVendor) ? null : device.GpuVendor.Trim();

        if (gpuName is null)
        {
            var display = drivers.FirstOrDefault(row =>
                row.Class.Equals("Display", StringComparison.OrdinalIgnoreCase) &&
                !row.IsProblem);

            if (display is not null && !string.IsNullOrWhiteSpace(display.Name))
            {
                gpuName = display.Name.Trim();
                gpuVendor = string.IsNullOrWhiteSpace(display.Provider)
                    ? null
                    : display.Provider.Trim();
            }
        }

        return new HardwareInfo
        {
            CpuName = string.IsNullOrWhiteSpace(cpuName) ? "Desconocido" : cpuName,
            CpuVendor = cpuVendor,
            CpuLogicalProcessors = Environment.ProcessorCount,
            CpuMhz = cpuMhz > 0 ? cpuMhz : 0,
            ChipsetFamily = cpuVendor,
            BoardManufacturer = device.BoardManufacturer,
            BoardProduct = device.BoardProduct,
            SystemManufacturer = device.Manufacturer,
            SystemModel = device.Model,
            Chassis = device.Chassis,
            GpuName = gpuName ?? "Desconocido",
            GpuVendor = gpuVendor ?? "Desconocido",
        };
    }

    /// <summary>Anade una nota breve solo cuando falta la CPU o la placa.</summary>
    private static void AddHardwareNotes(HardwareInfo hardware, List<string> notes)
    {
        if (IsUnknownText(hardware.CpuName))
        {
            notes.Add("No se pudo identificar la CPU; la familia de chipset queda sin determinar.");
        }

        if (IsUnknownText(hardware.BoardManufacturer) &&
            IsUnknownText(hardware.BoardProduct))
        {
            notes.Add("No se pudo identificar la placa base; el enlace de soporte es Windows Update.");
        }
    }

    private static string MapCpuVendor(string? vendorIdentifier)
    {
        if (string.IsNullOrWhiteSpace(vendorIdentifier))
        {
            return "Desconocido";
        }

        var value = vendorIdentifier.Trim();
        if (value.Equals("GenuineIntel", StringComparison.OrdinalIgnoreCase))
        {
            return "Intel";
        }

        if (value.Equals("AuthenticAMD", StringComparison.OrdinalIgnoreCase))
        {
            return "AMD";
        }

        return "Desconocido";
    }

    private static bool IsUnknownText(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        var text = value.Trim();
        return text.Equals("Desconocido", StringComparison.OrdinalIgnoreCase) ||
               text.Equals("System manufacturer", StringComparison.OrdinalIgnoreCase) ||
               text.Equals("System Product Name", StringComparison.OrdinalIgnoreCase) ||
               text.Equals("To be filled by O.E.M.", StringComparison.OrdinalIgnoreCase) ||
               text.Equals("Default string", StringComparison.OrdinalIgnoreCase) ||
               text.Equals("OEM", StringComparison.OrdinalIgnoreCase);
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
            // pnputil describe el dispositivo con DeviceDescription, mientras
            // que el registro usa DriverDesc. Si es la misma pieza, se marca la
            // fila existente en vez de duplicarla en el inventario y en el
            // conteo de problemas.
            var index = drivers.FindIndex(existing => SameDevice(existing, device));
            if (index >= 0)
            {
                var existing = drivers[index];
                drivers[index] = existing with
                {
                    IsProblem = true,
                    ProblemCode = device.ProblemCode,
                    Name = string.IsNullOrWhiteSpace(existing.Name) ? device.Name : existing.Name,
                    Provider = string.IsNullOrWhiteSpace(existing.Provider)
                        ? device.Provider
                        : existing.Provider,
                };
            }
            else
            {
                drivers.Add(Enrich(device));
            }
        }

        return true;
    }

    /// <summary>
    /// True si dos filas describen la misma pieza. Se compara la clase y el
    /// identificador de hardware cuando ambos existen; si no, el nombre. No se
    /// comparan versiones: pnputil no las publica.
    /// </summary>
    private static bool SameDevice(DriverInfo left, DriverInfo right)
    {
        if (!left.Class.Equals(right.Class, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(left.MatchingDeviceId) &&
            !string.IsNullOrWhiteSpace(right.MatchingDeviceId) &&
            left.MatchingDeviceId.Equals(
                right.MatchingDeviceId,
                StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        // pnputil puede publicar un InstanceId distinto del MatchingDeviceId
        // del registro; el nombre es el respaldo practico.
        return !string.IsNullOrWhiteSpace(left.Name) &&
               left.Name.Equals(right.Name, StringComparison.OrdinalIgnoreCase);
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
