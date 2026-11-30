using Microsoft.Win32;

namespace RongoBoost.Core.Recommendations;

// Core no declara un TFM -windows porque tambien lo consume el SelfTest de
// consola; estas llamadas solo se ejecutan en Windows. Cada lectura degrada a
// null (o lista vacia) y nunca lanza.
#pragma warning disable CA1416

/// <summary>Raiz del registro que se consulta.</summary>
public enum FactsRegistryRoot
{
    /// <summary>HKEY_LOCAL_MACHINE: ajustes del equipo.</summary>
    LocalMachine,

    /// <summary>HKEY_CURRENT_USER: ajustes del usuario que ejecuta el producto.</summary>
    CurrentUser,
}

/// <summary>
/// Lectura de solo lectura del registro para los hechos del equipo. Es una
/// costura: las pruebas inyectan un doble y nunca tocan el registro real.
///
/// No se reutiliza <c>IRegistryReader</c> porque ese contrato solo abre
/// HKEY_LOCAL_MACHINE y solo devuelve cadenas; los hechos necesitan HKCU
/// (Game Mode, apps de inicio, efectos visuales) y <c>PagingFiles</c> es
/// REG_MULTI_SZ (una lista, no una cadena).
///
/// Todas las operaciones devuelven null (o lista vacia) cuando la clave o el
/// valor no existen: "no existe" es un dato, no un fallo.
/// </summary>
public interface IFactsRegistry
{
    /// <summary>
    /// Valor de texto de <paramref name="root"/>\<paramref name="subKey"/>. Las
    /// listas de cadenas se devuelven unidas con <c>;</c>.
    /// </summary>
    string? ReadString(FactsRegistryRoot root, string subKey, string valueName);

    /// <summary>Valor entero (DWORD) de la clave, o null si no existe o no es entero.</summary>
    int? ReadInt32(FactsRegistryRoot root, string subKey, string valueName);

    /// <summary>Nombres de los valores de la clave; vacio si no se pudo leer.</summary>
    IReadOnlyList<string> GetValueNames(FactsRegistryRoot root, string subKey);
}

/// <summary>
/// Lector real del registro sobre <c>HKEY_LOCAL_MACHINE</c> y
/// <c>HKEY_CURRENT_USER</c>, en la vista por defecto del proceso. Ninguna
/// lectura escribe ni crea claves, y cualquier fallo (clave ausente, acceso
/// denegado, valor de otro tipo) degrada a null.
/// </summary>
public sealed class WindowsFactsRegistry : IFactsRegistry
{
    /// <inheritdoc />
    public string? ReadString(FactsRegistryRoot root, string subKey, string valueName)
    {
        try
        {
            using var key = OpenKey(root, subKey);
            return key?.GetValue(valueName) switch
            {
                string text => text,
                // PagingFiles es REG_MULTI_SZ: se une para poder mirar si la
                // primera entrada empieza por "?:\".
                string[] lines => string.Join(";", lines),
                _ => null,
            };
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <inheritdoc />
    public int? ReadInt32(FactsRegistryRoot root, string subKey, string valueName)
    {
        try
        {
            using var key = OpenKey(root, subKey);
            return key?.GetValue(valueName) switch
            {
                int number => number,
                long wide when wide is >= int.MinValue and <= int.MaxValue => (int)wide,
                _ => null,
            };
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<string> GetValueNames(FactsRegistryRoot root, string subKey)
    {
        try
        {
            using var key = OpenKey(root, subKey);
            return key is null ? Array.Empty<string>() : key.GetValueNames();
        }
        catch (Exception)
        {
            return Array.Empty<string>();
        }
    }

    private static RegistryKey? OpenKey(FactsRegistryRoot root, string subKey)
    {
        if (string.IsNullOrWhiteSpace(subKey))
        {
            return null;
        }

        var hive = root == FactsRegistryRoot.CurrentUser
            ? RegistryHive.CurrentUser
            : RegistryHive.LocalMachine;

        using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Default);
        return baseKey.OpenSubKey(subKey, writable: false);
    }
}

#pragma warning restore CA1416
