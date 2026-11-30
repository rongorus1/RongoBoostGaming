using System.Windows;
using System.Windows.Controls;
using RongoBoost.App.ViewModels;

namespace RongoBoost.App.Views;

/// <summary>
/// Vista de la página "Ajustes". La confirmación del borrado es modal y vive
/// aquí (es interfaz, no estado); el trabajo lo hace el ViewModel, que no lanza.
/// </summary>
public partial class SettingsView : UserControl
{
    private const string DeleteConfirmation =
        "Se borrarán de este equipo:\n\n" +
        "• El historial de limpiezas (historial.csv)\n" +
        "• Los registros de cada pasada (carpeta logs)\n" +
        "• Los ajustes guardados y el fondo elegido (settings.json, wallpaper.json)\n" +
        "• La caché de comprobación de actualizaciones (update-cache.json)\n\n" +
        "No se borra el programa ni se cambia el fondo del escritorio. Si habías " +
        "aplicado uno, dejarás de poder restaurar el anterior.\n\n¿Quieres continuar?";

    /// <summary>Crea la vista; el DataContext lo aporta el ContentControl.</summary>
    public SettingsView()
    {
        InitializeComponent();
    }

    private async void DeleteLocalData_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not SettingsViewModel viewModel)
        {
            return;
        }

        var owner = Window.GetWindow(this);
        var answer = owner is null
            ? MessageBox.Show(
                DeleteConfirmation,
                "Borrar datos locales",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning,
                MessageBoxResult.No)
            : MessageBox.Show(
                owner,
                DeleteConfirmation,
                "Borrar datos locales",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning,
                MessageBoxResult.No);

        if (answer != MessageBoxResult.Yes)
        {
            return;
        }

        try
        {
            await viewModel.DeleteLocalDataAsync();
        }
        catch (Exception)
        {
            // El contrato del ViewModel es no lanzar; si algo se escapara, la
            // vista no debe tumbar la aplicación por un borrado de mejor esfuerzo.
        }
    }
}
