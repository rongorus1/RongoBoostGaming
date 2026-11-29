namespace RongoBoost.Core.Models;

/// <summary>
/// Definicion declarativa de un grupo de limpieza. Es solo un dato:
/// no sabe medir, borrar ni decidir; esas tareas viven en otras capas.
/// Los valores por defecto son conservadores: riesgo Medium y desactivado.
///
/// Un grupo trabaja sobre una lista de <see cref="GroupEntry"/>; cada entrada
/// lleva su propia forma de actuar, exclusiones y antiguedad minima. Asi un
/// grupo puede mezclar carpetas cuyo contenido se borra con carpetas o
/// archivos que se borran enteros, como hace el script de referencia.
/// </summary>
public sealed record GroupDefinition
{
    /// <summary>Identificador estable, sin espacios (se usa en logs y planes).</summary>
    public required string Id { get; init; }

    /// <summary>Nombre visible para el usuario.</summary>
    public required string Name { get; init; }

    /// <summary>Seccion de la interfaz (p. ej. SEGURO, MEDIO, TRABAJO).</summary>
    public string Section { get; init; } = string.Empty;

    /// <summary>Nivel de riesgo del grupo.</summary>
    public RiskLevel Risk { get; init; } = RiskLevel.Medium;

    /// <summary>
    /// Estado inicial de la seleccion: Seguro se marca, Medio se deja
    /// desactivado y Trabajo queda bloqueado. Por defecto, desactivado.
    /// </summary>
    public GroupDefaultState DefaultState { get; init; } = GroupDefaultState.Off;

    /// <summary>
    /// Vista de compatibilidad: true solo si el grupo viene marcado.
    /// Deriva de <see cref="DefaultState"/>; no se asigna por separado.
    /// </summary>
    public bool DefaultEnabled => DefaultState == GroupDefaultState.On;

    /// <summary>
    /// Modo global del grupo. En los grupos con entradas resume la primera
    /// entrada (misma forma de actuar) y sirve para la interfaz; la ejecucion
    /// debe usar el <see cref="GroupEntry.Kind"/> de cada entrada. Los grupos
    /// sin rutas (papelera, dism) solo tienen este modo.
    /// </summary>
    public GroupKind Kind { get; init; } = GroupKind.FolderContents;

    /// <summary>
    /// Entradas declaradas por el grupo. Es la unica fuente de rutas: cada una
    /// conserva su modo, sus exclusiones y su antiguedad. No se normalizan aqui.
    /// </summary>
    public IReadOnlyList<GroupEntry> Entries { get; init; } = Array.Empty<GroupEntry>();

    /// <summary>
    /// Vista derivada de solo lectura con la ruta de cada entrada, en orden.
    /// Se conserva para no duplicar el dato y para los consumidores que solo
    /// necesitan las rutas. No se puede asignar.
    /// </summary>
    public IReadOnlyList<string> Paths =>
        Entries.Count == 0
            ? Array.Empty<string>()
            : Entries.Select(entry => entry.Path).ToArray();

    /// <summary>Aviso adicional para la interfaz, si el grupo lo necesita.</summary>
    public string? Warning { get; init; }

    /// <summary>Proceso que debe estar cerrado antes de tocar el grupo.</summary>
    public string? RequiresProcess { get; init; }

    /// <summary>
    /// Id de la aplicacion que debe estar instalada para que el grupo tenga
    /// sentido (script: -Deteccion). Null si el grupo no depende de deteccion.
    /// Solo es un dato: la deteccion se implementa en otra capa.
    /// </summary>
    public string? RequiresDetection { get; init; }

    /// <summary>
    /// Condicion de entorno que debe cumplirse (script: -Condicion, p. ej.
    /// "nvidia"). Null si el grupo no depende de ninguna condicion.
    /// </summary>
    public string? RequiresCondition { get; init; }

    /// <summary>
    /// Servicios de Windows que hay que parar antes de tocar el grupo
    /// (script: -Servicios; p. ej. wuauserv, bits y dosvc en wu_download).
    /// Solo es un dato: la gestion de servicios va en otra capa.
    /// </summary>
    public IReadOnlyList<string> Services { get; init; } = Array.Empty<string>();

    /// <summary>
    /// Metadato informativo: el grupo declara una raiz permitida entera
    /// (p. ej. Windows.old o $WinREAgent) y la interfaz debe avisarlo.
    /// No habilita borrar la raiz: la regla inmutable de SAFETY.md impide
    /// borrar una raiz permitida, asi que se borra su contenido y la carpeta
    /// se conserva. PathGuard rechaza la raiz aunque este marcada.
    /// </summary>
    public bool DeletesWholeRoot { get; init; }

    /// <summary>Si solo se ofrece en la fase profunda (opt-in explicito).</summary>
    public bool SoloProfundo { get; init; }

    /// <summary>Si el grupo solo se mide y se informa, sin opcion de borrado.</summary>
    public bool IsInformational { get; init; }

    /// <summary>Descripcion breve de que contiene y por que existe.</summary>
    public string Description { get; init; } = string.Empty;
}
