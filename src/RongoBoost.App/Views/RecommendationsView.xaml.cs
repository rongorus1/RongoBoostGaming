using System.Windows;
using System.Windows.Controls;

namespace RongoBoost.App.Views;

/// <summary>
/// Vista de recomendaciones. El DataContext lo aporta el ContentControl; la
/// vista solo pide el análisis la primera vez que entra en pantalla.
/// </summary>
public partial class RecommendationsView : UserControl
{
    /// <summary>Crea la vista y se engancha a la carga.</summary>
    public RecommendationsView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is ViewModels.RecommendationsViewModel viewModel)
        {
            // LoadAsync analiza una sola vez y captura sus propios errores:
            // nunca bloquea la página.
            await viewModel.LoadAsync();
        }
    }
}
