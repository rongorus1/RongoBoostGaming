namespace RongoBoost.Core.Settings;

/// <summary>
/// Perfiles de limpieza integrados del producto: Esencial, Gaming, Streaming
/// y Personalizado.
///
/// Solo declaran Ids de grupo del catalogo. Aplicarlos no analiza ni ejecuta
/// nada: la interfaz los traduce a marcas en la tabla y el usuario sigue
/// teniendo que revisar, simular y confirmar la limpieza.
/// </summary>
public static class CleaningProfilePresets
{
    // Los 13 grupos Seguro que vienen activos por defecto.
    private static readonly string[] EssentialIds =
    {
        "temp_usuario",
        "d3d",
        "gpu_nvidia",
        "nv_logs_user",
        "fortnite_logs",
        "windows_temp",
        "delivery_opt",
        "wer",
        "windows_logs",
        "nv_logs_sys",
        "discord",
        "steam",
        "navegadores",
    };

    // Grupos Medio utiles para jugar: caches de shaders y restos de juegos
    // y launchers. Todos son seleccionables (Medio, desactivados por defecto).
    private static readonly string[] GamingExtraIds =
    {
        "ea_fc27",
        "fortnite_crashes",
        "epic",
        "miniaturas",
    };

    // Grupos Medio utiles para emitir o editar video. Todos seleccionables.
    private static readonly string[] StreamingExtraIds =
    {
        "epic",
        "miniaturas",
        "op_adobe_media",
        "op_resolve",
        "op_capcut",
    };

    /// <summary>Perfiles integrados en el orden que muestra la interfaz.</summary>
    public static IReadOnlyList<CleaningProfile> All { get; } = Create();

    /// <summary>Busca un perfil integrado por Id (sin distinguir mayusculas).</summary>
    public static CleaningProfile? GetById(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return null;
        }

        foreach (var profile in All)
        {
            if (string.Equals(profile.Id, id.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return profile;
            }
        }

        return null;
    }

    private static IReadOnlyList<CleaningProfile> Create()
    {
        return new[]
        {
            new CleaningProfile
            {
                Id = CleaningProfile.EsencialId,
                Name = "Esencial",
                Description = "Limpieza segura: temporales, caches del sistema, navegadores y apps habituales (solo grupos Seguro).",
                GroupIds = Array.AsReadOnly(EssentialIds),
                IsBuiltIn = true,
            },
            new CleaningProfile
            {
                Id = CleaningProfile.GamingId,
                Name = "Gaming",
                Description = "Esencial más caches de shaders y restos de juegos y launchers (DirectX, NVIDIA, Fortnite, EA SPORTS FC 27, Epic, miniaturas).",
                GroupIds = Combine(EssentialIds, GamingExtraIds),
                IsBuiltIn = true,
            },
            new CleaningProfile
            {
                Id = CleaningProfile.StreamingId,
                Name = "Streaming",
                Description = "Esencial más caches de grabación y edición (Adobe Media Cache, DaVinci Resolve, CapCut), Epic y miniaturas.",
                GroupIds = Combine(EssentialIds, StreamingExtraIds),
                IsBuiltIn = true,
            },
            new CleaningProfile
            {
                Id = CleaningProfile.PersonalizadoId,
                Name = "Personalizado",
                Description = "Conserva la selección actual. Elige uno de tus perfiles guardados o escribe un nombre y guarda la selección actual.",
                GroupIds = Array.Empty<string>(),
                IsBuiltIn = true,
                KeepsSelection = true,
            },
        };
    }

    private static IReadOnlyList<string> Combine(string[] baseIds, string[] extraIds)
    {
        var combined = new string[baseIds.Length + extraIds.Length];
        Array.Copy(baseIds, combined, baseIds.Length);
        Array.Copy(extraIds, 0, combined, baseIds.Length, extraIds.Length);
        return Array.AsReadOnly(combined);
    }
}
