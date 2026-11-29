using System.Globalization;
using System.Windows.Data;
using RongoBoost.App.Services;

namespace RongoBoost.App.Converters;

/// <summary>
/// Convierte un tamano en bytes al texto legible de <see cref="SizeFormatter"/>.
/// Se usa en las plantillas de XAML que enlazan directamente a
/// <c>ScanEntry.SizeBytes</c>, para no duplicar el dato en un ViewModel.
/// </summary>
public sealed class BytesToTextConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value switch
        {
            long bytes => SizeFormatter.Format(bytes),
            int bytes => SizeFormatter.Format(bytes),
            _ => "0 B",
        };
    }

    /// <inheritdoc />
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotSupportedException("El tamano solo se muestra; no se edita en la interfaz.");
    }
}
