namespace RongoBoost.App.ViewModels;

/// <summary>
/// Entrada de la barra lateral: texto, glifo (Segoe MDL2 Assets) y la página
/// que representa. El <see cref="ListBoxItem"/> de navegación muestra los dos
/// primeros; el shell pinta <see cref="ViewModel"/> en el área de contenido.
/// </summary>
public sealed record NavigationItem(string Title, string Glyph, PageViewModel ViewModel)
{
    /// <summary>
    /// Texto que exponen los lectores de pantalla y la automatización de UI
    /// para la entrada: el título visible, no el nombre del tipo.
    /// </summary>
    public override string ToString() => Title;
}
