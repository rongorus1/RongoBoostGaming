using System.Diagnostics;
using System.Globalization;
using RongoBoost.App.Mvvm;
using RongoBoost.Core.Diagnostics;
using RongoBoost.Core.Recommendations;

namespace RongoBoost.App.ViewModels;

/// <summary>
/// Página de recomendaciones: reúne los hechos del equipo, los evalúa con el
/// motor real y presenta el resultado agrupado por impacto.
///
/// Es solo lectura. Nada se aplica solo: abrir Ajustes o una página oficial
/// solo lanza el destino con el shell de Windows, y la limpieza navega a la
/// página Limpiar, donde el usuario decide qué hacer sin preselecciones.
/// La recolección se ejecuta en segundo plano porque tarda alrededor de un
/// segundo y reutiliza la captura compartida de la sesión.
/// </summary>
public sealed class RecommendationsViewModel : PageViewModel, IBusyPage
{
    /// <summary>Título exacto de la página Limpiar en el shell.</summary>
    public const string CleanupPageTitle = "Limpiar";

    private readonly Func<bool, FactsCollection> _collectFacts;
    private readonly Func<SystemFacts, IReadOnlyList<Recommendation>> _evaluate;
    private readonly Action<string>? _navigateTo;

    private bool _isLoading;
    private bool _hasAnalyzed;
    private string? _errorText;
    private string _unavailableText = string.Empty;
    private string _statusText = "Sin analizar";
    private IReadOnlyList<RecommendationGroup> _groups = Array.Empty<RecommendationGroup>();

    /// <summary>
    /// Crea la página. El colector y el motor se pueden sustituir para probar
    /// sin tocar el equipo; por defecto se usan los reales
    /// (<see cref="SystemFactsCollector"/> y <see cref="RecommendationEngine"/>).
    /// </summary>
    /// <param name="collector">
    /// Colector de hechos. Nulo usa el colector real del equipo.
    /// </param>
    /// <param name="evaluate">
    /// Motor de evaluación. Nulo usa <see cref="RecommendationEngine.Evaluate"/>.
    /// </param>
    /// <param name="navigateTo">
    /// Navegación del shell por título de página. La usa "Ir a Limpiar" para
    /// cambiar de página de verdad; sin ella se muestra el aviso en línea.
    /// </param>
    /// <param name="capture">
    /// Captura compartida de la sesión. Si se aporta, los hechos se reutilizan
    /// entre Inicio, Diagnóstico y Recomendaciones.
    /// </param>
    public RecommendationsViewModel(
        SystemFactsCollector? collector = null,
        Func<SystemFacts, IReadOnlyList<Recommendation>>? evaluate = null,
        Action<string>? navigateTo = null,
        SharedCaptureSession? capture = null)
        : base(
            "Recomendaciones para este equipo",
            "Consejos con fuente para este equipo. Nada se aplica solo: tú decides qué hacer.",
            "La app solo lee hechos del equipo y los contrasta con el motor de " +
            "recomendaciones. No cambia la configuración, no descarga nada y no " +
            "ejecuta limpiezas desde aquí.")
    {
        _navigateTo = navigateTo;

        if (capture is not null)
        {
            _collectFacts = refresh => capture.GetFacts(refresh);
        }
        else
        {
            var realCollector = collector ?? new SystemFactsCollector();
            _collectFacts = _ => realCollector.Collect();
        }

        _evaluate = evaluate ?? RecommendationEngine.Evaluate;

        AnalyzeCommand = new AsyncRelayCommand(
            () => AnalyzeAsync(refresh: true),
            () => !IsLoading);
    }

    // -----------------------------------------------------------------
    // Estado
    // -----------------------------------------------------------------

    /// <summary>True mientras se reúnen y evalúan los hechos del equipo.</summary>
    public bool IsLoading
    {
        get => _isLoading;
        private set
        {
            if (SetProperty(ref _isLoading, value))
            {
                OnPropertyChanged(nameof(IsBusy));
                OnPropertyChanged(nameof(ShowEmptyState));
            }
        }
    }

    /// <summary>El shell no debe cerrar la ventana mientras se analiza.</summary>
    public bool IsBusy => IsLoading;

    /// <summary>Último error no bloqueante del análisis.</summary>
    public string? ErrorText
    {
        get => _errorText;
        private set
        {
            if (SetProperty(ref _errorText, value))
            {
                OnPropertyChanged(nameof(HasError));
                OnPropertyChanged(nameof(ShowEmptyState));
            }
        }
    }

    /// <summary>True si hay un error que mostrar.</summary>
    public bool HasError => !string.IsNullOrWhiteSpace(ErrorText);

    /// <summary>
    /// Hechos que Windows no permitió leer, ya con nombres legibles. Vacío si
    /// se pudo comprobar todo.
    /// </summary>
    public string UnavailableText
    {
        get => _unavailableText;
        private set
        {
            if (SetProperty(ref _unavailableText, value))
            {
                OnPropertyChanged(nameof(HasUnavailable));
            }
        }
    }

    /// <summary>True si conviene avisar de hechos no comprobados.</summary>
    public bool HasUnavailable => UnavailableText.Length > 0;

    /// <summary>Línea de estado: analizando o resumen con la hora del análisis.</summary>
    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    /// <summary>Recomendaciones agrupadas por impacto: Alto, Medio, Bajo, Informativo.</summary>
    public IReadOnlyList<RecommendationGroup> Groups
    {
        get => _groups;
        private set
        {
            if (SetProperty(ref _groups, value))
            {
                OnPropertyChanged(nameof(HasGroups));
                OnPropertyChanged(nameof(ShowEmptyState));
            }
        }
    }

    /// <summary>True si hay algún grupo con recomendaciones.</summary>
    public bool HasGroups => Groups.Count > 0;

    /// <summary>True si el análisis terminó sin resultados ni errores.</summary>
    public bool ShowEmptyState => _hasAnalyzed && !IsLoading && !HasError && Groups.Count == 0;

    /// <summary>Vuelve a analizar el equipo (botón "Analizar de nuevo").</summary>
    public AsyncRelayCommand AnalyzeCommand { get; }

    // -----------------------------------------------------------------
    // Ciclo de vida
    // -----------------------------------------------------------------

    /// <summary>
    /// Analiza al entrar en la página, una sola vez. Si ya hay resultados o un
    /// análisis está en curso, no repite el trabajo de ~1 segundo.
    /// </summary>
    public Task LoadAsync()
    {
        if (_hasAnalyzed || IsLoading)
        {
            return Task.CompletedTask;
        }

        return AnalyzeAsync(refresh: false);
    }

    /// <summary>F5: repite el análisis con los hechos actuales.</summary>
    public override Task RefreshAsync() => AnalyzeAsync(refresh: true);

    private async Task AnalyzeAsync(bool refresh)
    {
        if (IsLoading)
        {
            return;
        }

        IsLoading = true;
        ErrorText = null;
        StatusText = "Analizando el equipo…";

        try
        {
            var (collection, recommendations) = await Task.Run(() =>
                {
                    var facts = _collectFacts(refresh);
                    return (Facts: facts, Recommendations: _evaluate(facts.Facts));
                })
                .ConfigureAwait(true);

            Apply(collection, recommendations);

            _hasAnalyzed = true;
            StatusText =
                CountText(recommendations.Count) + " · analizado a las " +
                DateTime.Now.ToString("HH:mm:ss", CultureInfo.CurrentCulture);
        }
        catch (Exception ex)
        {
            // Frontera de la interfaz: un fallo del colector o del motor deja
            // el mensaje visible, pero no rompe la página.
            ErrorText = "No se pudo completar el análisis: " + ex.Message;
            StatusText = "Análisis incompleto";
        }
        finally
        {
            IsLoading = false;
            OnPropertyChanged(nameof(ShowEmptyState));
        }
    }

    private void Apply(FactsCollection collection, IReadOnlyList<Recommendation> recommendations)
    {
        UnavailableText = BuildUnavailableText(collection.Unavailable ?? Array.Empty<string>());
        Groups = BuildGroups(recommendations);
    }

    private IReadOnlyList<RecommendationGroup> BuildGroups(IReadOnlyList<Recommendation> recommendations)
    {
        var groups = new List<RecommendationGroup>();

        // El motor ya ordena por impacto y luego por Id; los grupos mantienen
        // ese mismo orden de presentación.
        foreach (var impact in new[]
                 {
                     RecommendationImpact.High,
                     RecommendationImpact.Medium,
                     RecommendationImpact.Low,
                     RecommendationImpact.Info,
                 })
        {
            var items = recommendations
                .Where(recommendation => recommendation.Impact == impact)
                .Select(CreateCard)
                .ToArray();

            if (items.Length > 0)
            {
                groups.Add(new RecommendationGroup(impact, TitleFor(impact), items));
            }
        }

        return groups;
    }

    private RecommendationCard CreateCard(Recommendation recommendation) =>
        new(recommendation, HandleAction, OpenUrl);

    // -----------------------------------------------------------------
    // Acciones
    // -----------------------------------------------------------------

    private void HandleAction(RecommendationCard card)
    {
        switch (card.ActionKind)
        {
            case RecommendationActionKind.OpenSettings:
            case RecommendationActionKind.OpenLink:
                OpenUrl(card.ActionTarget);
                break;

            case RecommendationActionKind.RunCleanup:
                if (_navigateTo is not null)
                {
                    // Navega de verdad a Limpiar sin preseleccionar grupos: la
                    // página Limpiar conserva sus propias reglas y estado.
                    card.ActionMessage = string.Empty;
                    _navigateTo(CleanupPageTitle);
                }
                else
                {
                    card.ActionMessage = "Hazlo desde la página Limpiar.";
                }

                break;

            case RecommendationActionKind.Inform:
            default:
                break;
        }
    }

    private void OpenUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return;
        }

        try
        {
            // UseShellExecute deja que Windows elija el navegador o abra la
            // página de Configuración. La app no descarga ni aplica nada.
            Process.Start(new ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true,
            });
        }
        catch (Exception ex)
        {
            AppendError("No se pudo abrir el destino: " + ex.Message);
        }
    }

    private void AppendError(string message)
    {
        ErrorText = string.IsNullOrWhiteSpace(ErrorText)
            ? message
            : ErrorText + " " + message;
    }

    // -----------------------------------------------------------------
    // Textos
    // -----------------------------------------------------------------

    private static string TitleFor(RecommendationImpact impact) => impact switch
    {
        RecommendationImpact.High => "Alto",
        RecommendationImpact.Medium => "Medio",
        RecommendationImpact.Low => "Bajo",
        RecommendationImpact.Info => "Informativo",
        _ => "Otros",
    };

    private static string CountText(int count) => count == 1
        ? "1 recomendación"
        : count + " recomendaciones";

    private static string BuildUnavailableText(IReadOnlyList<string> unavailable)
    {
        if (unavailable.Count == 0)
        {
            return string.Empty;
        }

        return "No se pudieron comprobar: " +
               string.Join(", ", unavailable.Select(LabelForFact)) + ".";
    }

    /// <summary>Nombre legible de los hechos de <see cref="FactNames"/>.</summary>
    private static string LabelForFact(string fact) => fact switch
    {
        FactNames.SystemDrive => "el espacio del disco del sistema",
        FactNames.TotalRamBytes => "la memoria RAM",
        FactNames.WindowsBuild => "la versión de Windows",
        FactNames.PendingReboot => "el reinicio pendiente",
        FactNames.GameMode => "el modo de juego",
        FactNames.Hags => "la programación de GPU",
        FactNames.PageFile => "el archivo de paginación",
        FactNames.StartupApps => "las aplicaciones de inicio",
        FactNames.VisualEffects => "los efectos visuales",
        FactNames.GpuDriver => "el driver de la GPU",
        FactNames.MissingRuntimes => "los runtimes instalados",
        FactNames.TempFiles => "los archivos temporales",
        FactNames.WindowsUpdate => "la actualización de Windows",
        _ => fact.Replace('_', ' '),
    };
}

/// <summary>
/// Un nivel de impacto con sus recomendaciones. Existe solo si tiene al menos
/// una tarjeta, de modo que la vista no pinta cabeceras vacías.
/// </summary>
public sealed class RecommendationGroup
{
    /// <summary>Crea el grupo con su impacto, título y tarjetas.</summary>
    public RecommendationGroup(
        RecommendationImpact impact,
        string title,
        IReadOnlyList<RecommendationCard> items)
    {
        Impact = impact;
        Title = title;
        Items = items;
        CountText = items.Count == 1
            ? "1 recomendación"
            : items.Count + " recomendaciones";
    }

    /// <summary>Nivel de impacto; la vista lo usa para elegir el color.</summary>
    public RecommendationImpact Impact { get; }

    /// <summary>Nombre visible del grupo: Alto, Medio, Bajo o Informativo.</summary>
    public string Title { get; }

    /// <summary>Tarjetas del grupo, en el orden que devolvió el motor.</summary>
    public IReadOnlyList<RecommendationCard> Items { get; }

    /// <summary>Etiqueta con el número de recomendaciones del grupo.</summary>
    public string CountText { get; }
}

/// <summary>
/// Tarjeta presentable de una <see cref="Recommendation"/>: textos ya
/// formateados y los dos comandos que puede ejecutar (acción y fuente).
/// </summary>
public sealed class RecommendationCard : ObservableObject
{
    private readonly Recommendation _recommendation;
    private string _actionMessage = string.Empty;

    /// <summary>
    /// Proyecta la recomendación. Los delegados son del ViewModel: la tarjeta
    /// no abre procesos ni conoce el shell de Windows.
    /// </summary>
    /// <param name="recommendation">Recomendación calculada por el motor.</param>
    /// <param name="onAction">Ejecuta la acción principal de la tarjeta.</param>
    /// <param name="openUrl">Abre una URL con el shell del sistema.</param>
    public RecommendationCard(
        Recommendation recommendation,
        Action<RecommendationCard> onAction,
        Action<string> openUrl)
    {
        ArgumentNullException.ThrowIfNull(recommendation);
        ArgumentNullException.ThrowIfNull(onAction);
        ArgumentNullException.ThrowIfNull(openUrl);

        _recommendation = recommendation;

        ActionCommand = new RelayCommand(() => onAction(this));
        OpenSourceCommand = new RelayCommand(() => openUrl(SourceUrl));
    }

    /// <summary>Identificador estable de la regla que generó la recomendación.</summary>
    public string Id => _recommendation.Id;

    /// <summary>Título corto de la recomendación.</summary>
    public string Title => _recommendation.Title;

    /// <summary>Motivo, sin promesas de rendimiento.</summary>
    public string Why => _recommendation.Why;

    /// <summary>Dato medido que respalda la recomendación.</summary>
    public string Evidence => _recommendation.Evidence;

    /// <summary>Riesgo con etiqueta legible ("Riesgo bajo", "Sin riesgo"…).</summary>
    public string RiskText => _recommendation.Risk switch
    {
        RecommendationRisk.None => "Sin riesgo",
        RecommendationRisk.Low => "Riesgo bajo",
        RecommendationRisk.Medium => "Riesgo medio",
        RecommendationRisk.High => "Riesgo alto",
        _ => "Riesgo desconocido",
    };

    /// <summary>Nivel de riesgo; la vista lo usa para elegir el color.</summary>
    public RecommendationRisk Risk => _recommendation.Risk;

    /// <summary>True si la recomendación se puede deshacer con facilidad.</summary>
    public bool IsReversible => _recommendation.IsReversible;

    /// <summary>Fuente oficial que respalda la regla.</summary>
    public string SourceUrl => _recommendation.SourceUrl;

    /// <summary>Tipo de acción que propone el motor.</summary>
    public RecommendationActionKind ActionKind => _recommendation.ActionKind;

    /// <summary>Destino de la acción (URI, enlace o identificador de limpieza).</summary>
    public string ActionTarget => _recommendation.ActionTarget;

    /// <summary>Texto del botón de acción según el destino.</summary>
    public string ActionText => _recommendation.ActionKind switch
    {
        RecommendationActionKind.OpenSettings => "Abrir Ajustes de Windows",
        RecommendationActionKind.OpenLink => IsDirectDownload(_recommendation.ActionTarget)
            ? "Descargar"
            : "Más información",
        RecommendationActionKind.RunCleanup => "Ir a Limpiar",
        _ => string.Empty,
    };

    /// <summary>True si la tarjeta lleva botón de acción (Inform no lo lleva).</summary>
    public bool HasAction => _recommendation.ActionKind != RecommendationActionKind.Inform;

    /// <summary>
    /// Mensaje en línea tras pulsar una acción que no se ejecuta desde aquí
    /// ("Hazlo desde la página Limpiar."). Vacío si no hay nada que decir.
    /// </summary>
    public string ActionMessage
    {
        get => _actionMessage;
        set
        {
            if (SetProperty(ref _actionMessage, value ?? string.Empty))
            {
                OnPropertyChanged(nameof(HasActionMessage));
            }
        }
    }

    /// <summary>True si hay un mensaje en línea que mostrar bajo el botón.</summary>
    public bool HasActionMessage => ActionMessage.Length > 0;

    /// <summary>Ejecuta la acción principal de la tarjeta.</summary>
    public RelayCommand ActionCommand { get; }

    /// <summary>Abre la fuente oficial en el navegador del sistema.</summary>
    public RelayCommand OpenSourceCommand { get; }

    private static bool IsDirectDownload(string target)
    {
        if (string.IsNullOrWhiteSpace(target))
        {
            return false;
        }

        var path = target.Split('?', '#')[0];
        return path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
               path.EndsWith(".msi", StringComparison.OrdinalIgnoreCase) ||
               path.EndsWith(".msix", StringComparison.OrdinalIgnoreCase);
    }
}
