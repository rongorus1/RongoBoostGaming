using System.Globalization;
using System.Text;

namespace RongoBoost.Core.Services;

/// <summary>
/// Registro de ejecucion en un archivo de texto por pasada. Nombre
/// <c>run_yyyyMMdd_HHmmss.log</c> dentro de una carpeta configurable (por
/// defecto <c>%LOCALAPPDATA%\RongoBoostApp\logs</c>), en UTF-8 sin BOM.
///
/// Es deliberadamente tolerante: si la carpeta no se puede crear o el disco
/// falla, el registro queda desactivado y la limpieza continua. Registrar es
/// un extra de trazabilidad, nunca un requisito para completar el trabajo.
/// </summary>
public sealed class RunLog : IDisposable
{
    private static readonly UTF8Encoding Utf8SinBom = new(encoderShouldEmitUTF8Identifier: false);

    private readonly StreamWriter? _writer;
    private bool _disposed;

    /// <summary>
    /// Abre (o intenta abrir) el registro del momento actual. Sin argumentos
    /// usa la carpeta por defecto y el reloj local; las pruebas inyectan una
    /// carpeta temporal.
    /// </summary>
    public RunLog(string? directory = null, Func<DateTime>? nowLocal = null)
    {
        var folder = string.IsNullOrWhiteSpace(directory) ? DefaultDirectory : directory!;
        var clock = nowLocal ?? (static () => DateTime.Now);
        var stamp = clock().ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);

        FilePath = System.IO.Path.Combine(folder, $"run_{stamp}.log");

        try
        {
            Directory.CreateDirectory(folder);
            var stream = new FileStream(FilePath, FileMode.Append, FileAccess.Write, FileShare.Read);
            _writer = new StreamWriter(stream, Utf8SinBom) { AutoFlush = true };
        }
        catch (Exception)
        {
            // Sin registro se sigue trabajando: la limpieza no depende de el.
            _writer = null;
        }
    }

    /// <summary>Carpeta por defecto del registro.</summary>
    public static string DefaultDirectory => System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "RongoBoostApp",
        "logs");

    /// <summary>Ruta completa del archivo de registro (existe o no).</summary>
    public string FilePath { get; }

    /// <summary>True si el archivo se pudo abrir y se esta escribiendo.</summary>
    public bool IsEnabled => _writer is not null;

    /// <summary>Escribe una linea. Nunca lanza.</summary>
    public void WriteLine(string message) => WriteLine(message, string.Empty);

    /// <summary>Escribe una linea con detalle opcional. Nunca lanza.</summary>
    public void WriteLine(string message, string detail)
    {
        if (_writer is null || _disposed)
        {
            return;
        }

        try
        {
            var line = string.IsNullOrWhiteSpace(detail) ? message : message + " | " + detail;
            _writer.WriteLine(line);
        }
        catch (Exception)
        {
            // Un fallo de disco no debe interrumpir la operacion.
        }
    }

    /// <summary>Cierra el archivo. Nunca lanza.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        try
        {
            _writer?.Dispose();
        }
        catch (Exception)
        {
            // Cerrar tambien es best-effort.
        }
    }
}
