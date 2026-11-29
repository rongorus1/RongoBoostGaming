using System.Globalization;
using RongoBoost.Core.Services;

namespace RongoBoost.App.ViewModels;

/// <summary>
/// Fila de la tabla de historial con los valores ya formateados para la
/// interfaz. Es un dato inmutable de presentación: no decide nada y no
/// modifica el CSV.
/// </summary>
public sealed class HistoryRowViewModel
{
    /// <summary>Crea la fila a partir de una entrada del historial.</summary>
    public HistoryRowViewModel(HistoryEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        DateText = entry.Timestamp.ToString("yyyy-MM-dd HH:mm", CultureInfo.CurrentCulture);
        ModeText = entry.DryRun ? "Simulación" : "Real";
        FreeBeforeText = FormatGb(entry.FreeBeforeGb);
        FreeAfterText = FormatGb(entry.FreeAfterGb);
        FreedText = FormatGb(entry.FreedGb);
        Groups = entry.Groups;
    }

    /// <summary>Fecha y hora local de la pasada.</summary>
    public string DateText { get; }

    /// <summary>Modo de la pasada: "Real" o "Simulación".</summary>
    public string ModeText { get; }

    /// <summary>Espacio libre en el disco del sistema antes, en GB.</summary>
    public string FreeBeforeText { get; }

    /// <summary>Espacio libre en el disco del sistema después, en GB.</summary>
    public string FreeAfterText { get; }

    /// <summary>Espacio liberado según el informe, en GB.</summary>
    public string FreedText { get; }

    /// <summary>Número de grupos evaluados en la pasada.</summary>
    public int Groups { get; }

    private static string FormatGb(double value)
    {
        return value.ToString("0.###", CultureInfo.CurrentCulture);
    }
}
