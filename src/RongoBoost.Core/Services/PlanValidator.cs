using RongoBoost.Core.Catalog;
using RongoBoost.Core.Models;

namespace RongoBoost.Core.Services;

/// <summary>
/// Motivo tipado por el que un plan se rechaza. La validacion es todo o nada:
/// si hay un solo motivo, no se ejecuta ningun grupo.
/// </summary>
public enum PlanValidationCode
{
    /// <summary>La version del formato no es la unica admitida.</summary>
    UnsupportedVersion,

    /// <summary>El plan se creo en el futuro (reloj o manipulacion).</summary>
    CreatedUtcInFuture,

    /// <summary>El plan tiene mas de 15 minutos: hay que revisarlo de nuevo.</summary>
    CreatedUtcTooOld,

    /// <summary>No hay ningun grupo seleccionado.</summary>
    EmptyGroupSelection,

    /// <summary>Hay mas de 200 Ids distintos.</summary>
    TooManyGroups,

    /// <summary>Un Id no existe en el catalogo.</summary>
    UnknownGroupId,

    /// <summary>Un grupo de trabajo: nunca se ejecuta, ni con permiso.</summary>
    WorkGroupNotAllowed,

    /// <summary>Un grupo importante sin <see cref="CleanPlan.AllowProtected"/>.</summary>
    ProtectedGroupNotAllowed,
}

/// <summary>Un motivo de rechazo, con el Id implicado si lo hay.</summary>
public sealed record PlanValidationIssue(
    PlanValidationCode Code,
    string Message,
    string? GroupId = null);

/// <summary>
/// Resultado de validar un plan: o la lista de grupos resueltos en el orden
/// del plan, o la lista completa de motivos. Nunca ambas cosas a la vez.
/// </summary>
public sealed record PlanValidationResult
{
    /// <summary>Grupos resueltos; vacio si el plan no es valido.</summary>
    public IReadOnlyList<GroupDefinition> Groups { get; init; } = Array.Empty<GroupDefinition>();

    /// <summary>Motivos de rechazo; vacio si el plan es valido.</summary>
    public IReadOnlyList<PlanValidationIssue> Issues { get; init; } = Array.Empty<PlanValidationIssue>();

    /// <summary>True solo si no hay ningun motivo de rechazo.</summary>
    public bool IsValid => Issues.Count == 0;

    /// <summary>Resultado valido con los grupos resueltos.</summary>
    public static PlanValidationResult Valid(IReadOnlyList<GroupDefinition> groups)
    {
        ArgumentNullException.ThrowIfNull(groups);
        return new PlanValidationResult { Groups = groups };
    }

    /// <summary>Resultado invalido con todos los motivos encontrados.</summary>
    public static PlanValidationResult Invalid(IReadOnlyList<PlanValidationIssue> issues)
    {
        ArgumentNullException.ThrowIfNull(issues);
        return new PlanValidationResult { Issues = issues };
    }
}

/// <summary>
/// Valida un <see cref="CleanPlan"/> contra el catalogo y el reloj antes de
/// ejecutarlo. No toca el disco y no sabe borrar.
///
/// Reglas:
/// - <see cref="CleanPlan.CurrentVersion"/> exacta.
/// - <see cref="CleanPlan.CreatedUtc"/> no futuro y no mas de 15 minutos viejo
///   (reloj inyectable para las pruebas).
/// - Ids existentes en el catalogo, sin duplicados (se deduplican sin error),
///   maximo 200 distintos y seleccion no vacia.
/// - Riesgo <see cref="RiskLevel.Work"/>: rechazo siempre.
/// - Riesgo <see cref="RiskLevel.Important"/>: solo con
///   <see cref="CleanPlan.AllowProtected"/>.
///
/// Los errores estructurales (version, seleccion, cantidad, antiguedad) cortan
/// la validacion; los de Id se acumulan para informar de todos de una vez.
/// </summary>
public sealed class PlanValidator
{
    /// <summary>Maximo de Ids distintos admitidos en un plan.</summary>
    public const int MaxGroupIds = 200;

    /// <summary>Antiguedad maxima de un plan desde su creacion.</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(15);

    private static readonly StringComparer IdComparer = StringComparer.OrdinalIgnoreCase;

    private readonly CleaningCatalog _catalog;
    private readonly Func<DateTime> _utcNow;

    /// <summary>
    /// Crea el validador. Sin argumentos usa el catalogo del producto y el
    /// reloj del sistema; las pruebas inyectan ambos.
    /// </summary>
    public PlanValidator(CleaningCatalog? catalog = null, Func<DateTime>? utcNow = null)
    {
        _catalog = catalog ?? CleaningCatalog.Default;
        _utcNow = utcNow ?? (static () => DateTime.UtcNow);
    }

    /// <summary>Catalogo contra el que se resuelven los Ids.</summary>
    public CleaningCatalog Catalog => _catalog;

    /// <summary>Valida el plan y devuelve grupos resueltos o motivos tipados.</summary>
    public PlanValidationResult Validate(CleanPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);

        var issues = new List<PlanValidationIssue>();

        if (plan.Version != CleanPlan.CurrentVersion)
        {
            issues.Add(new PlanValidationIssue(
                PlanValidationCode.UnsupportedVersion,
                $"Version de plan no admitida: {plan.Version} " +
                $"(se esperaba {CleanPlan.CurrentVersion})."));
            return PlanValidationResult.Invalid(issues);
        }

        var now = ToUtc(_utcNow());
        var created = ToUtc(plan.CreatedUtc);

        if (created > now)
        {
            issues.Add(new PlanValidationIssue(
                PlanValidationCode.CreatedUtcInFuture,
                "El plan esta fechado en el futuro."));
        }
        else if (now - created > MaxAge)
        {
            issues.Add(new PlanValidationIssue(
                PlanValidationCode.CreatedUtcTooOld,
                "El plan tiene mas de 15 minutos: vuelve a revisarlo antes de ejecutarlo."));
        }

        var ids = Dedupe(plan.GroupIds);

        if (ids.Count == 0)
        {
            issues.Add(new PlanValidationIssue(
                PlanValidationCode.EmptyGroupSelection,
                "El plan no selecciona ningun grupo."));
        }
        else if (ids.Count > MaxGroupIds)
        {
            issues.Add(new PlanValidationIssue(
                PlanValidationCode.TooManyGroups,
                $"El plan selecciona {ids.Count} grupos; el maximo es {MaxGroupIds}."));
        }

        if (issues.Count > 0)
        {
            return PlanValidationResult.Invalid(issues);
        }

        var groups = new List<GroupDefinition>(ids.Count);
        foreach (var id in ids)
        {
            var group = _catalog.GetById(id);
            if (group is null)
            {
                issues.Add(new PlanValidationIssue(
                    PlanValidationCode.UnknownGroupId,
                    $"El grupo '{id}' no existe en el catalogo.",
                    id));
                continue;
            }

            if (group.Risk == RiskLevel.Work)
            {
                issues.Add(new PlanValidationIssue(
                    PlanValidationCode.WorkGroupNotAllowed,
                    $"El grupo '{id}' es de trabajo y nunca se ejecuta.",
                    id));
                continue;
            }

            if (group.Risk == RiskLevel.Important && !plan.AllowProtected)
            {
                issues.Add(new PlanValidationIssue(
                    PlanValidationCode.ProtectedGroupNotAllowed,
                    $"El grupo '{id}' es importante y requiere permiso explicito.",
                    id));
                continue;
            }

            groups.Add(group);
        }

        return issues.Count == 0
            ? PlanValidationResult.Valid(groups)
            : PlanValidationResult.Invalid(issues);
    }

    /// <summary>
    /// Ids limpios, sin vacios ni duplicados (sin distinguir mayusculas) y en
    /// el orden del plan. Un duplicado no es un error: se ejecuta una vez.
    /// </summary>
    private static List<string> Dedupe(IReadOnlyList<string>? ids)
    {
        var result = new List<string>();
        if (ids is null)
        {
            return result;
        }

        var seen = new HashSet<string>(IdComparer);
        foreach (var raw in ids)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                continue;
            }

            var id = raw.Trim();
            if (seen.Add(id))
            {
                result.Add(id);
            }
        }

        return result;
    }

    /// <summary>Normaliza a UTC: 'Unspecified' se interpreta como UTC.</summary>
    private static DateTime ToUtc(DateTime value)
    {
        return value.Kind == DateTimeKind.Local
            ? value.ToUniversalTime()
            : DateTime.SpecifyKind(value, DateTimeKind.Utc);
    }
}
