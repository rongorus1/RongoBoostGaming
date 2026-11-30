namespace RongoBoost.Core.Diagnostics;

/// <summary>
/// Fuente del diagnostico de drivers y redistribuibles. Existe como interfaz
/// para que la UI dependa del contrato y las pruebas inyecten datos sin tocar
/// el equipo real.
/// </summary>
public interface ISystemDiagnostics
{
    /// <summary>
    /// Captura una foto completa. Es solo lectura y no lanza: cualquier fallo
    /// devuelve datos parciales con su motivo en <see cref="DiagnosticsSnapshot.Notes"/>.
    /// </summary>
    DiagnosticsSnapshot Collect();
}
