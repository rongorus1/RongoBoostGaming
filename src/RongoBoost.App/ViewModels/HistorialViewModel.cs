using System.Collections.ObjectModel;
using RongoBoost.App.Mvvm;
using RongoBoost.App.Services;

namespace RongoBoost.App.ViewModels;

/// <summary>
/// Página de historial: lee el CSV local de limpiezas y lo muestra en una
/// tabla, de la pasada más reciente a la más antigua.
///
/// Es solo lectura: la fila la escribe el flujo de limpieza, nunca esta
/// página. Un archivo ausente o una línea mal formada no son errores: se
/// muestra el estado vacío.
/// </summary>
public sealed class HistorialViewModel : PageViewModel
{
    private readonly AppServices _services;
    private readonly ObservableCollection<HistoryRowViewModel> _rows = new();

    private bool _isLoading;
    private string? _errorText;
    private string _summaryText = "Sin pasadas registradas";

    /// <summary>Crea la página con la ruta real del historial del producto.</summary>
    public HistorialViewModel(AppServices services)
        : base(
            "Historial",
            "Evolución del espacio libre",
            "Cada limpieza deja una fila con fecha, modo (real o simulación), " +
            "espacio libre antes y después, espacio liberado y número de grupos.")
    {
        ArgumentNullException.ThrowIfNull(services);

        _services = services;
        HistoryPath = services.History.FilePath;
        RefreshCommand = new AsyncRelayCommand(ReloadAsync, () => !IsLoading);
    }

    /// <summary>Ruta completa del CSV de historial.</summary>
    public string HistoryPath { get; }

    /// <summary>Filas del historial, de la más reciente a la más antigua.</summary>
    public ObservableCollection<HistoryRowViewModel> Rows => _rows;

    /// <summary>True si hay al menos una pasada registrada.</summary>
    public bool HasRows => _rows.Count > 0;

    /// <summary>True si no hay nada que mostrar (estado vacío visible).</summary>
    public bool IsEmpty => !HasRows;

    /// <summary>Resumen de la tabla ("3 pasadas registradas").</summary>
    public string SummaryText
    {
        get => _summaryText;
        private set => SetProperty(ref _summaryText, value);
    }

    /// <summary>True mientras se lee el CSV.</summary>
    public bool IsLoading
    {
        get => _isLoading;
        private set => SetProperty(ref _isLoading, value);
    }

    /// <summary>Último error no bloqueante de la página.</summary>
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

    /// <summary>Vuelve a leer el CSV (botón "Actualizar" y tecla F5).</summary>
    public AsyncRelayCommand RefreshCommand { get; }

    /// <summary>Lectura inicial al entrar en la página.</summary>
    public Task LoadAsync() => ReloadAsync();

    /// <summary>Tecla F5: vuelve a leer el historial.</summary>
    public override Task RefreshAsync() => ReloadAsync();

    private async Task ReloadAsync()
    {
        if (IsLoading)
        {
            return;
        }

        IsLoading = true;
        ErrorText = null;

        try
        {
            var store = _services.History;
            var entries = await Task.Run(() => store.Load()).ConfigureAwait(true);

            _rows.Clear();
            foreach (var entry in entries.OrderByDescending(entry => entry.Timestamp))
            {
                _rows.Add(new HistoryRowViewModel(entry));
            }

            SummaryText = _rows.Count switch
            {
                0 => "Sin pasadas registradas",
                1 => "1 pasada registrada",
                _ => $"{_rows.Count} pasadas registradas",
            };

            OnPropertyChanged(nameof(HasRows));
            OnPropertyChanged(nameof(IsEmpty));
        }
        catch (Exception ex)
        {
            // Frontera de la interfaz: un CSV ilegible se informa y la página
            // sigue utilizable con el estado vacío.
            _rows.Clear();
            SummaryText = "Sin pasadas registradas";
            OnPropertyChanged(nameof(HasRows));
            OnPropertyChanged(nameof(IsEmpty));
            ErrorText = "No se pudo leer el historial: " + ex.Message;
        }
        finally
        {
            IsLoading = false;
        }
    }
}
