using System;
using System.ComponentModel;
using System.Windows;
using Microsoft.Win32;
using RongoBoost.App.ViewModels;

namespace RongoBoost.App.Views;

/// <summary>
/// Ventana del informe diagnóstico. Conecta los diálogos nativos de guardado y
/// carpeta con el ViewModel, carga la vista previa al abrirse y bloquea el
/// cierre mientras se está reuniendo o escribiendo el informe. No guarda nada
/// por sí sola: solo lo hace cuando el usuario pulsa un botón de guardar.
/// </summary>
public partial class DiagnosticReportWindow : Window
{
    private DiagnosticReportViewModel? _viewModel;
    private bool _loaded;

    /// <summary>Crea la ventana y engancha el ciclo de vida.</summary>
    public DiagnosticReportWindow()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Attach();
        Loaded += OnLoaded;
        Closing += OnClosing;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        Attach();
        if (_loaded || _viewModel is null)
        {
            return;
        }

        _loaded = true;
        await _viewModel.LoadAsync();
    }

    private void Attach()
    {
        var viewModel = DataContext as DiagnosticReportViewModel;
        if (ReferenceEquals(_viewModel, viewModel))
        {
            return;
        }

        if (_viewModel is not null)
        {
            _viewModel.CloseRequested -= CloseFromViewModel;
        }

        _viewModel = viewModel;
        if (viewModel is null)
        {
            return;
        }

        viewModel.PickSaveFile = PickSaveFile;
        viewModel.PickFolder = PickFolder;
        viewModel.CloseRequested += CloseFromViewModel;
    }

    private void CloseFromViewModel()
    {
        Close();
    }

    private string? PickSaveFile(ReportSaveFileRequest request)
    {
        var dialog = new SaveFileDialog
        {
            Title = request.Title,
            FileName = request.SuggestedFileName,
            Filter = request.Filter,
            DefaultExt = request.DefaultExtension,
            AddExtension = true,
            OverwritePrompt = true,
            CheckPathExists = true,
        };

        return dialog.ShowDialog(this) == true ? dialog.FileName : null;
    }

    private string? PickFolder()
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Elegir carpeta para guardar el informe",
            Multiselect = false,
        };

        return dialog.ShowDialog(this) == true ? dialog.FolderName : null;
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_viewModel?.IsBusy == true)
        {
            // No se cierra a mitad de una carga o escritura: evita dejar el
            // informe a medias sin aviso.
            e.Cancel = true;
        }
    }
}
