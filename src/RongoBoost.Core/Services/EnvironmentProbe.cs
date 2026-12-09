using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using RongoBoost.Core.Models;

namespace RongoBoost.Core.Services;

/// <summary>
/// Fuente de informacion del entorno. Existe como interfaz para que los
/// tests puedan fijar el equipo, las apps abiertas y la condicion NVIDIA sin
/// tocar el equipo real.
/// </summary>
public interface IEnvironmentProbe
{
    /// <summary>Foto completa del entorno.</summary>
    EnvironmentSnapshot Probe();

    /// <summary>Indica si un proceso concreto esta en ejecucion.</summary>
    bool IsProcessRunning(string processName);
}

/// <summary>
/// Sonda de entorno sin registro, sin WMI y sin paquetes externos:
/// - Equipo: SMBIOS (kernel32, tabla RSMB) para fabricante, modelo, chasis y
///   placa base (fabricante y producto).
/// - GPU: DXGI (dxgi.dll) para el adaptador principal y su proveedor.
/// - Disco: <see cref="DriveInfo"/> sobre la raiz del sistema.
/// - Apps abiertas: <see cref="Process.GetProcesses()"/> filtrado.
/// - Reinicio pendiente: existencia de %SystemRoot%\WinSxS\pending.xml.
/// - Actualizacion en curso: heuristica TiWorker/TrustedInstaller.
///
/// Toda consulta degrada a un valor de reserva: la sonda nunca lanza.
/// </summary>
public sealed class EnvironmentProbe : IEnvironmentProbe
{
    /// <summary>Procesos que el producto vigila como "app abierta".</summary>
    public static readonly IReadOnlyList<string> WatchedProcesses = new[]
    {
        "discord",
        "steam",
        "chrome",
        "msedge",
        "brave",
        "firefox",
        "explorer",
    };

    private const int GpuBufferSize = 512;
    private const int GpuDescriptionLength = 128 * 2;

    private static readonly byte[] EmptyGpuBuffer = new byte[GpuBufferSize];
    private static readonly Guid DxgiFactoryId = new("7b7166ec-21c7-44ae-b21a-c9ae321ae369");

    private readonly string _windowsFolder;

    public EnvironmentProbe()
        : this(null)
    {
    }

    /// <summary>
    /// Crea la sonda. <paramref name="windowsFolder"/> permite redirigir la
    /// comprobacion de reinicio pendiente a un arbol temporal en los tests.
    /// </summary>
    public EnvironmentProbe(string? windowsFolder)
    {
        _windowsFolder = string.IsNullOrWhiteSpace(windowsFolder)
            ? ResolveWindowsFolder()
            : windowsFolder;
    }

    /// <summary>Carpeta de Windows que se usa para localizar pending.xml.</summary>
    public string WindowsFolder => _windowsFolder;

    /// <summary>Archivo que delata un reinicio pendiente de Windows.</summary>
    public string PendingRebootFile => Path.Combine(_windowsFolder, "WinSxS", "pending.xml");

    /// <summary>
    /// Foto del entorno. Enumera procesos una sola vez para las apps
    /// abiertas y la actualizacion en curso.
    /// </summary>
    public EnvironmentSnapshot Probe()
    {
        var running = GetRunningNames();
        var device = CaptureDevice();

        var openApps = new List<string>(WatchedProcesses.Count);
        foreach (var app in WatchedProcesses)
        {
            if (running.Contains(app))
            {
                openApps.Add(app);
            }
        }

        return new EnvironmentSnapshot
        {
            Device = device,
            OpenApps = openApps,
            PendingReboot = IsPendingReboot(),
            UpdateInProgress = IsUpdateInProgress(running),
            HasNvidia = device.GpuVendor.Equals("NVIDIA", StringComparison.OrdinalIgnoreCase),
        };
    }

    /// <summary>
    /// Hay un reinicio pendiente si existe %SystemRoot%\WinSxS\pending.xml.
    /// Es la senal que usa el producto; no se consulta el registro.
    /// </summary>
    public bool IsPendingReboot()
    {
        try
        {
            return File.Exists(PendingRebootFile);
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>Heuristica de actualizacion en curso: TiWorker o TrustedInstaller.</summary>
    public bool IsUpdateInProgress()
    {
        return IsUpdateInProgress(GetRunningNames());
    }

    /// <summary>Indica si un proceso concreto esta abierto (sin ".exe").</summary>
    public bool IsProcessRunning(string processName)
    {
        if (string.IsNullOrWhiteSpace(processName))
        {
            return false;
        }

        var name = NormalizeProcessName(processName);
        return GetRunningNames().Contains(name);
    }

    /// <summary>
    /// Datos del equipo. Cada fuente falla de forma independiente: un fallo
    /// de SMBIOS no impide leer la GPU ni el disco.
    /// </summary>
    public DeviceInfo CaptureDevice()
    {
        var smbios = ReadSmbios();
        var gpu = CaptureGpu();
        var drive = ReadSystemDrive();

        return new DeviceInfo
        {
            Manufacturer = NonEmpty(smbios?.Manufacturer) ?? "Desconocido",
            Model = NonEmpty(smbios?.Model) ?? Environment.MachineName,
            BoardManufacturer = NonEmpty(smbios?.BoardManufacturer) ?? "Desconocido",
            BoardProduct = NonEmpty(smbios?.BoardProduct) ?? "Desconocido",
            Chassis = smbios?.Chassis ?? ChassisType.Unknown,
            GpuName = gpu.Name,
            GpuVendor = gpu.Vendor,
            SystemDrive = drive.Root,
            SystemDriveTotalBytes = drive.Total,
            SystemDriveFreeBytes = drive.Free,
        };
    }

    private static bool IsUpdateInProgress(IReadOnlyCollection<string> running)
    {
        return running.Contains("tiworker") || running.Contains("trustedinstaller");
    }

    private static HashSet<string> GetRunningNames()
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (var process in Process.GetProcesses())
            {
                try
                {
                    names.Add(NormalizeProcessName(process.ProcessName));
                }
                catch (Exception)
                {
                    // El proceso termino entre la enumeracion y la lectura.
                }
                finally
                {
                    process.Dispose();
                }
            }
        }
        catch (Exception)
        {
            // Sin acceso a la lista de procesos: se trata como vacia.
        }

        return names;
    }

    private static string NormalizeProcessName(string name)
    {
        var trimmed = name.Trim();
        return trimmed.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            ? trimmed[..^4]
            : trimmed;
    }

    private static string ResolveWindowsFolder()
    {
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        return string.IsNullOrWhiteSpace(windows) ? @"C:\Windows" : windows;
    }

    private static string? NonEmpty(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    // -----------------------------------------------------------------
    // Disco del sistema
    // -----------------------------------------------------------------

    private static (string Root, long Total, long Free) ReadSystemDrive()
    {
        var root = ResolveSystemDrive();
        try
        {
            var drive = new DriveInfo(root);
            if (drive.IsReady)
            {
                return (root, drive.TotalSize, drive.AvailableFreeSpace);
            }
        }
        catch (Exception)
        {
            // Disco no listo o ruta no valida: se informa 0.
        }

        return (root, 0, 0);
    }

    private static string ResolveSystemDrive()
    {
        try
        {
            var windows = ResolveWindowsFolder();
            var root = Path.GetPathRoot(windows);
            if (!string.IsNullOrWhiteSpace(root))
            {
                return root;
            }
        }
        catch (Exception)
        {
            // Se usa la unidad C: como reserva.
        }

        return @"C:\";
    }

    // -----------------------------------------------------------------
    // SMBIOS (fabricante, modelo, chasis y placa base)
    // -----------------------------------------------------------------

    private sealed record SmbiosInfo(
        string? Manufacturer,
        string? Model,
        ChassisType Chassis,
        string? BoardManufacturer,
        string? BoardProduct);

    private static SmbiosInfo? ReadSmbios()
    {
        try
        {
            var size = GetSystemFirmwareTable(RsmbSignature, 0, IntPtr.Zero, 0);
            if (size == 0 || size > 16 * 1024 * 1024)
            {
                return null;
            }

            var buffer = Marshal.AllocHGlobal((int)size);
            try
            {
                var written = GetSystemFirmwareTable(RsmbSignature, 0, buffer, size);
                if (written == 0 || written > size)
                {
                    return null;
                }

                var data = new byte[written];
                Marshal.Copy(buffer, data, 0, (int)written);
                return ParseSmbios(data);
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static SmbiosInfo? ParseSmbios(byte[] data)
    {
        if (data.Length < 8)
        {
            return null;
        }

        var tableLength = BitConverter.ToUInt32(data, 4);
        var end = 8 + (int)tableLength;
        if (end > data.Length)
        {
            end = data.Length;
        }

        string? systemManufacturer = null;
        string? systemProduct = null;
        string? boardManufacturer = null;
        string? boardProduct = null;
        var chassis = ChassisType.Unknown;

        var offset = 8;
        while (offset + 4 <= end)
        {
            var structureType = data[offset];
            var formattedLength = data[offset + 1];
            if (formattedLength < 4 || offset + formattedLength > end)
            {
                break;
            }

            var formatStart = offset + 4;
            var cursor = offset + formattedLength;
            var strings = new List<string>();
            var current = new StringBuilder();
            while (cursor < end)
            {
                var value = data[cursor];
                cursor++;
                if (value == 0)
                {
                    if (current.Length == 0)
                    {
                        break;
                    }

                    strings.Add(current.ToString().Trim());
                    current.Clear();
                    continue;
                }

                current.Append((char)value);
            }

            if (structureType == 1 && formattedLength >= 6)
            {
                systemManufacturer = SmbiosString(strings, data[formatStart]);
                systemProduct = SmbiosString(strings, data[formatStart + 1]);
            }
            else if (structureType == 2 && formattedLength >= 6)
            {
                boardManufacturer = SmbiosString(strings, data[formatStart]);
                boardProduct = SmbiosString(strings, data[formatStart + 1]);
            }
            else if (structureType == 3 && formattedLength >= 6)
            {
                chassis = MapChassis(data[formatStart + 1]);
            }

            offset = cursor;
        }

        if (systemManufacturer is null && systemProduct is null &&
            boardManufacturer is null && boardProduct is null &&
            chassis == ChassisType.Unknown)
        {
            return null;
        }

        return new SmbiosInfo(
            systemManufacturer ?? boardManufacturer,
            systemProduct ?? boardProduct,
            chassis,
            boardManufacturer,
            boardProduct);
    }

    private static string? SmbiosString(IReadOnlyList<string> strings, int index)
    {
        if (index <= 0 || index > strings.Count)
        {
            return null;
        }

        var value = strings[index - 1].Trim();
        return value.Length == 0 ? null : value;
    }

    private static ChassisType MapChassis(byte chassisType)
    {
        return chassisType switch
        {
            // Portatil, notebook, handheld, subnotebook, tableta, convertible, separable.
            8 or 9 or 10 or 11 or 14 or 30 or 31 or 32 => ChassisType.Laptop,
            // Tableta.
            12 => ChassisType.Tablet,
            // Sobremesa, low profile, pizza box, mini torre, torre, todo en uno,
            // space-saving, lunch box, mini PC, stick PC.
            3 or 4 or 5 or 6 or 7 or 13 or 15 or 16 or 35 or 36 => ChassisType.Desktop,
            _ => ChassisType.Unknown,
        };
    }

    // -----------------------------------------------------------------
    // GPU (DXGI)
    // -----------------------------------------------------------------

    private static (string Name, string Vendor) CaptureGpu()
    {
        var unknown = ("Desconocido", "Desconocido");
        try
        {
            var factoryId = DxgiFactoryId;
            if (CreateDXGIFactory(ref factoryId, out var factory) < 0 || factory == IntPtr.Zero)
            {
                return unknown;
            }

            try
            {
                var factoryVtable = Marshal.ReadIntPtr(factory);
                var enumAdapters = Marshal.GetDelegateForFunctionPointer<EnumAdaptersDelegate>(
                    Marshal.ReadIntPtr(factoryVtable, 7 * IntPtr.Size));

                var buffer = Marshal.AllocHGlobal(GpuBufferSize);
                try
                {
                    string? fallbackName = null;
                    var fallbackVendor = 0;

                    for (uint index = 0; index < 16; index++)
                    {
                        if (enumAdapters(factory, index, out var adapter) < 0 || adapter == IntPtr.Zero)
                        {
                            break;
                        }

                        try
                        {
                            var adapterVtable = Marshal.ReadIntPtr(adapter);
                            var getDesc = Marshal.GetDelegateForFunctionPointer<GetDescDelegate>(
                                Marshal.ReadIntPtr(adapterVtable, 8 * IntPtr.Size));

                            Marshal.Copy(EmptyGpuBuffer, 0, buffer, GpuBufferSize);
                            if (getDesc(adapter, buffer) < 0)
                            {
                                continue;
                            }

                            var name = Marshal.PtrToStringUni(buffer)?.Trim();
                            var vendorId = Marshal.ReadInt32(buffer, GpuDescriptionLength);
                            if (string.IsNullOrWhiteSpace(name))
                            {
                                continue;
                            }

                            if (!IsSoftwareAdapter(name))
                            {
                                return (name, VendorName(vendorId, name));
                            }

                            fallbackName ??= name;
                            fallbackVendor = vendorId;
                        }
                        finally
                        {
                            ReleaseCom(adapter);
                        }
                    }

                    return fallbackName is null
                        ? unknown
                        : (fallbackName, VendorName(fallbackVendor, fallbackName));
                }
                finally
                {
                    Marshal.FreeHGlobal(buffer);
                }
            }
            finally
            {
                ReleaseCom(factory);
            }
        }
        catch (Exception)
        {
            return unknown;
        }
    }

    private static bool IsSoftwareAdapter(string name)
    {
        return name.Contains("Microsoft Basic", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("Remote Display", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("Render Driver", StringComparison.OrdinalIgnoreCase);
    }

    private static string VendorName(int vendorId, string name)
    {
        if (vendorId == 0x10DE || name.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase))
        {
            return "NVIDIA";
        }

        if (vendorId is 0x1002 or 0x1022 ||
            name.Contains("AMD", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Radeon", StringComparison.OrdinalIgnoreCase))
        {
            return "AMD";
        }

        if (vendorId == 0x8086 || name.Contains("Intel", StringComparison.OrdinalIgnoreCase))
        {
            return "Intel";
        }

        if (vendorId == 0x5143 || name.Contains("Qualcomm", StringComparison.OrdinalIgnoreCase))
        {
            return "Qualcomm";
        }

        if (vendorId == 0x13B5 || name.Contains("ARM", StringComparison.OrdinalIgnoreCase))
        {
            return "ARM";
        }

        if (name.Contains("Microsoft", StringComparison.OrdinalIgnoreCase))
        {
            return "Microsoft";
        }

        return "Desconocido";
    }

    private static void ReleaseCom(IntPtr instance)
    {
        if (instance == IntPtr.Zero)
        {
            return;
        }

        try
        {
            var vtable = Marshal.ReadIntPtr(instance);
            var release = Marshal.GetDelegateForFunctionPointer<ReleaseDelegate>(
                Marshal.ReadIntPtr(vtable, 2 * IntPtr.Size));
            release(instance);
        }
        catch (Exception)
        {
            // Si no se puede liberar, se deja al recolector: no se propaga.
        }
    }

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern uint GetSystemFirmwareTable(
        uint firmwareTableProviderSignature,
        uint firmwareTableId,
        IntPtr firmwareTableBuffer,
        uint bufferSize);

    [DllImport("dxgi.dll", ExactSpelling = true)]
    private static extern int CreateDXGIFactory(ref Guid riid, out IntPtr factory);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int EnumAdaptersDelegate(IntPtr self, uint index, out IntPtr adapter);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetDescDelegate(IntPtr self, IntPtr description);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int ReleaseDelegate(IntPtr self);

    private const uint RsmbSignature = 0x52534D42; // 'RSMB'
}
