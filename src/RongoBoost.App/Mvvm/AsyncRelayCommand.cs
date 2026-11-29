using System.Windows.Input;

namespace RongoBoost.App.Mvvm;

/// <summary>
/// <see cref="ICommand"/> asíncrono: mientras la tarea está en curso el comando
/// se deshabilita para evitar dobles ejecuciones (por ejemplo, lanzar dos
/// análisis o dos elevaciones).
///
/// El delegado es responsable de capturar y mostrar sus propios errores: una
/// excepción no controlada en <c>async void</c> termina el proceso.
/// </summary>
public sealed class AsyncRelayCommand : ICommand
{
    private readonly Func<Task> _execute;
    private readonly Func<bool>? _canExecute;
    private bool _isRunning;

    /// <summary>Crea el comando con su acción asíncrona y su condición opcional.</summary>
    public AsyncRelayCommand(Func<Task> execute, Func<bool>? canExecute = null)
    {
        ArgumentNullException.ThrowIfNull(execute);

        _execute = execute;
        _canExecute = canExecute;
    }

    /// <inheritdoc />
    public event EventHandler? CanExecuteChanged
    {
        add => CommandManager.RequerySuggested += value;
        remove => CommandManager.RequerySuggested -= value;
    }

    /// <summary>True mientras la tarea iniciada por el comando sigue en curso.</summary>
    public bool IsRunning => _isRunning;

    /// <inheritdoc />
    public bool CanExecute(object? parameter) => !_isRunning && (_canExecute?.Invoke() ?? true);

    /// <inheritdoc />
    public async void Execute(object? parameter)
    {
        if (!CanExecute(parameter))
        {
            return;
        }

        _isRunning = true;
        CommandManager.InvalidateRequerySuggested();

        try
        {
            await _execute().ConfigureAwait(true);
        }
        finally
        {
            _isRunning = false;
            CommandManager.InvalidateRequerySuggested();
        }
    }
}
