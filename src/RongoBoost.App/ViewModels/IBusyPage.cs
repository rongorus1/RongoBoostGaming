namespace RongoBoost.App.ViewModels;

/// <summary>
/// Página que puede estar ocupada con una operación larga. El shell lo usa
/// para no cerrar la ventana con ESC mientras se ejecuta una limpieza.
/// </summary>
public interface IBusyPage
{
    /// <summary>True mientras hay trabajo en curso que no se debe interrumpir.</summary>
    bool IsBusy { get; }
}
