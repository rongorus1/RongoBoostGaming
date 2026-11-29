using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace RongoBoost.App.Mvvm;

/// <summary>
/// Base minima de MVVM sin frameworks: notifica cambios de propiedad y
/// centraliza el patrón de campo + <see cref="SetProperty{T}"/>.
/// </summary>
public abstract class ObservableObject : INotifyPropertyChanged
{
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Lanza <see cref="PropertyChanged"/> para la propiedad indicada.</summary>
    /// <param name="propertyName">
    /// Nombre de la propiedad; por defecto lo deduce el compilador.
    /// </param>
    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    /// <summary>
    /// Asigna el campo y notifica solo si el valor cambia.
    /// </summary>
    /// <returns>True si hubo cambio y se notificó.</returns>
    protected bool SetProperty<T>(
        ref T field,
        T value,
        [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }
}
