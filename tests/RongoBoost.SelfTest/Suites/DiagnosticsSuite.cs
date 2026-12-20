using RongoBoost.Core.Diagnostics;
using RongoBoost.Core.Models;
using RongoBoost.Core.Services;

namespace RongoBoost.SelfTest;

/// <summary>
/// Suite de la capa de diagnostico (dispositivos instalados y redistribuibles).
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

    private const string DuplicateProblemDeviceXml = """
<?xml version="1.0" encoding="utf-8"?>
<PnpUtil Version="10.0.22621" Command="/enum-devices /problem /format xml">
  <Device InstanceId="PCI\VEN_10DE&amp;DEV_2D05\4&amp;1&amp;0">
    <DeviceDescription>NVIDIA GeForce RTX 5060</DeviceDescription>
    <ClassName>Display</ClassName>
    <ClassGuid>{4d36e968-e325-11ce-bfc1-08002be10318}</ClassGuid>
    <ManufacturerName>NVIDIA</ManufacturerName>
    <Status>Error</Status>
    <ProblemCode>28</ProblemCode>
  </Device>
</PnpUtil>
""";

    private const string TruncatedProblemDeviceXml = """
<?xml version="1.0" encoding="utf-8"?>
<PnpUtil Version="10.0.22621" Command="/enum-devices /problem /format xml">
  <Device InstanceId="PCI\VEN_1234&amp;DEV_5678\5&amp;2&amp;0">
    <DeviceDescription>ZZZ Problem GPU</DeviceDescription>
    <ClassName>Display</ClassName>
    <ClassGuid>{4d36e968-e325-11ce-bfc1-08002be10318}</ClassGuid>
    <ManufacturerName>Contoso</ManufacturerName>
    <Status>Error</Status>
    <ProblemCode>28</ProblemCode>
  </Device>
</PnpUtil>
""";

    private const string ClassRootKey = @"SYSTEM\CurrentControlSet\Control\Class";

    private const string DisplayGuid = "{4d36e968-e325-11ce-bfc1-08002be10318}";
    private const string MediaGuid = "{4d36e96c-e325-11ce-bfc1-08002be10318}";
    private const string NetGuid = "{4d36e972-e325-11ce-bfc1-08002be10318}";
    private const string MouseGuid = "{4d36e96f-e325-11ce-bfc1-08002be10318}";
    private const string PrinterGuid = "{4d36e979-e325-11ce-bfc1-08002be10318}";
    private const string ExtensionGuid = "{e2f84ce7-8efa-411c-aa69-97454ca4cb57}";
    private const string UnknownGuid = "{00000000-0000-0000-0000-000000000000}";

    private const string NvidiaUrl = "https://www.nvidia.com/en-us/drivers/";
    private const string AmdUrl = "https://www.amd.com/en/support/download/drivers.html";
    private const string IntelUrl =
        "https://www.intel.com/content/www/us/en/support/detect.html";

    private const string AmdChipsetUrl = "https://www.amd.com/en/support/download/drivers.html";
    private const string IntelChipsetUrl =
        "https://www.intel.com/content/www/us/en/download/19347/chipset-inf-utility.html";

    private const string AsusSupportUrl = "https://www.asus.com/support/";
    private const string MsiSupportUrl = "https://www.msi.com/support/download";
    private const string GigabyteSupportUrl = "https://www.gigabyte.com/Support";
    private const string AsRockSupportUrl = "https://www.asrock.com/support/index.asp";
    private const string DellSupportUrl = "https://www.dell.com/support/home";
    private const string HpSupportUrl = "https://support.hp.com/us-en/drivers";
    private const string LenovoSupportUrl = "https://pcsupport.lenovo.com/";
    private const string AcerSupportUrl = "https://www.acer.com/us-en/support";

    private const string ProcessorKey =
        @"HARDWARE\DESCRIPTION\System\CentralProcessor\0";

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

        InstalledDevices(check);
        UpdateSources(check);
        Deduplication(check);
        ClassLimit(check);
        CorruptAndEmpty(check);
        ProblemDevices(check);
        HardwareDiagnosis(check);
        HardwareIntel(check);
        UnknownHardware(check);
        BoardSources(check);
        Reviews(check);
        ReviewFilters(check);
        Runtimes(check);
        Isolation(check);
    }

    // -----------------------------------------------------------------
    // Inventario: solo dispositivos instalados, con importancia por clase
    // -----------------------------------------------------------------

    private static void InstalledDevices(Action<string, bool, string?> check)
    {
        var registry = RegistryWithClasses(
                (DisplayGuid, "Display"),
                (MediaGuid, "MEDIA"),
                (NetGuid, "Net"),
                (MouseGuid, "Mouse"),
                (PrinterGuid, "Printer"),
                (ExtensionGuid, "Extension"))
            .SetSubKeys(ClassKey(DisplayGuid), "0000")
            .SetString(InstanceKey(DisplayGuid, "0000"), "DriverDesc", "NVIDIA GeForce RTX 5060")
            .SetString(InstanceKey(DisplayGuid, "0000"), "ProviderName", "NVIDIA")
            .SetString(InstanceKey(DisplayGuid, "0000"), "DriverVersion", "32.0.16.2140")
            .SetString(InstanceKey(DisplayGuid, "0000"), "DriverDate", "11-21-2026")
            .SetString(InstanceKey(DisplayGuid, "0000"), "MatchingDeviceId", @"pci\ven_10de&dev_2d05")
            .SetString(InstanceKey(DisplayGuid, "0000"), "InfPath", "oem70.inf")
            .SetSubKeys(ClassKey(MediaGuid), "0000")
            .SetString(InstanceKey(MediaGuid, "0000"), "DriverDesc", "Realtek High Definition Audio")
            .SetString(InstanceKey(MediaGuid, "0000"), "ProviderName", "Realtek Semiconductor Corp.")
            .SetString(InstanceKey(MediaGuid, "0000"), "DriverVersion", "6.0.10034.1")
            .SetSubKeys(ClassKey(NetGuid), "0000")
            .SetString(InstanceKey(NetGuid, "0000"), "DriverDesc", "Intel(R) Wi-Fi 6E AX211")
            .SetString(InstanceKey(NetGuid, "0000"), "ProviderName", "Intel")
            .SetString(InstanceKey(NetGuid, "0000"), "DriverVersion", "22.250.1.2")
            .SetSubKeys(ClassKey(MouseGuid), "0000")
            .SetString(InstanceKey(MouseGuid, "0000"), "DriverDesc", "HID-compliant mouse")
            .SetString(InstanceKey(MouseGuid, "0000"), "ProviderName", "Microsoft")
            .SetString(InstanceKey(MouseGuid, "0000"), "DriverVersion", "10.0.26100.1")
            .SetSubKeys(ClassKey(PrinterGuid), "0000")
            .SetString(InstanceKey(PrinterGuid, "0000"), "DriverDesc", "Microsoft Print to PDF")
            .SetString(InstanceKey(PrinterGuid, "0000"), "ProviderName", "Microsoft")
            .SetString(InstanceKey(PrinterGuid, "0000"), "DriverVersion", "10.0.22621.1")
            .SetSubKeys(ClassKey(ExtensionGuid), "0000")
            .SetString(InstanceKey(ExtensionGuid, "0000"), "DriverDesc", "Paquete Extension")
            .SetString(InstanceKey(ExtensionGuid, "0000"), "ProviderName", "Microsoft");

        var snapshot = Collect(Runner(), registry);

        check(
            "Diagnostics: el inventario devuelve solo dispositivos instalados",
            snapshot.Drivers.Count == 5,
            $"{snapshot.Drivers.Count}: {string.Join(",", snapshot.Drivers.Select(driver => driver.Class))}");

        check(
            "Diagnostics: las clases Extension no se devuelven",
            snapshot.Drivers.All(driver => !driver.Class.Equals("Extension", StringComparison.OrdinalIgnoreCase)),
            string.Join(",", snapshot.Drivers.Select(driver => driver.Class)));

        check(
            "Diagnostics: el orden es importancia, clase y nombre",
            snapshot.Drivers.Select(driver => driver.Class).SequenceEqual(new[]
            {
                "Display",
                "MEDIA",
                "Net",
                "Mouse",
                "Printer",
            }),
            string.Join(",", snapshot.Drivers.Select(driver => $"{driver.Importance}:{driver.Class}")));

        var byClass = snapshot.Drivers.ToDictionary(driver => driver.Class, StringComparer.OrdinalIgnoreCase);
        byClass.TryGetValue("Display", out var gpu);
        byClass.TryGetValue("MEDIA", out var audio);
        byClass.TryGetValue("Net", out var network);
        byClass.TryGetValue("Mouse", out var mouse);
        byClass.TryGetValue("Printer", out var printer);

        check(
            "Diagnostics: GPU Critical y audio/red High",
            gpu?.Importance == DriverImportance.Critical &&
            audio?.Importance == DriverImportance.High &&
            network?.Importance == DriverImportance.High,
            $"{gpu?.Importance} | {audio?.Importance} | {network?.Importance}");

        check(
            "Diagnostics: raton Medium e impresora Low",
            mouse?.Importance == DriverImportance.Medium &&
            printer?.Importance == DriverImportance.Low,
            $"{mouse?.Importance} | {printer?.Importance}");

        check(
            "Diagnostics: la GPU conserva nombre, proveedor, version, fecha, hardware e INF",
            gpu is not null &&
            gpu.Name == "NVIDIA GeForce RTX 5060" &&
            gpu.Provider == "NVIDIA" &&
            gpu.Version == "32.0.16.2140" &&
            gpu.Date?.Date == new DateTime(2026, 11, 21) &&
            gpu.MatchingDeviceId == @"pci\ven_10de&dev_2d05" &&
            gpu.InfPath == "oem70.inf",
            $"{gpu?.Name} | {gpu?.Version} | {gpu?.Date:yyyy-MM-dd} | {gpu?.InfPath}");

        check(
            "Diagnostics: NVIDIA y Intel llevan a la pagina del fabricante",
            gpu?.UpdateKind == DriverUpdateKind.Vendor &&
            gpu.UpdateUrl == NvidiaUrl &&
            network?.UpdateKind == DriverUpdateKind.Vendor &&
            network.UpdateUrl == IntelUrl,
            $"{gpu?.UpdateKind}:{gpu?.UpdateUrl} | {network?.UpdateKind}:{network?.UpdateUrl}");

        check(
            "Diagnostics: Realtek y Microsoft llevan a Windows Update",
            audio?.UpdateKind == DriverUpdateKind.WindowsUpdate &&
            audio.UpdateUrl == DriverUpdateSources.WindowsUpdateUrl &&
            audio.UpdateLabel == DriverUpdateSources.WindowsUpdateLabel &&
            mouse?.UpdateKind == DriverUpdateKind.WindowsUpdate,
            $"{audio?.UpdateKind}:{audio?.UpdateUrl} | {mouse?.UpdateKind}:{mouse?.UpdateUrl}");

        check(
            "Diagnostics: ninguna fila queda sin URL de actualizacion",
            snapshot.Drivers.All(driver => !string.IsNullOrWhiteSpace(driver.UpdateUrl)),
            string.Join(" | ", snapshot.Drivers.Select(driver => $"{driver.Name}={driver.UpdateUrl}")));

        check(
            "Diagnostics: el inventario del registro queda explicado en Notes",
            snapshot.Notes.Any(note => note.Contains("registro", StringComparison.Ordinal)),
            string.Join(" | ", snapshot.Notes));
    }

    private static void UpdateSources(Action<string, bool, string?> check)
    {
        var registry = RegistryWithClasses((DisplayGuid, "Display"))
            .SetSubKeys(ClassKey(DisplayGuid), "0000", "0001", "0002")
            .SetString(InstanceKey(DisplayGuid, "0000"), "DriverDesc", "AMD Radeon RX 9070")
            .SetString(InstanceKey(DisplayGuid, "0000"), "ProviderName", "Advanced Micro Devices, Inc.")
            .SetString(InstanceKey(DisplayGuid, "0001"), "DriverDesc", "Adaptador de pantalla basico")
            .SetString(InstanceKey(DisplayGuid, "0001"), "ProviderName", "Contoso")
            .SetString(InstanceKey(DisplayGuid, "0002"), "DriverDesc", "Pantalla sin proveedor");

        var snapshot = Collect(Runner(), registry);
        var byName = snapshot.Drivers.ToDictionary(driver => driver.Name, StringComparer.OrdinalIgnoreCase);

        check(
            "Diagnostics: AMD se reconoce como fabricante",
            byName.TryGetValue("AMD Radeon RX 9070", out var amd) &&
            amd.UpdateKind == DriverUpdateKind.Vendor &&
            amd.UpdateUrl == AmdUrl,
            $"{amd?.UpdateKind}:{amd?.UpdateUrl}");

        check(
            "Diagnostics: un proveedor desconocido en Display cae en Windows Update",
            byName.TryGetValue("Adaptador de pantalla basico", out var unknown) &&
            unknown.UpdateKind == DriverUpdateKind.WindowsUpdate &&
            unknown.UpdateUrl == DriverUpdateSources.WindowsUpdateUrl,
            $"{unknown?.UpdateKind}:{unknown?.UpdateUrl}");

        check(
            "Diagnostics: sin proveedor tambien se usa Windows Update",
            byName.TryGetValue("Pantalla sin proveedor", out var noProvider) &&
            noProvider.Provider.Length == 0 &&
            noProvider.UpdateKind == DriverUpdateKind.WindowsUpdate &&
            noProvider.UpdateUrl == DriverUpdateSources.WindowsUpdateUrl,
            $"{noProvider?.Provider} | {noProvider?.UpdateKind}:{noProvider?.UpdateUrl}");

        check(
            "Diagnostics: todas las fuentes tienen etiqueta y URL",
            snapshot.Drivers.All(driver =>
                driver.UpdateLabel.Length > 0 &&
                driver.UpdateUrl.Length > 0),
            string.Join(" | ", snapshot.Drivers.Select(driver => driver.UpdateLabel)));
    }

    // -----------------------------------------------------------------
    // Deduplicacion: misma clase + DriverDesc + version
    // -----------------------------------------------------------------

    private static void Deduplication(Action<string, bool, string?> check)
    {
        var registry = RegistryWithClasses((DisplayGuid, "Display"))
            .SetSubKeys(ClassKey(DisplayGuid), "0000", "0001", "0002", "0003")
            .SetString(InstanceKey(DisplayGuid, "0000"), "DriverDesc", "NVIDIA GeForce RTX 5060")
            .SetString(InstanceKey(DisplayGuid, "0000"), "DriverVersion", "32.0.16.2140")
            .SetString(InstanceKey(DisplayGuid, "0001"), "DriverDesc", "NVIDIA GeForce RTX 5060")
            .SetString(InstanceKey(DisplayGuid, "0001"), "DriverVersion", "32.0.16.2140")
            .SetString(InstanceKey(DisplayGuid, "0002"), "DriverDesc", "NVIDIA GeForce RTX 5060")
            .SetString(InstanceKey(DisplayGuid, "0002"), "DriverVersion", "31.0.15.3699")
            // Sin DriverDesc: no es un dispositivo instalado.
            .SetString(InstanceKey(DisplayGuid, "0003"), "DriverVersion", "1.2.3.4");

        var snapshot = Collect(Runner(), registry);
        var versions = snapshot.Drivers.Select(driver => driver.Version).OrderBy(value => value).ToArray();

        check(
            "Diagnostics: dos subclaves identicas producen una sola fila",
            snapshot.Drivers.Count == 2,
            $"{snapshot.Drivers.Count}: {string.Join(",", versions)}");

        check(
            "Diagnostics: una version distinta sigue siendo otra fila",
            versions.SequenceEqual(new[] { "31.0.15.3699", "32.0.16.2140" }),
            string.Join(",", versions));

        check(
            "Diagnostics: una subclave sin DriverDesc no se devuelve",
            snapshot.Drivers.All(driver => driver.Name.Length > 0) &&
            snapshot.Drivers.All(driver => !driver.Version.Equals("1.2.3.4", StringComparison.Ordinal)),
            string.Join(",", snapshot.Drivers.Select(driver => $"{driver.Name}:{driver.Version}")));

        check(
            "Diagnostics: la deduplicacion deja constancia en Notes",
            snapshot.Notes.Any(note => note.Contains("duplicadas", StringComparison.OrdinalIgnoreCase)),
            string.Join(" | ", snapshot.Notes));
    }

    // -----------------------------------------------------------------
    // Tope por clase con marca de recorte
    // -----------------------------------------------------------------

    private static void ClassLimit(Action<string, bool, string?> check)
    {
        var mouseInstances = Enumerable.Range(0, 15)
            .Select(index => index.ToString("D4", System.Globalization.CultureInfo.InvariantCulture))
            .ToArray();

        var registry = RegistryWithClasses(
                (MouseGuid, "Mouse"),
                (DisplayGuid, "Display"))
            .SetSubKeys(ClassKey(MouseGuid), mouseInstances)
            .SetSubKeys(ClassKey(DisplayGuid), "0000")
            .SetString(InstanceKey(DisplayGuid, "0000"), "DriverDesc", "NVIDIA GeForce RTX 5060")
            .SetString(InstanceKey(DisplayGuid, "0000"), "ProviderName", "NVIDIA");

        foreach (var instance in mouseInstances)
        {
            registry.SetString(
                InstanceKey(MouseGuid, instance),
                "DriverDesc",
                "Mouse " + instance);
        }

        var snapshot = Collect(Runner(), registry);
        var mice = snapshot.Drivers.Where(driver => driver.Class == "Mouse").ToList();
        var truncated = snapshot.Drivers.Where(driver => driver.IsTruncated).ToList();
        var gpu = snapshot.Drivers.Single(driver => driver.Class == "Display");

        check(
            "Diagnostics: una clase se recorta a 12 filas",
            mice.Count == 12,
            $"{mice.Count} ratones de 15");

        check(
            "Diagnostics: la ultima fila recortada marca IsTruncated y cuantas faltan",
            truncated.Count == 1 &&
            truncated[0].HiddenCount == 3 &&
            mice[^1].IsTruncated,
            $"{truncated.Count} marcas | ocultas={truncated.FirstOrDefault()?.HiddenCount}");

        check(
            "Diagnostics: una clase corta no se marca como recortada",
            !gpu.IsTruncated && gpu.HiddenCount == 0,
            $"{gpu.IsTruncated} | {gpu.HiddenCount}");

        check(
            "Diagnostics: el recorte queda explicado en Notes",
            snapshot.Notes.Any(note => note.Contains("recortadas", StringComparison.OrdinalIgnoreCase)),
            string.Join(" | ", snapshot.Notes));

        check(
            "Diagnostics: TotalDriverCount cuenta la lista completa, no la recortada",
            snapshot.TotalDriverCount == 16 &&
            snapshot.Drivers.Count == 13,
            $"total={snapshot.TotalDriverCount} mostrados={snapshot.Drivers.Count}");
    }

    // -----------------------------------------------------------------
    // Tolerancia: registro vacio y valores corruptos
    // -----------------------------------------------------------------

    private static void CorruptAndEmpty(Action<string, bool, string?> check)
    {
        var empty = Collect(Runner(), new FakeRegistryReader());

        check(
            "Diagnostics: un registro vacio no lanza y deja el inventario vacio",
            empty.Drivers.Count == 0 &&
            empty.Notes.Any(note => note.Contains("registro", StringComparison.OrdinalIgnoreCase)),
            $"{empty.Drivers.Count} filas | {string.Join(" | ", empty.Notes)}");

        var corrupt = RegistryWithClasses(
                (DisplayGuid, "Display"),
                (UnknownGuid, string.Empty))
            .SetSubKeys(ClassKey(DisplayGuid), "0000", "0001")
            .SetString(InstanceKey(DisplayGuid, "0000"), "DriverDesc", "GPU sin fecha")
            .SetString(InstanceKey(DisplayGuid, "0000"), "DriverVersion", "???")
            .SetString(InstanceKey(DisplayGuid, "0000"), "DriverDate", "no-es-una-fecha")
            .SetString(InstanceKey(DisplayGuid, "0001"), "DriverDesc", "   ")
            .SetSubKeys(ClassKey(UnknownGuid), "0000")
            .SetString(InstanceKey(UnknownGuid, "0000"), "DriverDesc", "Clase sin nombre");

        var snapshot = Collect(Runner(), corrupt);
        var row = snapshot.Drivers.SingleOrDefault(driver => driver.Name == "GPU sin fecha");

        check(
            "Diagnostics: una fecha corrupta queda null sin lanzar",
            row is not null && row.Date is null,
            $"{row?.Date?.ToString("O") ?? "(null)"}");

        check(
            "Diagnostics: un proveedor ausente queda vacio, no inventado",
            row is not null && row.Provider.Length == 0,
            row?.Provider ?? "(sin fila)");

        check(
            "Diagnostics: una descripcion en blanco se descarta",
            snapshot.Drivers.Count == 1 &&
            snapshot.Drivers.All(driver => driver.Name == "GPU sin fecha"),
            string.Join(",", snapshot.Drivers.Select(driver => driver.Name)));

        check(
            "Diagnostics: una clase sin nombre no se interpreta",
            snapshot.Drivers.All(driver => !driver.Name.Contains("Clase sin nombre", StringComparison.Ordinal)),
            string.Join(",", snapshot.Drivers.Select(driver => driver.Name)));
    }

    // -----------------------------------------------------------------
    // Dispositivos con problema
    // -----------------------------------------------------------------

    private static void ProblemDevices(Action<string, bool, string?> check)
    {
        var withProblem = Collect(Runner(OneProblemDeviceXml));

        check(
            "Diagnostics: /enum-devices /problem disponible se marca como tal",
            withProblem.ProblemDevicesAvailable,
            $"available={withProblem.ProblemDevicesAvailable}");

        var problem = withProblem.Drivers.LastOrDefault();
        check(
            "Diagnostics: el dispositivo con problema se anade con su codigo",
            withProblem.Drivers.Count == 1 &&
            problem is not null &&
            problem.IsProblem &&
            problem.ProblemCode == 28 &&
            problem.Class == "Display" &&
            problem.Name.Contains("Controlador de video", StringComparison.Ordinal),
            $"{withProblem.Drivers.Count} | {problem?.Class} | {problem?.ProblemCode} | {problem?.Name}");

        check(
            "Diagnostics: el problema hereda importancia y fuente de actualizacion",
            problem is not null &&
            problem.Importance == DriverImportance.Critical &&
            problem.UpdateKind == DriverUpdateKind.WindowsUpdate &&
            !string.IsNullOrWhiteSpace(problem.UpdateUrl),
            $"{problem?.Importance} | {problem?.UpdateKind}:{problem?.UpdateUrl}");

        var empty = Collect(Runner(EmptyProblemXml));
        check(
            "Diagnostics: un mensaje localizado sin dispositivos no se interpreta",
            empty.ProblemDevicesAvailable && empty.Drivers.Count == 0,
            $"{empty.Drivers.Count} filas, available={empty.ProblemDevicesAvailable}");

        var failed = Collect(Runner(problemXml: null));
        check(
            "Diagnostics: si falla la consulta, ProblemDevicesAvailable es false",
            !failed.ProblemDevicesAvailable &&
            failed.Drivers.Count == 0 &&
            failed.Notes.Any(note => note.Contains("/enum-devices", StringComparison.Ordinal)),
            string.Join(" | ", failed.Notes));

        // Misma pieza en el registro y en pnputil: se marca la fila existente,
        // no se duplica el dispositivo ni el conteo de problemas.
        var duplicateRegistry = RegistryWithClasses((DisplayGuid, "Display"))
            .SetSubKeys(ClassKey(DisplayGuid), "0000")
            .SetString(InstanceKey(DisplayGuid, "0000"), "DriverDesc", "NVIDIA GeForce RTX 5060")
            .SetString(InstanceKey(DisplayGuid, "0000"), "ProviderName", "NVIDIA")
            .SetString(InstanceKey(DisplayGuid, "0000"), "DriverVersion", "32.0.16.2140")
            .SetString(InstanceKey(DisplayGuid, "0000"), "DriverDate", "11-21-2026");

        var duplicate = Collect(Runner(DuplicateProblemDeviceXml), duplicateRegistry);
        check(
            "Diagnostics: pnputil no duplica una pieza que ya esta en el registro",
            duplicate.Drivers.Count == 1 &&
            duplicate.Drivers[0].IsProblem &&
            duplicate.Drivers[0].ProblemCode == 28 &&
            duplicate.ProblemDeviceCount == 1 &&
            duplicate.TotalDriverCount == 0,
            $"filas={duplicate.Drivers.Count} problemas={duplicate.ProblemDeviceCount} sanos={duplicate.TotalDriverCount}");

        // Un problema en una clase recortada no debe desaparecer del conteo ni
        // de los reviews, aunque no quepa en las 12 filas visibles.
        var manyInstances = Enumerable.Range(0, 13)
            .Select(index => index.ToString("D4", System.Globalization.CultureInfo.InvariantCulture))
            .ToArray();

        var manyRegistry = RegistryWithClasses((DisplayGuid, "Display"))
            .SetSubKeys(ClassKey(DisplayGuid), manyInstances);

        foreach (var instance in manyInstances)
        {
            manyRegistry
                .SetString(InstanceKey(DisplayGuid, instance), "DriverDesc", "GPU " + instance)
                .SetString(InstanceKey(DisplayGuid, instance), "ProviderName", "NVIDIA")
                .SetString(InstanceKey(DisplayGuid, instance), "DriverVersion", "1.0.0." + instance)
                .SetString(InstanceKey(DisplayGuid, instance), "DriverDate", "11-21-2026");
        }

        var truncatedProblem = Collect(Runner(TruncatedProblemDeviceXml), manyRegistry);
        check(
            "Diagnostics: un problema truncado sigue en ProblemDeviceCount y en Reviews",
            truncatedProblem.Drivers.Count == 12 &&
            truncatedProblem.Drivers.All(driver => !driver.IsProblem) &&
            truncatedProblem.ProblemDeviceCount == 1 &&
            truncatedProblem.TotalDriverCount == 13 &&
            truncatedProblem.Reviews.Count(review =>
                review.Driver.Name == "ZZZ Problem GPU" &&
                review.Severity == DriverReviewSeverity.Critical) == 1,
            $"filas={truncatedProblem.Drivers.Count} problemas={truncatedProblem.ProblemDeviceCount} sanos={truncatedProblem.TotalDriverCount} reviews={truncatedProblem.Reviews.Count}");
    }

    // -----------------------------------------------------------------
    // Hardware: CPU, placa, GPU y consejos de controladores
    // -----------------------------------------------------------------

    private static void HardwareDiagnosis(Action<string, bool, string?> check)
    {
        var registry = RegistryWithClasses((DisplayGuid, "Display"))
            .SetString(
                ProcessorKey,
                "ProcessorNameString",
                "AMD Ryzen 7 7800X3D 8-Core Processor")
            .SetString(ProcessorKey, "VendorIdentifier", "AuthenticAMD")
            .SetInt(ProcessorKey, "~MHz", 4200)
            .SetSubKeys(ClassKey(DisplayGuid), "0000")
            .SetString(
                InstanceKey(DisplayGuid, "0000"),
                "DriverDesc",
                "NVIDIA GeForce RTX 5060")
            .SetString(InstanceKey(DisplayGuid, "0000"), "ProviderName", "NVIDIA")
            .SetString(InstanceKey(DisplayGuid, "0000"), "DriverVersion", "32.0.16.2140")
            .SetString(InstanceKey(DisplayGuid, "0000"), "DriverDate", "11-21-2026");

        var device = new DeviceInfo
        {
            Manufacturer = "ASUSTeK COMPUTER INC.",
            Model = "System Product Name",
            BoardManufacturer = "ASUSTeK COMPUTER INC.",
            BoardProduct = "ROG STRIX B650E-F GAMING WIFI",
            Chassis = ChassisType.Desktop,
            GpuName = "NVIDIA GeForce RTX 5060",
            GpuVendor = "NVIDIA",
        };

        var snapshot = Collect(Runner(), registry, device);
        var hardware = snapshot.Hardware;
        var chipset = snapshot.Advice.Single(advice => advice.Kind == HardwareAdviceKind.CpuChipset);
        var board = snapshot.Advice.Single(advice => advice.Kind == HardwareAdviceKind.Board);
        var gpu = snapshot.Advice.Single(advice => advice.Kind == HardwareAdviceKind.Gpu);

        check(
            "Diagnostics: la CPU AMD se lee del registro con hilos y MHz",
            hardware.CpuName == "AMD Ryzen 7 7800X3D 8-Core Processor" &&
            hardware.CpuVendor == "AMD" &&
            hardware.CpuMhz == 4200 &&
            hardware.CpuLogicalProcessors == Environment.ProcessorCount,
            $"{hardware.CpuName} | {hardware.CpuVendor} | " +
            $"{hardware.CpuMhz} | {hardware.CpuLogicalProcessors}");

        check(
            "Diagnostics: la placa ASUS y el chasis llegan desde la sonda",
            hardware.BoardManufacturer == "ASUSTeK COMPUTER INC." &&
            hardware.BoardProduct == "ROG STRIX B650E-F GAMING WIFI" &&
            hardware.SystemManufacturer == "ASUSTeK COMPUTER INC." &&
            hardware.SystemModel == "System Product Name" &&
            hardware.Chassis == ChassisType.Desktop &&
            !hardware.IsLaptop,
            $"{hardware.BoardManufacturer} | {hardware.BoardProduct} | {hardware.Chassis}");

        check(
            "Diagnostics: la familia de chipset sigue al fabricante de la CPU",
            hardware.ChipsetFamily == "AMD",
            hardware.ChipsetFamily);

        check(
            "Diagnostics: el consejo contiene CPU/chipset, placa y GPU con su URL",
            snapshot.Advice.Count == 3 &&
            snapshot.Advice.Select(advice => advice.Kind).SequenceEqual(new[]
            {
                HardwareAdviceKind.CpuChipset,
                HardwareAdviceKind.Board,
                HardwareAdviceKind.Gpu,
            }) &&
            chipset.SourceUrl == AmdChipsetUrl &&
            chipset.SourceLabel == "Chipset AMD" &&
            board.SourceUrl == AsusSupportUrl &&
            gpu.SourceUrl == NvidiaUrl,
            string.Join(" | ", snapshot.Advice.Select(advice => $"{advice.Kind}:{advice.SourceUrl}")));

        check(
            "Diagnostics: el detalle de la CPU incluye chipset, hilos y MHz",
            chipset.Detail.Contains("Chipset AMD", StringComparison.Ordinal) &&
            chipset.Detail.Contains("hilos", StringComparison.Ordinal) &&
            chipset.Detail.Contains("4200 MHz", StringComparison.Ordinal),
            chipset.Detail);

        check(
            "Diagnostics: la placa muestra fabricante y modelo como valor",
            board.Value == "ASUSTeK COMPUTER INC. ROG STRIX B650E-F GAMING WIFI",
            board.Value);

        check(
            "Diagnostics: la GPU muestra version y fecha sin afirmar nada",
            gpu.Value == "NVIDIA GeForce RTX 5060" &&
            gpu.Detail.Contains("32.0.16.2140", StringComparison.Ordinal) &&
            gpu.Detail.Contains("2026-11-21", StringComparison.Ordinal) &&
            gpu.Detail.Contains("no consulta", StringComparison.Ordinal),
            $"{gpu.Value} | {gpu.Detail}");

        check(
            "Diagnostics: ningun consejo queda sin URL oficial",
            snapshot.Advice.All(advice => !string.IsNullOrWhiteSpace(advice.SourceUrl)),
            string.Join(" | ", snapshot.Advice.Select(advice => advice.SourceUrl)));

        check(
            "Diagnostics: el consejo no afirma que haya un driver desactualizado",
            snapshot.Advice.All(advice =>
                !advice.Detail.Contains("desactualizado", StringComparison.OrdinalIgnoreCase)),
            string.Join(" | ", snapshot.Advice.Select(advice => advice.Detail)));
    }

    private static void HardwareIntel(Action<string, bool, string?> check)
    {
        var registry = new FakeRegistryReader()
            .SetString(
                ProcessorKey,
                "ProcessorNameString",
                "12th Gen Intel(R) Core(TM) i7-12700K")
            .SetString(ProcessorKey, "VendorIdentifier", "GenuineIntel")
            .SetInt(ProcessorKey, "~MHz", 3600);

        var device = new DeviceInfo
        {
            Manufacturer = "Dell Inc.",
            Model = "OptiPlex 7000",
            BoardManufacturer = "Dell Inc.",
            BoardProduct = "0ABCDE",
            Chassis = ChassisType.Desktop,
            GpuName = "Intel(R) UHD Graphics 770",
            GpuVendor = "Intel",
        };

        var snapshot = Collect(Runner(), registry, device);
        var chipset = snapshot.Advice.Single(advice => advice.Kind == HardwareAdviceKind.CpuChipset);
        var board = snapshot.Advice.Single(advice => advice.Kind == HardwareAdviceKind.Board);

        check(
            "Diagnostics: una CPU Intel produce chipset Intel",
            snapshot.Hardware.CpuVendor == "Intel" &&
            snapshot.Hardware.ChipsetFamily == "Intel",
            $"{snapshot.Hardware.CpuVendor} | {snapshot.Hardware.ChipsetFamily}");

        check(
            "Diagnostics: el chipset Intel lleva a la utilidad Chipset INF",
            chipset.SourceUrl == IntelChipsetUrl &&
            chipset.SourceLabel == "Chipset Intel",
            $"{chipset.SourceLabel} | {chipset.SourceUrl}");

        check(
            "Diagnostics: la placa Dell lleva al soporte Dell",
            board.SourceUrl == DellSupportUrl,
            board.SourceUrl);
    }

    private static void UnknownHardware(Action<string, bool, string?> check)
    {
        var unknownBoard = new DeviceInfo
        {
            Manufacturer = "Contoso",
            Model = "Equipo",
            BoardManufacturer = "Contoso",
            BoardProduct = "X1",
            Chassis = ChassisType.Desktop,
            GpuName = "Contoso GPU",
            GpuVendor = "Contoso",
        };

        var snapshot = Collect(Runner(), new FakeRegistryReader(), unknownBoard);
        var board = snapshot.Advice.Single(advice => advice.Kind == HardwareAdviceKind.Board);
        var gpu = snapshot.Advice.Single(advice => advice.Kind == HardwareAdviceKind.Gpu);
        var chipset = snapshot.Advice.Single(advice => advice.Kind == HardwareAdviceKind.CpuChipset);

        check(
            "Diagnostics: una placa desconocida usa Windows Update",
            board.Value == "Contoso X1" &&
            board.SourceUrl == DriverUpdateSources.WindowsUpdateUrl &&
            board.SourceLabel == DriverUpdateSources.WindowsUpdateLabel,
            $"{board.Value} | {board.SourceLabel}:{board.SourceUrl}");

        check(
            "Diagnostics: una GPU desconocida usa Windows Update",
            gpu.SourceUrl == DriverUpdateSources.WindowsUpdateUrl,
            gpu.SourceUrl);

        check(
            "Diagnostics: una CPU no identificada conserva la fila con No identificado",
            chipset.Value == "No identificado" &&
            chipset.SourceUrl == DriverUpdateSources.WindowsUpdateUrl,
            $"{chipset.Value} | {chipset.SourceUrl}");

        var noData = Collect(Runner(), new FakeRegistryReader());
        var noBoard = noData.Advice.Single(advice => advice.Kind == HardwareAdviceKind.Board);

        check(
            "Diagnostics: sin SMBIOS la placa queda No identificado y avisa en Notes",
            noData.Hardware.BoardManufacturer == "Desconocido" &&
            noData.Hardware.BoardProduct == "Desconocido" &&
            noBoard.Value == "No identificado" &&
            noBoard.SourceUrl == DriverUpdateSources.WindowsUpdateUrl &&
            noData.Notes.Any(note => note.Contains("placa base", StringComparison.Ordinal)),
            $"{noBoard.Value} | {string.Join(" | ", noData.Notes)}");

        check(
            "Diagnostics: sin CPU el chipset queda Desconocido y avisa en Notes",
            noData.Hardware.CpuName == "Desconocido" &&
            noData.Hardware.ChipsetFamily == "Desconocido" &&
            noData.Notes.Any(note => note.Contains("CPU", StringComparison.Ordinal)),
            $"{noData.Hardware.CpuName} | {noData.Hardware.ChipsetFamily}");
    }

    private static void BoardSources(Action<string, bool, string?> check)
    {
        var cases = new (string Manufacturer, string Url)[]
        {
            ("ASUSTeK COMPUTER INC.", AsusSupportUrl),
            ("ASUS", AsusSupportUrl),
            ("Micro-Star International Co., Ltd.", MsiSupportUrl),
            ("MSI", MsiSupportUrl),
            ("GIGA-BYTE TECHNOLOGY CO., LTD.", GigabyteSupportUrl),
            ("Gigabyte", GigabyteSupportUrl),
            ("ASRock", AsRockSupportUrl),
            ("Dell Inc.", DellSupportUrl),
            ("Hewlett-Packard", HpSupportUrl),
            ("HP", HpSupportUrl),
            ("LENOVO", LenovoSupportUrl),
            ("Acer", AcerSupportUrl),
        };

        var wrong = cases
            .Where(item => HardwareUpdateSources.ForBoard(item.Manufacturer).Url != item.Url)
            .Select(item =>
                $"{item.Manufacturer}->{HardwareUpdateSources.ForBoard(item.Manufacturer).Url}")
            .ToArray();

        check(
            "Diagnostics: ForBoard reconoce ASUS, MSI, Gigabyte, ASRock, Dell, HP, Lenovo y Acer",
            wrong.Length == 0,
            string.Join(" | ", wrong));

        check(
            "Diagnostics: las placas reconocidas declaran origen de fabricante",
            cases.All(item =>
                HardwareUpdateSources.ForBoard(item.Manufacturer).Kind == DriverUpdateKind.Vendor),
            string.Join(" | ", cases.Select(item =>
                $"{item.Manufacturer}:{HardwareUpdateSources.ForBoard(item.Manufacturer).Kind}")));

        var unknown = HardwareUpdateSources.ForBoard("Contoso");
        var empty = HardwareUpdateSources.ForBoard(" ");

        check(
            "Diagnostics: una placa sin marca cae en Windows Update",
            unknown.Kind == DriverUpdateKind.WindowsUpdate &&
            unknown.Url == DriverUpdateSources.WindowsUpdateUrl &&
            empty.Kind == DriverUpdateKind.WindowsUpdate &&
            empty.Url == DriverUpdateSources.WindowsUpdateUrl,
            $"{unknown.Kind}:{unknown.Url} | {empty.Kind}:{empty.Url}");

        var unknownChipset = HardwareUpdateSources.ForChipset("Qualcomm");
        check(
            "Diagnostics: un chipset sin familia cae en Windows Update",
            unknownChipset.Kind == DriverUpdateKind.WindowsUpdate &&
            unknownChipset.Url == DriverUpdateSources.WindowsUpdateUrl,
            $"{unknownChipset.Kind}:{unknownChipset.Url}");
    }

    private static void Reviews(Action<string, bool, string?> check)
    {
        var recent = new DateTimeOffset(2026, 11, 21, 0, 0, 0, TimeSpan.Zero);
        var old = new DateTimeOffset(2022, 1, 1, 0, 0, 0, TimeSpan.Zero);

        var drivers = new[]
        {
            ReviewRow(
                "Display",
                "Controlador de video basico",
                "Microsoft",
                string.Empty,
                recent,
                DriverImportance.Critical),
            ReviewRow(
                "Display",
                "NVIDIA GeForce RTX 5060",
                "NVIDIA",
                "32.0.16.2140",
                recent,
                DriverImportance.Critical),
            ReviewRow(
                "Net",
                "Adaptador Ethernet",
                "Microsoft",
                string.Empty,
                recent,
                DriverImportance.High),
            ReviewRow(
                "Mouse",
                "HID-compliant mouse",
                "Microsoft",
                string.Empty,
                recent,
                DriverImportance.Medium),
            ReviewRow(
                "Display",
                "AMD Radeon RX 580",
                "Advanced Micro Devices, Inc.",
                "30.0.1.0",
                old,
                DriverImportance.Critical),
            ReviewRow(
                "HDC",
                "Controladora SATA",
                "Contoso",
                "1.0.0.0",
                old,
                DriverImportance.Critical,
                isProblem: true,
                problemCode: 28),
        };

        var reviews = DriverReviewPolicy.Build(drivers, FixedNow);
        var byName = reviews.ToDictionary(review => review.Driver.Name, StringComparer.OrdinalIgnoreCase);

        check(
            "Diagnostics: solo los drivers con senal reciben review",
            reviews.Count == 4 &&
            !byName.ContainsKey("NVIDIA GeForce RTX 5060") &&
            !byName.ContainsKey("HID-compliant mouse"),
            string.Join(" | ", reviews.Select(review => $"{review.Severity}:{review.Driver.Name}")));

        check(
            "Diagnostics: Display con proveedor Microsoft es Critical",
            byName.TryGetValue("Controlador de video basico", out var generic) &&
            generic.Severity == DriverReviewSeverity.Critical &&
            generic.Reason.Contains("genérico", StringComparison.Ordinal),
            $"{generic?.Severity} | {generic?.Reason}");

        check(
            "Diagnostics: Net con proveedor Microsoft es High",
            byName.TryGetValue("Adaptador Ethernet", out var network) &&
            network.Severity == DriverReviewSeverity.High,
            $"{network?.Severity} | {network?.Reason}");

        check(
            "Diagnostics: un driver viejo en clase importante es Medium y habla de revisar",
            byName.TryGetValue("AMD Radeon RX 580", out var dated) &&
            dated.Severity == DriverReviewSeverity.Medium &&
            dated.Reason.Contains("3 años", StringComparison.Ordinal) &&
            dated.Reason.Contains("revisar", StringComparison.Ordinal),
            $"{dated?.Severity} | {dated?.Reason}");

        check(
            "Diagnostics: un dispositivo con problema es Critical con su codigo",
            byName.TryGetValue("Controladora SATA", out var problem) &&
            problem.Severity == DriverReviewSeverity.Critical &&
            problem.Reason.Contains("código 28", StringComparison.Ordinal),
            $"{problem?.Severity} | {problem?.Reason}");

        check(
            "Diagnostics: los reviews se ordenan por severidad (Critical primero)",
            reviews[0].Severity == DriverReviewSeverity.Critical &&
            reviews[^1].Severity == DriverReviewSeverity.Medium &&
            reviews.Select(review => review.Severity).SequenceEqual(
                reviews.Select(review => review.Severity)
                    .OrderBy(severity => (int)severity)),
            string.Join(",", reviews.Select(review => review.Severity)));

        // Frontera de antiguedad: criterio de revision de controladores de 1095
        // dias (3 anos); el motor de frescura usa 365 dias y la revision 1095.
        var atBoundary = DriverReviewPolicy.Build(
            new[]
            {
                ReviewRow(
                    "Display",
                    "GPU en el limite",
                    "NVIDIA",
                    "1.0.0.0",
                    FixedNow.AddDays(-DriverReviewPolicy.MaxDriverAgeDays),
                    DriverImportance.Critical),
            },
            FixedNow);
        var overBoundary = DriverReviewPolicy.Build(
            new[]
            {
                ReviewRow(
                    "Display",
                    "GPU pasada la frontera",
                    "NVIDIA",
                    "1.0.0.0",
                    FixedNow.AddDays(-(DriverReviewPolicy.MaxDriverAgeDays + 1)),
                    DriverImportance.Critical),
            },
            FixedNow);

        check(
            "Diagnostics: la antiguedad de revision usa 1095 dias y no marca 1095 exactos",
            DriverReviewPolicy.MaxDriverAgeDays == 1095 &&
            atBoundary.Count == 0,
            $"umbral={DriverReviewPolicy.MaxDriverAgeDays} enFrontera={atBoundary.Count}");

        check(
            "Diagnostics: 1096 dias en clase importante es Medium con aviso de revisar",
            overBoundary.Count == 1 &&
            overBoundary[0].Severity == DriverReviewSeverity.Medium &&
            overBoundary[0].Reason.Contains("3 años", StringComparison.Ordinal) &&
            overBoundary[0].Reason.Contains("revisar", StringComparison.Ordinal),
            overBoundary.FirstOrDefault()?.Reason ?? "(sin review)");

        // El tope por clase deja 12 filas visibles, pero los reviews se
        // calculan sobre las 15 para no perder las ocultas.
        var instances = Enumerable.Range(0, 15)
            .Select(index => index.ToString("D4", System.Globalization.CultureInfo.InvariantCulture))
            .ToArray();

        var registry = RegistryWithClasses((DisplayGuid, "Display"))
            .SetSubKeys(ClassKey(DisplayGuid), instances);

        foreach (var instance in instances)
        {
            registry
                .SetString(
                    InstanceKey(DisplayGuid, instance),
                    "DriverDesc",
                    "GPU generica " + instance)
                .SetString(InstanceKey(DisplayGuid, instance), "ProviderName", "Microsoft")
                .SetString(InstanceKey(DisplayGuid, instance), "DriverVersion", "10.0.0." + instance)
                .SetString(InstanceKey(DisplayGuid, instance), "DriverDate", "11-21-2026");
        }

        var limited = Collect(Runner(), registry);

        check(
            "Diagnostics: los reviews cubren las filas que oculta el tope por clase",
            limited.Drivers.Count == 12 &&
            limited.Reviews.Count == 15 &&
            limited.Reviews.All(review =>
                review.Driver.Class.Equals("Display", StringComparison.OrdinalIgnoreCase) &&
                review.Severity == DriverReviewSeverity.Critical),
            $"drivers={limited.Drivers.Count} reviews={limited.Reviews.Count}");
    }

    private static void ReviewFilters(Action<string, bool, string?> check)
    {
        var recent = FixedNow.AddDays(-30);
        var old = FixedNow.AddDays(-2000);

        var drivers = new[]
        {
            ReviewRow(
                "Net",
                "WAN Miniport (IP)",
                "Microsoft",
                "10.0.26100.1",
                recent,
                DriverImportance.High,
                matchingDeviceId: "ms_ndiswanip"),
            ReviewRow(
                "SCSIAdapter",
                "Microsoft Storage Spaces Controller",
                "Microsoft",
                "10.0.26100.9818",
                recent,
                DriverImportance.Critical,
                matchingDeviceId: @"Root\Spaceport"),
            ReviewRow(
                "USB",
                "USB Composite Device",
                "Microsoft",
                "10.0.26100.9818",
                old,
                DriverImportance.High,
                matchingDeviceId: @"USB\COMPOSITE"),
            ReviewRow(
                "USB",
                "Unknown USB Device (Device Descriptor Request Failed)",
                "Microsoft",
                "10.0.26100.9818",
                old,
                DriverImportance.High,
                matchingDeviceId: @"USB\DEVICE_DESCRIPTOR_FAILURE"),
            ReviewRow(
                "HDC",
                "Standard SATA AHCI Controller",
                "Microsoft",
                "10.0.26100.9818",
                recent,
                DriverImportance.Critical,
                matchingDeviceId: @"PCI\CC_010601"),
            ReviewRow(
                "MEDIA",
                "USB Audio 2.0",
                "Microsoft",
                "10.0.26100.9818",
                recent,
                DriverImportance.High,
                matchingDeviceId: @"USB\Class_01&SubClass_00&Prot_20"),
            ReviewRow(
                "Display",
                "GPU SiS",
                "SiS",
                "1.0.0.0",
                recent,
                DriverImportance.Critical),
        };

        var reviews = DriverReviewPolicy.Build(drivers, FixedNow);
        var byName = reviews.ToDictionary(review => review.Driver.Name, StringComparer.OrdinalIgnoreCase);

        check(
            "Diagnostics: WAN Miniport y Storage Spaces virtuales no generan review",
            !byName.ContainsKey("WAN Miniport (IP)") &&
            !byName.ContainsKey("Microsoft Storage Spaces Controller"),
            string.Join(" | ", reviews.Select(review => review.Driver.Name)));

        check(
            "Diagnostics: un USB compuesto no se marca solo por fecha antigua",
            !byName.ContainsKey("USB Composite Device"),
            string.Join(" | ", reviews.Select(review => review.Driver.Name)));

        check(
            "Diagnostics: un USB no identificado se revisa como Medium",
            byName.TryGetValue("Unknown USB Device (Device Descriptor Request Failed)", out var usb) &&
            usb.Severity == DriverReviewSeverity.Medium &&
            usb.Reason.Contains("no pudo identificar", StringComparison.Ordinal),
            $"{usb?.Severity} | {usb?.Reason}");

        check(
            "Diagnostics: el almacenamiento generico es Medium y habla de la placa",
            byName.TryGetValue("Standard SATA AHCI Controller", out var storage) &&
            storage.Severity == DriverReviewSeverity.Medium &&
            storage.Reason.Contains("almacenamiento genérico", StringComparison.Ordinal) &&
            storage.Reason.Contains("placa", StringComparison.Ordinal),
            $"{storage?.Severity} | {storage?.Reason}");

        check(
            "Diagnostics: el audio USB generico es Medium",
            byName.TryGetValue("USB Audio 2.0", out var audio) &&
            audio.Severity == DriverReviewSeverity.Medium,
            $"{audio?.Severity} | {audio?.Reason}");

        check(
            "Diagnostics: una GPU de fabricante no reconocido es Medium, no Critical",
            byName.TryGetValue("GPU SiS", out var sis) &&
            sis.Severity == DriverReviewSeverity.Medium &&
            sis.Reason.Contains("no reconocido", StringComparison.Ordinal),
            $"{sis?.Severity} | {sis?.Reason}");
    }

    private static DriverInfo ReviewRow(
        string className,
        string name,
        string provider,
        string version,
        DateTimeOffset? date,
        DriverImportance importance,
        bool isProblem = false,
        int? problemCode = null,
        string? matchingDeviceId = null)
    {
        return new DriverInfo
        {
            Class = className,
            Name = name,
            Provider = provider,
            Version = version,
            Date = date,
            Importance = importance,
            IsProblem = isProblem,
            ProblemCode = problemCode,
            MatchingDeviceId = matchingDeviceId,
        };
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
        var commands = Runner();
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
            "Diagnostics: el inventario ya no consulta /enum-drivers",
            commands.Calls.All(call => !call.Contains("/enum-drivers", StringComparison.Ordinal)),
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
        var wowSnapshot = Collect(Runner(), wowRegistry);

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

    private static string ClassKey(string guid) => ClassRootKey + "\\" + guid;

    private static string InstanceKey(string guid, string instance) =>
        ClassKey(guid) + "\\" + instance;

    private static FakeRegistryReader RegistryWithClasses(
        params (string Guid, string Name)[] classes)
    {
        var registry = new FakeRegistryReader()
            .SetSubKeys(ClassRootKey, classes.Select(item => item.Guid).ToArray());

        foreach (var (guid, name) in classes)
        {
            registry.SetString(ClassKey(guid), "Class", name);
        }

        return registry;
    }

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
    /// Ejecutor falso: responde a la consulta de problemas y rechaza cualquier
    /// intento de volver a <c>/enum-drivers</c>. Con datos nulos simula que el
    /// comando no se pudo ejecutar.
    /// </summary>
    private static FakeCommandRunner Runner(string? problemXml = EmptyProblemXml)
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
                    return new CommandResult
                    {
                        Started = false,
                        Error = "el inventario ya no usa /enum-drivers",
                    };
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
