using Microsoft.Win32;

namespace RongoBoost.Core.Diagnostics;

// Core no declara un TFM -windows porque tambien lo consume el SelfTest de
// consola; el producto entero es WPF/Windows y estas llamadas solo se ejecutan
// alli. Cada lectura degrada a null y nunca lanza.
#pragma warning disable CA1416

/// <summary>
/// Lector real del registro sobre <c>HKEY_LOCAL_MACHINE</c>. Abre cada clave en
/// la vista por defecto del proceso; la vista de 32 bits se consulta pasando la
/// ruta con <c>WOW6432Node</c>, que es lo que publica Microsoft.
/// </summary>
internal sealed class WindowsRegistryReader : IRegistryReader
{
    public IReadOnlyList<string> GetSubKeyNames(string subKey)
    {
        try
        {
            using var key = OpenKey(subKey);
            return key is null ? Array.Empty<string>() : key.GetSubKeyNames();
        }
        catch (Exception)
        {
            return Array.Empty<string>();
        }
    }

    public IReadOnlyList<string> GetValueNames(string subKey)
    {
        try
        {
            using var key = OpenKey(subKey);
            return key is null ? Array.Empty<string>() : key.GetValueNames();
        }
        catch (Exception)
        {
            return Array.Empty<string>();
        }
    }

    public string? ReadString(string subKey, string valueName)
    {
        try
        {
            using var key = OpenKey(subKey);
            return key?.GetValue(valueName) as string;
        }
        catch (Exception)
        {
            return null;
        }
    }

    public int? ReadInt32(string subKey, string valueName)
    {
        try
        {
            using var key = OpenKey(subKey);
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

    private static RegistryKey? OpenKey(string subKey)
    {
        if (string.IsNullOrWhiteSpace(subKey))
        {
            return null;
        }

        using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default);
        return baseKey.OpenSubKey(subKey, writable: false);
    }
}

#pragma warning restore CA1416
