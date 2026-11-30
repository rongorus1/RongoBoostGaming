namespace RongoBoost.Core.Diagnostics;

/// <summary>
/// Lectura de solo lectura del registro de Windows. Siempre sobre
/// <c>HKEY_LOCAL_MACHINE</c>; la vista WOW6432Node se consulta por ruta
/// explicita. Es una costura: las pruebas inyectan un doble para no tocar el
/// registro real.
///
/// Todas las operaciones degradan a null (o lista vacia) y nunca lanzan.
/// </summary>
public interface IRegistryReader
{
    /// <summary>Nombres de las subclaves directas de <paramref name="subKey"/>.</summary>
    IReadOnlyList<string> GetSubKeyNames(string subKey);

    /// <summary>Nombres de los valores de <paramref name="subKey"/>.</summary>
    IReadOnlyList<string> GetValueNames(string subKey);

    /// <summary>Valor de tipo cadena, o null si no existe o no se pudo leer.</summary>
    string? ReadString(string subKey, string valueName);

    /// <summary>Valor entero (DWORD), o null si no existe o no se pudo leer.</summary>
    int? ReadInt32(string subKey, string valueName);
}
