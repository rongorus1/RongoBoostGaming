using RongoBoost.Core.Settings;

namespace RongoBoost.App.ViewModels;

/// <summary>
/// Opción del selector de perfiles de la página Limpiar. Es solo presentación:
/// envuelve un <see cref="CleaningProfile"/> (integrado o personalizado) para
/// que la vista muestre su nombre y la lógica distinga los tipos sin cadenas
/// mágicas.
/// </summary>
public sealed class CleaningProfileOptionViewModel
{
    /// <summary>Envuelve el perfil del catálogo de perfiles.</summary>
    public CleaningProfileOptionViewModel(CleaningProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        Profile = profile;
    }

    /// <summary>Perfil subyacente.</summary>
    public CleaningProfile Profile { get; }

    /// <summary>Id estable del perfil.</summary>
    public string Id => Profile.Id;

    /// <summary>Nombre visible.</summary>
    public string Name => Profile.Name;

    /// <summary>Descripción breve que se muestra bajo el selector.</summary>
    public string Description => Profile.Description;

    /// <summary>True para Esencial, Gaming, Streaming y Personalizado.</summary>
    public bool IsBuiltIn => Profile.IsBuiltIn;

    /// <summary>True para los perfiles guardados por el usuario.</summary>
    public bool IsCustom => !Profile.IsBuiltIn;

    /// <summary>
    /// True para el perfil integrado "Personalizado": conserva la selección
    /// actual en vez de marcar unos Ids fijos.
    /// </summary>
    public bool IsPersonalizado => Profile.KeepsSelection;

    /// <summary>Texto alternativo para lectores de pantalla y depuración.</summary>
    public override string ToString() => Name;
}
