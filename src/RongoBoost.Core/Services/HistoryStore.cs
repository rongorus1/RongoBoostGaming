using System.Globalization;
using System.Text;

namespace RongoBoost.Core.Services;

/// <summary>
/// Una fila del historial de limpiezas. Es solo un dato para mostrar la
/// evolucion del espacio libre; no participa en ninguna decision.
/// </summary>
public sealed record HistoryEntry
{
    /// <summary>Momento local de la limpieza (se guarda con segundos).</summary>
    public DateTime Timestamp { get; init; } = DateTime.Now;

    /// <summary>True si fue una simulacion; false si se borro de verdad.</summary>
    public bool DryRun { get; init; }

    /// <summary>Espacio libre en el disco del sistema antes, en GB.</summary>
    public double FreeBeforeGb { get; init; }

    /// <summary>Espacio libre en el disco del sistema despues, en GB.</summary>
    public double FreeAfterGb { get; init; }

    /// <summary>Espacio liberado segun el informe, en GB.</summary>
    public double FreedGb { get; init; }

    /// <summary>Numero de grupos evaluados en la pasada.</summary>
    public int Groups { get; init; }
}

/// <summary>
/// Historial de limpiezas en CSV con cabecera fija:
/// <c>Fecha;Modo;LibreAntesGB;LibreDespuesGB;LiberadoGB;Grupos</c>.
///
/// - Separador ';' y cultura invariante: los decimales usan '.', asi el
///   archivo se lee igual en cualquier configuracion regional.
/// - La cabecera se escribe solo cuando el archivo no existe o esta vacio:
///   nunca se duplica.
/// - <see cref="Load"/> tolera lineas mal formadas (las omite) y no lanza si
///   el archivo no existe.
/// </summary>
public sealed class HistoryStore
{
    /// <summary>Cabecera exacta del CSV.</summary>
    public const string Header = "Fecha;Modo;LibreAntesGB;LibreDespuesGB;LiberadoGB;Grupos";

    private const string DateFormat = "yyyy-MM-dd HH:mm:ss";
    private const string RealMode = "Real";
    private const string DryRunMode = "Simulacion";

    private static readonly UTF8Encoding Utf8SinBom = new(encoderShouldEmitUTF8Identifier: false);
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    private readonly string _filePath;

    /// <summary>
    /// Crea el historial. Sin ruta usa
    /// <c>%LOCALAPPDATA%\RongoBoostApp\historial.csv</c>.
    /// </summary>
    public HistoryStore(string? filePath = null)
    {
        _filePath = string.IsNullOrWhiteSpace(filePath) ? DefaultPath : filePath!;
    }

    /// <summary>Ruta por defecto del historial.</summary>
    public static string DefaultPath => System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "RongoBoostApp",
        "historial.csv");

    /// <summary>Ruta completa del CSV (existe o no).</summary>
    public string FilePath => _filePath;

    /// <summary>
    /// Anade una entrada. Crea la carpeta y la cabecera si hacen falta. Lanza
    /// solo si el archivo no se puede escribir; el llamador decide si eso
    /// interrumpe la limpieza o no.
    /// </summary>
    public void Append(HistoryEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        var directory = System.IO.Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var needsHeader = !File.Exists(_filePath) || new FileInfo(_filePath).Length == 0;

        using var writer = new StreamWriter(
            new FileStream(_filePath, FileMode.Append, FileAccess.Write, FileShare.Read),
            Utf8SinBom);
        if (needsHeader)
        {
            writer.WriteLine(Header);
        }

        writer.WriteLine(Format(entry));
    }

    /// <summary>
    /// Lee las entradas del historial. Sin archivo devuelve una lista vacia;
    /// las lineas que no se pueden interpretar se omiten en silencio.
    /// </summary>
    public IReadOnlyList<HistoryEntry> Load()
    {
        if (!File.Exists(_filePath))
        {
            return Array.Empty<HistoryEntry>();
        }

        var entries = new List<HistoryEntry>();
        foreach (var line in File.ReadLines(_filePath, Encoding.UTF8))
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            var parts = line.Split(';');
            if (parts.Length < 6 || parts[0].Trim().Equals("Fecha", StringComparison.Ordinal))
            {
                continue;
            }

            if (!DateTime.TryParseExact(
                    parts[0].Trim(),
                    DateFormat,
                    Invariant,
                    DateTimeStyles.None,
                    out var timestamp))
            {
                continue;
            }

            if (!double.TryParse(parts[2], NumberStyles.Float, Invariant, out var before) ||
                !double.TryParse(parts[3], NumberStyles.Float, Invariant, out var after) ||
                !double.TryParse(parts[4], NumberStyles.Float, Invariant, out var freed) ||
                !int.TryParse(parts[5], NumberStyles.Integer, Invariant, out var groups))
            {
                continue;
            }

            entries.Add(new HistoryEntry
            {
                Timestamp = timestamp,
                DryRun = !parts[1].Trim().Equals(RealMode, StringComparison.OrdinalIgnoreCase),
                FreeBeforeGb = before,
                FreeAfterGb = after,
                FreedGb = freed,
                Groups = groups,
            });
        }

        return entries;
    }

    /// <summary>Una linea CSV con cultura invariante y decimales con '.'</summary>
    private static string Format(HistoryEntry entry)
    {
        return string.Join(
            ";",
            new[]
            {
                entry.Timestamp.ToString(DateFormat, Invariant),
                entry.DryRun ? DryRunMode : RealMode,
                Number(entry.FreeBeforeGb),
                Number(entry.FreeAfterGb),
                Number(entry.FreedGb),
                entry.Groups.ToString(Invariant),
            });
    }

    private static string Number(double value)
    {
        return Math.Round(value, 3).ToString("0.###", Invariant);
    }
}
