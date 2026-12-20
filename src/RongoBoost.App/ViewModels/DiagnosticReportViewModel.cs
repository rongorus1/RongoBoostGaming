using RongoBoost.App.Mvvm;
using RongoBoost.Core.Reporting;

namespace RongoBoost.App.ViewModels;

/// <summary>Petición al diálogo de guardado de la vista (la resuelve la ventana).</summary>
public sealed record ReportSaveFileRequest(
    string Title,
    string SuggestedFileName,
    string Filter,
    string DefaultExtension);

/// <summary>
/// ViewModel de la ventana «Exportar informe diagnóstico».
///
/// Reúne una sola vez la entrada del informe (datos compartidos de la sesión
/// y almacenes locales), mantiene la vista previa textual HTML/JSON en memoria
/// y solo escribe en disco cuando el usuario elige una ruta y pulsa guardar.
/// Las opciones de secciones y privacidad parten de un perfil conservador:
/// nombre de equipo, usuario y rutas personales ocultos por defecto.
/// </summary>
public sealed class DiagnosticReportViewModel : ObservableObject
{
    private readonly Func<DiagnosticReportInput> _inputFactory;
    private readonly DiagnosticReportExporter _exporter;

    private DiagnosticReportInput? _input;
    private DiagnosticReportPreview? _preview;
    private bool _isLoading;
    private bool _isSaving;
    private string? _errorText;
    private string _statusText = "Preparando vista previa…";
    private string _savedText = string.Empty;
    private string _previewHtml = string.Empty;
    private string _previewJson = string.Empty;
    private string _suggestedHtmlFileName = string.Empty;
    private string _suggestedJsonFileName = string.Empty;

    private bool _includeMachineName;
    private bool _includeUserName;
    private bool _includePersonalPaths;
    private bool _includeSystemInfo = true;
    private bool _includeHardware = true;
    private bool _includeDrivers = true;
    private bool _includeRuntimes = true;
    private bool _includeRecommendations = true;
    private bool _includeWarnings = true;
    private bool _includeHistory;
    private bool _includeHealth;

    /// <summary>Crea el ViewModel con el proveedor de entrada y el exportador.</summary>
    public DiagnosticReportViewModel(
        Func<DiagnosticReportInput> inputFactory,
        DiagnosticReportExporter? exporter = null)
    {
        _inputFactory = inputFactory ?? throw new ArgumentNullException(nameof(inputFactory));
        _exporter = exporter ?? new DiagnosticReportExporter();

        ReloadCommand = new AsyncRelayCommand(LoadAsync, () => !IsBusy);
        SaveHtmlCommand = new AsyncRelayCommand(SaveHtmlAsync, () => HasPreview && !IsBusy);
        SaveJsonCommand = new AsyncRelayCommand(SaveJsonAsync, () => HasPreview && !IsBusy);
        SaveBothCommand = new AsyncRelayCommand(SaveBothAsync, () => HasPreview && !IsBusy);
        CloseRequestedCommand = new RelayCommand(() => CloseRequested?.Invoke(), () => CanClose);
    }

    /// <summary>Pide una ruta de archivo para guardar. La conecta la ventana.</summary>
    public Func<ReportSaveFileRequest, string?>? PickSaveFile { get; set; }

    /// <summary>Pide una carpeta para guardar ambos archivos. La conecta la ventana.</summary>
    public Func<string?>? PickFolder { get; set; }

    /// <summary>La ventana se suscribe para cerrarse con el botón Cerrar.</summary>
    public event Action? CloseRequested;

    // -----------------------------------------------------------------
    // Estado
    // -----------------------------------------------------------------

    /// <summary>True mientras se reúnen los datos o se crea la vista previa.</summary>
    public bool IsLoading
    {
        get => _isLoading;
        private set
        {
            if (SetProperty(ref _isLoading, value))
            {
                NotifyBusyChanged();
            }
        }
    }

    /// <summary>True mientras se escribe un archivo.</summary>
    public bool IsSaving
    {
        get => _isSaving;
        private set
        {
            if (SetProperty(ref _isSaving, value))
            {
                NotifyBusyChanged();
            }
        }
    }

    /// <summary>True si hay trabajo en curso.</summary>
    public bool IsBusy => IsLoading || IsSaving;

    /// <summary>True si las opciones se pueden cambiar.</summary>
    public bool CanEditOptions => !IsBusy;

    /// <summary>True si la ventana se puede cerrar sin interrumpir una escritura.</summary>
    public bool CanClose => !IsBusy;

    /// <summary>Último error no bloqueante.</summary>
    public string? ErrorText
    {
        get => _errorText;
        private set
        {
            if (SetProperty(ref _errorText, value))
            {
                OnPropertyChanged(nameof(HasError));
            }
        }
    }

    /// <summary>True si hay un error que mostrar.</summary>
    public bool HasError => !string.IsNullOrWhiteSpace(ErrorText);

    /// <summary>Estado legible de la ventana.</summary>
    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    /// <summary>Rutas guardadas en la última operación correcta.</summary>
    public string SavedText
    {
        get => _savedText;
        private set
        {
            if (SetProperty(ref _savedText, value))
            {
                OnPropertyChanged(nameof(HasSavedText));
            }
        }
    }

    /// <summary>True si hay un guardado confirmado que mostrar.</summary>
    public bool HasSavedText => !string.IsNullOrWhiteSpace(SavedText);

    // -----------------------------------------------------------------
    // Vista previa
    // -----------------------------------------------------------------

    /// <summary>HTML autocontenido ya redactado (vista previa en memoria).</summary>
    public string PreviewHtml
    {
        get => _previewHtml;
        private set => SetProperty(ref _previewHtml, value);
    }

    /// <summary>JSON estructurado ya redactado (vista previa en memoria).</summary>
    public string PreviewJson
    {
        get => _previewJson;
        private set => SetProperty(ref _previewJson, value);
    }

    /// <summary>Nombre sugerido para el HTML.</summary>
    public string SuggestedHtmlFileName
    {
        get => _suggestedHtmlFileName;
        private set => SetProperty(ref _suggestedHtmlFileName, value);
    }

    /// <summary>Nombre sugerido para el JSON.</summary>
    public string SuggestedJsonFileName
    {
        get => _suggestedJsonFileName;
        private set => SetProperty(ref _suggestedJsonFileName, value);
    }

    /// <summary>True si hay vista previa lista para guardar.</summary>
    public bool HasPreview => _preview is not null;

    // -----------------------------------------------------------------
    // Opciones de privacidad (conservadoras por defecto)
    // -----------------------------------------------------------------

    /// <summary>Incluir el nombre del equipo. Desactivado por defecto.</summary>
    public bool IncludeMachineName
    {
        get => _includeMachineName;
        set
        {
            if (SetProperty(ref _includeMachineName, value))
            {
                RebuildPreview();
            }
        }
    }

    /// <summary>Incluir el nombre de usuario. Desactivado por defecto.</summary>
    public bool IncludeUserName
    {
        get => _includeUserName;
        set
        {
            if (SetProperty(ref _includeUserName, value))
            {
                RebuildPreview();
            }
        }
    }

    /// <summary>Incluir rutas personales. Desactivado por defecto.</summary>
    public bool IncludePersonalPaths
    {
        get => _includePersonalPaths;
        set
        {
            if (SetProperty(ref _includePersonalPaths, value))
            {
                RebuildPreview();
            }
        }
    }

    // -----------------------------------------------------------------
    // Opciones de secciones
    // -----------------------------------------------------------------

    /// <summary>Incluir la sección de sistema.</summary>
    public bool IncludeSystemInfo
    {
        get => _includeSystemInfo;
        set
        {
            if (SetProperty(ref _includeSystemInfo, value))
            {
                RebuildPreview();
            }
        }
    }

    /// <summary>Incluir la sección de hardware.</summary>
    public bool IncludeHardware
    {
        get => _includeHardware;
        set
        {
            if (SetProperty(ref _includeHardware, value))
            {
                RebuildPreview();
            }
        }
    }

    /// <summary>Incluir la sección de drivers.</summary>
    public bool IncludeDrivers
    {
        get => _includeDrivers;
        set
        {
            if (SetProperty(ref _includeDrivers, value))
            {
                RebuildPreview();
            }
        }
    }

    /// <summary>Incluir la sección de redistribuibles.</summary>
    public bool IncludeRuntimes
    {
        get => _includeRuntimes;
        set
        {
            if (SetProperty(ref _includeRuntimes, value))
            {
                RebuildPreview();
            }
        }
    }

    /// <summary>Incluir las recomendaciones.</summary>
    public bool IncludeRecommendations
    {
        get => _includeRecommendations;
        set
        {
            if (SetProperty(ref _includeRecommendations, value))
            {
                RebuildPreview();
            }
        }
    }

    /// <summary>Incluir los avisos.</summary>
    public bool IncludeWarnings
    {
        get => _includeWarnings;
        set
        {
            if (SetProperty(ref _includeWarnings, value))
            {
                RebuildPreview();
            }
        }
    }

    /// <summary>Incluir el historial de limpiezas (opcional, desactivado por defecto).</summary>
    public bool IncludeHistory
    {
        get => _includeHistory;
        set
        {
            if (SetProperty(ref _includeHistory, value))
            {
                RebuildPreview();
            }
        }
    }

    /// <summary>Incluir los resultados de salud (opcional, desactivado por defecto).</summary>
    public bool IncludeHealth
    {
        get => _includeHealth;
        set
        {
            if (SetProperty(ref _includeHealth, value))
            {
                RebuildPreview();
            }
        }
    }

    // -----------------------------------------------------------------
    // Comandos
    // -----------------------------------------------------------------

    /// <summary>Vuelve a reunir los datos y regenerar la vista previa.</summary>
    public AsyncRelayCommand ReloadCommand { get; }

    /// <summary>Guarda la vista previa como HTML en la ruta elegida.</summary>
    public AsyncRelayCommand SaveHtmlCommand { get; }

    /// <summary>Guarda la vista previa como JSON en la ruta elegida.</summary>
    public AsyncRelayCommand SaveJsonCommand { get; }

    /// <summary>Guarda HTML y JSON en la carpeta elegida.</summary>
    public AsyncRelayCommand SaveBothCommand { get; }

    /// <summary>Cierra la ventana.</summary>
    public RelayCommand CloseRequestedCommand { get; }

    // -----------------------------------------------------------------
    // Carga y vista previa
    // -----------------------------------------------------------------

    /// <summary>
    /// Reúne la entrada en segundo plano y crea la vista previa en memoria.
    /// No escribe archivos. Los fallos quedan en <see cref="ErrorText"/>.
    /// </summary>
    public async Task LoadAsync()
    {
        if (IsLoading || IsSaving)
        {
            return;
        }

        IsLoading = true;
        ErrorText = null;
        StatusText = "Reuniendo datos y creando la vista previa…";

        try
        {
            var input = await Task.Run(_inputFactory).ConfigureAwait(true);
            _input = input;
            RebuildPreview();
            if (HasPreview)
            {
                StatusText = "Vista previa lista. Aún no se ha guardado ningún archivo.";
            }
        }
        catch (Exception ex)
        {
            ErrorText = "No se pudo preparar el informe: " + ex.Message;
            StatusText = "Vista previa no disponible.";
        }
        finally
        {
            IsLoading = false;
        }
    }

    private void RebuildPreview()
    {
        var input = _input;
        if (input is null)
        {
            return;
        }

        try
        {
            var preview = _exporter.CreatePreview(input, BuildOptions());
            _preview = preview;
            PreviewHtml = preview.Html;
            PreviewJson = preview.Json;
            SuggestedHtmlFileName = preview.SuggestedHtmlFileName;
            SuggestedJsonFileName = preview.SuggestedJsonFileName;
            ErrorText = null;
            SavedText = string.Empty;
            StatusText = "Vista previa actualizada (sin guardar).";
            OnPropertyChanged(nameof(HasPreview));
            RelayCommand.RaiseCanExecuteChanged();
        }
        catch (Exception ex)
        {
            _preview = null;
            PreviewHtml = string.Empty;
            PreviewJson = string.Empty;
            ErrorText = "No se pudo generar la vista previa: " + ex.Message;
            StatusText = "Vista previa no disponible.";
            OnPropertyChanged(nameof(HasPreview));
            RelayCommand.RaiseCanExecuteChanged();
        }
    }

    private DiagnosticReportOptions BuildOptions()
    {
        return new DiagnosticReportOptions
        {
            IncludeMachineName = IncludeMachineName,
            IncludeUserName = IncludeUserName,
            IncludePersonalPaths = IncludePersonalPaths,
            IncludeSystemInfo = IncludeSystemInfo,
            IncludeHardware = IncludeHardware,
            IncludeDrivers = IncludeDrivers,
            IncludeRuntimes = IncludeRuntimes,
            IncludeRecommendations = IncludeRecommendations,
            IncludeWarnings = IncludeWarnings,
            IncludeHistory = IncludeHistory,
            IncludeHealth = IncludeHealth,
        };
    }

    // -----------------------------------------------------------------
    // Guardado
    // -----------------------------------------------------------------

    private async Task SaveHtmlAsync()
    {
        var preview = _preview;
        if (preview is null || IsBusy)
        {
            return;
        }

        var path = PickFile(new ReportSaveFileRequest(
            "Guardar informe HTML",
            string.IsNullOrWhiteSpace(SuggestedHtmlFileName)
                ? "RongoBoost-diagnostico.html"
                : SuggestedHtmlFileName,
            "Informe HTML (*.html)|*.html",
            ".html"));
        if (path is null)
        {
            return;
        }

        await SaveAsync(
            () =>
            {
                _exporter.SaveHtml(preview, path);
                return path;
            },
            "Archivo HTML guardado en:").ConfigureAwait(true);
    }

    private async Task SaveJsonAsync()
    {
        var preview = _preview;
        if (preview is null || IsBusy)
        {
            return;
        }

        var path = PickFile(new ReportSaveFileRequest(
            "Guardar informe JSON",
            string.IsNullOrWhiteSpace(SuggestedJsonFileName)
                ? "RongoBoost-diagnostico.json"
                : SuggestedJsonFileName,
            "Informe JSON (*.json)|*.json",
            ".json"));
        if (path is null)
        {
            return;
        }

        await SaveAsync(
            () =>
            {
                _exporter.SaveJson(preview, path);
                return path;
            },
            "Archivo JSON guardado en:").ConfigureAwait(true);
    }

    private async Task SaveBothAsync()
    {
        var preview = _preview;
        if (preview is null || IsBusy)
        {
            return;
        }

        var picker = PickFolder;
        if (picker is null)
        {
            ErrorText = "No hay un diálogo disponible para elegir la carpeta de destino.";
            StatusText = "No se guardó nada.";
            return;
        }

        string? folder;
        try
        {
            folder = picker();
        }
        catch (Exception ex)
        {
            ErrorText = "No se pudo abrir el diálogo de carpeta: " + ex.Message;
            StatusText = "No se guardó nada.";
            return;
        }

        if (string.IsNullOrWhiteSpace(folder))
        {
            StatusText = "Guardado cancelado. No se escribió ningún archivo.";
            return;
        }

        await SaveAsync(
            () => string.Join(Environment.NewLine, _exporter.SaveBoth(preview, folder)),
            "Archivos guardados en:").ConfigureAwait(true);
    }

    private string? PickFile(ReportSaveFileRequest request)
    {
        var picker = PickSaveFile;
        if (picker is null)
        {
            ErrorText = "No hay un diálogo de guardado disponible para elegir el archivo.";
            StatusText = "No se guardó nada.";
            return null;
        }

        try
        {
            var path = picker(request);
            if (string.IsNullOrWhiteSpace(path))
            {
                StatusText = "Guardado cancelado. No se escribió ningún archivo.";
                return null;
            }

            return path;
        }
        catch (Exception ex)
        {
            ErrorText = "No se pudo abrir el diálogo de guardado: " + ex.Message;
            StatusText = "No se guardó nada.";
            return null;
        }
    }

    private async Task SaveAsync(Func<string> saveOperation, string label)
    {
        if (IsSaving)
        {
            return;
        }

        ErrorText = null;
        SavedText = string.Empty;
        IsSaving = true;
        StatusText = "Guardando informe…";

        try
        {
            var saved = await Task.Run(saveOperation).ConfigureAwait(true);
            SavedText = label + Environment.NewLine + saved;
            StatusText = "Guardado completado.";
        }
        catch (DiagnosticReportException ex)
        {
            ErrorText = ex.Message;
            StatusText = "No se pudo guardar el informe.";
        }
        catch (Exception ex)
        {
            ErrorText = "No se pudo guardar el informe: " + ex.Message;
            StatusText = "No se pudo guardar el informe.";
        }
        finally
        {
            IsSaving = false;
        }
    }

    private void NotifyBusyChanged()
    {
        OnPropertyChanged(nameof(IsBusy));
        OnPropertyChanged(nameof(CanEditOptions));
        OnPropertyChanged(nameof(CanClose));
        RelayCommand.RaiseCanExecuteChanged();
    }
}
