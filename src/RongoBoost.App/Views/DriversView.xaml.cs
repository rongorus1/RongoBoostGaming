using System.Windows;
using System.Windows.Controls;

namespace RongoBoost.App.Views;

/// <summary>
/// Vista de la pagina de diagnostico. El DataContext lo aporta el
/// ContentControl del shell; la vista solo pide la primera captura cuando entra
/// en pantalla.
/// </summary>
public partial class DriversView : UserControl
{
    private bool _loaded;

    /// <summary>Crea la vista y se engancha a la primera carga.</summary>
    public DriversView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        // Solo la primera entrada dispara el analisis automatico: volver a la
        // pagina no repite pnputil sin que el usuario lo pida.
        if (_loaded || DataContext is not ViewModels.DriversViewModel viewModel)
        {
            return;
        }

        _loaded = true;

        // LoadAsync captura sus propios errores: nunca bloquea la pagina.
        await viewModel.LoadAsync();
    }
}
