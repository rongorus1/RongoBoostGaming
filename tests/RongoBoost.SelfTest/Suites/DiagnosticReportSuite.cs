using System.Globalization;
using System.Text;
using System.Text.Json;
using RongoBoost.Core.Diagnostics;
using RongoBoost.Core.Health;
using RongoBoost.Core.Models;
using RongoBoost.Core.Recommendations;
using RongoBoost.Core.Reporting;
using RongoBoost.Core.Services;

namespace RongoBoost.SelfTest;

/// <summary>
/// Suite del exportador de informe diagnóstico HTML/JSON (RB-T4).
///
/// Es completamente hermética: construye un modelo de ejemplo con valores
/// fijos (equipo, usuario, perfil, fechas) y usa una carpeta temporal propia
/// para las pruebas de escritura, que se borra siempre al terminar. No lee el
/// registro, no consulta la red y no usa los datos reales del equipo.
/// </summary>
[SelfTestSuite]
internal static class DiagnosticReportSuite
{
    private const long Gib = 1024L * 1024 * 1024;
    private const string Machine = "PC-CASA-77";
    private const string User = "MariaGarcia";
    private const string Profile = @"C:\Users\MariaGarcia";
    private const string ScriptPayload = "<script>alert('x')</script>";
    private const string ImgPayload = "<img src=x onerror=alert(1)>";
    private const string IframePayload = "<iframe src=\"https://ejemplo.invalid\"></iframe>";

    private static readonly DateTimeOffset FixedNow =
        new(2026, 12, 16, 9, 30, 45, TimeSpan.FromHours(-3));

    private static readonly DateTimeOffset DriverDate =
        new(2024, 3, 15, 0, 0, 0, TimeSpan.FromHours(-3));

    public static void Run(Action<string, bool, string?> check)
    {
        ArgumentNullException.ThrowIfNull(check);

        HtmlEscaping(check);
        JsonStructure(check);
        PrivacyRedaction(check);
        SectionOptions(check);
        CultureAndDates(check);
        PreviewAndWriting(check);
        DefaultsAndFactory(check);
        MissingDataAndMeasuredDefaults(check);
    }

    // -----------------------------------------------------------------
    // HTML: autocontenido y escapado
    // -----------------------------------------------------------------
    private static void HtmlEscaping(Action<string, bool, string?> check)
    {
        var exporter = new DiagnosticReportExporter();
        var preview = exporter.CreatePreview(Input(), AllSections());
        var html = preview.Html;

        check(
            "report: HTML es un documento completo con charset UTF-8 e idioma",
            html.StartsWith("<!DOCTYPE html>", StringComparison.Ordinal) &&
            html.Contains("<html lang=\"es\">", StringComparison.Ordinal) &&
            html.Contains("<meta charset=\"utf-8\">", StringComparison.Ordinal) &&
            html.Contains("</html>", StringComparison.Ordinal),
            html[..Math.Min(120, html.Length)]);

        var lower = html.ToLowerInvariant();
        check(
            "report: HTML no incluye scripts, iframes, imágenes ni recursos externos",
            !lower.Contains("<script") &&
            !lower.Contains("<iframe") &&
            !lower.Contains("<img") &&
            !lower.Contains("<link") &&
            !lower.Contains("href=") &&
            !lower.Contains("@import") &&
            !lower.Contains("url("),
            "Se encontró una etiqueta o recurso no permitido.");

        check(
            "report: HTML incluye CSS en línea y no tiene hojas externas",
            html.Contains("<style>", StringComparison.Ordinal) &&
            html.Contains("</style>", StringComparison.Ordinal),
            "Falta el bloque <style>.");

        check(
            "report: los datos con etiquetas se escapan en el HTML",
            html.Contains("GPU &lt;script&gt;alert(&#39;x&#39;)&lt;/script&gt;", StringComparison.Ordinal) &&
            html.Contains("&lt;img src=x onerror=alert(1)&gt;", StringComparison.Ordinal) &&
            html.Contains("&lt;iframe src=&quot;https://ejemplo.invalid&quot;&gt;&lt;/iframe&gt;", StringComparison.Ordinal) &&
            html.Contains("TUF &amp; Co &lt;X&gt;", StringComparison.Ordinal) &&
            !html.Contains("<img ", StringComparison.Ordinal) &&
            !html.Contains("<iframe ", StringComparison.Ordinal) &&
            !html.Contains("<script", StringComparison.Ordinal) &&
            !html.Contains(ImgPayload, StringComparison.Ordinal) &&
            !html.Contains(IframePayload, StringComparison.Ordinal),
            "Algún dato sensible a HTML quedó sin escapar.");

        var json = preview.Json;
        check(
            "report: el JSON no contiene etiquetas HTML en crudo",
            !json.Contains("<script", StringComparison.OrdinalIgnoreCase) &&
            !json.Contains("<img", StringComparison.OrdinalIgnoreCase),
            "El codificador JSON dejó pasar '<' sin escapar.");

        using var parsed = JsonDocument.Parse(json);
        var root = parsed.RootElement;
        var driverName = root.GetProperty("driversToReview")[0].GetProperty("name").GetString();
        var recTitle = root.GetProperty("recommendations")[0].GetProperty("title").GetString();
        var warning = root.GetProperty("warnings")[0].GetString();
        var healthLine = root.GetProperty("health")[0].GetProperty("lines")[1].GetString();
        check(
            "report: el JSON conserva el texto original tras desescapar",
            driverName == "GPU " + ScriptPayload &&
            recTitle == "Activa HAGS " + ImgPayload &&
            warning == "Aviso con \"comillas\" y " + ScriptPayload + " " + IframePayload &&
            healthLine == @"%USERPROFILE%\Desktop\informe.txt <b>ok</b>",
            $"driver={driverName} | rec={recTitle} | warning={warning} | line={healthLine}");
    }

    // -----------------------------------------------------------------
    // JSON: validez y estructura versionada
    // -----------------------------------------------------------------
    private static void JsonStructure(Action<string, bool, string?> check)
    {
        var exporter = new DiagnosticReportExporter();
        var preview = exporter.CreatePreview(Input(), AllSections());
        var json = preview.Json;

        JsonDocument parsed;
        try
        {
            parsed = JsonDocument.Parse(json);
        }
        catch (JsonException ex)
        {
            check("report: el JSON es válido", false, ex.Message);
            return;
        }

        using (parsed)
        {
            var root = parsed.RootElement;
            check(
                "report: JSON válido con cabecera versionada",
                root.ValueKind == JsonValueKind.Object &&
                root.GetProperty("schemaVersion").GetInt32() == 1 &&
                root.GetProperty("generator").GetString() == "RongoBoost" &&
                root.GetProperty("appVersion").GetString() == "1.9.1" &&
                root.GetProperty("generatedAt").GetDateTimeOffset() == FixedNow,
                json[..Math.Min(200, json.Length)]);

            var privacy = root.GetProperty("privacy");
            check(
                "report: JSON declara las banderas de privacidad",
                privacy.GetProperty("machineNameIncluded").GetBoolean() == false &&
                privacy.GetProperty("userNameIncluded").GetBoolean() == false &&
                privacy.GetProperty("personalPathsIncluded").GetBoolean() == false &&
                !root.TryGetProperty("machineName", out _) &&
                !root.TryGetProperty("userName", out _),
                "Las banderas de privacidad o la omisión de identidad no coinciden.");

            var system = root.GetProperty("system");
            check(
                "report: JSON incluye el sistema con cifras correctas",
                system.GetProperty("operatingSystem").GetString() == "Windows 11 Pro" &&
                system.GetProperty("osBuild").GetInt32() == 26100 &&
                system.GetProperty("isWindows11").GetBoolean() &&
                system.GetProperty("totalRamBytes").GetInt64() == 16 * Gib &&
                system.GetProperty("systemDriveFreeBytes").GetInt64() == 200 * Gib &&
                system.GetProperty("systemDriveTotalBytes").GetInt64() == 500 * Gib &&
                Math.Abs(system.GetProperty("freeSpacePercent").GetDouble() - 40) < 0.001 &&
                system.GetProperty("pendingReboot").GetBoolean() &&
                system.GetProperty("windowsUpdatePending").GetBoolean() &&
                system.GetProperty("gameModeEnabled").GetBoolean() &&
                system.GetProperty("hagsEnabled").GetBoolean() == false &&
                system.GetProperty("startupAppCount").GetInt32() == 5 &&
                system.GetProperty("gpuVendor").GetString() == "NVIDIA" &&
                system.GetProperty("gpuDriverAgeDays").GetInt32() == 120,
                system.GetRawText());

            var hardware = root.GetProperty("hardware");
            check(
                "report: JSON incluye hardware identificado",
                hardware.GetProperty("cpuName").GetString() == "AMD Ryzen 7 7800X3D" &&
                hardware.GetProperty("cpuVendor").GetString() == "AMD" &&
                hardware.GetProperty("cpuLogicalProcessors").GetInt32() == 16 &&
                hardware.GetProperty("cpuMhz").GetInt32() == 4200 &&
                hardware.GetProperty("chipsetFamily").GetString() == "AMD" &&
                hardware.GetProperty("boardManufacturer").GetString() == "ASUS" &&
                hardware.GetProperty("boardProduct").GetString() == "TUF & Co <X>" &&
                hardware.GetProperty("systemManufacturer").GetString() == "ASUS" &&
                hardware.GetProperty("systemModel").GetString() == "TUF" &&
                hardware.GetProperty("chassis").GetString() == "desktop" &&
                hardware.GetProperty("gpuName").GetString() == "NVIDIA GeForce RTX 5060" &&
                hardware.GetProperty("gpuVendor").GetString() == "NVIDIA",
                hardware.GetRawText());

            var diagnostics = root.GetProperty("diagnostics");
            var advice = root.GetProperty("advice");
            var reviews = root.GetProperty("driversToReview");
            check(
                "report: JSON incluye resumen y drivers a revisar",
                diagnostics.GetProperty("capturedAt").GetDateTimeOffset() == FixedNow.AddMinutes(-5) &&
                diagnostics.GetProperty("totalDriverCount").GetInt32() == 42 &&
                diagnostics.GetProperty("problemDeviceCount").GetInt32() == 1 &&
                diagnostics.GetProperty("problemDevicesAvailable").GetBoolean() &&
                advice.GetArrayLength() == 1 &&
                advice[0].GetProperty("component").GetString() == "GPU" &&
                advice[0].GetProperty("value").GetString() == "NVIDIA GeForce RTX <b>5060</b>" &&
                advice[0].GetProperty("sourceUrl").GetString() == "https://www.nvidia.com/en-us/drivers/" &&
                reviews.GetArrayLength() == 2 &&
                reviews[0].GetProperty("severity").GetString() == "critical" &&
                reviews[0].GetProperty("deviceClass").GetString() == "Display" &&
                reviews[0].GetProperty("provider").GetString() == "NVIDIA" &&
                reviews[0].GetProperty("version").GetString() == "566.03" &&
                reviews[0].GetProperty("date").GetDateTimeOffset() == DriverDate &&
                reviews[0].GetProperty("importance").GetString() == "critical" &&
                reviews[0].GetProperty("updateLabel").GetString() == "Descargar de NVIDIA" &&
                reviews[1].GetProperty("severity").GetString() == "medium",
                reviews.GetRawText());

            var runtimes = root.GetProperty("runtimes");
            check(
                "report: JSON incluye runtimes con estado",
                runtimes.GetArrayLength() == 2 &&
                runtimes[0].GetProperty("id").GetString() == "vcpp-x64" &&
                runtimes[0].GetProperty("name").GetString() == "Visual C++ 2015-2022 x64" &&
                runtimes[0].GetProperty("requiredForGaming").GetBoolean() &&
                runtimes[0].GetProperty("detected").GetBoolean() &&
                runtimes[0].GetProperty("version").GetString() == "v14.52.37029.00" &&
                runtimes[0].GetProperty("isOutdated").GetBoolean() == false &&
                runtimes[1].GetProperty("id").GetString() == "directx-legacy" &&
                runtimes[1].GetProperty("detected").GetBoolean() == false &&
                runtimes[1].GetProperty("isOutdated").GetBoolean() &&
                runtimes[1].GetProperty("downloadUrl").GetString() == "https://www.microsoft.com/directx",
                runtimes.GetRawText());

            var recommendations = root.GetProperty("recommendations");
            check(
                "report: JSON incluye recomendaciones con impacto y riesgo",
                recommendations.GetArrayLength() == 2 &&
                recommendations[0].GetProperty("id").GetString() == "hags" &&
                recommendations[0].GetProperty("impact").GetString() == "high" &&
                recommendations[0].GetProperty("risk").GetString() == "low" &&
                recommendations[0].GetProperty("isReversible").GetBoolean() &&
                recommendations[0].GetProperty("sourceUrl").GetString() == "https://learn.microsoft.com/gaming" &&
                recommendations[0].GetProperty("actionKind").GetString() == "openSettings" &&
                recommendations[0].GetProperty("actionTarget").GetString() == "ms-settings:display-advancedgraphics" &&
                recommendations[1].GetProperty("impact").GetString() == "medium" &&
                recommendations[1].GetProperty("risk").GetString() == "none" &&
                recommendations[1].GetProperty("actionKind").GetString() == "runCleanup",
                recommendations.GetRawText());

            var warnings = root.GetProperty("warnings");
            check(
                "report: JSON incluye avisos del usuario y notas del diagnóstico",
                warnings.GetArrayLength() == 4 &&
                warnings[1].GetString() == "El perfil %USERPROFILE%/Documents tiene archivos" &&
                warnings[3].GetString() == @"Nota: no se pudo leer %USERPROFILE%\AppData\Local\X",
                warnings.GetRawText());

            var history = root.GetProperty("history");
            var health = root.GetProperty("health");
            check(
                "report: JSON incluye historial y salud cuando se activan",
                history.GetArrayLength() == 2 &&
                history[0].GetProperty("dryRun").GetBoolean() &&
                Math.Abs(history[0].GetProperty("freeBeforeGb").GetDouble() - 100.25) < 0.001 &&
                Math.Abs(history[0].GetProperty("freeAfterGb").GetDouble() - 102.5) < 0.001 &&
                Math.Abs(history[0].GetProperty("freedGb").GetDouble() - 2.25) < 0.001 &&
                history[0].GetProperty("groups").GetInt32() == 8 &&
                history[1].GetProperty("dryRun").GetBoolean() == false &&
                health.GetArrayLength() == 1 &&
                health[0].GetProperty("commandId").GetString() == "sfc-scannow" &&
                health[0].GetProperty("title").GetString() == "SFC /SCANNOW" &&
                health[0].GetProperty("exitCode").GetInt32() == 0 &&
                health[0].GetProperty("timedOut").GetBoolean() == false &&
                health[0].GetProperty("requiresElevation").GetBoolean() == false &&
                health[0].GetProperty("durationMilliseconds").GetInt64() == 12345 &&
                health[0].GetProperty("finishedAtUtc").GetDateTimeOffset() == FixedNow.ToUniversalTime() &&
                health[0].GetProperty("lines").GetArrayLength() == 3,
                health.GetRawText());
        }

        check(
            "report: JSON no contiene documentos de historial ni salud por defecto",
            True(() =>
            {
                using var defaultParsed = JsonDocument.Parse(
                    exporter.CreatePreview(Input()).Json);
                return !defaultParsed.RootElement.TryGetProperty("history", out _) &&
                       !defaultParsed.RootElement.TryGetProperty("health", out _);
            }),
            "El informe por defecto incluyó historial o salud.");

        check(
            "report: nombres sugeridos coherentes con la fecha del informe",
            preview.SuggestedHtmlFileName == "RongoBoost-diagnostico-20261216-093045.html" &&
            preview.SuggestedJsonFileName == "RongoBoost-diagnostico-20261216-093045.json",
            $"{preview.SuggestedHtmlFileName} | {preview.SuggestedJsonFileName}");

        check(
            "report: el modelo de la vista previa corresponde al JSON",
            preview.Document.SchemaVersion == 1 &&
            preview.Document.AppVersion == "1.9.1" &&
            preview.Document.GeneratedAt == FixedNow &&
            preview.Document.System?.OperatingSystem == "Windows 11 Pro" &&
            preview.Document.Hardware?.CpuName == "AMD Ryzen 7 7800X3D" &&
            preview.Document.DriversToReview?.Count == 2 &&
            preview.Document.Runtimes?.Count == 2 &&
            preview.Document.Recommendations?.Count == 2,
            "El documento no refleja los datos de entrada.");
    }

    // -----------------------------------------------------------------
    // Privacidad y redacción recursiva
    // -----------------------------------------------------------------
    private static void PrivacyRedaction(Action<string, bool, string?> check)
    {
        var exporter = new DiagnosticReportExporter();
        var hidden = exporter.CreatePreview(Input(), AllSections());
        var hiddenHtml = hidden.Html;
        var hiddenJson = hidden.Json;
        var hiddenLowerHtml = hiddenHtml.ToLowerInvariant();
        var hiddenLowerJson = hiddenJson.ToLowerInvariant();

        check(
            "report: por defecto se ocultan usuario, equipo y rutas en HTML y JSON",
            !hiddenLowerHtml.Contains(User.ToLowerInvariant(), StringComparison.Ordinal) &&
            !hiddenLowerJson.Contains(User.ToLowerInvariant(), StringComparison.Ordinal) &&
            !hiddenLowerHtml.Contains(Machine.ToLowerInvariant(), StringComparison.Ordinal) &&
            !hiddenLowerJson.Contains(Machine.ToLowerInvariant(), StringComparison.Ordinal) &&
            !hiddenLowerHtml.Contains("c:\\users\\", StringComparison.Ordinal) &&
            !hiddenLowerJson.Contains("c:\\users\\", StringComparison.Ordinal) &&
            !hiddenLowerHtml.Contains("c:/users/", StringComparison.Ordinal) &&
            !hiddenLowerJson.Contains("c:/users/", StringComparison.Ordinal),
            "Se filtró un dato personal en la salida.");

        check(
            "report: los marcadores de redacción aparecen en HTML y JSON",
            hiddenHtml.Contains(DiagnosticReportRedactor.UserPlaceholder, StringComparison.Ordinal) &&
            hiddenHtml.Contains(DiagnosticReportRedactor.MachinePlaceholder, StringComparison.Ordinal) &&
            hiddenHtml.Contains(DiagnosticReportRedactor.PathPlaceholder, StringComparison.Ordinal) &&
            hiddenJson.Contains(DiagnosticReportRedactor.UserPlaceholder, StringComparison.Ordinal) &&
            hiddenJson.Contains(DiagnosticReportRedactor.MachinePlaceholder, StringComparison.Ordinal) &&
            hiddenJson.Contains(DiagnosticReportRedactor.PathPlaceholder, StringComparison.Ordinal),
            "Faltan marcadores de redacción.");

        var doc = hidden.Document;
        check(
            "report: el modelo redactado no conserva identidad ni rutas personales",
            doc.MachineName is null &&
            doc.UserName is null &&
            !doc.Privacy.MachineNameIncluded &&
            !doc.Privacy.UserNameIncluded &&
            !doc.Privacy.PersonalPathsIncluded &&
            doc.Warnings is not null &&
            doc.Warnings[1] == "El perfil %USERPROFILE%/Documents tiene archivos" &&
            doc.Warnings[2] == "Ancla: usuario [usuario] (minúsculas) y equipo [equipo]." &&
            doc.Warnings[3] == @"Nota: no se pudo leer %USERPROFILE%\AppData\Local\X" &&
            doc.Recommendations is not null &&
            doc.Recommendations[0].Why == "El usuario [usuario] tiene HAGS desactivado en [equipo]." &&
            doc.Recommendations[0].Evidence == @"Revisado %USERPROFILE%\AppData\Local\Temp" &&
            doc.Health is not null &&
            doc.Health[0].Lines[1] == @"%USERPROFILE%\Desktop\informe.txt <b>ok</b>" &&
            doc.Health[0].Lines[2] == "[usuario] en [equipo]",
            "La redacción no llegó a todos los campos anidados.");

        check(
            "report: la cabecera HTML indica que la identidad está oculta",
            hiddenHtml.Contains("Oculto por privacidad", StringComparison.Ordinal) &&
            hiddenHtml.Contains("se ocultan el nombre del equipo, el nombre de usuario y las rutas personales",
                StringComparison.Ordinal),
            "La cabecera no declara la privacidad aplicada.");

        // Todas las categorías visibles: no se redacta nada.
        var visibleOptions = new DiagnosticReportOptions
        {
            IncludeMachineName = true,
            IncludeUserName = true,
            IncludePersonalPaths = true,
            IncludeHistory = true,
            IncludeHealth = true,
        };
        var visible = exporter.CreatePreview(Input(), visibleOptions);
        check(
            "report: con privacidad desactivada se conservan los datos originales",
            visible.Html.Contains(Machine, StringComparison.Ordinal) &&
            visible.Html.Contains(User, StringComparison.Ordinal) &&
            visible.Html.Contains(Profile, StringComparison.Ordinal) &&
            visible.Json.Contains(Machine, StringComparison.Ordinal) &&
            visible.Json.Contains(User, StringComparison.Ordinal) &&
            visible.Document.MachineName == Machine &&
            visible.Document.UserName == User &&
            visible.Document.Privacy.MachineNameIncluded &&
            visible.Document.Privacy.UserNameIncluded &&
            visible.Document.Privacy.PersonalPathsIncluded &&
            visible.Document.Recommendations?[0].Why == "El usuario MariaGarcia tiene HAGS desactivado en PC-CASA-77." &&
            visible.Document.Health?[0].Lines[1] == @"C:\Users\MariaGarcia\Desktop\informe.txt <b>ok</b>",
            "Con las opciones activas se redactó de más.");

        // Categorías independientes: mostrar usuario no revela equipo ni rutas.
        var userOnly = exporter.CreatePreview(Input(), new DiagnosticReportOptions
        {
            IncludeUserName = true,
            IncludeHistory = true,
            IncludeHealth = true,
        });
        check(
            "report: mostrar usuario no revela equipo ni rutas personales",
            userOnly.Document.UserName == User &&
            userOnly.Document.MachineName is null &&
            userOnly.Html.Contains(User, StringComparison.Ordinal) &&
            !userOnly.Html.Contains(Machine, StringComparison.Ordinal) &&
            !userOnly.Html.Contains(Profile, StringComparison.Ordinal) &&
            userOnly.Document.Recommendations?[0].Evidence == @"Revisado %USERPROFILE%\AppData\Local\Temp" &&
            userOnly.Document.Health?[0].Lines[1] == @"%USERPROFILE%\Desktop\informe.txt <b>ok</b>",
            "La categoría de usuario arrastró otras categorías.");

        var machineOnly = exporter.CreatePreview(Input(), new DiagnosticReportOptions
        {
            IncludeMachineName = true,
            IncludeHistory = true,
            IncludeHealth = true,
        });
        check(
            "report: mostrar equipo no revela usuario ni rutas personales",
            machineOnly.Document.MachineName == Machine &&
            machineOnly.Document.UserName is null &&
            !machineOnly.Html.Contains(User, StringComparison.Ordinal) &&
            machineOnly.Document.Warnings?[2] == "Ancla: usuario [usuario] (minúsculas) y equipo PC-CASA-77.",
            "La categoría de equipo arrastró otras categorías.");

        // Redacciones concretas con variantes y límites de palabra/ruta.
        var hiddenOptions = DiagnosticReportOptions.Default;
        check(
            "report: redacción de rutas con barras, mayúsculas y prefijo \\\\?\\",
            DiagnosticReportRedactor.RedactText(
                @"Abrir C:\Users\MariaGarcia\AppData\Local\Temp\x.log", hiddenOptions, Machine, User, Profile)
                == @"Abrir %USERPROFILE%\AppData\Local\Temp\x.log" &&
            DiagnosticReportRedactor.RedactText(
                "Abrir c:/users/mariagarcia/AppData/Local/x.log", hiddenOptions, Machine, User, Profile)
                == "Abrir %USERPROFILE%/AppData/Local/x.log" &&
            DiagnosticReportRedactor.RedactText(
                @"\\?\C:\Users\MariaGarcia\Documentos\a.txt", hiddenOptions, Machine, User, Profile)
                == @"%USERPROFILE%\Documentos\a.txt" &&
            DiagnosticReportRedactor.RedactText(
                @"Perfil en C:\Users\MariaGarcia", hiddenOptions, Machine, User, Profile)
                == "Perfil en %USERPROFILE%",
            "Las variantes de ruta no se redactaron de forma consistente.");

        check(
            "report: redacción de otras carpetas de usuarios y límites de ruta",
            DiagnosticReportRedactor.RedactText(
                @"Otro perfil D:\Users\Otro.Usuario\Docs", hiddenOptions, Machine, User, Profile)
                == @"Otro perfil %USERPROFILE%\Docs" &&
            DiagnosticReportRedactor.RedactText(
                @"Ruta parecida C:\Users\MariaGarcia2\file.txt", hiddenOptions, Machine, User, Profile)
                == @"Ruta parecida %USERPROFILE%\file.txt" &&
            DiagnosticReportRedactor.RedactText(
                @"Perfil distinto D:\Perfiles\Ana2\base", hiddenOptions, Machine, "Ana", @"D:\Perfiles\Ana")
                == @"Perfil distinto D:\Perfiles\Ana2\base" &&
            DiagnosticReportRedactor.RedactText(
                @"Perfil D:\Perfiles\Ana\base", hiddenOptions, Machine, "Ana", @"D:\Perfiles\Ana")
                == @"Perfil %USERPROFILE%\base",
            "Los límites de ruta o las carpetas de otros usuarios fallaron.");

        check(
            "report: redacción de perfiles con espacios propios y ajenos",
            DiagnosticReportRedactor.RedactText(
                @"Abrir C:\Users\Juan Perez\Docs\a.txt", hiddenOptions, Machine, "Juan Perez", @"C:\Users\Juan Perez")
                == @"Abrir %USERPROFILE%\Docs\a.txt" &&
            DiagnosticReportRedactor.RedactText(
                "Abrir C:/Users/Juan Perez/Docs", hiddenOptions, Machine, "Juan Perez", @"C:\Users\Juan Perez")
                == "Abrir %USERPROFILE%/Docs" &&
            DiagnosticReportRedactor.RedactText(
                @"\\?\C:\Users\Juan Perez\Docs", hiddenOptions, Machine, "Juan Perez", @"C:\Users\Juan Perez")
                == @"%USERPROFILE%\Docs" &&
            DiagnosticReportRedactor.RedactText(
                @"Otro perfil D:\Users\John Doe\Docs\b.txt", hiddenOptions, Machine, "Juan Perez", @"C:\Users\Juan Perez")
                == @"Otro perfil %USERPROFILE%\Docs\b.txt" &&
            DiagnosticReportRedactor.RedactText(
                "Otro perfil d:/users/john doe/Docs", hiddenOptions, Machine, "Juan Perez", @"C:\Users\Juan Perez")
                == "Otro perfil %USERPROFILE%/Docs" &&
            DiagnosticReportRedactor.RedactText(
                @"\\?\D:\Users\John Doe\Docs", hiddenOptions, Machine, "Juan Perez", @"C:\Users\Juan Perez")
                == @"%USERPROFILE%\Docs" &&
            DiagnosticReportRedactor.RedactText(
                "Ruta \"C:\\Users\\John Doe\" y\nC:/Users/John Doe/Docs",
                hiddenOptions, Machine, "Juan Perez", @"C:\Users\Juan Perez")
                == "Ruta \"%USERPROFILE%\" y\n%USERPROFILE%/Docs" &&
            DiagnosticReportRedactor.RedactText(
                @"C:\Users\Juan Perez2\Docs", hiddenOptions, Machine, "Juan Perez", @"C:\Users\Juan Perez")
                == @"%USERPROFILE%\Docs",
            "Los perfiles con espacios no se redactaron completos o se cortaron en el espacio.");

        check(
            "report: redacción de usuario y equipo como palabras completas",
            DiagnosticReportRedactor.RedactText(
                "Equipo PC-CASA-77, usuario MariaGarcia y PC-CASA-77@correo",
                hiddenOptions, Machine, User, Profile)
                == "Equipo [equipo], usuario [usuario] y [equipo]@correo" &&
            DiagnosticReportRedactor.RedactText(
                "No tocar: MariaGarcia2, PC-CASA-770, PC-CASA-77X y XMariaGarcia",
                hiddenOptions, Machine, User, Profile)
                == "No tocar: MariaGarcia2, PC-CASA-770, PC-CASA-77X y XMariaGarcia" &&
            DiagnosticReportRedactor.RedactText(null, hiddenOptions, Machine, User, Profile) == string.Empty &&
            DiagnosticReportRedactor.RedactText(string.Empty, hiddenOptions, Machine, User, Profile) == string.Empty,
            "La sustitución de usuario/equipo no respetó los límites de palabra.");
    }

    // -----------------------------------------------------------------
    // Opciones de secciones
    // -----------------------------------------------------------------
    private static void SectionOptions(Action<string, bool, string?> check)
    {
        var exporter = new DiagnosticReportExporter();
        var input = Input();

        var allIds = new[] { "system", "hardware", "drivers", "runtimes", "recommendations", "warnings", "history", "health" };
        var allKeys = new[]
        {
            "system", "hardware", "diagnostics", "advice", "driversToReview",
            "runtimes", "recommendations", "warnings", "history", "health",
        };

        var allPreview = exporter.CreatePreview(input, AllSections());
        using (var allDoc = JsonDocument.Parse(allPreview.Json))
        {
            var missingKeys = allKeys
                .Where(key => !allDoc.RootElement.TryGetProperty(key, out _))
                .ToArray();
            var missingIds = allIds
                .Where(id => !allPreview.Html.Contains($"id=\"{id}\"", StringComparison.Ordinal))
                .ToArray();
            check(
                "report: con todas las opciones activas aparecen todas las secciones",
                missingKeys.Length == 0 && missingIds.Length == 0,
                $"faltan claves: {string.Join(",", missingKeys)} | faltan ids: {string.Join(",", missingIds)}");
        }

        var onlySystem = new DiagnosticReportOptions
        {
            IncludeSystemInfo = true,
            IncludeHardware = false,
            IncludeDrivers = false,
            IncludeRuntimes = false,
            IncludeRecommendations = false,
            IncludeWarnings = false,
            IncludeHistory = false,
            IncludeHealth = false,
        };
        var systemPreview = exporter.CreatePreview(input, onlySystem);
        var absentKeys = allKeys.Where(key => key != "system").ToArray();
        var absentIds = allIds.Where(id => id != "system").ToArray();
        using (var parsed = JsonDocument.Parse(systemPreview.Json))
        {
            var unexpectedKeys = absentKeys
                .Where(key => parsed.RootElement.TryGetProperty(key, out _))
                .ToArray();
            var unexpectedIds = absentIds
                .Where(id => systemPreview.Html.Contains($"id=\"{id}\"", StringComparison.Ordinal))
                .ToArray();
            check(
                "report: solo la sección de sistema deja fuera las demás en JSON y HTML",
                parsed.RootElement.TryGetProperty("system", out _) &&
                unexpectedKeys.Length == 0 &&
                unexpectedIds.Length == 0 &&
                systemPreview.Html.Contains("id=\"system\"", StringComparison.Ordinal),
                $"claves inesperadas: {string.Join(",", unexpectedKeys)} | ids inesperados: {string.Join(",", unexpectedIds)}");
        }

        // Cada sección se puede desactivar por separado sin afectar al resto.
        var toggles = new (string Name, string[] Keys, string[] Ids, DiagnosticReportOptions Options)[]
        {
            ("sistema", new[] { "system" }, new[] { "system" },
                new DiagnosticReportOptions { IncludeSystemInfo = false, IncludeHistory = true, IncludeHealth = true }),
            ("hardware", new[] { "hardware" }, new[] { "hardware" },
                new DiagnosticReportOptions { IncludeHardware = false, IncludeHistory = true, IncludeHealth = true }),
            ("drivers", new[] { "diagnostics", "advice", "driversToReview" }, new[] { "drivers" },
                new DiagnosticReportOptions { IncludeDrivers = false, IncludeHistory = true, IncludeHealth = true }),
            ("runtimes", new[] { "runtimes" }, new[] { "runtimes" },
                new DiagnosticReportOptions { IncludeRuntimes = false, IncludeHistory = true, IncludeHealth = true }),
            ("recomendaciones", new[] { "recommendations" }, new[] { "recommendations" },
                new DiagnosticReportOptions { IncludeRecommendations = false, IncludeHistory = true, IncludeHealth = true }),
            ("avisos", new[] { "warnings" }, new[] { "warnings" },
                new DiagnosticReportOptions { IncludeWarnings = false, IncludeHistory = true, IncludeHealth = true }),
            ("historial", new[] { "history" }, new[] { "history" },
                new DiagnosticReportOptions { IncludeHistory = false, IncludeHealth = true }),
            ("salud", new[] { "health" }, new[] { "health" },
                new DiagnosticReportOptions { IncludeHistory = true, IncludeHealth = false }),
        };

        foreach (var toggle in toggles)
        {
            var preview = exporter.CreatePreview(input, toggle.Options);
            using var parsed = JsonDocument.Parse(preview.Json);
            var leakedKeys = toggle.Keys.Where(key => parsed.RootElement.TryGetProperty(key, out _)).ToArray();
            var leakedIds = toggle.Ids
                .Where(id => preview.Html.Contains($"id=\"{id}\"", StringComparison.Ordinal))
                .ToArray();
            check(
                $"report: desactivar la sección de {toggle.Name} la omite en JSON y HTML",
                leakedKeys.Length == 0 && leakedIds.Length == 0,
                $"claves: {string.Join(",", leakedKeys)} | ids: {string.Join(",", leakedIds)}");
        }

        // Secciones activas pero sin datos: mensajes vacíos claros.
        var empty = exporter.CreatePreview(
            new DiagnosticReportInput
            {
                AppVersion = "1.9.1",
                GeneratedAt = FixedNow,
                Facts = new SystemFacts(),
                Diagnostics = new DiagnosticsSnapshot(),
                Recommendations = Array.Empty<Recommendation>(),
                Warnings = Array.Empty<string>(),
                History = Array.Empty<HistoryEntry>(),
                Health = Array.Empty<HealthResult>(),
            },
            AllSections());
        check(
            "report: las secciones vacías se muestran con texto claro y listas vacías en JSON",
            empty.Html.Contains("Sin recomendaciones.", StringComparison.Ordinal) &&
            empty.Html.Contains("Sin avisos.", StringComparison.Ordinal) &&
            empty.Html.Contains("Sin registros en el historial.", StringComparison.Ordinal) &&
            empty.Html.Contains("Sin resultados de salud.", StringComparison.Ordinal) &&
            empty.Html.Contains("No hay controladores marcados para revisar.", StringComparison.Ordinal) &&
            True(() =>
            {
                using var parsed = JsonDocument.Parse(empty.Json);
                return parsed.RootElement.GetProperty("recommendations").GetArrayLength() == 0 &&
                       parsed.RootElement.GetProperty("warnings").GetArrayLength() == 0 &&
                       parsed.RootElement.GetProperty("history").GetArrayLength() == 0 &&
                       parsed.RootElement.GetProperty("health").GetArrayLength() == 0 &&
                       parsed.RootElement.GetProperty("driversToReview").GetArrayLength() == 0 &&
                       parsed.RootElement.TryGetProperty("system", out _) &&
                       parsed.RootElement.TryGetProperty("hardware", out _);
            }),
            "Faltan mensajes de sección vacía o listas vacías.");
    }

    // -----------------------------------------------------------------
    // Cultura y fechas
    // -----------------------------------------------------------------
    private static void CultureAndDates(Action<string, bool, string?> check)
    {
        var exporter = new DiagnosticReportExporter();
        var originalCulture = CultureInfo.CurrentCulture;
        var originalUiCulture = CultureInfo.CurrentUICulture;

        DiagnosticReportPreview french;
        DiagnosticReportPreview german;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("fr-FR");
            CultureInfo.CurrentUICulture = new CultureInfo("fr-FR");
            french = exporter.CreatePreview(Input(), AllSections());

            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            CultureInfo.CurrentUICulture = new CultureInfo("de-DE");
            german = exporter.CreatePreview(Input(), AllSections());
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
            CultureInfo.CurrentUICulture = originalUiCulture;
        }

        check(
            "report: la salida no depende de la cultura del sistema",
            french.Html == german.Html && french.Json == german.Json,
            "El HTML o el JSON cambian entre fr-FR y de-DE.");

        check(
            "report: fechas del informe en formato ISO legible con zona",
            french.Html.Contains(
                "<time datetime=\"2026-12-16T09:30:45-03:00\">2026-12-16 09:30:45 -03:00</time>",
                StringComparison.Ordinal) &&
            french.Html.Contains("2026-12-15 18:05:00", StringComparison.Ordinal) &&
            french.Html.Contains("2024-03-15", StringComparison.Ordinal),
            "Las fechas no usan el formato invariante esperado.");

        check(
            "report: números en HTML con punto decimal y porcentaje",
            french.Html.Contains("(40 % libre)", StringComparison.Ordinal) &&
            french.Html.Contains("<td>2.25</td>", StringComparison.Ordinal) &&
            !french.Html.Contains("2,25", StringComparison.Ordinal) &&
            !french.Html.Contains("40,0", StringComparison.Ordinal),
            "Los números dependen de la cultura.");

        check(
            "report: fechas y números del JSON son invariantes",
            True(() =>
            {
                using var parsed = JsonDocument.Parse(french.Json);
                var root = parsed.RootElement;
                var historyTimestamp = root.GetProperty("history")[0].GetProperty("timestamp").GetString();
                return root.GetProperty("generatedAt").GetDateTimeOffset() == FixedNow &&
                       historyTimestamp is not null &&
                       historyTimestamp.StartsWith("2026-12-15T18:05:00", StringComparison.Ordinal) &&
                       Math.Abs(root.GetProperty("system").GetProperty("freeSpacePercent").GetDouble() - 40) < 0.001 &&
                       Math.Abs(root.GetProperty("history")[0].GetProperty("freedGb").GetDouble() - 2.25) < 0.001;
            }),
            "El JSON depende de la cultura o pierde la fecha.");
    }

    // -----------------------------------------------------------------
    // Vista previa y escritura explícita
    // -----------------------------------------------------------------
    private static void PreviewAndWriting(Action<string, bool, string?> check)
    {
        var root = Path.Combine(Path.GetTempPath(), "omega-report-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);

        try
        {
            var exporter = new DiagnosticReportExporter();
            var preview = exporter.CreatePreview(Input(), AllSections());

            check(
                "report: crear la vista previa no escribe archivos",
                Directory.GetFileSystemEntries(root).Length == 0 &&
                preview.Html.Length > 0 &&
                preview.Json.Length > 0,
                "La vista previa escribió en disco antes de guardar.");

            var htmlPath = Path.Combine(root, "sub", "informe.html");
            exporter.SaveHtml(preview, htmlPath);
            var htmlBytes = File.ReadAllBytes(htmlPath);
            var htmlText = Encoding.UTF8.GetString(htmlBytes);

            check(
                "report: HTML se guarda en UTF-8 sin BOM y conserva acentos",
                File.Exists(htmlPath) &&
                !(htmlBytes.Length >= 3 && htmlBytes[0] == 0xEF && htmlBytes[1] == 0xBB && htmlBytes[2] == 0xBF) &&
                htmlText == preview.Html &&
                htmlText.Contains("Informe de diagnóstico", StringComparison.Ordinal) &&
                htmlText.Contains("<meta charset=\"utf-8\">", StringComparison.Ordinal),
                $"bytes={htmlBytes.Length}");

            var jsonPath = Path.Combine(root, "sub", "informe.json");
            exporter.SaveJson(preview, jsonPath);
            var jsonBytes = File.ReadAllBytes(jsonPath);
            var jsonText = Encoding.UTF8.GetString(jsonBytes);
            var jsonValid = True(() =>
            {
                using var parsed = JsonDocument.Parse(jsonText);
                return parsed.RootElement.GetProperty("schemaVersion").GetInt32() == 1;
            });

            check(
                "report: JSON se guarda en UTF-8 sin BOM, es válido y conserva acentos",
                File.Exists(jsonPath) &&
                !(jsonBytes.Length >= 3 && jsonBytes[0] == 0xEF && jsonBytes[1] == 0xBB && jsonBytes[2] == 0xBF) &&
                jsonText == preview.Json &&
                jsonValid,
                $"bytes={jsonBytes.Length}");

            var bothPaths = exporter.SaveBoth(preview, root);
            check(
                "report: SaveBoth usa los nombres sugeridos y escribe ambos formatos",
                bothPaths.Count == 2 &&
                bothPaths[0] == Path.Combine(root, preview.SuggestedHtmlFileName) &&
                bothPaths[1] == Path.Combine(root, preview.SuggestedJsonFileName) &&
                File.Exists(bothPaths[0]) &&
                File.Exists(bothPaths[1]) &&
                File.ReadAllText(bothPaths[0], Encoding.UTF8) == preview.Html &&
                File.ReadAllText(bothPaths[1], Encoding.UTF8) == preview.Json,
                string.Join(" | ", bothPaths));

            var customPaths = exporter.SaveBoth(preview, Path.Combine(root, "otra"), "mi-informe.json");
            check(
                "report: SaveBoth con nombre base quita extensión previa y crea la carpeta",
                customPaths.Count == 2 &&
                Path.GetFileName(customPaths[0]) == "mi-informe.html" &&
                Path.GetFileName(customPaths[1]) == "mi-informe.json" &&
                File.Exists(customPaths[0]) &&
                File.Exists(customPaths[1]),
                string.Join(" | ", customPaths));

            var overwritePath = Path.Combine(root, "sobrescribir.html");
            File.WriteAllText(overwritePath, "contenido anterior");
            exporter.SaveHtml(preview, overwritePath);
            check(
                "report: guardar en una ruta existente la sobrescribe por completo",
                File.ReadAllText(overwritePath, Encoding.UTF8) == preview.Html,
                "No se sobrescribió el archivo existente.");

            var emptyPathThrew = ThrowsReportException(() => exporter.SaveHtml(preview, "   "));
            var directoryTargetThrew = ThrowsReportException(() =>
                exporter.SaveJson(preview, Path.Combine(root, "sub")));
            var badBaseNameThrew = ThrowsReportException(() =>
                exporter.SaveBoth(preview, root, "sub/informe"));
            var leftoverTemp = Directory
                .EnumerateFiles(root, "*", SearchOption.AllDirectories)
                .Any(path => path.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase));

            check(
                "report: errores de ruta o destino se informan con DiagnosticReportException",
                emptyPathThrew && directoryTargetThrew && badBaseNameThrew && !leftoverTemp,
                $"vacia={emptyPathThrew} directorio={directoryTargetThrew} nombre={badBaseNameThrew} temporal={leftoverTemp}");
        }
        finally
        {
            BorrarArbol(root);
        }

        check(
            "report: la carpeta temporal de la suite queda limpia",
            !Directory.Exists(root),
            root);
    }

    // -----------------------------------------------------------------
    // Entrada vacía y fábrica local
    // -----------------------------------------------------------------
    private static void DefaultsAndFactory(Action<string, bool, string?> check)
    {
        var exporter = new DiagnosticReportExporter();
        var minimal = exporter.CreatePreview(
            new DiagnosticReportInput { GeneratedAt = FixedNow },
            DiagnosticReportOptions.Default);

        check(
            "report: una entrada mínima produce HTML y JSON válidos sin inventar datos",
            minimal.Html.StartsWith("<!DOCTYPE html>", StringComparison.Ordinal) &&
            !minimal.Html.Contains("Windows 11", StringComparison.Ordinal) &&
            !minimal.Html.Contains("Game Mode", StringComparison.Ordinal) &&
            !minimal.Html.Contains("RAM total", StringComparison.Ordinal) &&
            !minimal.Html.Contains("0 B", StringComparison.Ordinal) &&
            !minimal.Html.Contains("id=\"system\"", StringComparison.Ordinal) &&
            !minimal.Html.Contains("id=\"hardware\"", StringComparison.Ordinal) &&
            !minimal.Html.Contains("id=\"drivers\"", StringComparison.Ordinal) &&
            !minimal.Html.Contains("id=\"runtimes\"", StringComparison.Ordinal) &&
            minimal.Html.Contains("Sin recomendaciones.", StringComparison.Ordinal) &&
            !minimal.Html.Contains("id=\"history\"", StringComparison.Ordinal) &&
            !minimal.Html.Contains("id=\"health\"", StringComparison.Ordinal) &&
            minimal.Document.System is null &&
            minimal.Document.Hardware is null &&
            minimal.Document.Diagnostics is null &&
            minimal.Document.Advice is null &&
            minimal.Document.DriversToReview is null &&
            minimal.Document.Runtimes is null &&
            True(() =>
            {
                using var parsed = JsonDocument.Parse(minimal.Json);
                var root = parsed.RootElement;
                return root.GetProperty("schemaVersion").GetInt32() == 1 &&
                       !string.IsNullOrWhiteSpace(root.GetProperty("appVersion").GetString()) &&
                       !root.TryGetProperty("system", out _) &&
                       !root.TryGetProperty("hardware", out _) &&
                       !root.TryGetProperty("diagnostics", out _) &&
                       !root.TryGetProperty("advice", out _) &&
                       !root.TryGetProperty("driversToReview", out _) &&
                       !root.TryGetProperty("runtimes", out _) &&
                       root.GetProperty("recommendations").GetArrayLength() == 0 &&
                       root.GetProperty("warnings").GetArrayLength() == 0 &&
                       !root.TryGetProperty("history", out _) &&
                       !root.TryGetProperty("health", out _);
            }),
            "La entrada mínima no genera un informe coherente.");

        var local = DiagnosticReportInput.FromLocal(generatedAt: FixedNow);
        check(
            "report: FromLocal rellena versión, identidad local y fecha",
            local.AppVersion == ReportVersionProbe() &&
            !string.IsNullOrWhiteSpace(local.MachineName) &&
            !string.IsNullOrWhiteSpace(local.UserName) &&
            !string.IsNullOrWhiteSpace(local.UserProfilePath) &&
            local.GeneratedAt == FixedNow &&
            local.Recommendations.Count == 0 &&
            local.Warnings.Count == 0,
            $"app={local.AppVersion} machine={local.MachineName} user={local.UserName}");
    }

    // -----------------------------------------------------------------
    // Disponibilidad: sin datos no se inventan false/0
    // -----------------------------------------------------------------
    private static void MissingDataAndMeasuredDefaults(Action<string, bool, string?> check)
    {
        var exporter = new DiagnosticReportExporter();

        var absent = exporter.CreatePreview(
            new DiagnosticReportInput
            {
                AppVersion = "1.9.1",
                GeneratedAt = FixedNow,
            },
            AllSections());
        check(
            "report: sin hechos ni diagnóstico no aparecen secciones ni valores ficticios",
            absent.Document.System is null &&
            absent.Document.Hardware is null &&
            absent.Document.Diagnostics is null &&
            absent.Document.Advice is null &&
            absent.Document.DriversToReview is null &&
            absent.Document.Runtimes is null &&
            !absent.Html.Contains("Windows 11", StringComparison.Ordinal) &&
            !absent.Html.Contains("Game Mode", StringComparison.Ordinal) &&
            !absent.Html.Contains("RAM total", StringComparison.Ordinal) &&
            !absent.Html.Contains("0 B", StringComparison.Ordinal) &&
            !absent.Html.Contains("id=\"system\"", StringComparison.Ordinal) &&
            !absent.Html.Contains("id=\"hardware\"", StringComparison.Ordinal) &&
            !absent.Html.Contains("id=\"drivers\"", StringComparison.Ordinal) &&
            !absent.Html.Contains("id=\"runtimes\"", StringComparison.Ordinal) &&
            True(() =>
            {
                using var parsed = JsonDocument.Parse(absent.Json);
                var root = parsed.RootElement;
                return !root.TryGetProperty("system", out _) &&
                       !root.TryGetProperty("hardware", out _) &&
                       !root.TryGetProperty("diagnostics", out _) &&
                       !root.TryGetProperty("advice", out _) &&
                       !root.TryGetProperty("driversToReview", out _) &&
                       !root.TryGetProperty("runtimes", out _);
            }),
            "La salida sin datos incluyó secciones o valores no medidos.");

        var measuredFalse = exporter.CreatePreview(
            new DiagnosticReportInput
            {
                AppVersion = "1.9.1",
                GeneratedAt = FixedNow,
                Facts = new SystemFacts
                {
                    OperatingSystem = "Windows 10 Pro",
                    OsBuild = 19045,
                    TotalRamBytes = 0,
                    SystemDriveFreeBytes = 0,
                    SystemDriveTotalBytes = 0,
                    PendingReboot = false,
                    WindowsUpdatePending = false,
                    GameModeEnabled = false,
                    HagsEnabled = false,
                    StartupAppCount = 0,
                    TempFilesBytes = 0,
                    GpuVendor = string.Empty,
                    GpuDriverAgeDays = 0,
                },
            },
            AllSections());
        check(
            "report: con hechos medidos se conservan los false y 0 reales sin inventar hardware",
            measuredFalse.Document.System is not null &&
            measuredFalse.Document.System.IsWindows11 == false &&
            measuredFalse.Document.System.TotalRamBytes == 0 &&
            measuredFalse.Document.System.GameModeEnabled == false &&
            measuredFalse.Document.Hardware is null &&
            measuredFalse.Document.Diagnostics is null &&
            measuredFalse.Html.Contains("<dt>Windows 11</dt><dd>No</dd>", StringComparison.Ordinal) &&
            measuredFalse.Html.Contains("<dt>Game Mode</dt><dd>No</dd>", StringComparison.Ordinal) &&
            measuredFalse.Html.Contains("<dt>RAM total</dt><dd>0 B</dd>", StringComparison.Ordinal) &&
            measuredFalse.Html.Contains("<dt>Aplicaciones de inicio</dt><dd>0</dd>", StringComparison.Ordinal) &&
            !measuredFalse.Html.Contains("id=\"hardware\"", StringComparison.Ordinal) &&
            !measuredFalse.Html.Contains("id=\"drivers\"", StringComparison.Ordinal) &&
            True(() =>
            {
                using var parsed = JsonDocument.Parse(measuredFalse.Json);
                var root = parsed.RootElement;
                var system = root.GetProperty("system");
                return system.GetProperty("isWindows11").GetBoolean() == false &&
                       system.GetProperty("totalRamBytes").GetInt64() == 0 &&
                       system.GetProperty("gameModeEnabled").GetBoolean() == false &&
                       !root.TryGetProperty("hardware", out _) &&
                       !root.TryGetProperty("diagnostics", out _);
            }),
            "Los valores medidos false/0 se perdieron o se inventó hardware.");

        var diagnosticsOnly = exporter.CreatePreview(
            new DiagnosticReportInput
            {
                AppVersion = "1.9.1",
                GeneratedAt = FixedNow,
                Diagnostics = new DiagnosticsSnapshot
                {
                    CapturedAt = FixedNow,
                    TotalDriverCount = 0,
                    ProblemDeviceCount = 0,
                    ProblemDevicesAvailable = false,
                    Hardware = new HardwareInfo
                    {
                        CpuName = "CPU de prueba",
                        CpuVendor = "AMD",
                        CpuLogicalProcessors = 8,
                        CpuMhz = 3600,
                        ChipsetFamily = "AMD",
                        BoardManufacturer = "ASUS",
                        BoardProduct = "Placa de prueba",
                        SystemManufacturer = "ASUS",
                        SystemModel = "Modelo de prueba",
                        Chassis = ChassisType.Desktop,
                        GpuName = "GPU de prueba",
                        GpuVendor = "NVIDIA",
                    },
                    Advice = Array.Empty<HardwareAdvice>(),
                    Reviews = Array.Empty<DriverReview>(),
                    Runtimes = Array.Empty<RuntimeInfo>(),
                    Notes = Array.Empty<string>(),
                },
            },
            AllSections());
        check(
            "report: con diagnóstico pero sin hechos se conserva hardware y diagnóstico reales",
            diagnosticsOnly.Document.System is null &&
            diagnosticsOnly.Document.Hardware is not null &&
            diagnosticsOnly.Document.Hardware.CpuName == "CPU de prueba" &&
            diagnosticsOnly.Document.Diagnostics is not null &&
            diagnosticsOnly.Document.Diagnostics.TotalDriverCount == 0 &&
            diagnosticsOnly.Document.Diagnostics.ProblemDevicesAvailable == false &&
            diagnosticsOnly.Document.Runtimes is not null &&
            diagnosticsOnly.Html.Contains("id=\"hardware\"", StringComparison.Ordinal) &&
            diagnosticsOnly.Html.Contains("CPU de prueba", StringComparison.Ordinal) &&
            diagnosticsOnly.Html.Contains("id=\"drivers\"", StringComparison.Ordinal) &&
            diagnosticsOnly.Html.Contains("consulta de problemas no disponible", StringComparison.Ordinal) &&
            !diagnosticsOnly.Html.Contains("id=\"system\"", StringComparison.Ordinal) &&
            !diagnosticsOnly.Html.Contains("Windows 11</dt>", StringComparison.Ordinal) &&
            True(() =>
            {
                using var parsed = JsonDocument.Parse(diagnosticsOnly.Json);
                var root = parsed.RootElement;
                var diagnostics = root.GetProperty("diagnostics");
                return !root.TryGetProperty("system", out _) &&
                       root.TryGetProperty("hardware", out _) &&
                       diagnostics.GetProperty("totalDriverCount").GetInt32() == 0 &&
                       diagnostics.GetProperty("problemDevicesAvailable").GetBoolean() == false;
            }),
            "El diagnóstico presente se perdió o se rellenó un sistema ficticio.");
    }

    // -----------------------------------------------------------------
    // Datos de ejemplo
    // -----------------------------------------------------------------
    private static DiagnosticReportInput Input()
    {
        var snapshot = new DiagnosticsSnapshot
        {
            CapturedAt = FixedNow.AddMinutes(-5),
            TotalDriverCount = 42,
            ProblemDeviceCount = 1,
            ProblemDevicesAvailable = true,
            Notes = new[] { @"Nota: no se pudo leer C:\Users\MariaGarcia\AppData\Local\X" },
            Hardware = new HardwareInfo
            {
                CpuName = "AMD Ryzen 7 7800X3D",
                CpuVendor = "AMD",
                CpuLogicalProcessors = 16,
                CpuMhz = 4200,
                ChipsetFamily = "AMD",
                BoardManufacturer = "ASUS",
                BoardProduct = "TUF & Co <X>",
                SystemManufacturer = "ASUS",
                SystemModel = "TUF",
                Chassis = ChassisType.Desktop,
                GpuName = "NVIDIA GeForce RTX 5060",
                GpuVendor = "NVIDIA",
            },
            Advice = new[]
            {
                new HardwareAdvice
                {
                    Kind = HardwareAdviceKind.Gpu,
                    Component = "GPU",
                    Value = "NVIDIA GeForce RTX <b>5060</b>",
                    Detail = "Driver 566.03 · 2024-03-15.",
                    SourceLabel = "Descargar de NVIDIA",
                    SourceUrl = "https://www.nvidia.com/en-us/drivers/",
                },
            },
            Reviews = new[]
            {
                new DriverReview
                {
                    Driver = new DriverInfo
                    {
                        Class = "Display",
                        Name = "GPU " + ScriptPayload,
                        Provider = "NVIDIA",
                        Version = "566.03",
                        Date = DriverDate,
                        Importance = DriverImportance.Critical,
                        UpdateLabel = "Descargar de NVIDIA",
                    },
                    Severity = DriverReviewSeverity.Critical,
                    Reason = "Windows marca un problema (código 28).",
                },
                new DriverReview
                {
                    Driver = new DriverInfo
                    {
                        Class = "Net",
                        Name = "Adaptador Ethernet",
                        Provider = "Microsoft",
                        Version = "10.0.1",
                        Date = null,
                        Importance = DriverImportance.High,
                        UpdateLabel = "Buscar en Windows Update",
                    },
                    Severity = DriverReviewSeverity.Medium,
                    Reason = "Windows usa un driver genérico.",
                },
            },
            Runtimes = new[]
            {
                new RuntimeInfo
                {
                    Id = RuntimeIds.VcRuntimeX64,
                    Name = "Visual C++ 2015-2022 x64",
                    RequiredForGaming = true,
                    Detected = true,
                    Version = "v14.52.37029.00",
                    IsOutdated = false,
                    Why = "Muchos juegos lo necesitan.",
                    DownloadUrl = "https://aka.ms/vs/17/release/vc_redist.x64.exe",
                },
                new RuntimeInfo
                {
                    Id = RuntimeIds.DirectXLegacy,
                    Name = "DirectX heredado",
                    RequiredForGaming = true,
                    Detected = false,
                    Version = null,
                    IsOutdated = true,
                    Why = "Faltan d3dx9_43.dll y d3dcompiler_47.dll.",
                    DownloadUrl = "https://www.microsoft.com/directx",
                },
            },
        };

        return new DiagnosticReportInput
        {
            AppVersion = "1.9.1",
            MachineName = Machine,
            UserName = User,
            UserProfilePath = Profile,
            GeneratedAt = FixedNow,
            Facts = new SystemFacts
            {
                OperatingSystem = "Windows 11 Pro",
                OsBuild = 26100,
                TotalRamBytes = 16 * Gib,
                SystemDriveFreeBytes = 200 * Gib,
                SystemDriveTotalBytes = 500 * Gib,
                PendingReboot = true,
                WindowsUpdatePending = true,
                GameModeEnabled = true,
                HagsEnabled = false,
                StartupAppCount = 5,
                TempFilesBytes = 2 * Gib,
                GpuVendor = "NVIDIA",
                GpuDriverAgeDays = 120,
            },
            Diagnostics = snapshot,
            Recommendations = new[]
            {
                new Recommendation(
                    "hags",
                    "Activa HAGS " + ImgPayload,
                    "El usuario MariaGarcia tiene HAGS desactivado en PC-CASA-77.",
                    @"Revisado C:\Users\MariaGarcia\AppData\Local\Temp",
                    RecommendationImpact.High,
                    RecommendationRisk.Low,
                    true,
                    "https://learn.microsoft.com/gaming",
                    RecommendationActionKind.OpenSettings,
                    "ms-settings:display-advancedgraphics"),
                new Recommendation(
                    "cleanup",
                    "Limpia temporales",
                    "Hay archivos temporales antiguos.",
                    "2 GB en %TEMP%",
                    RecommendationImpact.Medium,
                    RecommendationRisk.None,
                    true,
                    "https://learn.microsoft.com/windows",
                    RecommendationActionKind.RunCleanup,
                    "temp_usuario"),
            },
            Warnings = new[]
            {
                "Aviso con \"comillas\" y " + ScriptPayload + " " + IframePayload,
                "El perfil C:/Users/MariaGarcia/Documents tiene archivos",
                "Ancla: usuario mariaGarcia (minúsculas) y equipo PC-CASA-77.",
            },
            History = new[]
            {
                new HistoryEntry
                {
                    Timestamp = new DateTime(2026, 12, 15, 18, 5, 0),
                    DryRun = true,
                    FreeBeforeGb = 100.25,
                    FreeAfterGb = 102.5,
                    FreedGb = 2.25,
                    Groups = 8,
                },
                new HistoryEntry
                {
                    Timestamp = new DateTime(2026, 12, 14, 20, 0, 0),
                    DryRun = false,
                    FreeBeforeGb = 99.5,
                    FreeAfterGb = 100.25,
                    FreedGb = 0.75,
                    Groups = 8,
                },
            },
            Health = new[]
            {
                new HealthResult
                {
                    CommandId = "sfc-scannow",
                    Title = "SFC /SCANNOW",
                    ExitCode = 0,
                    TimedOut = false,
                    RequiresElevation = false,
                    DurationMilliseconds = 12345,
                    FinishedAtUtc = FixedNow.ToUniversalTime(),
                    Lines = new[]
                    {
                        "Inicio del análisis",
                        @"C:\Users\MariaGarcia\Desktop\informe.txt <b>ok</b>",
                        "MariaGarcia en PC-CASA-77",
                    },
                },
            },
        };
    }

    private static DiagnosticReportOptions AllSections()
    {
        return new DiagnosticReportOptions
        {
            IncludeHistory = true,
            IncludeHealth = true,
        };
    }

    private static bool ThrowsReportException(Action action)
    {
        try
        {
            action();
            return false;
        }
        catch (DiagnosticReportException)
        {
            return true;
        }
    }

    private static bool True(Func<bool> condition)
    {
        return condition();
    }

    private static string ReportVersionProbe()
    {
        var assembly = typeof(RongoBoost.Core.ProductInfo).Assembly;
        var informational = assembly
            .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), inherit: false)
            .OfType<System.Reflection.AssemblyInformationalVersionAttribute>()
            .FirstOrDefault()?
            .InformationalVersion;
        if (!string.IsNullOrWhiteSpace(informational))
        {
            var trimmed = informational.Trim();
            var plus = trimmed.IndexOf('+');
            return plus > 0 ? trimmed[..plus] : trimmed;
        }

        return assembly.GetName().Version?.ToString(3) ?? "desconocida";
    }

    private static void BorrarArbol(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch (Exception)
        {
            // La limpieza no debe ocultar el resultado de las pruebas.
        }
    }
}
