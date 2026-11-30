using System.Diagnostics;

namespace RongoBoost.Core.Recommendations;

/// <summary>
/// Resultado de medir una carpeta de temporales. <see cref="Completed"/> es
/// false cuando no se pudo recorrer entera (carpeta ausente, limite de tiempo o
/// de entradas): en ese caso el tamano no es fiable y el hecho queda no
/// disponible.
/// </summary>
public sealed record TempScanResult
{
    /// <summary>El recorrido termino dentro de los limites.</summary>
    public bool Completed { get; init; }

    /// <summary>Bytes sumados de los archivos leidos.</summary>
    public long Bytes { get; init; }

    /// <summary>Entradas (archivos y carpetas) visitadas.</summary>
    public int Entries { get; init; }

    /// <summary>Motivo del recorrido incompleto, si lo hubo.</summary>
    public string? Failure { get; init; }
}

/// <summary>Medidor de una carpeta de temporales. Costura para las pruebas.</summary>
public interface ITempFolderScanner
{
    /// <summary>Mide la carpeta. Nunca lanza: los fallos se informan en el resultado.</summary>
    TempScanResult Scan();
}

/// <summary>
/// Recorre una carpeta (por defecto <c>%TEMP%</c>) y suma el tamano de sus
/// archivos. Es solo lectura: no borra nada.
///
/// Tiene dos guardas para no bloquear el arranque del producto: un presupuesto
/// de tiempo y un limite de entradas. Si se agota cualquiera de las dos, el
/// recorrido se da por incompleto en lugar de devolver una cifra a medias.
///
/// Las carpetas o archivos ilegibles se omiten y el recorrido continua: el
/// total puede quedar corto, nunca largo, asi que no puede disparar una
/// recomendacion por exceso. Los puntos de reenganche (junctions) no se
/// siguen, para no medir el mismo arbol dos veces ni entrar en un bucle.
/// </summary>
public sealed class TempFolderScanner : ITempFolderScanner
{
    /// <summary>Presupuesto de tiempo por defecto para recorrer la carpeta.</summary>
    public static readonly TimeSpan DefaultTimeBudget = TimeSpan.FromSeconds(2);

    /// <summary>Limite de entradas visitadas por defecto.</summary>
    public const int DefaultMaxEntries = 20000;

    private readonly string _root;
    private readonly TimeSpan _timeBudget;
    private readonly int _maxEntries;

    /// <summary>
    /// Medidor de <c>%TEMP%</c> con los limites por defecto.
    /// </summary>
    public TempFolderScanner()
        : this(null, null, DefaultMaxEntries)
    {
    }

    /// <summary>
    /// Medidor con carpeta y limites explicitos. Un <paramref name="root"/>
    /// vacio usa <c>%TEMP%</c>; limites no positivos usan los valores por
    /// defecto.
    /// </summary>
    public TempFolderScanner(string? root, TimeSpan? timeBudget, int maxEntries = DefaultMaxEntries)
    {
        _root = string.IsNullOrWhiteSpace(root) ? ResolveTempFolder() : root;
        _timeBudget = timeBudget is { } budget && budget > TimeSpan.Zero ? budget : DefaultTimeBudget;
        _maxEntries = maxEntries > 0 ? maxEntries : DefaultMaxEntries;
    }

    /// <summary>Carpeta que se mide.</summary>
    public string Root => _root;

    /// <inheritdoc />
    public TempScanResult Scan()
    {
        try
        {
            if (!Directory.Exists(_root))
            {
                return Incomplete("la carpeta no existe", 0, 0);
            }

            var stopwatch = Stopwatch.StartNew();
            long bytes = 0;
            var entries = 0;
            var pending = new Stack<string>();
            pending.Push(_root);

            while (pending.Count > 0)
            {
                var folder = pending.Pop();

                foreach (var file in SafeGetFiles(folder))
                {
                    entries++;
                    if (LimitReached(stopwatch, entries, out var limit))
                    {
                        return Incomplete(limit, bytes, entries);
                    }

                    try
                    {
                        bytes += new FileInfo(file).Length;
                    }
                    catch (Exception)
                    {
                        // El archivo desaparecio entre la enumeracion y la medida.
                    }
                }

                foreach (var subfolder in SafeGetDirectories(folder))
                {
                    entries++;
                    if (LimitReached(stopwatch, entries, out var limit))
                    {
                        return Incomplete(limit, bytes, entries);
                    }

                    try
                    {
                        var attributes = File.GetAttributes(subfolder);
                        if ((attributes & FileAttributes.ReparsePoint) != 0)
                        {
                            continue;
                        }

                        pending.Push(subfolder);
                    }
                    catch (Exception)
                    {
                        // Subcarpeta desaparecida o sin permisos: se omite.
                    }
                }
            }

            return new TempScanResult { Completed = true, Bytes = bytes, Entries = entries };
        }
        catch (Exception exception)
        {
            return Incomplete(exception.Message, 0, 0);
        }
    }

    private bool LimitReached(Stopwatch stopwatch, int entries, out string reason)
    {
        if (entries > _maxEntries)
        {
            reason = "limite de entradas";
            return true;
        }

        if (stopwatch.Elapsed > _timeBudget)
        {
            reason = "tiempo agotado";
            return true;
        }

        reason = string.Empty;
        return false;
    }

    private static string[] SafeGetFiles(string folder)
    {
        try
        {
            return Directory.GetFiles(folder);
        }
        catch (Exception)
        {
            return Array.Empty<string>();
        }
    }

    private static string[] SafeGetDirectories(string folder)
    {
        try
        {
            return Directory.GetDirectories(folder);
        }
        catch (Exception)
        {
            return Array.Empty<string>();
        }
    }

    private static TempScanResult Incomplete(string reason, long bytes, int entries) =>
        new()
        {
            Completed = false,
            Bytes = bytes,
            Entries = entries,
            Failure = reason,
        };

    private static string ResolveTempFolder()
    {
        var temp = Environment.GetEnvironmentVariable("TEMP");
        if (string.IsNullOrWhiteSpace(temp))
        {
            temp = Path.GetTempPath();
        }

        return temp;
    }
}
