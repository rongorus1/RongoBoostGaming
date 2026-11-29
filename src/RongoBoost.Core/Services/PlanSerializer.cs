using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using RongoBoost.Core.Models;

namespace RongoBoost.Core.Services;

/// <summary>
/// Error de formato de un plan: JSON invalido, campo desconocido, tipo
/// incorrecto, plan vacio o demasiado grande. El mensaje es apto para mostrar
/// al usuario; nunca incluye el contenido del plan.
/// </summary>
public sealed class PlanFormatException : Exception
{
    /// <summary>Crea el error con un mensaje claro.</summary>
    public PlanFormatException(string message)
        : base(message)
    {
    }

    /// <summary>Crea el error conservando la causa original.</summary>
    public PlanFormatException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// Serializa y carga <see cref="CleanPlan"/> como JSON estricto.
///
/// Opciones fijas (no configurables):
/// - <see cref="JsonUnmappedMemberHandling.Disallow"/>: un campo desconocido
///   invalida el plan entero.
/// - <see cref="JsonSerializerOptions.PropertyNameCaseInsensitive"/> en false:
///   los nombres deben coincidir exactamente.
/// - <see cref="JsonSerializerOptions.WriteIndented"/>: legible para auditar.
///
/// Limite de tamano: 64 KB, suficiente para 200 Ids con holgura. Se comprueba
/// antes de leer y despues de leer, para no cargar un archivo enorme.
/// </summary>
public static class PlanSerializer
{
    /// <summary>Tamano maximo admitido para un archivo de plan (64 KB).</summary>
    public const int MaxPlanBytes = 64 * 1024;

    private static readonly UTF8Encoding Utf8SinBom = new(encoderShouldEmitUTF8Identifier: false);

    private static readonly JsonSerializerOptions Options = new()
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        PropertyNameCaseInsensitive = false,
        WriteIndented = true,
    };

    /// <summary>Serializa el plan a JSON con las opciones del contrato.</summary>
    public static string Serialize(CleanPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        try
        {
            return JsonSerializer.Serialize(plan, Options);
        }
        catch (JsonException ex)
        {
            throw new PlanFormatException("No se pudo serializar el plan.", ex);
        }
    }

    /// <summary>
    /// Interpreta el JSON de un plan. Un campo desconocido, un nombre con
    /// mayusculas distintas o un tipo incorrecto lanzan
    /// <see cref="PlanFormatException"/>.
    /// </summary>
    public static CleanPlan Deserialize(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        var bytes = Utf8SinBom.GetByteCount(json);
        if (bytes > MaxPlanBytes)
        {
            throw new PlanFormatException(
                $"El plan supera el limite de {MaxPlanBytes} bytes ({bytes} bytes).");
        }

        try
        {
            var plan = JsonSerializer.Deserialize<CleanPlan>(json, Options);
            return plan ?? throw new PlanFormatException("El plan esta vacio.");
        }
        catch (JsonException ex)
        {
            throw new PlanFormatException(
                "El plan no es JSON valido o contiene campos no permitidos: " + ex.Message,
                ex);
        }
    }

    /// <summary>Escribe el plan en la ruta indicada, creando la carpeta si falta.</summary>
    public static void Save(CleanPlan plan, string path)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var json = Serialize(plan);
        var directory = System.IO.Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllText(path, json, Utf8SinBom);
    }

    /// <summary>
    /// Carga un plan de disco. Comprueba existencia y tamano antes de leer;
    /// cualquier problema de formato se informa como <see cref="PlanFormatException"/>.
    /// </summary>
    public static CleanPlan Load(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        FileInfo info;
        try
        {
            info = new FileInfo(path);
        }
        catch (Exception ex) when (ex is ArgumentException or PathTooLongException
            or NotSupportedException)
        {
            throw new PlanFormatException($"Ruta de plan no valida: {path}", ex);
        }

        if (!info.Exists)
        {
            throw new PlanFormatException($"No existe el plan: {path}");
        }

        if (info.Length > MaxPlanBytes)
        {
            throw new PlanFormatException(
                $"El plan supera el limite de {MaxPlanBytes} bytes ({info.Length} bytes).");
        }

        string json;
        try
        {
            json = File.ReadAllText(path, Encoding.UTF8);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new PlanFormatException($"No se pudo leer el plan: {path}", ex);
        }

        return Deserialize(json);
    }
}
