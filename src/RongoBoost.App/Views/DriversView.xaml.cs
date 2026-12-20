using System;
using System.Windows;
using System.Windows.Controls;
using RongoBoost.App.ViewModels;

namespace RongoBoost.App.Views;

/// <summary>
/// Vista de la pagina de diagnostico. El DataContext lo aporta el
/// ContentControl del shell; la vista solo pide la primera captura cuando entra
/// en pantalla y abre las ventanas modales que el ViewModel solicita.
/// </summary>
public partial class DriversView : UserControl
{
    private bool _loaded;

    /// <summary>Crea la vista y se engancha a la carga y al DataContext.</summary>
    public DriversView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        Loaded += OnLoaded;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        AttachWindows();
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        AttachWindows();

        // Solo la primera entrada dispara el analisis automatico: volver a la
        // pagina no repite pnputil sin que el usuario lo pida.
        if (_loaded || DataContext is not DriversViewModel viewModel)
        {
            return;
        }

        _loaded = true;

        // LoadAsync captura sus propios errores: nunca bloquea la pagina.
        await viewModel.LoadAsync();
    }

    private void AttachWindows()
    {
        if (DataContext is not DriversViewModel viewModel)
        {
            return;
        }

        // La vista es la unica que puede crear ventanas; el ViewModel decide
        // cuando pedirlas y nunca ejecuta nada al abrirlas.
        viewModel.ShowRepairPlan = ShowRepairPlan;
        viewModel.ShowReport = ShowReport;
    }

    private void ShowRepairPlan(WindowsUpdatePlanViewModel planViewModel)
    {
        ArgumentNullException.ThrowIfNull(planViewModel);

        var window = new WindowsUpdatePlanWindow
        {
            DataContext = planViewModel,
            Owner = Window.GetWindow(this),
        };

        window.ShowDialog();
    }

    private void ShowReport(DiagnosticReportViewModel reportViewModel)
    {
        ArgumentNullException.ThrowIfNull(reportViewModel);

        var window = new DiagnosticReportWindow
        {
            DataContext = reportViewModel,
            Owner = Window.GetWindow(this),
        };

        window.ShowDialog();
    }
}
