namespace RongoBoost.Core.Diagnostics;

/// <summary>
/// Prioridad de revision de un controlador. No significa que exista una
/// version nueva: ordena las senales que Windows ya declara.
/// </summary>
public enum DriverReviewSeverity
{
    /// <summary>Dispositivo con problema o GPU sin driver del fabricante.</summary>
    Critical,

    /// <summary>Driver generico de Windows en una clase importante.</summary>
    High,

    /// <summary>Driver generico en audio o fecha muy antigua: senal para revisar.</summary>
    Medium,
}

/// <summary>
/// Un controlador "a revisar": la fila del inventario, la severidad y el
/// motivo concreto. Un mismo driver puede acumular varias razones; se combinan
/// en una sola entrada con la severidad maxima.
/// </summary>
public sealed record DriverReview
{
    /// <summary>Fila del inventario revisada.</summary>
    public DriverInfo Driver { get; init; } = new();

    /// <summary>Severidad maxima de las razones encontradas.</summary>
    public DriverReviewSeverity Severity { get; init; }

    /// <summary>Motivos legibles, ya combinados.</summary>
    public string Reason { get; init; } = string.Empty;
}

/// <summary>
/// Decide que controladores merecen una revision. Es pura: solo mira los
/// datos del inventario y la fecha de captura.
///
/// Reglas, con la intencion de no generar ruido:
/// - Un problema declarado por Windows siempre es Critical.
/// - Una GPU que no usa driver de NVIDIA, AMD o Intel es Critical.
/// - Proveedor Microsoft o vacio en Display/Net/MEDIA/Bluetooth/HDC/SCSIAdapter:
///   Display Critical, Net/Bluetooth High, MEDIA y almacenamiento Medium.
/// - Un dispositivo USB que Windows no puede identificar es Medium.
/// - Driver de mas de 3 anos en Display/Net/MEDIA/Bluetooth/HDC/SCSIAdapter:
///   Medium. La fecha es una senal para revisar, nunca una prueba de que haya
///   una version nueva.
/// - Adaptadores virtuales (WAN Miniport, Wi-Fi Direct, Storage Spaces, VHD,
///   depuracion...) no se revisan salvo que Windows declare un problema.
/// - Raton, teclado, HID, impresora, monitor, puertos y USB compuesto no se
///   marcan por proveedor generico ni por edad.
/// </summary>
public static class DriverReviewPolicy
{
    /// <summary>Umbral de antiguedad: 3 anos en dias.</summary>
    public const int MaxDriverAgeDays = 1095;

    /// <summary>
    /// Un review por driver, sin duplicados, ordenado por severidad,
    /// importancia, clase y nombre.
    /// </summary>
    public static IReadOnlyList<DriverReview> Build(
        IReadOnlyList<DriverInfo> drivers,
        DateTimeOffset capturedAt)
    {
        if (drivers is null || drivers.Count == 0)
        {
            return Array.Empty<DriverReview>();
        }

        var reviews = new List<DriverReview>();

        foreach (var driver in drivers)
        {
            if (driver is null)
            {
                continue;
            }

            // El inventario ya deduplica clase + nombre + version. No se vuelve
            // a colapsar aqui: dos filas con el mismo nombre pero distinto
            // proveedor pueden ser revisiones distintas.
            var review = Evaluate(driver, capturedAt);
            if (review is not null)
            {
                reviews.Add(review);
            }
        }

        reviews.Sort(CompareReviews);
        return reviews;
    }

    private static DriverReview? Evaluate(DriverInfo driver, DateTimeOffset capturedAt)
    {
        var className = driver.Class?.Trim() ?? string.Empty;
        var reasons = new List<string>(3);
        DriverReviewSeverity? severity = null;

        void AddReason(DriverReviewSeverity candidate, string reason)
        {
            if (!reasons.Contains(reason, StringComparer.Ordinal))
            {
                reasons.Add(reason);
            }

            if (severity is null || candidate < severity.Value)
            {
                severity = candidate;
            }
        }

        // 1) Windows ya declara un problema en este dispositivo.
        var problemCode = driver.ProblemCode;
        var hasProblem = driver.IsProblem || (problemCode is not null and not 0);
        if (hasProblem)
        {
            AddReason(
                DriverReviewSeverity.Critical,
                problemCode is not null and not 0
                    ? $"Windows marca un problema (código {problemCode})."
                    : "Windows marca un problema.");
        }

        // Los adaptadores virtuales (WAN Miniport, Wi-Fi Direct, Storage
        // Spaces, VHD, depuración...) no se actualizan como un driver de
        // hardware: no generan ruido salvo que Windows declare un problema.
        var virtualOrSoftware = IsVirtualOrSoftware(driver);
        if (virtualOrSoftware)
        {
            return severity is null
                ? null
                : new DriverReview
                {
                    Driver = driver,
                    Severity = severity.Value,
                    Reason = string.Join(" ", reasons),
                };
        }

        var isDisplay = className.Equals("Display", StringComparison.OrdinalIgnoreCase);
        var provider = driver.Provider?.Trim() ?? string.Empty;
        var genericProvider = provider.Length == 0 ||
                              provider.Contains("Microsoft", StringComparison.OrdinalIgnoreCase);

        // 2) La GPU no usa un driver de NVIDIA, AMD o Intel.
        //    - Microsoft o proveedor vacio: lo cubre la regla de generico
        //      (Critical para Display).
        //    - Fabricante no reconocido pero real (SiS, VIA, Qualcomm...): es
        //      una senal Media, no un Critical, porque el driver puede ser
        //      legitimo y solo falta catalogarlo.
        if (isDisplay && !IsKnownGpuVendor(provider) && !genericProvider)
        {
            AddReason(
                DriverReviewSeverity.Medium,
                $"La GPU usa un driver de un fabricante no reconocido ({provider}); " +
                "revisa su web o Windows Update.");
        }

        // 3) Driver generico en clases donde el fabricante suele publicar uno.
        if (genericProvider && GenericProviderSeverity(className) is { } genericSeverity)
        {
            AddReason(
                genericSeverity,
                GenericProviderReason(className, provider));
        }

        // 4) Dispositivo USB que Windows no pudo identificar.
        if (className.Equals("USB", StringComparison.OrdinalIgnoreCase) &&
            (driver.Name.Contains("Unknown USB Device", StringComparison.OrdinalIgnoreCase) ||
             driver.Name.Contains("Device Descriptor Request Failed", StringComparison.OrdinalIgnoreCase)))
        {
            AddReason(
                DriverReviewSeverity.Medium,
                "Windows no pudo identificar el dispositivo USB; " +
                "revisa el puerto, el cable o el propio dispositivo.");
        }

        // 5) Fecha muy antigua en clases donde la fecha aporta contexto. Un
        // driver inbox de Microsoft suele arrastrar una fecha de 2006 que no
        // representa la edad real del paquete: en ese caso ya hay una razon
        // por proveedor generico y no se anade ruido.
        if (!genericProvider &&
            driver.Date is { } date &&
            AgeReviewClasses.Contains(className) &&
            (capturedAt - date).TotalDays > MaxDriverAgeDays)
        {
            AddReason(
                DriverReviewSeverity.Medium,
                "La fecha del driver supera los 3 años; es una señal para revisar, " +
                "no una prueba de que exista una versión nueva.");
        }

        if (severity is null || reasons.Count == 0)
        {
            return null;
        }

        return new DriverReview
        {
            Driver = driver,
            Severity = severity.Value,
            Reason = string.Join(" ", reasons),
        };
    }

    private static readonly HashSet<string> AgeReviewClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Display",
        "Net",
        "MEDIA",
        "Bluetooth",
        "HDC",
        "SCSIAdapter",
    };

    /// <summary>
    /// Detecta dispositivos virtuales o de software que Windows enumera como
    /// hardware (WAN Miniport, Wi-Fi Direct, Storage Spaces, VHD, depuracion).
    /// No se revisan como un driver de fabricante salvo que tengan un problema.
    /// </summary>
    private static bool IsVirtualOrSoftware(DriverInfo driver)
    {
        var name = driver.Name ?? string.Empty;
        var id = driver.MatchingDeviceId ?? string.Empty;

        if (id.StartsWith(@"SW\", StringComparison.OrdinalIgnoreCase) ||
            id.StartsWith(@"ROOT\", StringComparison.OrdinalIgnoreCase) ||
            id.StartsWith("{", StringComparison.Ordinal) ||
            id.StartsWith("ms_", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (id.Contains("MsVhdHba", StringComparison.OrdinalIgnoreCase) ||
            id.Contains("vwifimp", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return name.Contains("WAN Miniport", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("Virtual", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("Loopback", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("Kernel Debug", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("Wi-Fi Direct", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("Hosted Network", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("Storage Spaces", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("Streaming Service Proxy", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("Teredo", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("ISATAP", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("6to4", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("Hyper-V", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("VMware", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("VirtualBox", StringComparison.OrdinalIgnoreCase);
    }

    private static string GenericProviderReason(string className, string provider)
    {
        if (className.Equals("HDC", StringComparison.OrdinalIgnoreCase) ||
            className.Equals("SCSIAdapter", StringComparison.OrdinalIgnoreCase))
        {
            return "Windows usa su controlador de almacenamiento genérico; " +
                   "revisa el soporte de la placa solo si hay problemas de " +
                   "estabilidad o rendimiento.";
        }

        return provider.Length == 0
            ? "Windows no declara proveedor del driver."
            : "Windows usa un driver genérico en una clase donde el fabricante " +
              "suele publicar uno específico.";
    }

    /// <summary>
    /// Severidad del driver generico segun la clase. Devuelve null en las
    /// clases que no se revisan por proveedor (raton, teclado, HID...).
    /// </summary>
    private static DriverReviewSeverity? GenericProviderSeverity(string className)
    {
        if (className.Equals("Display", StringComparison.OrdinalIgnoreCase))
        {
            return DriverReviewSeverity.Critical;
        }

        if (className.Equals("MEDIA", StringComparison.OrdinalIgnoreCase))
        {
            return DriverReviewSeverity.Medium;
        }

        if (className.Equals("Net", StringComparison.OrdinalIgnoreCase) ||
            className.Equals("Bluetooth", StringComparison.OrdinalIgnoreCase))
        {
            return DriverReviewSeverity.High;
        }

        // El driver de almacenamiento inbox de Windows es habitual y no
        // siempre conviene sustituirlo; se deja como señal media.
        if (className.Equals("HDC", StringComparison.OrdinalIgnoreCase) ||
            className.Equals("SCSIAdapter", StringComparison.OrdinalIgnoreCase))
        {
            return DriverReviewSeverity.Medium;
        }

        return null;
    }

    private static bool IsKnownGpuVendor(string provider)
    {
        return provider.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) ||
               provider.Contains("AMD", StringComparison.OrdinalIgnoreCase) ||
               provider.Contains("Advanced Micro Devices", StringComparison.OrdinalIgnoreCase) ||
               provider.Contains("Intel", StringComparison.OrdinalIgnoreCase);
    }

    private static int CompareReviews(DriverReview left, DriverReview right)
    {
        var bySeverity = left.Severity.CompareTo(right.Severity);
        if (bySeverity != 0)
        {
            return bySeverity;
        }

        var byImportance = left.Driver.Importance.CompareTo(right.Driver.Importance);
        if (byImportance != 0)
        {
            return byImportance;
        }

        var byClass = string.Compare(
            left.Driver.Class,
            right.Driver.Class,
            StringComparison.OrdinalIgnoreCase);
        if (byClass != 0)
        {
            return byClass;
        }

        var byName = string.Compare(
            left.Driver.Name,
            right.Driver.Name,
            StringComparison.OrdinalIgnoreCase);
        return byName != 0
            ? byName
            : string.Compare(
                left.Driver.Version,
                right.Driver.Version,
                StringComparison.OrdinalIgnoreCase);
    }
}
