namespace RongoBoost.Core.Health;

/// <summary>
/// Convierte un flujo de caracteres en lineas legibles. Windows escribe de
/// tres maneras distintas y las tres deben entenderse:
/// <list type="bullet">
///   <item><c>\r\n</c>: lineas normales.</item>
///   <item><c>\n</c>: tuberias y algunas herramientas.</item>
///   <item><c>\r</c>: progreso que se reescribe en la misma linea (SFC).</item>
/// </list>
/// Un <c>\r</c> cierra la linea de inmediato: el usuario ve cada avance en
/// lugar de una sola linea gigante al final. Los <c>\r\n</c> partidos entre dos
/// lecturas no generan una linea vacia.
///
/// Es una pieza pura (sin procesos ni E/S): se puede probar directamente.
/// </summary>
public sealed class HealthLineSplitter
{
    /// <summary>Longitud maxima de una linea; lo demas se recorta.</summary>
    public const int MaxLineLength = 2000;

    private readonly System.Text.StringBuilder _buffer = new();
    private bool _pendingCarriageReturn;
    private bool _truncated;

    /// <summary>
    /// Procesa un fragmento y devuelve las lineas que quedaron completas. Un
    /// fragmento puede cerrar varias lineas o dejar una a medias.
    /// </summary>
    public IReadOnlyList<string> Push(string? chunk)
    {
        if (string.IsNullOrEmpty(chunk))
        {
            return Array.Empty<string>();
        }

        var lines = new List<string>();
        foreach (var character in chunk)
        {
            if (character == '\r')
            {
                Emit(lines);
                _pendingCarriageReturn = true;
                continue;
            }

            if (character == '\n')
            {
                if (_pendingCarriageReturn)
                {
                    // Ya se emitio en el '\r'; el '\n' solo completa el par.
                    _pendingCarriageReturn = false;
                    continue;
                }

                Emit(lines);
                continue;
            }

            _pendingCarriageReturn = false;

            // Retroceso usado por las barras de progreso: no aporta texto.
            if (character == '\b')
            {
                continue;
            }

            if (_buffer.Length < MaxLineLength)
            {
                _buffer.Append(character);
            }
            else
            {
                _truncated = true;
            }
        }

        return lines;
    }

    /// <summary>
    /// Devuelve la linea que quedo sin terminador (o cadena vacia). Se usa al
    /// cerrar el flujo para no perder el ultimo avance.
    /// </summary>
    public string Flush()
    {
        var lines = new List<string>();
        Emit(lines);
        return lines.Count == 0 ? string.Empty : lines[lines.Count - 1];
    }

    private void Emit(List<string> lines)
    {
        var text = _buffer.ToString().TrimEnd();
        _buffer.Clear();
        if (_truncated)
        {
            text += "...";
            _truncated = false;
        }

        _pendingCarriageReturn = false;
        if (text.Length == 0)
        {
            return;
        }

        lines.Add(text);
    }
}
