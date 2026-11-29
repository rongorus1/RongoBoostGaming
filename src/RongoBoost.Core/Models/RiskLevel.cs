namespace RongoBoost.Core.Models;

/// <summary>
/// Nivel de riesgo de un grupo de limpieza.
/// Ordenados de menor a mayor impacto para que el valor numerico sirva
/// como umbral (p. ej. "solo hasta Medium").
/// </summary>
public enum RiskLevel
{
    /// <summary>Cache regenerable: borrarla no pierde estado del usuario.</summary>
    Safe,

    /// <summary>Regenerable, pero reconstruirla cuesta tiempo o red.</summary>
    Medium,

    /// <summary>Irreversible o elimina una opcion de recuperacion del sistema.</summary>
    Important,

    /// <summary>Datos de trabajo del usuario: nunca se borra por el producto.</summary>
    Work,
}
