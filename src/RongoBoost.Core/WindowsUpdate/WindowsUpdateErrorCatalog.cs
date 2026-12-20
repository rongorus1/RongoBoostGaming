using System.Globalization;

namespace RongoBoost.Core.WindowsUpdate;

/// <summary>Causa probable deducida del codigo de error y la evidencia local.</summary>
public enum UpdateFailureCause
{
    /// <summary>Codigo no catalogado o historial sin codigo.</summary>
    Unknown,

    /// <summary>Ensamblado de componentes ausente o resto huerfano (0x800736B3).</summary>
    ComponentStoreMissingOrOrphan,

    /// <summary>Origen de archivos no encontrado (0x800F081F).</summary>
    SourceNotFound,

    /// <summary>Particion de sistema o WinRE (0x800F0922).</summary>
    SystemPartitionOrWinRe,

    /// <summary>Sin espacio libre (0x80070070).</summary>
    NoSpace,

    /// <summary>Almacen de componentes incoherente (0x800F0989).</summary>
    ComponentStoreInconsistent,

    /// <summary>Corrupcion (0x80073712).</summary>
    Corruption,

    /// <summary>Red o descarga (0x8024402C).</summary>
    NetworkDownload,

    /// <summary>Actualizacion a medio aplicar (0x80242016).</summary>
    PartiallyApplied,
}

/// <summary>Traduccion de un codigo de error de Windows Update.</summary>
public sealed record WindowsUpdateErrorInfo
{
    /// <summary>Codigo tal y como se compara (entero sin signo).</summary>
    public required uint Code { get; init; }

    /// <summary>Codigo en hexadecimal mayuscula con prefijo 0x.</summary>
    public required string CodeText { get; init; }

    /// <summary>Causa probable.</summary>
    public UpdateFailureCause Cause { get; init; }

    /// <summary>Explicacion en una frase.</summary>
    public required string Description { get; init; }
}

/// <summary>
/// Catalogo cerrado de codigos de error de Windows Update que documenta la
/// propuesta. Un codigo fuera de la lista no se adivina: se devuelve como
/// <see cref="UpdateFailureCause.Unknown"/>.
/// </summary>
public static class WindowsUpdateErrorCatalog
{
    /// <summary>Codigo de ensamblado de componentes ausente o resto huerfano.</summary>
    public const uint ComponentStoreMissingOrOrphan = 0x800736B3;

    /// <summary>Build parado mas de este numero de dias cuenta como cronico.</summary>
    public const int StaleBuildDays = 21;

    private static readonly WindowsUpdateErrorInfo[] Entries =
    {
        new()
        {
            Code = ComponentStoreMissingOrOrphan,
            CodeText = "0x800736B3",
            Cause = UpdateFailureCause.ComponentStoreMissingOrOrphan,
            Description =
                "Ensamblado de componentes ausente o resto huerfano en el almacen " +
                "de componentes (TLC que el instalador no marco).",
        },
        new()
        {
            Code = 0x800F081F,
            CodeText = "0x800F081F",
            Cause = UpdateFailureCause.SourceNotFound,
            Description =
                "Origen no encontrado: no hay archivos de origen para reparar el " +
                "almacen de componentes.",
        },
        new()
        {
            Code = 0x800F0922,
            CodeText = "0x800F0922",
            Cause = UpdateFailureCause.SystemPartitionOrWinRe,
            Description =
                "Fallo de la particion del sistema o del Entorno de recuperacion (WinRE).",
        },
        new()
        {
            Code = 0x80070070,
            CodeText = "0x80070070",
            Cause = UpdateFailureCause.NoSpace,
            Description = "No hay espacio libre suficiente en el disco del sistema.",
        },
        new()
        {
            Code = 0x800F0989,
            CodeText = "0x800F0989",
            Cause = UpdateFailureCause.ComponentStoreInconsistent,
            Description = "El almacen de componentes esta incoherente.",
        },
        new()
        {
            Code = 0x80073712,
            CodeText = "0x80073712",
            Cause = UpdateFailureCause.Corruption,
            Description = "Corrupcion detectada en el almacen de componentes o archivos del sistema.",
        },
        new()
        {
            Code = 0x8024402C,
            CodeText = "0x8024402C",
            Cause = UpdateFailureCause.NetworkDownload,
            Description = "Error de red o de descarga al buscar o descargar la actualizacion.",
        },
        new()
        {
            Code = 0x80242016,
            CodeText = "0x80242016",
            Cause = UpdateFailureCause.PartiallyApplied,
            Description =
                "Actualizacion a medio aplicar: quedo un estado pendiente de finalizar o revertir.",
        },
    };

    /// <summary>Todos los codigos catalogados, en orden fijo.</summary>
    public static IReadOnlyList<WindowsUpdateErrorInfo> All => Entries;

    /// <summary>Formatea un codigo como 0xXXXXXXXX en mayusculas.</summary>
    public static string Format(uint code)
    {
        return "0x" + code.ToString("X8", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Interpreta un texto hexadecimal (con o sin 0x) a codigo. Devuelve false
    /// ante textos vacios, no numericos o fuera de rango.
    /// </summary>
    public static bool TryParseCode(string? text, out uint code)
    {
        code = 0;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var value = text.Trim();
        if (value.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            value = value[2..];
        }

        if (value.Length == 0 || value.Length > 8)
        {
            return false;
        }

        if (!uint.TryParse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var parsed) ||
            parsed == 0)
        {
            return false;
        }

        code = parsed;
        return true;
    }

    /// <summary>Busca un codigo catalogado. Nunca lanza.</summary>
    public static bool TryGet(uint code, out WindowsUpdateErrorInfo info)
    {
        foreach (var entry in Entries)
        {
            if (entry.Code == code)
            {
                info = entry;
                return true;
            }
        }

        info = null!;
        return false;
    }

    /// <summary>Traduce un codigo; uno no catalogado se describe sin inventar causa.</summary>
    public static string Translate(uint code)
    {
        return TryGet(code, out var info)
            ? info.Description
            : $"Codigo de error no catalogado ({Format(code)}).";
    }
}
