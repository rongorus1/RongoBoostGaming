using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace RongoBoost.App.Services;

/// <summary>
/// Pinta la barra de titulo con el modo inmersivo de DWM para que acompanie al
/// tema de la aplicacion. Windows 10 2004 y posteriores usan el atributo 20;
/// las versiones anteriores usaban el 19, que se intenta como respaldo.
/// Es cosmetico: si falla, la ventana sigue funcionando con la barra del sistema.
/// </summary>
public static class TitleBarTheme
{
    private const int UseImmersiveDarkMode = 20;
    private const int UseImmersiveDarkModeLegacy = 19;

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    /// <summary>Aplica el modo a todas las ventanas abiertas de la aplicacion.</summary>
    public static void Apply(bool dark)
    {
        var app = Application.Current;
        if (app is null)
        {
            return;
        }

        foreach (Window window in app.Windows)
        {
            Apply(window, dark);
        }
    }

    /// <summary>Aplica el modo a una ventana concreta. Nunca lanza.</summary>
    public static void Apply(Window window, bool dark)
    {
        ArgumentNullException.ThrowIfNull(window);

        try
        {
            var handle = new WindowInteropHelper(window).Handle;
            if (handle == IntPtr.Zero)
            {
                return;
            }

            var value = dark ? 1 : 0;
            if (DwmSetWindowAttribute(handle, UseImmersiveDarkMode, ref value, sizeof(int)) != 0)
            {
                DwmSetWindowAttribute(handle, UseImmersiveDarkModeLegacy, ref value, sizeof(int));
            }
        }
        catch (Exception)
        {
            // Sin DWM (o sin permisos) la barra se queda con el color del sistema.
        }
    }
}
