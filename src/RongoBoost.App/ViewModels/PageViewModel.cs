using RongoBoost.App.Mvvm;

namespace RongoBoost.App.ViewModels;

/// <summary>
/// Base de las páginas de la aplicación. Cada página aporta su título, un
/// subtítulo corto y una descripción para la cabecera y el contenido.
/// </summary>
public abstract class PageViewModel : ObservableObject
{
    /// <summary>Crea la página con sus textos fijos.</summary>
    protected PageViewModel(string title, string subtitle, string description)
    {
        Title = title;
        Subtitle = subtitle;
        Description = description;
    }

    /// <summary>Título visible de la página.</summary>
    public string Title { get; }

    /// <summary>Línea corta bajo el título.</summary>
    public string Subtitle { get; }

    /// <summary>Texto explicativo de la página.</summary>
    public string Description { get; }

    /// <summary>
    /// Vuelve a pedir los datos de la página (tecla F5). Por defecto no hace
    /// nada: cada página que tenga algo que refrescar lo sobrescribe.
    /// </summary>
    public virtual Task RefreshAsync() => Task.CompletedTask;
}
