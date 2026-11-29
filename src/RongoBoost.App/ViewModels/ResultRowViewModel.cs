namespace RongoBoost.App.ViewModels;

/// <summary>
/// Fila del panel de resultado de una limpieza: grupo, desenlace y cifras ya
/// formateadas. Es un dato inmutable de presentacion; no participa en ninguna
/// decision ni se puede editar en la interfaz.
/// </summary>
public sealed record ResultRowViewModel(
    string Group,
    string Status,
    string Freed,
    string Detail);
