using System;
using System.ComponentModel;
using System.Windows;
using RongoBoost.App.ViewModels;
using RongoBoost.Core.WindowsUpdate;

namespace RongoBoost.App.Views;

/// <summary>
/// Ventana del plan de reparación de Windows Update. Solo abre el diálogo de
/// confirmación por paso que el ViewModel exige antes de elevar; no ejecuta
/// comandos por sí misma y bloquea el cierre mientras hay trabajo en curso.
/// </summary>
public partial class WindowsUpdatePlanWindow : Window
{
    /// <summary>Crea la ventana y conecta la confirmación y el cierre seguro.</summary>
    public WindowsUpdatePlanWindow()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => AttachConfirmation();
        Loaded += (_, _) => AttachConfirmation();
        Closing += OnClosing;
    }

    private void AttachConfirmation()
    {
        if (DataContext is WindowsUpdatePlanViewModel viewModel)
        {
            viewModel.ConfirmStep = ConfirmStep;
        }
    }

    private bool ConfirmStep(UpdateRepairStep step)
    {
        try
        {
            var dialog = new WindowsUpdateStepConfirmWindow(step)
            {
                Owner = this,
            };

            return dialog.ShowDialog() == true;
        }
        catch (Exception)
        {
            // Si el diálogo no se puede mostrar, el paso no se ejecuta.
            return false;
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (DataContext is not WindowsUpdatePlanViewModel viewModel || !viewModel.IsBusy)
        {
            return;
        }

        // Con una simulación o reparación en curso no se cierra la ventana: se
        // pide cancelar y la sesión se detiene de forma segura entre pasos.
        e.Cancel = true;
        if (viewModel.CancelCommand.CanExecute(null))
        {
            viewModel.CancelCommand.Execute(null);
        }
    }
}
