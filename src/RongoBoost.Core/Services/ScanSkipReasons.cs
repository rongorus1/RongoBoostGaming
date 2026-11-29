namespace RongoBoost.Core.Services;

/// <summary>
/// Motivos por los que un grupo no se pudo medir. Son cadenas estables y
/// comparables (mismas en toda la app y en los tests).
/// </summary>
public static class ScanSkipReasons
{
    /// <summary>Ninguna de las rutas declaradas existe en este equipo.</summary>
    public const string NotFound = "no existe";

    /// <summary>Las rutas existen pero el acceso fue denegado.</summary>
    public const string AccessDenied = "sin permiso";

    /// <summary>El software que exige el grupo no esta instalado.</summary>
    public const string NotDetected = "sin deteccion";

    /// <summary>No se cumple la condicion de entorno (p. ej. nvidia).</summary>
    public const string ConditionNotMet = "condicion no cumplida";

    /// <summary>El grupo no declara rutas (papelera, DISM): solo se informa.</summary>
    public const string NoEntries = "sin rutas declaradas";
}
