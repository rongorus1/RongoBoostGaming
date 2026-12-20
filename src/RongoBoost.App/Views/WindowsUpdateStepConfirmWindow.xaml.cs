using System;
using System.Windows;
using RongoBoost.App.ViewModels;
using RongoBoost.Core.WindowsUpdate;

namespace RongoBoost.App.Views;

/// <summary>
/// Diálogo modal de confirmación de un paso concreto del plan de Windows
/// Update. No ejecuta nada por sí mismo: solo devuelve true cuando el usuario
/// pulsa explícitamente el botón de confirmar.
/// </summary>
public partial class WindowsUpdateStepConfirmWindow : Window
{
    /// <summary>Crea el aviso para el paso indicado.</summary>
    public WindowsUpdateStepConfirmWindow(UpdateRepairStep step)
    {
        ArgumentNullException.ThrowIfNull(step);

        InitializeComponent();
        DataContext = new WindowsUpdateStepItem(step, isRecommended: false);
        Loaded += (_, _) => CancelButton.Focus();
    }

    private void Confirm_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
    }
}
