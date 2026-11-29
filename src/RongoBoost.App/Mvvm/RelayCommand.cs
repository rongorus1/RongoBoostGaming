using System.Windows.Input;

namespace RongoBoost.App.Mvvm;

/// <summary>
/// <see cref="ICommand"/> síncrono sobre un delegado. La reevaluación de
/// <see cref="CanExecute"/> se apoya en <see cref="CommandManager"/>, así que
/// no hace falta dispararla a mano en cada cambio de estado.
/// </summary>
public sealed class RelayCommand : ICommand
{
    private readonly Action _execute;
    private readonly Func<bool>? _canExecute;

    /// <summary>Crea el comando con su acción y, opcionalmente, su condición.</summary>
    public RelayCommand(Action execute, Func<bool>? canExecute = null)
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

    /// <inheritdoc />
    public bool CanExecute(object? parameter) => _canExecute?.Invoke() ?? true;

    /// <inheritdoc />
    public void Execute(object? parameter) => _execute();

    /// <summary>Pide a WPF que vuelva a consultar <see cref="CanExecute"/>.</summary>
    public static void RaiseCanExecuteChanged() => CommandManager.InvalidateRequerySuggested();
}

/// <summary>
/// Variante genérica de <see cref="RelayCommand"/> que recibe el parámetro del
/// comando (por ejemplo, el elemento seleccionado en una lista).
/// </summary>
/// <typeparam name="T">Tipo esperado del parámetro.</typeparam>
public sealed class RelayCommand<T> : ICommand
{
    private readonly Action<T?> _execute;
    private readonly Func<T?, bool>? _canExecute;

    /// <summary>Crea el comando con su acción y, opcionalmente, su condición.</summary>
    public RelayCommand(Action<T?> execute, Func<T?, bool>? canExecute = null)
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

    /// <inheritdoc />
    public bool CanExecute(object? parameter)
    {
        if (parameter is null)
        {
            return _canExecute?.Invoke(default) ?? true;
        }

        if (parameter is not T value)
        {
            return false;
        }

        return _canExecute?.Invoke(value) ?? true;
    }

    /// <inheritdoc />
    public void Execute(object? parameter)
    {
        _execute(parameter is T value ? value : default);
    }
}
