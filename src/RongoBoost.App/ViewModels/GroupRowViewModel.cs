using System.Windows;
using System.Windows.Media;
using RongoBoost.App.Mvvm;
using RongoBoost.App.Services;
using RongoBoost.Core.Models;
using RongoBoost.Core.Services;

namespace RongoBoost.App.ViewModels;

/// <summary>
/// Una fila de la tabla de grupos de la pagina Limpiar: combina la definicion
/// del catalogo (nombre, riesgo, estado inicial) con lo medido por el analisis
/// (tamano, archivos, ejemplos) y guarda la decision del usuario.
///
/// Es solo presentacion: no mide ni decide. El plan se construye en
/// <see cref="LimpiarViewModel"/> a partir de <see cref="Id"/>.
/// </summary>
public sealed class GroupRowViewModel : ObservableObject
{
    private bool _isSelected;

    /// <summary>
    /// Crea la fila con la definicion del catalogo y su medicion. El estado
    /// inicial de la casilla sale de <see cref="GroupDefaultState"/>: solo los
    /// grupos "On" llegan marcados y los bloqueados nunca son seleccionables.
    /// </summary>
    public GroupRowViewModel(GroupDefinition definition, GroupScanResult scan)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(scan);

        Id = definition.Id;
        Name = definition.Name;
        Risk = definition.Risk;
        RiskLabel = LabelFor(definition.Risk);
        RiskBrush = BrushFor(definition.Risk);
        DefaultState = definition.DefaultState;
        IsSelectable = definition.DefaultState != GroupDefaultState.Blocked;
        IsSelected = IsSelectable && definition.DefaultState == GroupDefaultState.On;
        SizeBytes = scan.SizeBytes;
        FileCount = scan.FileCount;
        Entries = scan.Entries ?? Array.Empty<ScanEntry>();
        StatusText = DescribeStatus(definition, scan);
        Warning = DescribeWarning(definition, scan);
    }

    /// <summary>Identificador del grupo en el catalogo.</summary>
    public string Id { get; }

    /// <summary>Nombre visible del grupo.</summary>
    public string Name { get; }

    /// <summary>Nivel de riesgo declarado por el catalogo.</summary>
    public RiskLevel Risk { get; }

    /// <summary>Etiqueta corta del riesgo: Seguro, Medio, Importante o Trabajo.</summary>
    public string RiskLabel { get; }

    /// <summary>Color del riesgo segun el tema (badge de la tabla).</summary>
    public Brush RiskBrush { get; }

    /// <summary>Estado inicial declarado por el catalogo.</summary>
    public GroupDefaultState DefaultState { get; }

    /// <summary>True si el usuario puede marcar la fila (los bloqueados, no).</summary>
    public bool IsSelectable { get; }

    /// <summary>True si el usuario incluyo el grupo en la seleccion.</summary>
    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (!IsSelectable)
            {
                // Un grupo protegido o bloqueado nunca entra en la seleccion,
                // aunque un enlace intente marcarlo.
                value = false;
            }

            SetProperty(ref _isSelected, value);
        }
    }

    /// <summary>Espacio medido del grupo, en bytes.</summary>
    public long SizeBytes { get; }

    /// <summary>Tamano legible ("48,3 MB", "1,2 GB").</summary>
    public string SizeText => SizeFormatter.Format(SizeBytes);

    /// <summary>Archivos contados por el analisis.</summary>
    public int FileCount { get; }

    /// <summary>
    /// Primeros N elementos medidos, en orden de tamano descendente. Es lo que
    /// se muestra en el panel de detalle; nunca se usa para borrar.
    /// </summary>
    public IReadOnlyList<ScanEntry> Entries { get; }

    /// <summary>Aviso del catalogo (antiguedad minima, regeneracion...).</summary>
    public string Warning { get; }

    /// <summary>
    /// Estado para la tabla: "ON por defecto", "OFF por defecto", "PROTEGIDO"
    /// o el motivo por el que no se pudo medir.
    /// </summary>
    public string StatusText { get; }

    private static string DescribeStatus(GroupDefinition definition, GroupScanResult scan)
    {
        if (definition.DefaultState == GroupDefaultState.Blocked)
        {
            return "PROTEGIDO";
        }

        return scan.SkippedReason switch
        {
            ScanSkipReasons.NotDetected => "No instalado",
            ScanSkipReasons.ConditionNotMet => "No aplica",
            ScanSkipReasons.AccessDenied => "Acceso denegado",
            ScanSkipReasons.NotFound => "Nada que medir",
            ScanSkipReasons.NoEntries => "Sin rutas",
            _ => scan.ProcessRunning
                ? "Proceso abierto"
                : definition.DefaultState == GroupDefaultState.On
                    ? "ON por defecto"
                    : "OFF por defecto",
        };
    }

    private static string DescribeWarning(GroupDefinition definition, GroupScanResult scan)
    {
        var parts = new List<string>(2);
        if (!string.IsNullOrWhiteSpace(definition.Warning))
        {
            parts.Add(definition.Warning!.Trim());
        }

        if (scan.ProcessRunning && !string.IsNullOrWhiteSpace(definition.RequiresProcess))
        {
            parts.Add($"Cierra {definition.RequiresProcess!.Trim()} antes de limpiar");
        }

        return string.Join(" · ", parts);
    }

    private static string LabelFor(RiskLevel risk)
    {
        return risk switch
        {
            RiskLevel.Safe => "Seguro",
            RiskLevel.Medium => "Medio",
            RiskLevel.Important => "Importante",
            RiskLevel.Work => "Trabajo",
            _ => risk.ToString(),
        };
    }

    /// <summary>
    /// Color del badge segun el tema. Si no hay aplicacion WPF (pruebas), se
    /// devuelve un gris neutro en vez de fallar.
    /// </summary>
    private static Brush BrushFor(RiskLevel risk)
    {
        var key = risk switch
        {
            RiskLevel.Safe => "Brush.Accent",
            RiskLevel.Medium => "Brush.Cyan",
            RiskLevel.Important => "Brush.Warning",
            RiskLevel.Work => "Brush.Danger",
            _ => "Brush.TextSecondary",
        };

        return Application.Current?.TryFindResource(key) as Brush ?? Brushes.Gray;
    }
}
