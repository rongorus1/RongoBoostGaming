using RongoBoost.Core.Diagnostics;
using RongoBoost.Core.Models;
using RongoBoost.Core.Services;

namespace RongoBoost.SelfTest;

/// <summary>
/// Suite de la capa de diagnostico (drivers y redistribuibles).
///
/// Es completamente hermetica: inyecta el ejecutor de procesos, el lector del
/// registro y la sonda del equipo, asi que no lanza pnputil ni dotnet y no
/// toca el registro real. La comprobacion con datos de este equipo se hace
/// aparte, desde un programa temporal, para no acoplar el SelfTest a la maquina.
///
/// Los XML de ejemplo empiezan en la columna 0 a proposito: la declaracion XML
/// tiene que ser el primer caracter del documento.
/// </summary>
[SelfTestSuite]
internal static class DiagnosticsSuite
{
    private const string EmptyProblemXml = """
<?xml version="1.0" encoding="utf-8"?>
<PnpUtil Version="10.0.22621" Command="/enum-devices /problem /format xml">
No se encontro ningun dispositivo en el sistema.
</PnpUtil>
""";

    private const string ThreeDriversXml = """
<?xml version="1.0" encoding="utf-8"?>
<PnpUtil Version="10.0.22621" Command="/enum-drivers /format xml">
  <Driver DriverName="oem10.inf">
    <OriginalName>netwtw10.inf</OriginalName>
    <ProviderName>Intel</ProviderName>
    <ClassName>Net</ClassName>
    <ClassGuid>{4d36e972-e325-11ce-bfc1-08002be10318}</ClassGuid>
    <DriverVersion>02/13/2025 22.250.1.2</DriverVersion>
  </Driver>
  <Driver DriverName="oem21.inf">
    <OriginalName>rt640x64.inf</OriginalName>
    <ProviderName>Realtek</ProviderName>
    <ClassName>MEDIA</ClassName>
    <ClassGuid>{4d36e96c-e325-11ce-bfc1-08002be10318}</ClassGuid>
    <DriverVersion>11/21/2026 6.0.9689.1</DriverVersion>
  </Driver>
  <Driver DriverName="oem32.inf">
    <OriginalName>usbvideo.inf</OriginalName>
    <ProviderName>Microsoft</ProviderName>
    <ClassName>USB</ClassName>
    <ClassGuid>{36fc9e60-c465-11cf-8056-444553540000}</ClassGuid>
    <DriverVersion>07/25/2024 10.0.22621.1</DriverVersion>
  </Driver>
</PnpUtil>
""";

    private const string DisplayAndNetXml = """
<?xml version="1.0" encoding="utf-8"?>
<PnpUtil Version="10.0.22621" Command="/enum-drivers /format xml">
  <Driver DriverName="oem70.inf">
    <OriginalName>nv_dispi.inf</OriginalName>
    <ProviderName>NVIDIA</ProviderName>
    <ClassName>Display</ClassName>
    <ClassGuid>{4d36e968-e325-11ce-bfc1-08002be10318}</ClassGuid>
    <DriverVersion>11/21/2026 32.0.16.2140</DriverVersion>
  </Driver>
  <Driver DriverName="oem10.inf">
    <OriginalName>netwtw10.inf</OriginalName>
    <ProviderName>Intel</ProviderName>
    <ClassName>Net</ClassName>
    <ClassGuid>{4d36e972-e325-11ce-bfc1-08002be10318}</ClassGuid>
    <DriverVersion>02/13/2025 22.250.1.2</DriverVersion>
  </Driver>
</PnpUtil>
""";

    private const string OneProblemDeviceXml = """
<?xml version="1.0" encoding="utf-8"?>
<PnpUtil Version="10.0.22621" Command="/enum-devices /problem /format xml">
  <Device InstanceId="PCI\VEN_8086&amp;DEV_A7A0\3&amp;11583659&amp;0&amp;10">
    <DeviceDescription>Controlador de video (compatibilidad basica)</DeviceDescription>
    <ClassName>Display</ClassName>
    <ClassGuid>{4d36e968-e325-11ce-bfc1-08002be10318}</ClassGuid>
    <ManufacturerName>Microsoft</ManufacturerName>
    <Status>Error</Status>
    <ProblemCode>28</ProblemCode>
  </Device>
</PnpUtil>
""";

    private const string DisplayClassKey =
        @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";

    private const string MediaClassKey =
        @"SYSTEM\CurrentControlSet\Control\Class\{4d36e96c-e325-11ce-bfc1-08002be10318}";

    private const string NetClassKey =
        @"SYSTEM\CurrentControlSet\Control\Class\{4d36e972-e325-11ce-bfc1-08002be10318}";

    private const string VcRuntimeX64Key =
        @"SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\x64";

    private const string WowVcRuntimeX64Key =
        @"SOFTWARE\WOW6432Node\Microsoft\VisualStudio\14.0\VC\Runtimes\x64";

    private const string DotnetSharedFxKey =
        @"SOFTWARE\dotnet\Setup\InstalledVersions\x64\sharedfx\Microsoft.WindowsDesktop.App";

    private const string CurrentVersionKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";

    private static readonly DateTimeOffset FixedNow =
        new(2026, 11, 29, 10, 30, 0, TimeSpan.FromHours(1));

    public static void Run(Action<string, bool, string?> check)
    {
        ArgumentNullException.ThrowIfNull(check);

        PnputilParsing(check);
        RegistryFallback(check);
        GpuRow(check);
        ProblemDevices(check);
        Runtimes(check);
        Isolation(check);
    }

    // -----------------------------------------------------------------
    // XML de pnputil
    // -----------------------------------------------------------------

    private static void PnputilParsing(Action<string, bool, string?> check)
    {
        var snapshot = Collect(Runner(drivers: ThreeDriversXml));

        check(
            "Diagnostics: el XML de ejemplo produce 3 drivers",
            snapshot.Drivers.Count == 3,
            $"{snapshot.Drivers.Count}: {string.Join(",", snapshot.Drivers.Select(driver => driver.Class))}");

        var byClass = new Dictionary<string, DriverInfo>(StringComparer.OrdinalIgnoreCase);
        foreach (var driver in snapshot.Drivers)
        {
            byClass[driver.Class] = driver;
        }

        check(
            "Diagnostics: cada driver conserva su clase",
            byClass.ContainsKey("Net") && byClass.ContainsKey("MEDIA") && byClass.ContainsKey("USB"),
            string.Join(",", byClass.Keys));

        byClass.TryGetValue("Net", out var net);
        byClass.TryGetValue("MEDIA", out var media);
        byClass.TryGetValue("USB", out var usb);

        check(
            "Diagnostics: las versiones se separan de la fecha",
            net is not null &&
            media is not null &&
            usb is not null &&
            net.Version == "22.250.1.2" &&
            media.Version == "6.0.9689.1" &&
            usb.Version == "10.0.22621.1",
            string.Join(
                " | ",
                new[] { net?.Version, media?.Version, usb?.Version }.Select(value => value ?? "(null)")));

        check(
            "Diagnostics: las fechas MM/dd/yyyy se interpretan bien",
            net?.Date?.Date == new DateTime(2025, 2, 13) &&
            media?.Date?.Date == new DateTime(2026, 11, 21) &&
            usb?.Date?.Date == new DateTime(2024, 7, 25),
            $"{net?.Date:yyyy-MM-dd} | {media?.Date:yyyy-MM-dd} | {usb?.Date:yyyy-MM-dd}");

        check(
            "Diagnostics: nombre publicado y proveedor vienen del XML",
            net is not null &&
            net.PublishedName == "oem10.inf" &&
            net.Provider == "Intel" &&
            net.Name == "netwtw10.inf",
            $"{net?.PublishedName} | {net?.Provider} | {net?.Name}");

        check(
            "Diagnostics: ningun paquete se marca como problema",
            snapshot.Drivers.All(driver => !driver.IsProblem && driver.ProblemCode is null),
            $"{snapshot.Drivers.Count} filas revisadas");

        var malformed = Collect(Runner(drivers: "<PnpUtil><Driver DriverName=\"oem1.inf\">"));

        check(
            "Diagnostics: un XML malformado devuelve lista vacia sin excepcion",
            malformed.Drivers.Count == 0,
            string.Join(",", malformed.Drivers.Select(driver => driver.Class)));

        check(
            "Diagnostics: la degradacion deja el motivo en Notes",
            malformed.Notes.Any(note => note.Contains("pnputil", StringComparison.Ordinal)),
            string.Join(" | ", malformed.Notes));

        var foreignRoot = Collect(Runner(drivers: "<Otro><Driver DriverName=\"x.inf\" /></Otro>"));
        check(
            "Diagnostics: una raiz XML ajena no se interpreta como pnputil",
            foreignRoot.Drivers.Count == 0,
            string.Join(",", foreignRoot.Drivers.Select(driver => driver.Class)));
    }

    // -----------------------------------------------------------------
    // Reserva por clases del registro
    // -----------------------------------------------------------------

    private static void RegistryFallback(Action<string, bool, string?> check)
    {
        var registry = new FakeRegistryReader()
            .SetSubKeys(DisplayClassKey, "0000", "0001", "Configuration")
            .SetString(DisplayClassKey + @"\0000", "DriverDesc", "NVIDIA GeForce RTX 5060")
            .SetString(DisplayClassKey + @"\0000", "ProviderName", "NVIDIA")
            .SetString(DisplayClassKey + @"\0000", "DriverVersion", "32.0.16.2140")
            .SetString(DisplayClassKey + @"\0000", "DriverDate", "11-21-2026")
            .SetString(DisplayClassKey + @"\0001", "DriverDesc", "Intel(R) UHD Graphics")
            .SetString(DisplayClassKey + @"\0001", "DriverVersion", "31.0.101.5333")
            .SetString(DisplayClassKey + @"\0001", "DriverDate", "03-04-2025")
            .SetSubKeys(MediaClassKey, "0000")
            .SetString(MediaClassKey + @"\0000", "DriverDesc", "Realtek(R) Audio")
            .SetString(MediaClassKey + @"\0000", "ProviderName", "Realtek")
            .SetString(MediaClassKey + @"\0000", "DriverVersion", "6.0.9689.1")
            .SetSubKeys(NetClassKey, "0000")
            .SetString(NetClassKey + @"\0000", "DriverDesc", "Intel(R) Wi-Fi 6E AX211")
            .SetString(NetClassKey + @"\0000", "DriverVersion", "22.250.1.2");

        // pnputil falla: se degrada a las claves de clase.
        var snapshot = Collect(Runner(drivers: null), registry);

        check(
            "Diagnostics: si pnputil falla se leen las clases Display, Media y Net",
            snapshot.Drivers.Count == 4,
            $"{snapshot.Drivers.Count}: {string.Join(",", snapshot.Drivers.Select(driver => driver.Class))}");

        var gpu = snapshot.Drivers.FirstOrDefault(driver => driver.Name == "NVIDIA GeForce RTX 5060");
        check(
            "Diagnostics: la reserva lee version, fecha y proveedor del registro",
            gpu is not null &&
            gpu.Class == "Display" &&
            gpu.Provider == "NVIDIA" &&
            gpu.Version == "32.0.16.2140" &&
            gpu.Date?.Date == new DateTime(2026, 11, 21),
            $"{gpu?.Version} | {gpu?.Date:yyyy-MM-dd} | {gpu?.Provider}");

        check(
            "Diagnostics: solo se leen las subclaves numericas de la clase",
            snapshot.Drivers.All(driver => !driver.Name.Contains("Configuration", StringComparison.Ordinal)) &&
            snapshot.Drivers.Count(driver => driver.Class == "Display") == 2,
            string.Join(",", snapshot.Drivers.Select(driver => driver.Name)));

        check(
            "Diagnostics: la reserva queda explicada en Notes",
            snapshot.Notes.Any(note => note.Contains("registro", StringComparison.Ordinal)),
            string.Join(" | ", snapshot.Notes));
    }

    // -----------------------------------------------------------------
    // GPU: adaptador (sonda) + version y fecha (clase Display)
    // -----------------------------------------------------------------

    private static void GpuRow(Action<string, bool, string?> check)
    {
        var registry = new FakeRegistryReader()
            .SetSubKeys(DisplayClassKey, "0000")
            .SetString(DisplayClassKey + @"\0000", "DriverDesc", "NVIDIA GeForce RTX 5060")
            .SetString(DisplayClassKey + @"\0000", "DriverVersion", "32.0.16.2140")
            .SetString(DisplayClassKey + @"\0000", "DriverDate", "11-21-2026");

        var device = new DeviceInfo
        {
            GpuName = "NVIDIA GeForce RTX 5060",
            GpuVendor = "NVIDIA",
        };

        var snapshot = Collect(Runner(drivers: DisplayAndNetXml), registry, device);

        check(
            "Diagnostics: la GPU se informa con el adaptador real y no duplica la clase Display",
            snapshot.Drivers.Count == 2 &&
            snapshot.Drivers[0].Class == "Display" &&
            snapshot.Drivers[1].Class == "Net",
            $"{snapshot.Drivers.Count}: {string.Join(",", snapshot.Drivers.Select(driver => driver.Class))}");

        var gpu = snapshot.Drivers[0];
        check(
            "Diagnostics: la GPU toma version y fecha de la clase Display",
            gpu.Name == "NVIDIA GeForce RTX 5060" &&
            gpu.Provider == "NVIDIA" &&
            gpu.Version == "32.0.16.2140" &&
            gpu.Date?.Date == new DateTime(2026, 11, 21),
            $"{gpu.Name} | {gpu.Provider} | {gpu.Version} | {gpu.Date:yyyy-MM-dd}");

        // Sin adaptador identificado, la clase Display se conserva tal cual.
        var unknown = Collect(Runner(drivers: DisplayAndNetXml), registry, new DeviceInfo());
        check(
            "Diagnostics: sin adaptador identificado se conservan las filas de Display",
            unknown.Drivers.Count == 2 &&
            unknown.Drivers.All(driver => driver.Class is "Display" or "Net") &&
            unknown.Drivers[0].Name == "nv_dispi.inf",
            string.Join(",", unknown.Drivers.Select(driver => $"{driver.Class}:{driver.Name}")));
    }

    // -----------------------------------------------------------------
    // Dispositivos con problema
    // -----------------------------------------------------------------

    private static void ProblemDevices(Action<string, bool, string?> check)
    {
        var withProblem = Collect(Runner(ThreeDriversXml, OneProblemDeviceXml));

        check(
            "Diagnostics: /enum-devices /problem disponible se marca como tal",
            withProblem.ProblemDevicesAvailable,
            $"available={withProblem.ProblemDevicesAvailable}");

        var problem = withProblem.Drivers.LastOrDefault();
        check(
            "Diagnostics: el dispositivo con problema se anade con su codigo",
            withProblem.Drivers.Count == 4 &&
            problem is not null &&
            problem.IsProblem &&
            problem.ProblemCode == 28 &&
            problem.Class == "Display" &&
            problem.Name.Contains("Controlador de video", StringComparison.Ordinal),
            $"{withProblem.Drivers.Count} | {problem?.Class} | {problem?.ProblemCode} | {problem?.Name}");

        check(
            "Diagnostics: los paquetes de driver no se contaminan con el problema",
            withProblem.Drivers.Count(driver => driver.IsProblem) == 1 &&
            withProblem.Drivers.Count(driver => !driver.IsProblem) == 3,
            $"{withProblem.Drivers.Count(driver => driver.IsProblem)} con problema");

        var empty = Collect(Runner(ThreeDriversXml, EmptyProblemXml));
        check(
            "Diagnostics: un mensaje localizado sin dispositivos no se interpreta",
            empty.ProblemDevicesAvailable &&
            empty.Drivers.Count == 3 &&
            empty.Drivers.All(driver => !driver.IsProblem),
            $"{empty.Drivers.Count} filas, available={empty.ProblemDevicesAvailable}");

        var failed = Collect(Runner(ThreeDriversXml, problemXml: null));
        check(
            "Diagnostics: si falla la consulta, ProblemDevicesAvailable es false",
            !failed.ProblemDevicesAvailable &&
            failed.Drivers.Count == 3 &&
            failed.Notes.Any(note => note.Contains("/enum-devices", StringComparison.Ordinal)),
            string.Join(" | ", failed.Notes));
    }

    // -----------------------------------------------------------------
    // Redistribuibles: evaluacion pura con datos inyectados
    // -----------------------------------------------------------------

    private static void Runtimes(Action<string, bool, string?> check)
    {
        var evidence = ModernEvidence();
        var runtimes = RuntimeEvaluator.Evaluate(evidence);

        check(
            "Diagnostics: la evaluacion devuelve los 5 redistribuibles en orden estable",
            runtimes.Select(runtime => runtime.Id).SequenceEqual(new[]
            {
                RuntimeIds.VcRuntimeX64,
                RuntimeIds.VcRuntimeX86,
                RuntimeIds.DirectXLegacy,
                RuntimeIds.DotnetDesktop8,
                RuntimeIds.MediaFeaturePack,
            }),
            string.Join(",", runtimes.Select(runtime => runtime.Id)));

        var x64 = runtimes[0];
        var x86 = runtimes[1];
        check(
            "Diagnostics: VC++ x64 presente se detecta con su version",
            x64.Detected &&
            !x64.IsOutdated &&
            x64.Version == "v14.52.37029.00" &&
            x64.RequiredForGaming,
            $"{x64.Detected} | {x64.Version} | outdated={x64.IsOutdated}");

        check(
            "Diagnostics: VC++ x86 ausente se marca como faltante",
            !x86.Detected &&
            x86.Version is null &&
            x86.Why.Contains("x86", StringComparison.Ordinal),
            $"{x86.Detected} | {x86.Why}");

        check(
            "Diagnostics: DirectX heredado se detecta con d3dx9 y d3dcompiler",
            runtimes[2].Detected && runtimes[2].RequiredForGaming,
            runtimes[2].Why);

        check(
            "Diagnostics: .NET Desktop 8 presente se detecta por dotnet --list-runtimes",
            runtimes[3].Detected && runtimes[3].Version == "8.0.34",
            $"{runtimes[3].Detected} | {runtimes[3].Version} | {runtimes[3].Why}");

        check(
            "Diagnostics: una edicion no N tiene el Media Feature Pack",
            runtimes[4].Detected && !runtimes[4].RequiredForGaming,
            runtimes[4].Why);

        var outdated = RuntimeEvaluator.Evaluate(evidence with { VcRuntimeX64Version = "v14.29.37011.0" })[0];
        check(
            "Diagnostics: una version VC++ anterior a 14.30 se marca desactualizada",
            outdated.Detected && outdated.IsOutdated,
            $"{outdated.Version} | outdated={outdated.IsOutdated} | {outdated.Why}");

        var withoutD3dx9 = RuntimeEvaluator.Evaluate(evidence with { D3dx9Present = false })[2];
        check(
            "Diagnostics: sin d3dx9_43 el DirectX heredado queda faltante",
            !withoutD3dx9.Detected && withoutD3dx9.Why.Contains("d3dx9_43", StringComparison.Ordinal),
            withoutD3dx9.Why);

        var withoutDotnet8 = RuntimeEvaluator.Evaluate(evidence with
        {
            DotnetRuntimes = new[] { "Microsoft.NETCore.App 10.0.15 [C:\\Program Files\\dotnet]" },
        })[3];
        check(
            "Diagnostics: sin Microsoft.WindowsDesktop.App 8.0.x el runtime queda faltante",
            !withoutDotnet8.Detected && withoutDotnet8.Version is null,
            withoutDotnet8.Why);

        var byRegistryHint = RuntimeEvaluator.Evaluate(evidence with
        {
            DotnetProbeAvailable = false,
            DotnetRuntimes = Array.Empty<string>(),
            DotnetDesktop8InRegistry = true,
        })[3];
        check(
            "Diagnostics: la pista del registro cubre un dotnet no disponible",
            byRegistryHint.Detected && byRegistryHint.Version is null,
            byRegistryHint.Why);

        var nEdition = RuntimeEvaluator.Evaluate(evidence with { WindowsEditionId = "ProfessionalN" })[4];
        check(
            "Diagnostics: una edicion N marca el Media Feature Pack como faltante",
            !nEdition.Detected && nEdition.Why.Contains("N", StringComparison.Ordinal),
            nEdition.Why);

        var nullEvidence = RuntimeEvaluator.Evaluate(null);
        check(
            "Diagnostics: una evidencia nula no lanza y devuelve las 5 filas",
            nullEvidence.Count == 5 &&
            nullEvidence.All(runtime =>
                !runtime.Detected &&
                runtime.DownloadUrl.StartsWith("https://", StringComparison.Ordinal)),
            string.Join(",", nullEvidence.Select(runtime => runtime.Detected)));

        var urls = runtimes.Select(runtime => runtime.DownloadUrl).ToArray();
        check(
            "Diagnostics: todos los enlaces son https de dominios oficiales",
            urls.All(IsOfficialUrl),
            string.Join(" | ", urls.Where(url => !IsOfficialUrl(url))));

        check(
            "Diagnostics: cada redistribuible tiene nombre, motivo y enlace",
            runtimes.All(runtime =>
                runtime.Name.Length > 0 &&
                runtime.Why.Length > 0 &&
                runtime.DownloadUrl.Length > 0),
            string.Join(",", runtimes.Select(runtime => runtime.Id)));
    }

    // -----------------------------------------------------------------
    // Aislamiento: nada real se ejecuta ni se consulta
    // -----------------------------------------------------------------

    private static void Isolation(Action<string, bool, string?> check)
    {
        // Valores opuestos a los de un equipo con .NET 8 y edicion normal: si
        // el servicio hubiera tocado el registro o el disco reales, no podrian
        // coincidir.
        var commands = Runner(drivers: ThreeDriversXml);
        var registry = new FakeRegistryReader()
            .SetString(CurrentVersionKey, "EditionID", "CoreN");

        var snapshot = Collect(commands, registry);
        var media = snapshot.Runtimes.Single(runtime => runtime.Id == RuntimeIds.MediaFeaturePack);
        var dotnet = snapshot.Runtimes.Single(runtime => runtime.Id == RuntimeIds.DotnetDesktop8);

        check(
            "Diagnostics: el diagnostico respeta el lector del registro inyectado",
            !media.Detected,
            media.Why);

        check(
            "Diagnostics: el diagnostico respeta la salida inyectada de dotnet",
            !dotnet.Detected,
            dotnet.Why);

        check(
            "Diagnostics: solo se invocan pnputil y dotnet",
            commands.Calls.Count > 0 &&
            commands.Calls.All(call =>
                call.StartsWith("pnputil ", StringComparison.Ordinal) ||
                call.StartsWith("dotnet ", StringComparison.Ordinal)),
            string.Join(" | ", commands.Calls));

        check(
            "Diagnostics: la captura usa el reloj inyectado",
            snapshot.CapturedAt == FixedNow,
            snapshot.CapturedAt.ToString("O"));

        check(
            "Diagnostics: el lector falso recibio las lecturas del registro",
            registry.Reads > 0,
            $"lecturas={registry.Reads}");

        // VC++ solo en la vista WOW6432Node y .NET solo por la pista del
        // registro: cubre la doble vista y el respaldo documentado.
        var wowRegistry = new FakeRegistryReader()
            .SetInt(WowVcRuntimeX64Key, "Installed", 1)
            .SetString(WowVcRuntimeX64Key, "Version", "v14.52.37029.00")
            .SetValueNames(DotnetSharedFxKey, "8.0.34", "10.0.15");
        var wowSnapshot = Collect(Runner(ThreeDriversXml), wowRegistry);

        var wowX64 = wowSnapshot.Runtimes.Single(runtime => runtime.Id == RuntimeIds.VcRuntimeX64);
        check(
            "Diagnostics: VC++ se lee tambien de la vista WOW6432Node",
            wowX64.Detected && wowX64.Version == "v14.52.37029.00",
            $"{wowX64.Detected} | {wowX64.Version}");

        var hintDotnet = wowSnapshot.Runtimes.Single(runtime => runtime.Id == RuntimeIds.DotnetDesktop8);
        check(
            "Diagnostics: sin dotnet disponible se usa la pista del registro",
            hintDotnet.Detected && hintDotnet.Why.Contains("registro", StringComparison.Ordinal),
            hintDotnet.Why);

        check(
            "Diagnostics: el servicio real se construye sin tocar el equipo",
            new SystemDiagnostics() is ISystemDiagnostics,
            "costuras por defecto listas");
    }

    // -----------------------------------------------------------------
    // Utilidades de la suite
    // -----------------------------------------------------------------

    private static RuntimeEvidence ModernEvidence()
    {
        return new RuntimeEvidence
        {
            VcRuntimeX64Installed = true,
            VcRuntimeX64Version = "v14.52.37029.00",
            // La clave de x86 no existe en un equipo sin el runtime de 32 bits.
            VcRuntimeX86Installed = false,
            VcRuntimeX86Version = null,
            D3dx9Present = true,
            D3dCompiler47Present = true,
            DotnetRuntimes = new[]
            {
                "Microsoft.AspNetCore.App 8.0.34 [C:\\Program Files\\dotnet\\shared\\Microsoft.AspNetCore.App]",
                "Microsoft.WindowsDesktop.App 8.0.34 [C:\\Program Files\\dotnet\\shared\\Microsoft.WindowsDesktop.App]",
            },
            DotnetProbeAvailable = true,
            WindowsEditionId = "Professional",
        };
    }

    /// <summary>
    /// Ejecutor falso: responde segun los argumentos y, con datos nulos,
    /// simula que el comando no se pudo ejecutar.
    /// </summary>
    private static FakeCommandRunner Runner(string? drivers, string? problemXml = EmptyProblemXml)
    {
        return new FakeCommandRunner
        {
            Handler = (fileName, arguments) =>
            {
                if (!fileName.Equals("pnputil", StringComparison.OrdinalIgnoreCase))
                {
                    return new CommandResult { Started = false, Error = "no permitido en la suite" };
                }

                if (arguments.Contains("/enum-drivers", StringComparison.Ordinal))
                {
                    return drivers is null
                        ? new CommandResult { Started = false, Error = "pnputil no disponible" }
                        : new CommandResult { Started = true, ExitCode = 0, Output = drivers };
                }

                if (arguments.Contains("/enum-devices", StringComparison.Ordinal))
                {
                    return problemXml is null
                        ? new CommandResult { Started = false, Error = "acceso denegado" }
                        : new CommandResult { Started = true, ExitCode = 0, Output = problemXml };
                }

                return new CommandResult { Started = false, Error = "argumentos inesperados" };
            },
        };
    }

    private static DiagnosticsSnapshot Collect(
        ICommandRunner commands,
        IRegistryReader? registry = null,
        DeviceInfo? device = null)
    {
        var service = new SystemDiagnostics(
            new FakeEnvironmentProbe { Device = device ?? new DeviceInfo() },
            commands,
            registry ?? new FakeRegistryReader(),
            () => FixedNow);
        return service.Collect();
    }

    private static bool IsOfficialUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps)
        {
            return false;
        }

        var host = uri.Host;
        return host.Equals("aka.ms", StringComparison.OrdinalIgnoreCase) ||
               host.Equals("microsoft.com", StringComparison.OrdinalIgnoreCase) ||
               host.EndsWith(".microsoft.com", StringComparison.OrdinalIgnoreCase);
    }

    private sealed class FakeEnvironmentProbe : IEnvironmentProbe
    {
        public DeviceInfo Device { get; set; } = new();

        public EnvironmentSnapshot Probe()
        {
            return new EnvironmentSnapshot { Device = Device };
        }

        public bool IsProcessRunning(string processName)
        {
            return false;
        }
    }

    private sealed class FakeCommandRunner : ICommandRunner
    {
        public List<string> Calls { get; } = new();

        public Func<string, string, CommandResult>? Handler { get; set; }

        public CommandResult Run(string fileName, string arguments, TimeSpan timeout)
        {
            Calls.Add(fileName + " " + arguments);
            return Handler?.Invoke(fileName, arguments)
                ?? new CommandResult { Started = false, Error = "sin guion" };
        }
    }

    private sealed class FakeRegistryReader : IRegistryReader
    {
        private readonly Dictionary<string, Dictionary<string, string>> _strings =
            new(StringComparer.OrdinalIgnoreCase);

        private readonly Dictionary<string, Dictionary<string, int>> _numbers =
            new(StringComparer.OrdinalIgnoreCase);

        private readonly Dictionary<string, List<string>> _subKeys =
            new(StringComparer.OrdinalIgnoreCase);

        private readonly Dictionary<string, List<string>> _valueNames =
            new(StringComparer.OrdinalIgnoreCase);

        public int Reads { get; private set; }

        public FakeRegistryReader SetString(string subKey, string valueName, string value)
        {
            if (!_strings.TryGetValue(subKey, out var values))
            {
                values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                _strings[subKey] = values;
            }

            values[valueName] = value;
            return this;
        }

        public FakeRegistryReader SetInt(string subKey, string valueName, int value)
        {
            if (!_numbers.TryGetValue(subKey, out var values))
            {
                values = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                _numbers[subKey] = values;
            }

            values[valueName] = value;
            return this;
        }

        public FakeRegistryReader SetSubKeys(string subKey, params string[] names)
        {
            _subKeys[subKey] = new List<string>(names);
            return this;
        }

        public FakeRegistryReader SetValueNames(string subKey, params string[] names)
        {
            _valueNames[subKey] = new List<string>(names);
            return this;
        }

        public IReadOnlyList<string> GetSubKeyNames(string subKey)
        {
            Reads++;
            return _subKeys.TryGetValue(subKey, out var names) ? names : Array.Empty<string>();
        }

        public IReadOnlyList<string> GetValueNames(string subKey)
        {
            Reads++;
            return _valueNames.TryGetValue(subKey, out var names) ? names : Array.Empty<string>();
        }

        public string? ReadString(string subKey, string valueName)
        {
            Reads++;
            return _strings.TryGetValue(subKey, out var values) &&
                   values.TryGetValue(valueName, out var value)
                ? value
                : null;
        }

        public int? ReadInt32(string subKey, string valueName)
        {
            Reads++;
            return _numbers.TryGetValue(subKey, out var values) &&
                   values.TryGetValue(valueName, out var value)
                ? value
                : null;
        }
    }
}
