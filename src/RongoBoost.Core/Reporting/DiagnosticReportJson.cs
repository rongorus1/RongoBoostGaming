using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;

namespace RongoBoost.Core.Reporting;

/// <summary>
/// Serializa el modelo del informe a JSON estructurado y versionado
/// (<c>schemaVersion</c>). Usa nombres en camelCase, cultura invariante y
/// omite las secciones desactivadas (propiedades nulas). El codificador deja
/// los acentos legibles pero mantiene escapados los caracteres sensibles de
/// HTML por defensa en profundidad.
/// </summary>
public static class DiagnosticReportJson
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
    };

    /// <summary>Devuelve el JSON del documento (UTF-16 en memoria, sin BOM).</summary>
    public static string Serialize(DiagnosticReportDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return JsonSerializer.Serialize(document, Options);
    }
}
