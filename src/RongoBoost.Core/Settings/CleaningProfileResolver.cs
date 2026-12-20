using RongoBoost.Core.Catalog;
using RongoBoost.Core.Models;

namespace RongoBoost.Core.Settings;

/// <summary>
/// Resultado de traducir los Ids de un perfil contra el catalogo. Es solo
/// datos: la interfaz marca las filas cuyo Id aparece en
/// <see cref="SelectedIds"/>. Nunca implica ejecutar ni analizar nada.
/// </summary>
public sealed record CleaningProfileApplication
{
    /// <summary>Ids canonicos de grupos existentes y seleccionables.</summary>
    public IReadOnlyList<string> SelectedIds { get; init; } = Array.Empty<string>();

    /// <summary>Ids que no existen en el catalogo.</summary>
    public IReadOnlyList<string> SkippedUnknownIds { get; init; } = Array.Empty<string>();

    /// <summary>Ids de grupos protegidos o no seleccionables.</summary>
    public IReadOnlyList<string> SkippedUnavailableIds { get; init; } = Array.Empty<string>();

    /// <summary>True si se omitio algun Id.</summary>
    public bool HasSkipped => SkippedUnknownIds.Count > 0 || SkippedUnavailableIds.Count > 0;

    /// <summary>Aviso para mostrar al usuario si se omitieron Ids.</summary>
    public string? Warning { get; init; }

    /// <summary>True si hay aviso que mostrar.</summary>
    public bool HasWarning => !string.IsNullOrWhiteSpace(Warning);
}

/// <summary>
/// Traduce los Ids de un perfil a la seleccion efectiva sobre el catalogo.
/// Reglas:
/// - Sin distinguir mayusculas; se deduplica y se conserva el Id canonico.
/// - Un Id inexistente se omite y se registra como desconocido.
/// - Un grupo protegido (Trabajo, Importante o bloqueado) se omite siempre:
///   un perfil nunca puede marcar grupos que la interfaz no deja marcar.
/// - Las condiciones del catalogo (deteccion, proceso, etc.) no se tocan: el
///   analisis y el plan siguen aplicandolas igual.
/// </summary>
public static class CleaningProfileResolver
{
    /// <summary>
    /// True si un grupo se puede marcar en la pagina Limpiar: ni bloqueado ni
    /// de riesgo Importante o Trabajo.
    /// </summary>
    public static bool IsSelectable(GroupDefinition group)
    {
        ArgumentNullException.ThrowIfNull(group);
        return group.DefaultState != GroupDefaultState.Blocked &&
               group.Risk is RiskLevel.Safe or RiskLevel.Medium;
    }

    /// <summary>Resuelve los Ids pedidos contra el catalogo indicado.</summary>
    public static CleaningProfileApplication Resolve(
        CleaningCatalog catalog,
        IEnumerable<string>? requestedIds)
    {
        ArgumentNullException.ThrowIfNull(catalog);

        var selected = new List<string>();
        var unknown = new List<string>();
        var unavailable = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (requestedIds is not null)
        {
            foreach (var raw in requestedIds)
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

                var group = catalog.GetById(id);
                if (group is null)
                {
                    unknown.Add(id);
                    continue;
                }

                if (!IsSelectable(group))
                {
                    unavailable.Add(group.Id);
                    continue;
                }

                selected.Add(group.Id);
            }
        }

        return new CleaningProfileApplication
        {
            SelectedIds = selected,
            SkippedUnknownIds = unknown,
            SkippedUnavailableIds = unavailable,
            Warning = BuildWarning(unknown, unavailable),
        };
    }

    private static string? BuildWarning(List<string> unknown, List<string> unavailable)
    {
        if (unknown.Count == 0 && unavailable.Count == 0)
        {
            return null;
        }

        var parts = new List<string>(2);
        if (unknown.Count > 0)
        {
            parts.Add($"desconocidos: {string.Join(", ", unknown)}");
        }

        if (unavailable.Count > 0)
        {
            parts.Add($"no seleccionables: {string.Join(", ", unavailable)}");
        }

        return $"Se omitieron {unknown.Count + unavailable.Count} IDs del perfil " +
               $"({string.Join("; ", parts)}). Los grupos protegidos o desconocidos nunca se marcan.";
    }
}
