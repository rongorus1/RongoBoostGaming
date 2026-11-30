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
