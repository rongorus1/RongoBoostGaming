using RongoBoost.Core.Models;
using RongoBoost.Core.Services;

namespace RongoBoost.Core.Recommendations;

/// <summary>
/// Las tres consultas de <see cref="EnvironmentProbe"/> que alimentan los
/// hechos: disco del sistema, reinicio pendiente y actualizacion en curso.
/// Es una costura para que las pruebas fijen el equipo sin tocar el real.
/// </summary>
public interface IFactsEnvironmentProbe
{
    /// <summary>Datos del equipo; el disco del sistema es lo que interesa aqui.</summary>
    DeviceInfo CaptureDevice();

    /// <summary>Hay un reinicio de Windows pendiente.</summary>
    bool IsPendingReboot();

    /// <summary>Windows Update tiene una instalacion en curso.</summary>
    bool IsUpdateInProgress();
}

/// <summary>
/// Adaptador sobre <see cref="EnvironmentProbe"/>. La sonda es sealed y su
/// interfaz no expone estas dos comprobaciones, asi que se envuelve en lugar de
/// duplicar la logica de pending.xml y de TiWorker/TrustedInstaller.
/// </summary>
internal sealed class EnvironmentProbeSource : IFactsEnvironmentProbe
{
    private readonly EnvironmentProbe _probe;

    public EnvironmentProbeSource()
        : this(new EnvironmentProbe())
    {
    }

    public EnvironmentProbeSource(EnvironmentProbe probe)
    {
        _probe = probe ?? new EnvironmentProbe();
    }

    public DeviceInfo CaptureDevice() => _probe.CaptureDevice();

    public bool IsPendingReboot() => _probe.IsPendingReboot();

    public bool IsUpdateInProgress() => _probe.IsUpdateInProgress();
}
