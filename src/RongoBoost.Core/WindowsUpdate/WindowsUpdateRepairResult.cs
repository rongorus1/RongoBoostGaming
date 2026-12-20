using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using RongoBoost.Core.Health;

namespace RongoBoost.Core.WindowsUpdate;

/// <summary>Desenlace de un paso de reparación.</summary>
public enum UpdateRepairOutcome
{
    /// <summary>El paso terminó correctamente.</summary>
    Succeeded,

    /// <summary>El paso falló o no se pudo completar.</summary>
    Failed,

    /// <summary>Faltó elevación y no se tocó nada.</summary>
    RequiresElevation,

    /// <summary>Simulación: solo se muestran comandos, sin efectos.</summary>
    DryRun,

    /// <summary>No había respaldos .old-fecha que restaurar.</summary>
    NothingToRestore,
}

/// <summary>Acción realizada sobre un servicio (parar o arrancar).</summary>
public sealed record UpdateCacheServiceAction
{
    /// <summary>Nombre del servicio.</summary>
    public required string ServiceName { get; init; }

    /// <summary>Acción: stop o start.</summary>
    public required string Action { get; init; }

    /// <summary>True si la acción se aplicó o el servicio ya estaba como se pedía.</summary>
    public bool Succeeded { get; init; }

    /// <summary>Detalle opcional.</summary>
    public string? Message { get; init; }
}

/// <summary>Renombrado de carpeta con respaldo (o restauración).</summary>
public sealed record UpdateCacheRename
{
    /// <summary>Ruta original.</summary>
    public required string OriginalPath { get; init; }

    /// <summary>Ruta de respaldo o destino.</summary>
    public required string BackupPath { get; init; }

    /// <summary>True si el movimiento se completó.</summary>
    public bool Succeeded { get; init; }

    /// <summary>Error si falló.</summary>
    public string? Error { get; init; }
}

/// <summary>Resultado interno de una operación de caché (reset o restore).</summary>
public sealed record UpdateCacheOperationResult
{
    /// <summary>True si todo lo que se intentó salió bien.</summary>
    public bool Succeeded { get; init; }

    /// <summary>True si no había respaldos que restaurar.</summary>
    public bool NothingToRestore { get; init; }

    /// <summary>Acciones sobre servicios, en orden.</summary>
    public IReadOnlyList<UpdateCacheServiceAction> ServiceActions { get; init; } =
        Array.Empty<UpdateCacheServiceAction>();

    /// <summary>Renombrados realizados o intentados.</summary>
    public IReadOnlyList<UpdateCacheRename> Renames { get; init; } =
        Array.Empty<UpdateCacheRename>();

    /// <summary>Mensajes legibles del proceso.</summary>
    public IReadOnlyList<string> Messages { get; init; } = Array.Empty<string>();
}

/// <summary>
/// Informe final de ejecutar un paso de reparación. Es el único dato que
/// cruza del proceso elevado a la aplicación; se guarda como JSON estricto
/// bajo <c>%LOCALAPPDATA%\RongoBoostApp\windows-update</c>.
/// </summary>
public sealed record UpdateRepairResult
{
    /// <summary>Id del paso de la lista blanca.</summary>
    public required string StepId { get; init; }

    /// <summary>Título legible del paso.</summary>
    public string Title { get; init; } = string.Empty;

    /// <summary>Desenlace.</summary>
    public UpdateRepairOutcome Outcome { get; init; } = UpdateRepairOutcome.Failed;

    /// <summary>True solo si el desenlace es Succeeded.</summary>
    [JsonIgnore]
    public bool Succeeded => Outcome == UpdateRepairOutcome.Succeeded;

    /// <summary>True si fue una simulación.</summary>
    public bool DryRun { get; init; }

    /// <summary>True si faltó elevación.</summary>
    public bool RequiresElevation { get; init; }

    /// <summary>Inicio en UTC.</summary>
    public DateTimeOffset StartedAtUtc { get; init; }

    /// <summary>Fin en UTC.</summary>
    public DateTimeOffset FinishedAtUtc { get; init; }

    /// <summary>Duración en milisegundos.</summary>
    public long DurationMilliseconds { get; init; }

    /// <summary>Comandos mostrados (DryRun) o ejecutados.</summary>
    public IReadOnlyList<string> Commands { get; init; } = Array.Empty<string>();

    /// <summary>Mensajes legibles, en orden.</summary>
    public IReadOnlyList<string> Messages { get; init; } = Array.Empty<string>();

    /// <summary>Renombrados con respaldo realizados.</summary>
    public IReadOnlyList<UpdateCacheRename> Backups { get; init; } =
        Array.Empty<UpdateCacheRename>();

    /// <summary>Acciones sobre servicios.</summary>
    public IReadOnlyList<UpdateCacheServiceAction> ServiceActions { get; init; } =
        Array.Empty<UpdateCacheServiceAction>();

    /// <summary>Resultado crudo del comando de Salud, si el paso lo ejecutó.</summary>
    public HealthResult? Health { get; init; }

    /// <summary>Error, si lo hubo.</summary>
    public string? Error { get; init; }

    /// <summary>Resumen en una frase.</summary>
    public string Summary { get; init; } = string.Empty;
}

/// <summary>Error de formato o ruta de un resultado de reparación.</summary>
public sealed class WindowsUpdateResultException : Exception
{
    /// <summary>Crea el error con un mensaje claro.</summary>
    public WindowsUpdateResultException(string message)
        : base(message)
    {
    }

    /// <summary>Crea el error conservando la causa.</summary>
    public WindowsUpdateResultException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>JSON estricto del resultado de reparación.</summary>
public static class WindowsUpdateResultJson
{
    /// <summary>Tamaño máximo admitido (2 MB).</summary>
    public const int MaxResultBytes = 2 * 1024 * 1024;

    private static readonly UTF8Encoding Utf8SinBom = new(encoderShouldEmitUTF8Identifier: false);

    private static readonly JsonSerializerOptions Options = new()
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        PropertyNameCaseInsensitive = false,
        WriteIndented = true,
    };

    /// <summary>Serializa y comprueba el límite de tamaño.</summary>
    public static string Serialize(UpdateRepairResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        string json;
        try
        {
            json = JsonSerializer.Serialize(result, Options);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            throw new WindowsUpdateResultException(
                "No se pudo serializar el resultado de reparación.",
                ex);
        }

        var bytes = Utf8SinBom.GetByteCount(json);
        if (bytes > MaxResultBytes)
        {
            throw new WindowsUpdateResultException(
                $"El resultado supera el límite de {MaxResultBytes} bytes ({bytes} bytes).");
        }

        return json;
    }

    /// <summary>Interpreta el JSON; un campo desconocido o truncado lanza.</summary>
    public static UpdateRepairResult Deserialize(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        if (Utf8SinBom.GetByteCount(json) > MaxResultBytes)
        {
            throw new WindowsUpdateResultException(
                $"El resultado supera el límite de {MaxResultBytes} bytes.");
        }

        try
        {
            var result = JsonSerializer.Deserialize<UpdateRepairResult>(json, Options);
            return result ?? throw new WindowsUpdateResultException("El resultado está vacío.");
        }
        catch (JsonException ex)
        {
            throw new WindowsUpdateResultException(
                "El resultado no es JSON válido o contiene campos no permitidos.",
                ex);
        }
    }

    /// <summary>Bytes UTF-8 sin BOM del resultado.</summary>
    public static byte[] ToUtf8(UpdateRepairResult result)
    {
        return Utf8SinBom.GetBytes(Serialize(result));
    }
}

/// <summary>
/// Guarda y lee resultados de reparación bajo una raíz permitida, con
/// escritura atómica y exclusiva (nombre GUID .json). Los registros .log se
/// validan con <see cref="WindowsUpdatePaths.TryResolveLogPath"/>.
/// </summary>
public sealed class WindowsUpdateResultStore
{
    /// <summary>Extensión de los resultados.</summary>
    public const string FileExtension = ".json";

    private readonly string _root;

    /// <summary>Crea el almacén sobre la raíz indicada o la del producto.</summary>
    public WindowsUpdateResultStore(string? rootDirectory = null)
    {
        _root = WindowsUpdatePaths.NormalizeRoot(rootDirectory ?? WindowsUpdatePaths.DefaultRoot);
    }

    /// <summary>Raíz normalizada.</summary>
    public string RootDirectory => _root;

    /// <summary>Ruta nueva con nombre GUID bajo la raíz.</summary>
    public string CreateResultPath()
    {
        return Path.Combine(_root, Guid.NewGuid().ToString("N") + FileExtension);
    }

    /// <summary>True si la ruta es un resultado válido bajo la raíz.</summary>
    public bool TryResolveResultPath(string? path, out string fullPath)
    {
        return WindowsUpdatePaths.TryResolveResultPath(_root, path, out fullPath);
    }

    /// <summary>True si la ruta es un registro .log válido bajo la raíz.</summary>
    public bool TryResolveLogPath(string? path, out string fullPath)
    {
        return WindowsUpdatePaths.TryResolveLogPath(_root, path, out fullPath);
    }

    /// <summary>Guarda el resultado de forma atómica y exclusiva.</summary>
    public void Save(UpdateRepairResult result, string path)
    {
        ArgumentNullException.ThrowIfNull(result);

        if (!TryResolveResultPath(path, out var target))
        {
            throw new WindowsUpdateResultException(
                "La ruta del resultado no está permitida: solo se admite un JSON " +
                $"con nombre GUID dentro de {_root}.");
        }

        var payload = WindowsUpdateResultJson.ToUtf8(result);

        // Comprobar antes de crear la raiz y otra vez despues: crear carpetas
        // a traves de un padre que es punto de reanalisis tambien escribe fuera.
        if (WindowsUpdatePaths.HasReparsePointInChain(_root, target))
        {
            throw new WindowsUpdateResultException(
                "La ruta del resultado cruza un punto de reanálisis y no se escribe.");
        }

        Directory.CreateDirectory(_root);
        if (WindowsUpdatePaths.HasReparsePointInChain(_root, target))
        {
            throw new WindowsUpdateResultException(
                "La ruta del resultado cruza un punto de reanálisis y no se escribe.");
        }

        var temporary = Path.Combine(_root, "tmp-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            if (WindowsUpdatePaths.HasReparsePointInChain(_root, temporary))
            {
                throw new WindowsUpdateResultException(
                    "La ruta temporal del resultado cruza un punto de reanálisis y no se escribe.");
            }

            using (var stream = new FileStream(
                temporary,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None))
            {
                stream.Write(payload);
                stream.Flush(flushToDisk: true);
            }

            if (WindowsUpdatePaths.HasReparsePointInChain(_root, temporary) ||
                WindowsUpdatePaths.HasReparsePointInChain(_root, target))
            {
                throw new WindowsUpdateResultException(
                    "La ruta del resultado cruzó un punto de reanálisis antes de publicarse.");
            }

            File.Move(temporary, target, overwrite: false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new WindowsUpdateResultException(
                $"No se pudo escribir el resultado en {target}: {ex.Message}",
                ex);
        }
        finally
        {
            TryDelete(temporary);
        }
    }

    /// <summary>Carga tolerando errores: devuelve null en lugar de lanzar.</summary>
    public UpdateRepairResult? TryLoad(string? path)
    {
        try
        {
            return Load(path);
        }
        catch (WindowsUpdateResultException)
        {
            return null;
        }
    }

    /// <summary>
    /// Prepara la raiz para guardar: la crea si hace falta y comprueba que ni
    /// ella ni sus padres cruzan un punto de reanalisis. Devuelve false en vez
    /// de lanzar para que el CLI pueda rechazar antes de ejecutar el paso.
    /// </summary>
    internal bool TryPrepareRootDirectory()
    {
        if (WindowsUpdatePaths.HasReparsePointInChain(_root, _root))
        {
            return false;
        }

        try
        {
            Directory.CreateDirectory(_root);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }

        return !WindowsUpdatePaths.HasReparsePointInChain(_root, _root);
    }

    /// <summary>Carga y valida ruta, tamaño y formato.</summary>
    public UpdateRepairResult Load(string? path)
    {
        if (!WindowsUpdatePaths.TryResolveResultPath(_root, path, out var fullPath) ||
            WindowsUpdatePaths.HasReparsePointInChain(_root, fullPath))
        {
            throw new WindowsUpdateResultException(
                "La ruta del resultado no está dentro de la carpeta permitida " +
                "o cruza un punto de reanálisis.");
        }

        var info = new FileInfo(fullPath);
        if (!info.Exists)
        {
            throw new WindowsUpdateResultException($"No existe el resultado: {fullPath}");
        }

        if (info.Length > WindowsUpdateResultJson.MaxResultBytes)
        {
            throw new WindowsUpdateResultException(
                $"El resultado supera el límite de {WindowsUpdateResultJson.MaxResultBytes} bytes " +
                $"({info.Length} bytes).");
        }

        string json;
        try
        {
            using var stream = new FileStream(
                fullPath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read);
            if (WindowsUpdatePaths.HasReparsePointInChain(_root, fullPath))
            {
                throw new WindowsUpdateResultException(
                    "La ruta del resultado cruzo un punto de reanálisis y no se lee.");
            }

            using var reader = new StreamReader(
                stream,
                Encoding.UTF8,
                detectEncodingFromByteOrderMarks: true);
            json = reader.ReadToEnd();
        }
        catch (WindowsUpdateResultException)
        {
            throw;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new WindowsUpdateResultException($"No se pudo leer el resultado: {fullPath}", ex);
        }

        return WindowsUpdateResultJson.Deserialize(json);
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception)
        {
            // Un temporal que no se puede borrar no invalida el resultado.
        }
    }
}
