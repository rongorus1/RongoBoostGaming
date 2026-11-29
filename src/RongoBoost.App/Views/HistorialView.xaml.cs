using System.Windows;
using System.Windows.Controls;

namespace RongoBoost.App.Views;

/// <summary>
/// Vista de la página de historial. El DataContext lo aporta el ContentControl;
/// la vista solo pide la lectura del CSV cuando entra en pantalla.
/// </summary>
public partial class HistorialView : UserControl
{
    /// <summary>Crea la vista y se engancha a la carga.</summary>
    public HistorialView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is ViewModels.HistorialViewModel viewModel)
        {
            // LoadAsync captura sus propios errores: la tabla degrada a vacía.
            await viewModel.LoadAsync();
        }
    }
}
