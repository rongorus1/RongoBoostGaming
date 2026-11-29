using System.Windows;
using System.Windows.Controls;

namespace RongoBoost.App.Views;

/// <summary>
/// Vista de la página de inicio. El DataContext lo aporta el ContentControl;
/// la vista solo pide los datos reales del equipo cuando entra en pantalla.
/// </summary>
public partial class InicioView : UserControl
{
    /// <summary>Crea la vista y se engancha a la carga.</summary>
    public InicioView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is ViewModels.InicioViewModel viewModel)
        {
            // LoadAsync captura sus propios errores: nunca bloquea la página.
            await viewModel.LoadAsync();
        }
    }
}
