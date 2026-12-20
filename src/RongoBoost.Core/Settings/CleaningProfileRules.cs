namespace RongoBoost.Core.Settings;

/// <summary>
/// Reglas de validacion y saneado de perfiles de limpieza personalizados:
/// nombres, duplicados, limites y seleccion de grupos.
///
/// Es logica pura y sin estado: la interfaz la usa para dar mensajes claros
/// antes de guardar y las pruebas la ejercitan sin tocar disco ni interfaz.
/// </summary>
public static class CleaningProfileRules
{
    /// <summary>Longitud maxima del nombre de un perfil personalizado.</summary>
    public const int MaxNameLength = 40;

    /// <summary>Maximo de perfiles personalizados que se pueden guardar.</summary>
    public const int MaxCustomProfiles = 20;

    /// <summary>Maximo de Ids de grupo que puede contener un perfil.</summary>
    public const int MaxGroupIds = 64;

    /// <summary>Longitud maxima de la descripcion de un perfil.</summary>
    public const int MaxDescriptionLength = 200;

    /// <summary>Descripcion por defecto de un perfil personalizado.</summary>
    public const string DefaultCustomDescription = "Perfil personalizado guardado por el usuario.";

    private static readonly string[] ReservedNames =
    {
        "Esencial",
        "Gaming",
        "Streaming",
        "Personalizado",
    };

    /// <summary>Nombre sin espacios al principio ni al final.</summary>
    public static string NormalizeName(string? raw)
    {
        return (raw ?? string.Empty).Trim();
    }

    /// <summary>True si el nombre coincide con un perfil integrado.</summary>
    public static bool IsReservedName(string? raw)
    {
        var name = NormalizeName(raw);
        if (name.Length == 0)
        {
            return false;
        }

        foreach (var reserved in ReservedNames)
        {
            if (string.Equals(reserved, name, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Valida un nombre para un perfil personalizado.
    /// Devuelve null si es valido o el mensaje para el usuario si no lo es.
    /// </summary>
    /// <param name="raw">Nombre escrito por el usuario.</param>
    /// <param name="existingCustomProfiles">Perfiles personalizados ya guardados.</param>
    /// <param name="ignoreProfileId">
    /// Id que no cuenta como duplicado (el propio perfil al actualizarlo).
    /// </param>
    public static string? ValidateName(
        string? raw,
        IEnumerable<CleaningProfile>? existingCustomProfiles,
        string? ignoreProfileId = null)
    {
        var name = NormalizeName(raw);

        if (name.Length == 0)
        {
            return "Escribe un nombre para el perfil.";
        }

        if (name.Length > MaxNameLength)
        {
            return $"El nombre no puede superar los {MaxNameLength} caracteres.";
        }

        foreach (var character in name)
        {
            if (char.IsControl(character))
            {
                return "El nombre no puede contener saltos de linea ni caracteres de control.";
            }
        }

        if (IsReservedName(name))
        {
            return "Ese nombre está reservado para un perfil integrado.";
        }

        if (existingCustomProfiles is not null)
        {
            foreach (var profile in existingCustomProfiles)
            {
                if (profile is null)
                {
                    continue;
                }

                if (!string.IsNullOrWhiteSpace(ignoreProfileId) &&
                    string.Equals(profile.Id, ignoreProfileId.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var existingName = NormalizeName(profile.Name);
                if (string.Equals(existingName, name, StringComparison.OrdinalIgnoreCase))
                {
                    return $"Ya existe un perfil personalizado llamado «{existingName}».";
                }
            }
        }

        return null;
    }

    /// <summary>
    /// Ids limpios: sin espacios sobrantes, sin vacios, sin duplicados (sin
    /// distinguir mayusculas), en el orden original y como maximo
    /// <see cref="MaxGroupIds"/>.
    /// </summary>
    public static IReadOnlyList<string> SanitizeGroupIds(IEnumerable<string>? ids)
    {
        var result = new List<string>();
        if (ids is null)
        {
            return result;
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in ids)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                continue;
            }

            var id = raw.Trim();
            if (!seen.Add(id))
            {
                continue;
            }

            result.Add(id);
            if (result.Count >= MaxGroupIds)
            {
                break;
            }
        }

        return result;
    }

    /// <summary>
    /// Valida la seleccion de grupos de un perfil: al menos uno y como maximo
    /// <see cref="MaxGroupIds"/> distintos.
    /// </summary>
    public static string? ValidateGroupSelection(IEnumerable<string>? ids)
    {
        var count = 0;
        if (ids is not null)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var raw in ids)
            {
                if (string.IsNullOrWhiteSpace(raw))
                {
                    continue;
                }

                if (seen.Add(raw.Trim()))
                {
                    count++;
                }
            }
        }

        if (count == 0)
        {
            return "Marca al menos un grupo antes de guardar el perfil.";
        }

        if (count > MaxGroupIds)
        {
            return $"Un perfil no puede incluir más de {MaxGroupIds} grupos.";
        }

        return null;
    }

    /// <summary>
    /// Valida la creacion de un perfil personalizado nuevo (nombre, limite de
    /// perfiles y seleccion actual). Devuelve null si todo es valido.
    /// </summary>
    public static string? ValidateNew(
        string? name,
        IEnumerable<string>? groupIds,
        IEnumerable<CleaningProfile>? existingCustomProfiles)
    {
        var existing = Materialize(existingCustomProfiles);

        var nameError = ValidateName(name, existing);
        if (nameError is not null)
        {
            return nameError;
        }

        if (existing.Count >= MaxCustomProfiles)
        {
            return $"Ya tienes {MaxCustomProfiles} perfiles personalizados. Elimina uno antes de guardar otro.";
        }

        return ValidateGroupSelection(groupIds);
    }

    /// <summary>
    /// Valida la actualizacion de un perfil personalizado existente. El propio
    /// perfil no cuenta como duplicado ni para el limite de cantidad.
    /// </summary>
    public static string? ValidateUpdate(
        string? profileId,
        string? name,
        IEnumerable<string>? groupIds,
        IEnumerable<CleaningProfile>? existingCustomProfiles)
    {
        var id = (profileId ?? string.Empty).Trim();
        if (id.Length == 0)
        {
            return "El perfil personalizado ya no existe.";
        }

        var existing = Materialize(existingCustomProfiles);
        CleaningProfile? current = null;
        foreach (var profile in existing)
        {
            if (string.Equals(profile.Id, id, StringComparison.OrdinalIgnoreCase))
            {
                current = profile;
                break;
            }
        }

        if (current is null)
        {
            return "El perfil personalizado ya no existe.";
        }

        var nameError = ValidateName(name, existing, current.Id);
        if (nameError is not null)
        {
            return nameError;
        }

        return ValidateGroupSelection(groupIds);
    }

    /// <summary>Descripcion saneada: sin espacios sobrantes y acotada.</summary>
    public static string SanitizeDescription(string? raw)
    {
        var text = (raw ?? string.Empty).Trim();
        if (text.Length == 0)
        {
            return DefaultCustomDescription;
        }

        return text.Length <= MaxDescriptionLength
            ? text
            : text[..MaxDescriptionLength];
    }

    private static List<CleaningProfile> Materialize(IEnumerable<CleaningProfile>? profiles)
    {
        var result = new List<CleaningProfile>();
        if (profiles is null)
        {
            return result;
        }

        foreach (var profile in profiles)
        {
            if (profile is not null)
            {
                result.Add(profile);
            }
        }

        return result;
    }
}
