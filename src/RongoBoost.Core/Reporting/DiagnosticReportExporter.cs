using System.Text;

namespace RongoBoost.Core.Reporting;

/// <summary>
/// Error controlado del exportador de informes: ruta no válida, destino que no
/// se puede escribir o nombre de archivo no permitido. El mensaje es apto
/// para mostrar al usuario.
/// </summary>
public sealed class DiagnosticReportException : Exception
{
    /// <summary>Crea el error con un mensaje claro.</summary>
    public DiagnosticReportException(string message)
        : base(message)
    {
    }

    /// <summary>Crea el error conservando la causa original.</summary>
    public DiagnosticReportException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// Resultado de generar el informe en memoria, listo para la vista previa de
/// la UI. Crear la vista previa no escribe nada en disco ni accede a la red.
/// </summary>
public sealed class DiagnosticReportPreview
{
    private readonly DiagnosticReportDocument _document;

    internal DiagnosticReportPreview(
        DiagnosticReportDocument document,
        string html,
        string json,
        string suggestedHtmlFileName,
        string suggestedJsonFileName)
    {
        _document = document;
        Html = html;
        Json = json;
        SuggestedHtmlFileName = suggestedHtmlFileName;
        SuggestedJsonFileName = suggestedJsonFileName;
    }

    /// <summary>Modelo versionado ya redactado que alimenta ambas salidas.</summary>
    public DiagnosticReportDocument Document => _document;

    /// <summary>HTML autocontenido del informe.</summary>
    public string Html { get; }

    /// <summary>JSON estructurado y versionado del informe.</summary>
    public string Json { get; }

    /// <summary>Nombre de archivo sugerido para el HTML (sin carpeta).</summary>
    public string SuggestedHtmlFileName { get; }

    /// <summary>Nombre de archivo sugerido para el JSON (sin carpeta).</summary>
    public string SuggestedJsonFileName { get; }
}

/// <summary>
/// Punto de entrada del exportador de informe diagnóstico.
///
/// Uso típico desde la UI:
/// <code>
/// var exporter = new DiagnosticReportExporter();
/// var preview = exporter.CreatePreview(input, options); // HTML + JSON, sin tocar disco
/// exporter.SaveHtml(preview, rutaHtml);
/// exporter.SaveJson(preview, rutaJson);
/// // o ambos: exporter.SaveBoth(preview, carpeta);
/// </code>
///
/// El informe es voluntario y local: no hay subida, telemetría ni red.
/// </summary>
public sealed class DiagnosticReportExporter
{
    /// <summary>
    /// Construye el documento, aplica privacidad y redacción, y devuelve la
    /// vista previa con HTML y JSON. No escribe archivos.
    /// </summary>
    public DiagnosticReportPreview CreatePreview(
        DiagnosticReportInput input,
        DiagnosticReportOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(input);

        var effective = options ?? DiagnosticReportOptions.Default;
        var document = DiagnosticReportBuilder.Build(input, effective);
        DiagnosticReportRedactor.RedactDocument(
            document,
            effective,
            input.MachineName,
            input.UserName,
            input.UserProfilePath);

        var json = DiagnosticReportJson.Serialize(document);
        var html = DiagnosticReportHtml.Render(document);
        var baseName = "RongoBoost-diagnostico-" + document.GeneratedAt.ToString(
            "yyyyMMdd-HHmmss",
            System.Globalization.CultureInfo.InvariantCulture);

        return new DiagnosticReportPreview(
            document,
            html,
            json,
            baseName + ".html",
            baseName + ".json");
    }

    /// <summary>
    /// Escribe el HTML en la ruta indicada con UTF-8 sin BOM, creando la
    /// carpeta si hace falta. Lanza <see cref="DiagnosticReportException"/> si
    /// la ruta no es válida o no se puede escribir.
    /// </summary>
    public void SaveHtml(DiagnosticReportPreview preview, string path)
    {
        ArgumentNullException.ThrowIfNull(preview);
        DiagnosticReportWriter.WriteText(path, preview.Html, "HTML");
    }

    /// <summary>
    /// Escribe el JSON en la ruta indicada con UTF-8 sin BOM, creando la
    /// carpeta si hace falta. Lanza <see cref="DiagnosticReportException"/> si
    /// la ruta no es válida o no se puede escribir.
    /// </summary>
    public void SaveJson(DiagnosticReportPreview preview, string path)
    {
        ArgumentNullException.ThrowIfNull(preview);
        DiagnosticReportWriter.WriteText(path, preview.Json, "JSON");
    }

    /// <summary>
    /// Guarda HTML y JSON en <paramref name="directory"/> con los nombres
    /// sugeridos (<see cref="DiagnosticReportPreview.SuggestedHtmlFileName"/> y
    /// <see cref="DiagnosticReportPreview.SuggestedJsonFileName"/>). Devuelve
    /// las rutas escritas: primero HTML, después JSON.
    /// </summary>
    public IReadOnlyList<string> SaveBoth(DiagnosticReportPreview preview, string directory)
    {
        ArgumentNullException.ThrowIfNull(preview);
        if (string.IsNullOrWhiteSpace(directory))
        {
            throw new DiagnosticReportException("La carpeta de destino del informe está vacía.");
        }

        string fullDirectory;
        try
        {
            fullDirectory = Path.GetFullPath(directory);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw new DiagnosticReportException($"La carpeta de destino no es válida: {directory}", ex);
        }

        var htmlPath = Path.Combine(fullDirectory, preview.SuggestedHtmlFileName);
        var jsonPath = Path.Combine(fullDirectory, preview.SuggestedJsonFileName);
        DiagnosticReportWriter.WriteText(htmlPath, preview.Html, "HTML");
        DiagnosticReportWriter.WriteText(jsonPath, preview.Json, "JSON");
        return new[] { htmlPath, jsonPath };
    }

    /// <summary>
    /// Guarda HTML y JSON en <paramref name="directory"/> usando
    /// <paramref name="baseFileName"/> como nombre base (sin separadores de
    /// ruta ni caracteres no válidos). Si el nombre ya termina en
    /// <c>.html</c> o <c>.json</c>, se quita antes de añadir la extensión.
    /// Devuelve las rutas escritas: primero HTML, después JSON.
    /// </summary>
    public IReadOnlyList<string> SaveBoth(
        DiagnosticReportPreview preview,
        string directory,
        string baseFileName)
    {
        ArgumentNullException.ThrowIfNull(preview);
        if (string.IsNullOrWhiteSpace(directory))
        {
            throw new DiagnosticReportException("La carpeta de destino del informe está vacía.");
        }

        if (string.IsNullOrWhiteSpace(baseFileName))
        {
            throw new DiagnosticReportException("El nombre base del informe está vacío.");
        }

        var name = baseFileName.Trim();
        if (name.EndsWith(".html", StringComparison.OrdinalIgnoreCase))
        {
            name = name[..^5];
        }
        else if (name.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
        {
            name = name[..^5];
        }

        if (name.Length == 0 || name is "." or ".." ||
            name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            name.Contains('\\') || name.Contains('/') ||
            name.EndsWith(' ') || name.EndsWith('.'))
        {
            throw new DiagnosticReportException(
                $"El nombre base del informe no es válido: {baseFileName}");
        }

        string fullDirectory;
        try
        {
            fullDirectory = Path.GetFullPath(directory);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw new DiagnosticReportException($"La carpeta de destino no es válida: {directory}", ex);
        }

        var htmlPath = Path.Combine(fullDirectory, name + ".html");
        var jsonPath = Path.Combine(fullDirectory, name + ".json");
        DiagnosticReportWriter.WriteText(htmlPath, preview.Html, "HTML");
        DiagnosticReportWriter.WriteText(jsonPath, preview.Json, "JSON");
        return new[] { htmlPath, jsonPath };
    }
}

/// <summary>
/// Escritura explícita de informes: UTF-8 sin BOM, volcado a un temporal en la
/// misma carpeta y movimiento atómico al destino. Si algo falla, se limpia el
/// temporal y se lanza <see cref="DiagnosticReportException"/>.
/// </summary>
internal static class DiagnosticReportWriter
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    public static void WriteText(string path, string content, string formatLabel)
    {
        ArgumentNullException.ThrowIfNull(content);

        if (string.IsNullOrWhiteSpace(path))
        {
            throw new DiagnosticReportException($"La ruta del informe {formatLabel} está vacía.");
        }

        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(path);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw new DiagnosticReportException(
                $"La ruta del informe {formatLabel} no es válida: {path}",
                ex);
        }

        var directory = Path.GetDirectoryName(fullPath);
        string? temporary = null;

        try
        {
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var targetDirectory = string.IsNullOrEmpty(directory)
                ? Directory.GetCurrentDirectory()
                : directory;
            temporary = Path.Combine(
                targetDirectory,
                ".rongoboost-report-" + Guid.NewGuid().ToString("N") + ".tmp");

            var bytes = Utf8NoBom.GetBytes(content);
            using (var stream = new FileStream(
                temporary,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(flushToDisk: true);
            }

            File.Move(temporary, fullPath, overwrite: true);
            temporary = null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException
                                       or ArgumentException or System.Security.SecurityException)
        {
            throw new DiagnosticReportException(
                $"No se pudo guardar el informe {formatLabel} en {fullPath}: {ex.Message}",
                ex);
        }
        finally
        {
            if (temporary is not null)
            {
                try
                {
                    if (File.Exists(temporary))
                    {
                        File.Delete(temporary);
                    }
                }
                catch (Exception)
                {
                    // Un temporal que no se puede borrar no invalida el error original.
                }
            }
        }
    }
}
