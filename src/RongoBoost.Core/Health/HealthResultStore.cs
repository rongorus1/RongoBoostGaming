using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace RongoBoost.Core.Health;

/// <summary>
/// Error de formato o de ruta de un informe de salud. El mensaje es apto para
/// mostrar al usuario y nunca incluye el contenido completo del archivo.
/// </summary>
public sealed class HealthResultException : Exception
{
    /// <summary>Crea el error con un mensaje claro.</summary>
    public HealthResultException(string message)
        : base(message)
    {
    }

    /// <summary>Crea el error conservando la causa original.</summary>
    public HealthResultException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// JSON estricto del informe de salud.
///
/// Opciones fijas:
/// - <see cref="JsonUnmappedMemberHandling.Disallow"/>: un campo desconocido
///   invalida el archivo.
/// - <see cref="JsonSerializerOptions.PropertyNameCaseInsensitive"/> en false:
///   los nombres deben coincidir exactamente.
/// - Limite de tamano: 4 MB, suficiente para miles de lineas y holgado frente a
///   la salida real de SFC/DISM.
/// </summary>
public static class HealthResultJson
{
    /// <summary>Tamano maximo admitido para un informe (4 MB).</summary>
    public const int MaxResultBytes = 4 * 1024 * 1024;

    private static readonly UTF8Encoding Utf8SinBom = new(encoderShouldEmitUTF8Identifier: false);

    private static readonly JsonSerializerOptions Options = new()
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        PropertyNameCaseInsensitive = false,
        WriteIndented = true,
    };

    /// <summary>Serializa el informe y comprueba el limite de tamano.</summary>
    public static string Serialize(HealthResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        string json;
        try
        {
            json = JsonSerializer.Serialize(result, Options);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            throw new HealthResultException("No se pudo serializar el informe de salud.", ex);
        }

        var bytes = Utf8SinBom.GetByteCount(json);
        if (bytes > MaxResultBytes)
        {
            throw new HealthResultException(
                $"El informe supera el limite de {MaxResultBytes} bytes ({bytes} bytes).");
        }

        return json;
    }

    /// <summary>
    /// Interpreta el JSON de un informe. Un campo desconocido, un nombre con
    /// mayusculas distintas, un tipo incorrecto o un archivo truncado lanzan
    /// <see cref="HealthResultException"/>.
    /// </summary>
    public static HealthResult Deserialize(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        if (Utf8SinBom.GetByteCount(json) > MaxResultBytes)
        {
            throw new HealthResultException(
                $"El informe supera el limite de {MaxResultBytes} bytes.");
        }

        try
        {
            var result = JsonSerializer.Deserialize<HealthResult>(json, Options);
            return result ?? throw new HealthResultException("El informe esta vacio.");
        }
        catch (JsonException ex)
        {
            throw new HealthResultException(
                "El informe no es JSON valido o contiene campos no permitidos.",
                ex);
        }
    }

    /// <summary>Bytes UTF-8 (sin BOM) del informe, ya validado por tamano.</summary>
    public static byte[] ToUtf8(HealthResult result)
    {
        return Utf8SinBom.GetBytes(Serialize(result));
    }
}

/// <summary>
/// Guarda y lee informes de salud dentro de una carpeta permitida.
///
/// Escritura:
/// - Solo acepta un <c>.json</c> con nombre GUID directamente bajo la raiz.
/// - Crea el archivo temporal con <see cref="FileMode.CreateNew"/> (nunca
///   reutiliza uno existente), lo vuelca a disco y lo mueve con
///   <c>overwrite=false</c>: el resultado aparece completo o no aparece, y
///   nunca pisa un informe anterior.
/// - Rechaza puntos de reanalisis en la raiz o en la ruta.
///
/// Lectura:
/// - <see cref="TryLoad"/> no lanza: un archivo ausente, truncado, con campos
///   desconocidos o demasiado grande se devuelve como <c>null</c>.
///
/// La raiz por defecto es <c>%LOCALAPPDATA%\RongoBoostApp\health</c>.
/// </summary>
public sealed class HealthResultStore
{
    /// <summary>Extension de los informes.</summary>
    public const string FileExtension = ".json";

    private readonly string _root;

    /// <summary>
    /// Crea el almacen sobre la raiz indicada (o la del producto si es null).
    /// La carpeta se crea al guardar, no en el constructor.
    /// </summary>
    public HealthResultStore(string? rootDirectory = null)
    {
        _root = HealthPaths.NormalizeRoot(rootDirectory ?? HealthPaths.DefaultRoot);
    }

    /// <summary>Raiz normalizada bajo la que se escribe y se lee.</summary>
    public string RootDirectory => _root;

    /// <summary>Ruta nueva con nombre GUID dentro de la raiz.</summary>
    public string CreatePath()
    {
        return Path.Combine(_root, Guid.NewGuid().ToString("N") + FileExtension);
    }

    /// <summary>
    /// True si la ruta es un informe valido: <c>.json</c> con nombre GUID
    /// directamente bajo la raiz. No comprueba el contenido ni crea nada.
    /// </summary>
    public bool TryResolvePath(string? path, out string fullPath)
    {
        return HealthPaths.TryResolve(_root, path, requireGuidName: true, out fullPath);
    }

    /// <summary>
    /// Guarda el informe de forma atomica y exclusiva. Lanza
    /// <see cref="HealthResultException"/> si la ruta no esta permitida, si el
    /// informe es demasiado grande, si ya existe el archivo o si la escritura
    /// falla.
    /// </summary>
    public void Save(HealthResult result, string path)
    {
        ArgumentNullException.ThrowIfNull(result);

        if (!TryResolvePath(path, out var target))
        {
            throw new HealthResultException(
                "La ruta del informe no esta permitida: solo se admite un JSON " +
                $"con nombre GUID dentro de {_root}.");
        }

        var payload = HealthResultJson.ToUtf8(result);

        Directory.CreateDirectory(_root);
        if (HealthPaths.IsReparsePoint(_root) ||
            HealthPaths.HasReparsePointInChain(_root, target))
        {
            throw new HealthResultException(
                "La ruta del informe cruza un punto de reanalisis y no se escribe.");
        }

        var temporary = Path.Combine(
            _root,
            "tmp-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var stream = new FileStream(
                temporary,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None))
            {
                stream.Write(payload);
                stream.Flush(flushToDisk: true);
            }

            // Mover sin sobrescribir: el informe final aparece completo o no
            // aparece, y nunca reemplaza uno anterior.
            File.Move(temporary, target, overwrite: false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new HealthResultException(
                $"No se pudo escribir el informe en {target}: {ex.Message}",
                ex);
        }
        finally
        {
            TryDelete(temporary);
        }
    }

    /// <summary>
    /// Carga un informe tolerando archivos parciales: devuelve <c>null</c> ante
    /// cualquier problema en lugar de lanzar.
    /// </summary>
    public HealthResult? TryLoad(string? path)
    {
        try
        {
            return Load(path);
        }
        catch (HealthResultException)
        {
            return null;
        }
    }

    /// <summary>
    /// Carga un informe y valida ruta, tamano y formato. Lanza
    /// <see cref="HealthResultException"/> con el motivo.
    /// </summary>
    public HealthResult Load(string? path)
    {
        if (!HealthPaths.TryResolve(_root, path, requireGuidName: false, out var fullPath))
        {
            throw new HealthResultException(
                "La ruta del informe no esta dentro de la carpeta permitida.");
        }

        var info = new FileInfo(fullPath);
        if (!info.Exists)
        {
            throw new HealthResultException($"No existe el informe: {fullPath}");
        }

        if (info.Length > HealthResultJson.MaxResultBytes)
        {
            throw new HealthResultException(
                $"El informe supera el limite de {HealthResultJson.MaxResultBytes} bytes " +
                $"({info.Length} bytes).");
        }

        string json;
        try
        {
            json = File.ReadAllText(fullPath, Encoding.UTF8);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new HealthResultException($"No se pudo leer el informe: {fullPath}", ex);
        }

        return HealthResultJson.Deserialize(json);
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
