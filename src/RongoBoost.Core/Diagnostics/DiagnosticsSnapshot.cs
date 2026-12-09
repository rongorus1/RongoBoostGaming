namespace RongoBoost.Core.Diagnostics;

/// <summary>
/// Foto de solo lectura del diagnostico de drivers y redistribuibles. Si una
/// fuente falla, el resto se devuelve igual y el motivo queda en
/// <see cref="Notes"/>: nunca se pierde la foto entera por un fallo parcial.
/// </summary>
public sealed record DiagnosticsSnapshot
{
    /// <summary>
    /// Dispositivos instalados (clases de hardware leidas del registro) y
    /// dispositivos con problema. No incluye paquetes fantasma del DriverStore.
    /// Ordenado por importancia, clase y nombre.
    /// </summary>
    public IReadOnlyList<DriverInfo> Drivers { get; init; } = Array.Empty<DriverInfo>();

    /// <summary>Redistribuibles revisados, siempre los mismos cinco Ids.</summary>
    public IReadOnlyList<RuntimeInfo> Runtimes { get; init; } = Array.Empty<RuntimeInfo>();

    /// <summary>
    /// Hardware identificado sin red: CPU, placa, chasis y GPU. Los datos que
    /// no se pueden leer quedan como "Desconocido" y los numeros en 0.
    /// </summary>
    public HardwareInfo Hardware { get; init; } = new();

    /// <summary>
    /// Controladores a revisar por componente (CPU/chipset, placa y GPU), con
    /// su enlace oficial. Siempre hay una fila por componente.
    /// </summary>
    public IReadOnlyList<HardwareAdvice> Advice { get; init; } = Array.Empty<HardwareAdvice>();

    /// <summary>
    /// Dispositivos que merecen una revision: problemas declarados por Windows,
    /// drivers genericos y fechas muy antiguas. Se calcula sobre el inventario
    /// completo, antes del tope por clase.
    /// </summary>
    public IReadOnlyList<DriverReview> Reviews { get; init; } = Array.Empty<DriverReview>();

    /// <summary>
    /// Numero de dispositivos con problema en la lista completa, antes del
    /// tope por clase. La UI lo usa para que el resumen no oculte un problema
    /// que quedo fuera de las filas mostradas.
    /// </summary>
    public int ProblemDeviceCount { get; init; }

    /// <summary>
    /// Numero de drivers sanos en la lista completa, antes del tope por clase.
    /// Evita que el resumen subcuente cuando una clase se recorta a 12 filas.
    /// </summary>
    public int TotalDriverCount { get; init; }

    /// <summary>
    /// <c>pnputil /enum-devices /problem</c> respondio con XML valido. Si es
    /// false, la lista no incluye dispositivos con problema porque no se pudo
    /// consultar (nunca porque se haya interpretado texto localizado).
    /// </summary>
    public bool ProblemDevicesAvailable { get; init; }

    /// <summary>Instante de la captura.</summary>
    public DateTimeOffset CapturedAt { get; init; }

    /// <summary>
    /// Motivos de degradacion (comando ausente, XML inesperado, acceso denegado).
    /// Campo adicional al contrato base; vacio cuando todo respondio.
    /// </summary>
    public IReadOnlyList<string> Notes { get; init; } = Array.Empty<string>();
}
