namespace RongoBoost.Core.Models;

/// <summary>
/// Opciones de la fase profunda del ejecutor. Los valores por defecto son los
/// mas conservadores: no se ejecuta DISM ni se toma propiedad de nada; ambas
/// cosas deben pedirse de forma explicita.
/// </summary>
public sealed record DeepCleanOptions
{
    /// <summary>
    /// Ejecuta <c>dism /Online /Cleanup-Image /StartComponentCleanup</c> al
    /// terminar la limpieza, solo si el plan incluye el grupo DISM.
    /// </summary>
    public bool RunDism { get; init; }

    /// <summary>
    /// Toma propiedad y concede permisos sobre Windows.old antes de borrar su
    /// contenido. Solo se aplica si el plan incluye ese grupo con
    /// <see cref="CleanPlan.AllowProtected"/>.
    /// </summary>
    public bool TakeOwnershipForWindowsOld { get; init; }

    /// <summary>
    /// Tiempo maximo de cada operacion externa larga (DISM y takeown/icacls).
    /// Los servicios usan su propio limite, mucho mas corto.
    /// </summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromMinutes(30);
}
