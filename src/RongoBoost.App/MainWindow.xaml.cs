using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using RongoBoost.App.ViewModels;

namespace RongoBoost.App;

/// <summary>
/// Shell de la aplicación. Solo compone la vista: la navegación y el estado
/// viven en <c>MainViewModel</c>.
/// </summary>
public partial class MainWindow : Window
{
    /// <summary>Crea la ventana; el DataContext lo asigna <c>App.OnStartup</c>.</summary>
    public MainWindow()
    {
        InitializeComponent();
        PreviewKeyDown += OnPreviewKeyDown;
        Loaded += OnLoaded;
    }

    /// <summary>
    /// Pide a DWM la barra de título en modo oscuro para que el marco no
    /// contraste con el tema de la ventana. Es puramente cosmético: si el
    /// sistema no lo admite (Windows anterior a 1809) se conserva la barra
    /// estándar y la ventana funciona igual.
    /// </summary>
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        TryEnableDarkTitleBar();
    }

    /// <summary>
    /// Lanza la comprobación de versión una sola vez, ya con la ventana
    /// pintada: la ventana es usable antes de que la red conteste. El
    /// <c>async void</c> es deliberado (evento de WPF) y queda encerrado en un
    /// try/catch para que ningún fallo llegue al despachador y cierre la app.
    /// </summary>
    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;

        try
        {
            if (DataContext is MainViewModel viewModel)
            {
                await viewModel.CheckForUpdatesOnStartupAsync();
            }
        }
        catch (Exception)
        {
            // Frontera de la interfaz: la comprobación es opcional y nunca debe
            // tumbar la ventana. El ViewModel ya silencia sus propios fallos.
        }
    }

    private void TryEnableDarkTitleBar()
    {
        try
        {
            var handle = new WindowInteropHelper(this).Handle;
            if (handle == IntPtr.Zero)
            {
                return;
            }

            var enabled = 1;

            // 20 = DWMWA_USE_IMMERSIVE_DARK_MODE (Windows 10 2004+);
            // 19 = el identificador que usaban las builds anteriores.
            if (NativeMethods.DwmSetWindowAttribute(handle, 20, ref enabled, sizeof(int)) != 0)
            {
                NativeMethods.DwmSetWindowAttribute(handle, 19, ref enabled, sizeof(int));
            }
        }
        catch (Exception)
        {
            // Cosmético: sin DWM disponible la ventana se abre con la barra
            // de título del sistema.
        }
    }

    /// <summary>
    /// F5: pide el refresco de la página actual al ViewModel del shell. Se
    /// maneja en el túnel de la ventana para que funcione con el foco en
    /// cualquier control (barra lateral, tabla, botones) y se marca el evento
    /// como atendido para que no lo procese ningún otro control.
    /// </summary>
    private async void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.F5 || DataContext is not MainViewModel viewModel)
        {
            return;
        }

        e.Handled = true;

        try
        {
            // RefreshCurrentPageAsync respeta IBusyPage y delega en el
            // RefreshAsync de la página; cada página captura sus errores.
            await viewModel.RefreshCurrentPageAsync();
        }
        catch (Exception)
        {
            // Frontera de la interfaz: una excepción no controlada en un
            // manejador async void terminaría el proceso. Las páginas ya
            // informan de sus fallos en su propio estado.
        }
    }

    private static class NativeMethods
    {
        /// <summary>Atributo de DWM que activa el marco oscuro de la ventana.</summary>
        [DllImport("dwmapi.dll")]
        internal static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
    }
}
