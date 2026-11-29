using System.Runtime.InteropServices;

namespace RongoBoost.Core.Services;

/// <summary>
/// Comprueba si el proceso actual ya tiene privilegios de administrador.
///
/// Usa <c>shell32!IsUserAnAdmin</c> por P/Invoke, sin paquetes ni manifiestos.
/// Es una consulta de solo lectura: no solicita elevacion ni cambia nada. Si
/// la llamada falla por cualquier motivo, devuelve false en vez de lanzar;
/// quien decide es el llamador.
/// </summary>
public static class AdminCheck
{
    /// <summary>
    /// True si el proceso esta elevado. Nunca lanza; en un sistema no Windows
    /// o si la API falla, devuelve false.
    /// </summary>
    public static bool IsElevated()
    {
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        try
        {
            return IsUserAnAdmin();
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException
            or BadImageFormatException)
        {
            return false;
        }
    }

    [DllImport("shell32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsUserAnAdmin();
}
