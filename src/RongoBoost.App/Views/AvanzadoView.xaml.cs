using System.Windows;
using System.Windows.Controls;
using RongoBoost.App.ViewModels;

namespace RongoBoost.App.Views;

/// <summary>
/// Vista de la página Avanzado. El DataContext lo aporta el ContentControl; la
/// vista solo pide el primer sondeo (espacio libre y Windows.old) al entrar en
/// pantalla, sin ejecutar ninguna limpieza.
/// </summary>
public partial class AvanzadoView : UserControl
{
    /// <summary>Crea la vista y se engancha a la carga.</summary>
    public AvanzadoView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is AvanzadoViewModel viewModel)
        {
            // LoadAsync solo sondea la primera vez y captura sus propios errores.
            await viewModel.LoadAsync();
        }
    }
}
