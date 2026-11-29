namespace RongoBoost.Core.Models;

/// <summary>
/// Resultado de ejecutar DISM sobre el almacen de componentes. Es solo un
/// dato: incluye el codigo de salida, la duracion y el final de la salida.
/// </summary>
public sealed record DismResult
{
    /// <summary>True si el proceso llego a arrancar.</summary>
    public bool Started { get; init; }

    /// <summary>True si se agoto el tiempo de espera y se intento terminar.</summary>
    public bool TimedOut { get; init; }

    /// <summary>Codigo de salida de <c>dism.exe</c>; -1 si no se pudo ejecutar.</summary>
    public int ExitCode { get; init; } = -1;

    /// <summary>Tiempo que duro la operacion.</summary>
    public TimeSpan Duration { get; init; }

    /// <summary>Final de la salida combinada de DISM (recortada).</summary>
    public string Output { get; init; } = string.Empty;

    /// <summary>Motivo del fallo de lanzamiento, si lo hubo.</summary>
    public string? Message { get; init; }

    /// <summary>True solo si arranco, no expiro y termino con codigo 0.</summary>
    public bool Succeeded => Started && !TimedOut && ExitCode == 0;
}

/// <summary>
/// Resultado de preparar una carpeta (p. ej. Windows.old) para su borrado:
/// <c>takeown</c> para tomar propiedad e <c>icacls</c> para conceder control
/// total al grupo de administradores. Es solo un dato.
/// </summary>
public sealed record TakeOwnershipResult
{
    /// <summary>Ruta sobre la que se actuo.</summary>
    public required string Path { get; init; }

    /// <summary>True si takeown llego a arrancar.</summary>
    public bool Started { get; init; }

    /// <summary>True si alguna de las dos operaciones agoto el tiempo de espera.</summary>
    public bool TimedOut { get; init; }

    /// <summary>Codigo de salida de <c>takeown.exe</c>; -1 si no se pudo ejecutar.</summary>
    public int TakeOwnExitCode { get; init; } = -1;

    /// <summary>Codigo de salida de <c>icacls.exe</c>; -1 si no se pudo ejecutar.</summary>
    public int IcaclsExitCode { get; init; } = -1;

    /// <summary>Detalle para el informe, si hace falta.</summary>
    public string? Message { get; init; }

    /// <summary>True solo si ambas operaciones arrancaron, no expiraron y salieron con 0.</summary>
    public bool Succeeded => Started && !TimedOut && TakeOwnExitCode == 0 && IcaclsExitCode == 0;
}
