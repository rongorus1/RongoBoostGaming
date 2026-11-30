using System.Globalization;

namespace RongoBoost.Core.Updates;

/// <summary>
/// Version SemVer 2.0 (https://semver.org) suficiente para comparar etiquetas
/// de GitHub. Se usa porque <see cref="Version"/> no entiende sufijos como
/// "-beta.2" y compararia "1.10.0" con "1.9.0" de forma incorrecta si se
/// hiciera como cadena.
///
/// - Acepta el prefijo "v" o "V" delante de la version ("v1.2.3").
/// - La comparacion sigue la precedencia oficial: primero mayor, menor y
///   parche; despues la ausencia de prerelease gana ("1.0.0" &gt; "1.0.0-rc.1");
///   despues los identificadores se comparan uno a uno (numericos como numero,
///   alfanumericos en orden ASCII, y un conjunto mas largo gana si comparte
///   prefijo).
/// - Los metadatos de build ("+build") se conservan para mostrarlos pero no
///   participan ni en la comparacion ni en la igualdad.
/// - <see cref="TryParse"/> nunca lanza: devuelve false ante cualquier entrada
///   que no cumpla el formato.
/// </summary>
public readonly struct SemVer : IComparable<SemVer>, IEquatable<SemVer>
{
    private readonly int _major;
    private readonly int _minor;
    private readonly int _patch;
    private readonly string? _prerelease;
    private readonly string? _build;

    private SemVer(int major, int minor, int patch, string? prerelease, string? build)
    {
        _major = major;
        _minor = minor;
        _patch = patch;
        _prerelease = prerelease;
        _build = build;
    }

    /// <summary>Numero mayor.</summary>
    public int Major => _major;

    /// <summary>Numero menor.</summary>
    public int Minor => _minor;

    /// <summary>Numero de parche.</summary>
    public int Patch => _patch;

    /// <summary>Sufijo de prerelease sin el guion ("beta.2"); vacio si no hay.</summary>
    public string Prerelease => _prerelease ?? string.Empty;

    /// <summary>Metadatos de build sin el "+" ("sha.5114f85"); vacio si no hay.</summary>
    public string BuildMetadata => _build ?? string.Empty;

    /// <summary>True si la version lleva sufijo de prerelease.</summary>
    public bool HasPrerelease => !string.IsNullOrEmpty(_prerelease);

    /// <summary>
    /// Interpreta una etiqueta SemVer. Admite espacios alrededor y el prefijo
    /// "v". No lanza: ante cualquier entrada invalida devuelve false y
    /// <paramref name="value"/> queda en su valor por defecto.
    /// </summary>
    /// <param name="text">Texto a interpretar, por ejemplo "v1.2.3-beta.2".</param>
    /// <param name="value">Version interpretada cuando el resultado es true.</param>
    public static bool TryParse(string? text, out SemVer value)
    {
        value = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var span = text.Trim();
        if (span.Length > 1 && (span[0] == 'v' || span[0] == 'V'))
        {
            span = span[1..];
        }

        if (span.Length == 0)
        {
            return false;
        }

        string? build = null;
        var plus = span.IndexOf('+');
        if (plus >= 0)
        {
            build = span[(plus + 1)..];
            span = span[..plus];
            if (!IsValidIdentifiers(build, rejectLeadingZeros: false))
            {
                return false;
            }
        }

        string? prerelease = null;
        var dash = span.IndexOf('-');
        if (dash >= 0)
        {
            prerelease = span[(dash + 1)..];
            span = span[..dash];
            if (!IsValidIdentifiers(prerelease, rejectLeadingZeros: true))
            {
                return false;
            }
        }

        var parts = span.Split('.');
        if (parts.Length != 3 ||
            !TryParseCoreNumber(parts[0], out var major) ||
            !TryParseCoreNumber(parts[1], out var minor) ||
            !TryParseCoreNumber(parts[2], out var patch))
        {
            return false;
        }

        value = new SemVer(major, minor, patch, prerelease, build);
        return true;
    }

    /// <summary>
    /// Convierte un <see cref="Version"/> en SemVer. Los componentes que falten
    /// cuentan como cero ("1.2" equivale a "1.2.0") y el numero de revision se
    /// ignora, porque SemVer solo tiene tres numeros.
    /// </summary>
    /// <param name="version">Version de .NET que se quiere convertir.</param>
    public static SemVer FromVersion(Version version)
    {
        ArgumentNullException.ThrowIfNull(version);

        var major = Math.Max(version.Major, 0);
        var minor = version.Minor < 0 ? 0 : version.Minor;
        var patch = version.Build < 0 ? 0 : version.Build;
        return new SemVer(major, minor, patch, prerelease: null, build: null);
    }

    /// <summary>
    /// Devuelve la parte numerica como <see cref="Version"/>. El sufijo de
    /// prerelease y los metadatos de build se pierden: para mostrarlos, usa
    /// <see cref="ToString"/>.
    /// </summary>
    public Version ToVersion()
    {
        return new Version(_major, _minor, _patch);
    }

    /// <summary>Compara dos versiones por precedencia SemVer 2.0.</summary>
    /// <returns>Negativo si <paramref name="left"/> es anterior, cero si son
    /// equivalentes y positivo si es posterior.</returns>
    public static int Compare(SemVer left, SemVer right)
    {
        return left.CompareTo(right);
    }

    /// <inheritdoc />
    public int CompareTo(SemVer other)
    {
        var result = _major.CompareTo(other._major);
        if (result != 0)
        {
            return result;
        }

        result = _minor.CompareTo(other._minor);
        if (result != 0)
        {
            return result;
        }

        result = _patch.CompareTo(other._patch);
        if (result != 0)
        {
            return result;
        }

        var leftHasPrerelease = HasPrerelease;
        var rightHasPrerelease = other.HasPrerelease;
        if (!leftHasPrerelease && !rightHasPrerelease)
        {
            return 0;
        }

        if (!leftHasPrerelease)
        {
            return 1;
        }

        if (!rightHasPrerelease)
        {
            return -1;
        }

        return ComparePrerelease(Prerelease, other.Prerelease);
    }

    /// <inheritdoc />
    public bool Equals(SemVer other)
    {
        return CompareTo(other) == 0;
    }

    /// <inheritdoc />
    public override bool Equals(object? obj)
    {
        return obj is SemVer other && Equals(other);
    }

    /// <inheritdoc />
    public override int GetHashCode()
    {
        return HashCode.Combine(_major, _minor, _patch, Prerelease);
    }

    /// <summary>Forma canonica: "1.2.3", "1.2.3-beta.2" o "1.2.3+build".</summary>
    public override string ToString()
    {
        var text = $"{_major}.{_minor}.{_patch}";
        if (HasPrerelease)
        {
            text += "-" + Prerelease;
        }

        if (!string.IsNullOrEmpty(_build))
        {
            text += "+" + _build;
        }

        return text;
    }

    /// <summary>Dos versiones son iguales si su precedencia coincide.</summary>
    public static bool operator ==(SemVer left, SemVer right)
    {
        return left.Equals(right);
    }

    /// <summary>Dos versiones son distintas si su precedencia no coincide.</summary>
    public static bool operator !=(SemVer left, SemVer right)
    {
        return !left.Equals(right);
    }

    /// <summary>True si <paramref name="left"/> es anterior a <paramref name="right"/>.</summary>
    public static bool operator <(SemVer left, SemVer right)
    {
        return left.CompareTo(right) < 0;
    }

    /// <summary>True si <paramref name="left"/> es posterior a <paramref name="right"/>.</summary>
    public static bool operator >(SemVer left, SemVer right)
    {
        return left.CompareTo(right) > 0;
    }

    /// <summary>True si <paramref name="left"/> es anterior o igual.</summary>
    public static bool operator <=(SemVer left, SemVer right)
    {
        return left.CompareTo(right) <= 0;
    }

    /// <summary>True si <paramref name="left"/> es posterior o igual.</summary>
    public static bool operator >=(SemVer left, SemVer right)
    {
        return left.CompareTo(right) >= 0;
    }

    // Numero del nucleo: solo digitos, sin signo y sin ceros a la izquierda.
    private static bool TryParseCoreNumber(string text, out int value)
    {
        value = 0;
        if (text.Length == 0 || (text.Length > 1 && text[0] == '0'))
        {
            return false;
        }

        foreach (var character in text)
        {
            if (character is < '0' or > '9')
            {
                return false;
            }
        }

        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value);
    }

    // Conjunto de identificadores separados por '.'. Cada uno debe tener al
    // menos un caracter valido y los puramente numericos del prerelease no
    // admiten ceros a la izquierda ("01" no es valido, "0" si).
    private static bool IsValidIdentifiers(string text, bool rejectLeadingZeros)
    {
        if (text.Length == 0)
        {
            return false;
        }

        foreach (var identifier in text.Split('.'))
        {
            if (identifier.Length == 0)
            {
                return false;
            }

            foreach (var character in identifier)
            {
                var valid = character is >= '0' and <= '9'
                    or >= 'a' and <= 'z'
                    or >= 'A' and <= 'Z'
                    or '-';
                if (!valid)
                {
                    return false;
                }
            }

            if (rejectLeadingZeros &&
                identifier.Length > 1 &&
                identifier[0] == '0' &&
                IsDigits(identifier))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsDigits(string text)
    {
        foreach (var character in text)
        {
            if (character is < '0' or > '9')
            {
                return false;
            }
        }

        return text.Length > 0;
    }

    // Precedencia de sufijos: se comparan identificador a identificador; si uno
    // es prefijo del otro, el conjunto mas largo es posterior ("alpha" < "alpha.1").
    private static int ComparePrerelease(string left, string right)
    {
        var leftParts = left.Split('.');
        var rightParts = right.Split('.');
        var shared = Math.Min(leftParts.Length, rightParts.Length);
        for (var index = 0; index < shared; index++)
        {
            var result = CompareIdentifier(leftParts[index], rightParts[index]);
            if (result != 0)
            {
                return result;
            }
        }

        return leftParts.Length.CompareTo(rightParts.Length);
    }

    // Un identificador numerico siempre es anterior a uno alfanumerico. Los
    // numericos se comparan por longitud y luego en orden, lo que evita
    // desbordamientos con valores mayores que long.
    private static int CompareIdentifier(string left, string right)
    {
        var leftNumeric = IsDigits(left);
        var rightNumeric = IsDigits(right);
        if (leftNumeric && rightNumeric)
        {
            if (left.Length != right.Length)
            {
                return left.Length.CompareTo(right.Length);
            }

            return string.CompareOrdinal(left, right);
        }

        if (leftNumeric)
        {
            return -1;
        }

        if (rightNumeric)
        {
            return 1;
        }

        return string.CompareOrdinal(left, right);
    }
}
