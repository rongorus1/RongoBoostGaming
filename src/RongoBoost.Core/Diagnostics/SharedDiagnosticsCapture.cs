using RongoBoost.Core.Recommendations;

namespace RongoBoost.Core.Diagnostics;

/// <summary>
/// Captura de diagnostico cacheada por sesion. Envuelve un
/// <see cref="ISystemDiagnostics"/> y ejecuta la captura real una sola vez
/// hasta que se pida un refresco explicito o se invalide.
///
/// La usan Inicio, Diagnostico y Recomendaciones a traves de
/// <see cref="SharedCaptureSession"/>: pnputil y dotnet no se lanzan de nuevo al
/// cambiar de pagina.
/// </summary>
public sealed class SharedDiagnosticsCapture : ISystemDiagnostics
{
    private readonly ISystemDiagnostics _source;
    private readonly object _gate = new();
    private DiagnosticsSnapshot? _snapshot;
    private int _version;
    private int _collectionCount;

    /// <summary>
    /// Crea la captura compartida. Sin fuente usa el diagnostico real del
    /// equipo; la captura no se ejecuta hasta que alguien la pide.
    /// </summary>
    public SharedDiagnosticsCapture(ISystemDiagnostics? source = null)
    {
        _source = source ?? new SystemDiagnostics();
    }

    /// <summary>Numero de capturas reales ejecutadas sobre la fuente.</summary>
    public int CollectionCount
    {
        get
        {
            lock (_gate)
            {
                return _collectionCount;
            }
        }
    }

    /// <summary>
    /// Version incremental de la captura. Cambia cada vez que se renueva o se
    /// invalida, para que los hechos derivados sepan que quedaron viejos.
    /// </summary>
    public int Version
    {
        get
        {
            lock (_gate)
            {
                return _version;
            }
        }
    }

    /// <inheritdoc />
    public DiagnosticsSnapshot Collect() => GetSnapshot(refresh: false);

    /// <summary>
    /// Devuelve la captura de la sesion. Con <paramref name="refresh"/> a true
    /// se fuerza una captura nueva aunque ya exista una cacheada.
    /// </summary>
    public DiagnosticsSnapshot GetSnapshot(bool refresh = false)
    {
        lock (_gate)
        {
            if (!refresh && _snapshot is not null)
            {
                return _snapshot;
            }

            var snapshot = _source.Collect();
            _snapshot = snapshot;
            _version++;
            _collectionCount++;
            return snapshot;
        }
    }

    /// <summary>Descarta la captura cacheada; la proxima peticion vuelve a medir.</summary>
    public void Invalidate()
    {
        lock (_gate)
        {
            _snapshot = null;
            _version++;
        }
    }
}

/// <summary>
/// Hechos de recomendaciones cacheados por sesion. Reutiliza el mismo
/// <see cref="SystemFactsCollector"/> y se invalida solo si cambia la version
/// de la captura de diagnostico compartida.
/// </summary>
public sealed class SharedFactsCapture
{
    private readonly SystemFactsCollector _collector;
    private readonly SharedDiagnosticsCapture? _diagnostics;
    private readonly object _gate = new();
    private FactsCollection? _facts;
    private int _factsVersion;
    private int _collectionCount;

    /// <summary>
    /// Crea la cache de hechos. Si se aporta la captura de diagnostico
    /// compartida, un refresco de hechos tambien renueva esa captura y los
    /// hechos recuerdan con que version se calcularon.
    /// </summary>
    public SharedFactsCapture(
        SystemFactsCollector collector,
        SharedDiagnosticsCapture? diagnostics = null)
    {
        ArgumentNullException.ThrowIfNull(collector);
        _collector = collector;
        _diagnostics = diagnostics;
    }

    /// <summary>Numero de recolecciones reales de hechos ejecutadas.</summary>
    public int CollectionCount
    {
        get
        {
            lock (_gate)
            {
                return _collectionCount;
            }
        }
    }

    /// <summary>
    /// Devuelve los hechos de la sesion. Con <paramref name="refresh"/> a true
    /// renueva la captura de diagnostico y vuelve a recolectar los hechos.
    /// </summary>
    public FactsCollection GetFacts(bool refresh = false)
    {
        lock (_gate)
        {
            if (refresh)
            {
                _diagnostics?.GetSnapshot(refresh: true);
            }

            var version = _diagnostics?.Version ?? 0;
            if (!refresh && _facts is not null && _factsVersion == version)
            {
                return _facts;
            }

            // Asegura que exista una captura de diagnostico antes de fijar la
            // version de partida: asi la primera recoleccion no se confunde con
            // un refresco concurrente.
            _diagnostics?.Collect();
            var versionBefore = _diagnostics?.Version ?? 0;

            var facts = _collector.Collect();
            var versionAfter = _diagnostics?.Version ?? 0;
            _collectionCount++;

            if (versionAfter == versionBefore)
            {
                _facts = facts;
                _factsVersion = versionBefore;
            }
            else
            {
                // Otro hilo renovo el diagnostico durante la recoleccion: estos
                // hechos pueden reflejar la version anterior, asi que no se
                // guardan como actuales. La siguiente peticion recalcula.
                _facts = null;
            }

            return facts;
        }
    }

    /// <summary>Olvida los hechos cacheados sin tocar la captura de diagnostico.</summary>
    public void Invalidate()
    {
        lock (_gate)
        {
            _facts = null;
        }
    }
}

/// <summary>
/// Punto de entrada unico de la captura compartida por sesion. Conserva el
/// diagnostico y los hechos que consumen Inicio, Diagnostico y Recomendaciones,
/// de modo que pnputil y dotnet solo se ejecutan cuando toca capturar o el
/// usuario pide refrescar.
/// </summary>
public sealed class SharedCaptureSession
{
    private readonly SharedDiagnosticsCapture _diagnostics;
    private readonly SharedFactsCapture _facts;

    /// <summary>
    /// Crea la sesion de captura. Sin fuente usa <see cref="SystemDiagnostics"/>;
    /// sin fabrica de hechos usa <see cref="SystemFactsCollector"/> conectado a la
    /// misma captura de diagnostico.
    /// </summary>
    public SharedCaptureSession(
        ISystemDiagnostics? source = null,
        Func<ISystemDiagnostics, SystemFactsCollector>? factsFactory = null)
    {
        _diagnostics = new SharedDiagnosticsCapture(source);
        var collector = factsFactory is not null
            ? factsFactory(_diagnostics)
            : new SystemFactsCollector(diagnostics: _diagnostics);
        ArgumentNullException.ThrowIfNull(collector);
        _facts = new SharedFactsCapture(collector, _diagnostics);
    }

    /// <summary>Captura de diagnostico compartida.</summary>
    public SharedDiagnosticsCapture Diagnostics => _diagnostics;

    /// <summary>Cache de hechos derivados de la misma sesion.</summary>
    public SharedFactsCapture Facts => _facts;

    /// <summary>Devuelve el diagnostico de la sesion; con refresco vuelve a medir.</summary>
    public DiagnosticsSnapshot GetDiagnostics(bool refresh = false) =>
        _diagnostics.GetSnapshot(refresh);

    /// <summary>Devuelve los hechos de la sesion; con refresco vuelve a medir.</summary>
    public FactsCollection GetFacts(bool refresh = false) =>
        _facts.GetFacts(refresh);

    /// <summary>Descarta todo lo cacheado en la sesion.</summary>
    public void Invalidate()
    {
        _facts.Invalidate();
        _diagnostics.Invalidate();
    }
}
