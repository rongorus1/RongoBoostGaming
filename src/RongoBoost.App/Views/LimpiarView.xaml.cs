using System.Windows;
using System.Windows.Controls;
using RongoBoost.App.ViewModels;

namespace RongoBoost.App.Views;

/// <summary>
/// Vista de la página Limpiar. El DataContext lo aporta el ContentControl; la
/// vista solo pide el primer análisis cuando entra en pantalla, para que el
/// usuario vea datos reales sin pulsar nada.
/// </summary>
public partial class LimpiarView : UserControl
{
    /// <summary>Crea la vista y se engancha a la carga.</summary>
    public LimpiarView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is LimpiarViewModel viewModel)
        {
            // LoadAsync solo mide la primera vez y captura sus propios errores.
            await viewModel.LoadAsync();
        }
    }
}
