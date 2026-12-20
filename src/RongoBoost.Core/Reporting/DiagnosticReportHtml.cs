using System.Globalization;
using System.Net;
using System.Text;

namespace RongoBoost.Core.Reporting;

/// <summary>
/// Genera un único documento HTML autocontenido a partir del modelo del
/// informe. Reglas:
/// - Sin recursos externos, sin red y sin JavaScript: solo HTML y CSS en línea.
/// - Todo dato variable pasa por <see cref="WebUtility.HtmlEncode(string)"/>,
///   incluidos nombres de dispositivo, avisos, URLs y líneas de salud.
/// - Fechas y números se formatean con cultura invariante para que el
///   resultado no dependa de la configuración regional del equipo.
/// </summary>
public static class DiagnosticReportHtml
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    private const string Style = """
*, *::before, *::after { box-sizing: border-box; }
body { margin: 0; padding: 24px; background: #f3f5f8; color: #1c2430; font: 15px/1.55 "Segoe UI", system-ui, -apple-system, "Helvetica Neue", Arial, sans-serif; }
.report { max-width: 980px; margin: 0 auto; background: #ffffff; border: 1px solid #d9e0e8; border-radius: 12px; padding: 32px; }
.eyebrow { margin: 0; color: #2e6bdc; font-weight: 600; letter-spacing: .06em; text-transform: uppercase; font-size: 12px; }
h1 { margin: 2px 0 4px; font-size: 28px; line-height: 1.2; }
h2 { margin: 0 0 12px; font-size: 20px; border-bottom: 1px solid #e3e8ef; padding-bottom: 6px; }
h3 { margin: 18px 0 8px; font-size: 16px; }
p { margin: 6px 0; }
.meta { margin: 4px 0 16px; color: #5b6776; }
.identity, .facts { display: grid; grid-template-columns: repeat(auto-fit, minmax(230px, 1fr)); gap: 4px 20px; margin: 12px 0; }
.identity dt, .facts dt { font-size: 12px; text-transform: uppercase; letter-spacing: .04em; color: #5b6776; }
.identity dd, .facts dd { margin: 0 0 10px; font-weight: 600; word-break: break-word; }
.notice { background: #eef4ff; border-left: 4px solid #2e6bdc; padding: 10px 12px; margin: 14px 0; border-radius: 4px; font-size: 13px; }
.privacy { color: #5b6776; font-size: 13px; }
section { margin-top: 30px; }
table { width: 100%; border-collapse: collapse; font-size: 13.5px; margin: 8px 0 4px; }
th, td { text-align: left; vertical-align: top; padding: 7px 8px; border-bottom: 1px solid #e3e8ef; word-break: break-word; }
th { font-size: 12px; text-transform: uppercase; letter-spacing: .04em; color: #5b6776; background: #f8fafc; }
.badge { display: inline-block; padding: 1px 8px; border-radius: 999px; font-size: 11.5px; font-weight: 600; background: #e8edf4; color: #33414f; white-space: nowrap; }
.badge.critical, .badge.high { background: #fde8e8; color: #9b1c1c; }
.badge.medium { background: #fef3c7; color: #854d0e; }
.badge.low, .badge.info { background: #e0f2fe; color: #075985; }
.badge.ok { background: #dcfce7; color: #166534; }
.cards { display: grid; gap: 12px; }
.card { border: 1px solid #d9e0e8; border-radius: 8px; padding: 12px 14px; }
.card h3 { margin: 0 0 6px; }
.card p { margin: 4px 0; }
.muted { color: #5b6776; }
.url { font-family: Consolas, "Courier New", monospace; font-size: 12.5px; word-break: break-all; }
pre.log { background: #0f172a; color: #e2e8f0; padding: 10px 12px; border-radius: 6px; overflow-x: auto; font-size: 12.5px; white-space: pre-wrap; word-break: break-word; margin: 8px 0 0; }
ul.plain { margin: 8px 0; padding-left: 20px; }
li { margin: 3px 0; word-break: break-word; }
.empty { color: #5b6776; font-style: italic; }
footer { margin-top: 34px; padding-top: 12px; border-top: 1px solid #e3e8ef; color: #5b6776; font-size: 12px; }
@media (max-width: 640px) { body { padding: 12px; } .report { padding: 18px; } }
@media print { body { background: #ffffff; padding: 0; } .report { border: 0; padding: 0; max-width: none; } }
""";

    /// <summary>
    /// Renderiza el documento. Si una sección es nula se omite por completo
    /// (equivale a estar desactivada en las opciones); si está presente pero
    /// vacía, se muestra un texto indicando que no hay datos.
    /// </summary>
    public static string Render(DiagnosticReportDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        var builder = new StringBuilder(16384);
        builder.Append("<!DOCTYPE html>\n");
        builder.Append("<html lang=\"es\">\n");
        builder.Append("<head>\n");
        builder.Append("<meta charset=\"utf-8\">\n");
        builder.Append("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">\n");
        builder.Append("<meta name=\"rongoboost-report-schema\" content=\"")
            .Append(document.SchemaVersion.ToString(Invariant))
            .Append("\">\n");
        builder.Append("<meta name=\"generator\" content=\"").Append(Enc(document.Generator)).Append("\">\n");
        builder.Append("<title>Informe de diagnóstico — ").Append(Enc(document.Generator)).Append("</title>\n");
        builder.Append("<style>\n").Append(Style).Append("\n</style>\n");
        builder.Append("</head>\n");
        builder.Append("<body>\n");
        builder.Append("<main class=\"report\">\n");

        AppendHeader(builder, document);

        if (document.System is not null)
        {
            AppendSystem(builder, document.System);
        }

        if (document.Hardware is not null)
        {
            AppendHardware(builder, document.Hardware);
        }

        if (document.Diagnostics is not null ||
            document.Advice is not null ||
            document.DriversToReview is not null)
        {
            AppendDrivers(builder, document);
        }

        if (document.Runtimes is not null)
        {
            AppendRuntimes(builder, document.Runtimes);
        }

        if (document.Recommendations is not null)
        {
            AppendRecommendations(builder, document.Recommendations);
        }

        if (document.Warnings is not null)
        {
            AppendWarnings(builder, document.Warnings);
        }

        if (document.History is not null)
        {
            AppendHistory(builder, document.History);
        }

        if (document.Health is not null)
        {
            AppendHealth(builder, document.Health);
        }

        AppendFooter(builder, document);
        builder.Append("</main>\n");
        builder.Append("</body>\n");
        builder.Append("</html>\n");

        return builder.ToString();
    }

    private static void AppendHeader(StringBuilder builder, DiagnosticReportDocument document)
    {
        builder.Append("<header class=\"report-header\">\n");
        builder.Append("<p class=\"eyebrow\">").Append(Enc(document.Generator)).Append("</p>\n");
        builder.Append("<h1>Informe de diagnóstico</h1>\n");
        builder.Append("<p class=\"meta\">Generado: <time datetime=\"")
            .Append(Enc(Iso(document.GeneratedAt)))
            .Append("\">")
            .Append(Enc(DateText(document.GeneratedAt)))
            .Append("</time></p>\n");

        builder.Append("<dl class=\"identity\">\n");
        AppendFact(builder, "Versión de la app", TextOr(document.AppVersion, "No disponible"));
        if (document.MachineName is null)
        {
            AppendFactHtml(builder, "Equipo", "<span class=\"muted\">Oculto por privacidad</span>");
        }
        else
        {
            AppendFact(builder, "Equipo", document.MachineName);
        }

        if (document.UserName is null)
        {
            AppendFactHtml(builder, "Usuario", "<span class=\"muted\">Oculto por privacidad</span>");
        }
        else
        {
            AppendFact(builder, "Usuario", document.UserName);
        }

        builder.Append("</dl>\n");

        builder.Append("<p class=\"notice\">Informe generado localmente. ")
            .Append(Enc(document.Generator))
            .Append(" no sube este archivo a ningún servidor ni envía telemetría. ")
            .Append("Revísalo antes de compartirlo.</p>\n");

        var hidden = new List<string>(3);
        if (!document.Privacy.MachineNameIncluded)
        {
            hidden.Add("el nombre del equipo");
        }

        if (!document.Privacy.UserNameIncluded)
        {
            hidden.Add("el nombre de usuario");
        }

        if (!document.Privacy.PersonalPathsIncluded)
        {
            hidden.Add("las rutas personales");
        }

        builder.Append("<p class=\"privacy\">");
        if (hidden.Count == 0)
        {
            builder.Append("Privacidad: este informe incluye el nombre del equipo, ")
                .Append("el nombre de usuario y las rutas personales.");
        }
        else
        {
            builder.Append("Privacidad: se ocultan ").Append(Enc(JoinSpanish(hidden)))
                .Append("; sus apariciones en el texto se sustituyen por marcadores (")
                .Append(Enc(DiagnosticReportRedactor.MachinePlaceholder)).Append(", ")
                .Append(Enc(DiagnosticReportRedactor.UserPlaceholder)).Append(", ")
                .Append(Enc(DiagnosticReportRedactor.PathPlaceholder)).Append(").");
        }

        builder.Append("</p>\n");
        builder.Append("</header>\n");
    }

    private static void AppendSystem(StringBuilder builder, ReportSystemInfo system)
    {
        builder.Append("<section aria-labelledby=\"system-title\">\n");
        builder.Append("<h2 id=\"system\">Sistema</h2>\n");
        builder.Append("<dl class=\"facts\">\n");
        AppendFact(builder, "Sistema operativo", TextOr(system.OperatingSystem, "No disponible"));
        AppendFact(builder, "Compilación de Windows", system.OsBuild > 0
            ? system.OsBuild.ToString(Invariant)
            : "No disponible");
        AppendFact(builder, "Windows 11", Bool(system.IsWindows11));
        AppendFact(builder, "RAM total", FormatBytes(system.TotalRamBytes));
        AppendFact(
            builder,
            "Disco del sistema",
            system.SystemDriveTotalBytes > 0
                ? $"{FormatBytes(system.SystemDriveFreeBytes)} libres de " +
                  $"{FormatBytes(system.SystemDriveTotalBytes)} " +
                  $"({system.FreeSpacePercent.ToString("0.#", Invariant)} % libre)"
                : "No disponible");
        AppendFact(builder, "Reinicio pendiente", Bool(system.PendingReboot));
        AppendFact(builder, "Windows Update pendiente", Bool(system.WindowsUpdatePending));
        AppendFact(builder, "Game Mode", Bool(system.GameModeEnabled));
        AppendFact(builder, "HAGS", Bool(system.HagsEnabled));
        AppendFact(builder, "Aplicaciones de inicio", system.StartupAppCount.ToString(Invariant));
        AppendFact(builder, "GPU detectada", TextOr(system.GpuVendor, "No disponible"));
        AppendFact(builder, "Antigüedad del driver de GPU", system.GpuDriverAgeDays > 0
            ? $"{system.GpuDriverAgeDays.ToString(Invariant)} días"
            : "Desconocida");
        AppendFact(builder, "Archivos temporales", FormatBytes(system.TempFilesBytes));
        builder.Append("</dl>\n");
        builder.Append("</section>\n");
    }

    private static void AppendHardware(StringBuilder builder, ReportHardware hardware)
    {
        builder.Append("<section aria-labelledby=\"hardware-title\">\n");
        builder.Append("<h2 id=\"hardware\">Hardware</h2>\n");
        builder.Append("<dl class=\"facts\">\n");
        AppendFact(builder, "CPU", TextOr(hardware.CpuName, "Desconocido"));
        AppendFact(builder, "Fabricante de CPU", TextOr(hardware.CpuVendor, "Desconocido"));
        AppendFact(builder, "Procesadores lógicos", hardware.CpuLogicalProcessors > 0
            ? hardware.CpuLogicalProcessors.ToString(Invariant)
            : "Desconocido");
        AppendFact(builder, "Frecuencia nominal", hardware.CpuMhz > 0
            ? $"{hardware.CpuMhz.ToString(Invariant)} MHz"
            : "Desconocida");
        AppendFact(builder, "Familia de chipset", TextOr(hardware.ChipsetFamily, "Desconocido"));
        AppendFact(builder, "Fabricante de placa", TextOr(hardware.BoardManufacturer, "Desconocido"));
        AppendFact(builder, "Modelo de placa", TextOr(hardware.BoardProduct, "Desconocido"));
        AppendFact(builder, "Fabricante del sistema", TextOr(hardware.SystemManufacturer, "Desconocido"));
        AppendFact(builder, "Modelo del sistema", TextOr(hardware.SystemModel, "Desconocido"));
        AppendFact(builder, "Chasis", ChassisLabel(hardware.Chassis));
        AppendFact(builder, "GPU", TextOr(hardware.GpuName, "Desconocido"));
        AppendFact(builder, "Fabricante de GPU", TextOr(hardware.GpuVendor, "Desconocido"));
        builder.Append("</dl>\n");
        builder.Append("</section>\n");
    }

    private static void AppendDrivers(StringBuilder builder, DiagnosticReportDocument document)
    {
        builder.Append("<section aria-labelledby=\"drivers-title\">\n");
        builder.Append("<h2 id=\"drivers\">Controladores a revisar</h2>\n");

        var summary = document.Diagnostics;
        if (summary is null)
        {
            builder.Append("<p class=\"muted\">No hay resumen del diagnóstico disponible.</p>\n");
        }
        else
        {
            builder.Append("<p class=\"muted\">");
            if (summary.CapturedAt is { } capturedAt)
            {
                builder.Append("Captura: <time datetime=\"").Append(Enc(Iso(capturedAt))).Append("\">")
                    .Append(Enc(DateText(capturedAt))).Append("</time>. ");
            }
            else
            {
                builder.Append("Sin captura del diagnóstico. ");
            }

            builder.Append("Dispositivos en el inventario: ")
                .Append(summary.TotalDriverCount.ToString(Invariant))
                .Append(". Con problema: ")
                .Append(summary.ProblemDeviceCount.ToString(Invariant))
                .Append(summary.ProblemDevicesAvailable
                    ? "."
                    : " (consulta de problemas no disponible).")
                .Append("</p>\n");
        }

        builder.Append("<h3>Controladores por componente</h3>\n");
        var advice = document.Advice ?? new List<ReportDriverAdvice>();
        if (advice.Count == 0)
        {
            builder.Append("<p class=\"empty\">Sin datos de componentes.</p>\n");
        }
        else
        {
            builder.Append("<table>\n<thead>\n<tr>")
                .Append("<th>Componente</th><th>Dato identificado</th><th>Qué revisar</th><th>Fuente</th>")
                .Append("</tr>\n</thead>\n<tbody>\n");
            foreach (var row in advice)
            {
                builder.Append("<tr>");
                builder.Append("<td>").Append(Enc(row.Component)).Append("</td>");
                builder.Append("<td>").Append(Enc(row.Value)).Append("</td>");
                builder.Append("<td>").Append(Enc(row.Detail)).Append("</td>");
                builder.Append("<td>");
                if (!string.IsNullOrWhiteSpace(row.SourceLabel))
                {
                    builder.Append(Enc(row.SourceLabel)).Append("<br>");
                }

                if (!string.IsNullOrWhiteSpace(row.SourceUrl))
                {
                    builder.Append("<span class=\"url\">").Append(Enc(row.SourceUrl)).Append("</span>");
                }

                builder.Append("</td>");
                builder.Append("</tr>\n");
            }

            builder.Append("</tbody>\n</table>\n");
        }

        builder.Append("<h3>Dispositivos a revisar</h3>\n");
        var reviews = document.DriversToReview ?? new List<ReportDriverReview>();
        if (reviews.Count == 0)
        {
            builder.Append("<p class=\"empty\">No hay controladores marcados para revisar.</p>\n");
        }
        else
        {
            builder.Append("<table>\n<thead>\n<tr>")
                .Append("<th>Severidad</th><th>Clase</th><th>Dispositivo</th><th>Proveedor</th>")
                .Append("<th>Versión</th><th>Fecha</th><th>Motivo</th>")
                .Append("</tr>\n</thead>\n<tbody>\n");
            foreach (var review in reviews)
            {
                builder.Append("<tr>");
                builder.Append("<td><span class=\"badge ").Append(Enc(review.Severity)).Append("\">")
                    .Append(Enc(SeverityLabel(review.Severity))).Append("</span></td>");
                builder.Append("<td>").Append(Enc(review.DeviceClass)).Append("</td>");
                builder.Append("<td>").Append(Enc(review.Name)).Append("</td>");
                builder.Append("<td>").Append(Enc(TextOr(review.Provider, "—"))).Append("</td>");
                builder.Append("<td>").Append(Enc(TextOr(review.Version, "—"))).Append("</td>");
                builder.Append("<td>").Append(Enc(review.Date is { } date
                    ? date.ToString("yyyy-MM-dd", Invariant)
                    : "Sin fecha")).Append("</td>");
                builder.Append("<td>").Append(Enc(review.Reason));
                if (!string.IsNullOrWhiteSpace(review.UpdateLabel))
                {
                    builder.Append("<br><span class=\"muted\">").Append(Enc(review.UpdateLabel)).Append("</span>");
                }

                builder.Append("</td>");
                builder.Append("</tr>\n");
            }

            builder.Append("</tbody>\n</table>\n");
        }

        builder.Append("</section>\n");
    }

    private static void AppendRuntimes(StringBuilder builder, List<ReportRuntime> runtimes)
    {
        builder.Append("<section aria-labelledby=\"runtimes-title\">\n");
        builder.Append("<h2 id=\"runtimes\">Runtimes</h2>\n");
        if (runtimes.Count == 0)
        {
            builder.Append("<p class=\"empty\">Sin datos de runtimes.</p>\n");
            builder.Append("</section>\n");
            return;
        }

        builder.Append("<table>\n<thead>\n<tr>")
            .Append("<th>Componente</th><th>Estado</th><th>Versión</th><th>Por qué importa</th><th>Enlace oficial</th>")
            .Append("</tr>\n</thead>\n<tbody>\n");
        foreach (var runtime in runtimes)
        {
            builder.Append("<tr>");
            builder.Append("<td>").Append(Enc(runtime.Name));
            if (runtime.RequiredForGaming)
            {
                builder.Append(" <span class=\"muted\">(requerido para juegos)</span>");
            }

            builder.Append("</td>");
            builder.Append("<td>").Append(RuntimeStatusHtml(runtime)).Append("</td>");
            builder.Append("<td>").Append(Enc(TextOr(runtime.Version, "—"))).Append("</td>");
            builder.Append("<td>").Append(Enc(runtime.Why)).Append("</td>");
            builder.Append("<td><span class=\"url\">")
                .Append(Enc(TextOr(runtime.DownloadUrl, "—"))).Append("</span></td>");
            builder.Append("</tr>\n");
        }

        builder.Append("</tbody>\n</table>\n");
        builder.Append("</section>\n");
    }

    private static string RuntimeStatusHtml(ReportRuntime runtime)
    {
        if (runtime.IsOutdated)
        {
            return "<span class=\"badge medium\">Desactualizado</span>";
        }

        return runtime.Detected
            ? "<span class=\"badge ok\">Detectado</span>"
            : "<span class=\"badge high\">Faltante</span>";
    }

    private static void AppendRecommendations(StringBuilder builder, List<ReportRecommendation> recommendations)
    {
        builder.Append("<section aria-labelledby=\"recommendations-title\">\n");
        builder.Append("<h2 id=\"recommendations\">Recomendaciones</h2>\n");
        if (recommendations.Count == 0)
        {
            builder.Append("<p class=\"empty\">Sin recomendaciones.</p>\n");
            builder.Append("</section>\n");
            return;
        }

        builder.Append("<div class=\"cards\">\n");
        foreach (var recommendation in recommendations)
        {
            builder.Append("<article class=\"card\">\n");
            builder.Append("<h3><span class=\"badge ").Append(Enc(recommendation.Impact)).Append("\">")
                .Append(Enc(ImpactLabel(recommendation.Impact))).Append("</span> ")
                .Append(Enc(recommendation.Title)).Append("</h3>\n");
            builder.Append("<p>").Append(Enc(recommendation.Why)).Append("</p>\n");
            if (!string.IsNullOrWhiteSpace(recommendation.Evidence))
            {
                builder.Append("<p class=\"muted\">Evidencia: ").Append(Enc(recommendation.Evidence)).Append("</p>\n");
            }

            builder.Append("<p class=\"muted\">")
                .Append(Enc(RiskLabel(recommendation.Risk)))
                .Append(" · Reversible: ").Append(recommendation.IsReversible ? "Sí" : "No")
                .Append(" · Acción: ").Append(Enc(ActionLabel(recommendation.ActionKind)));
            if (!string.IsNullOrWhiteSpace(recommendation.ActionTarget))
            {
                builder.Append(" (<span class=\"url\">").Append(Enc(recommendation.ActionTarget)).Append("</span>)");
            }

            builder.Append("</p>\n");
            if (!string.IsNullOrWhiteSpace(recommendation.SourceUrl))
            {
                builder.Append("<p class=\"url\">Fuente: ").Append(Enc(recommendation.SourceUrl)).Append("</p>\n");
            }

            builder.Append("</article>\n");
        }

        builder.Append("</div>\n");
        builder.Append("</section>\n");
    }

    private static void AppendWarnings(StringBuilder builder, List<string> warnings)
    {
        builder.Append("<section aria-labelledby=\"warnings-title\">\n");
        builder.Append("<h2 id=\"warnings\">Avisos</h2>\n");
        if (warnings.Count == 0)
        {
            builder.Append("<p class=\"empty\">Sin avisos.</p>\n");
        }
        else
        {
            builder.Append("<ul class=\"plain\">\n");
            foreach (var warning in warnings)
            {
                builder.Append("<li>").Append(Enc(warning)).Append("</li>\n");
            }

            builder.Append("</ul>\n");
        }

        builder.Append("</section>\n");
    }

    private static void AppendHistory(StringBuilder builder, List<ReportHistoryEntry> history)
    {
        builder.Append("<section aria-labelledby=\"history-title\">\n");
        builder.Append("<h2 id=\"history\">Historial de limpiezas</h2>\n");
        if (history.Count == 0)
        {
            builder.Append("<p class=\"empty\">Sin registros en el historial.</p>\n");
            builder.Append("</section>\n");
            return;
        }

        builder.Append("<table>\n<thead>\n<tr>")
            .Append("<th>Fecha</th><th>Modo</th><th>Libre antes (GB)</th>")
            .Append("<th>Libre después (GB)</th><th>Liberado (GB)</th><th>Grupos</th>")
            .Append("</tr>\n</thead>\n<tbody>\n");
        foreach (var entry in history)
        {
            builder.Append("<tr>");
            builder.Append("<td>").Append(Enc(entry.Timestamp.ToString("yyyy-MM-dd HH:mm:ss", Invariant))).Append("</td>");
            builder.Append("<td>").Append(entry.DryRun ? "Simulación" : "Real").Append("</td>");
            builder.Append("<td>").Append(FormatNumber(entry.FreeBeforeGb)).Append("</td>");
            builder.Append("<td>").Append(FormatNumber(entry.FreeAfterGb)).Append("</td>");
            builder.Append("<td>").Append(FormatNumber(entry.FreedGb)).Append("</td>");
            builder.Append("<td>").Append(entry.Groups.ToString(Invariant)).Append("</td>");
            builder.Append("</tr>\n");
        }

        builder.Append("</tbody>\n</table>\n");
        builder.Append("</section>\n");
    }

    private static void AppendHealth(StringBuilder builder, List<ReportHealthResult> health)
    {
        builder.Append("<section aria-labelledby=\"health-title\">\n");
        builder.Append("<h2 id=\"health\">Salud del sistema</h2>\n");
        if (health.Count == 0)
        {
            builder.Append("<p class=\"empty\">Sin resultados de salud.</p>\n");
            builder.Append("</section>\n");
            return;
        }

        builder.Append("<div class=\"cards\">\n");
        foreach (var result in health)
        {
            builder.Append("<article class=\"card\">\n");
            builder.Append("<h3>").Append(Enc(TextOr(result.Title, result.CommandId))).Append(" ")
                .Append(result.ExitCode == 0
                    ? "<span class=\"badge ok\">Código 0</span>"
                    : $"<span class=\"badge high\">Código {Enc(result.ExitCode.ToString(Invariant))}</span>")
                .Append("</h3>\n");
            builder.Append("<p class=\"muted\">Comando: <span class=\"url\">")
                .Append(Enc(result.CommandId)).Append("</span> · Duración: ")
                .Append(result.DurationMilliseconds.ToString(Invariant))
                .Append(" ms · Terminado: <time datetime=\"")
                .Append(Enc(Iso(result.FinishedAtUtc))).Append("\">")
                .Append(Enc(DateText(result.FinishedAtUtc))).Append("</time></p>\n");

            if (result.TimedOut || result.RequiresElevation)
            {
                builder.Append("<p>");
                if (result.TimedOut)
                {
                    builder.Append("<span class=\"badge medium\">Tiempo agotado</span> ");
                }

                if (result.RequiresElevation)
                {
                    builder.Append("<span class=\"badge medium\">Requiere elevación</span>");
                }

                builder.Append("</p>\n");
            }

            if (result.Lines.Count == 0)
            {
                builder.Append("<p class=\"empty\">Sin salida registrada.</p>\n");
            }
            else
            {
                builder.Append("<pre class=\"log\">")
                    .Append(Enc(string.Join("\n", result.Lines)))
                    .Append("</pre>\n");
            }

            builder.Append("</article>\n");
        }

        builder.Append("</div>\n");
        builder.Append("</section>\n");
    }

    private static void AppendFooter(StringBuilder builder, DiagnosticReportDocument document)
    {
        builder.Append("<footer>\n");
        builder.Append("Informe generado localmente por ").Append(Enc(document.Generator))
            .Append(" · esquema ").Append(document.SchemaVersion.ToString(Invariant))
            .Append(" · sin conexión ni telemetría.\n");
        builder.Append("</footer>\n");
    }

    private static void AppendFact(StringBuilder builder, string term, string value)
    {
        builder.Append("<div><dt>").Append(Enc(term)).Append("</dt><dd>")
            .Append(Enc(value)).Append("</dd></div>\n");
    }

    private static void AppendFactHtml(StringBuilder builder, string term, string preEncodedValueHtml)
    {
        builder.Append("<div><dt>").Append(Enc(term)).Append("</dt><dd>")
            .Append(preEncodedValueHtml).Append("</dd></div>\n");
    }

    private static string Enc(string? value)
    {
        return WebUtility.HtmlEncode(value ?? string.Empty);
    }

    private static string TextOr(string? value, string fallback)
    {
        return string.IsNullOrWhiteSpace(value) ? fallback : value;
    }

    private static string Bool(bool value)
    {
        return value ? "Sí" : "No";
    }

    private static string Iso(DateTimeOffset value)
    {
        return value.ToString("yyyy-MM-dd'T'HH:mm:sszzz", Invariant);
    }

    private static string DateText(DateTimeOffset value)
    {
        return value.ToString("yyyy-MM-dd HH:mm:ss zzz", Invariant);
    }

    private static string FormatBytes(long bytes)
    {
        if (bytes <= 0)
        {
            return "0 B";
        }

        string[] units = { "B", "KB", "MB", "GB", "TB" };
        double value = bytes;
        var unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        return unit == 0
            ? $"{bytes.ToString(Invariant)} B"
            : $"{value.ToString("0.##", Invariant)} {units[unit]}";
    }

    private static string FormatNumber(double value)
    {
        return Math.Round(value, 3).ToString("0.###", Invariant);
    }

    private static string JoinSpanish(IReadOnlyList<string> parts)
    {
        if (parts.Count == 0)
        {
            return string.Empty;
        }

        if (parts.Count == 1)
        {
            return parts[0];
        }

        return string.Join(", ", parts.Take(parts.Count - 1)) + " y " + parts[^1];
    }

    private static string ChassisLabel(string? chassis)
    {
        return chassis switch
        {
            "desktop" => "Sobremesa",
            "laptop" => "Portátil",
            "tablet" => "Tableta",
            _ => "Desconocido",
        };
    }

    private static string SeverityLabel(string? severity)
    {
        return severity switch
        {
            "critical" => "Crítica",
            "high" => "Alta",
            "medium" => "Media",
            _ => "Desconocida",
        };
    }

    private static string ImpactLabel(string? impact)
    {
        return impact switch
        {
            "high" => "Impacto alto",
            "medium" => "Impacto medio",
            "low" => "Impacto bajo",
            _ => "Informativa",
        };
    }

    private static string RiskLabel(string? risk)
    {
        return risk switch
        {
            "none" => "Sin riesgo",
            "low" => "Riesgo bajo",
            "medium" => "Riesgo medio",
            "high" => "Riesgo alto",
            _ => "Riesgo desconocido",
        };
    }

    private static string ActionLabel(string? actionKind)
    {
        return actionKind switch
        {
            "openSettings" => "Abrir Configuración",
            "openLink" => "Abrir enlace",
            "runCleanup" => "Ejecutar limpieza",
            _ => "Informativa",
        };
    }
}
