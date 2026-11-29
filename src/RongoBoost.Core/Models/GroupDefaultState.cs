namespace RongoBoost.Core.Models;

/// <summary>
/// Estado inicial de un grupo en la seleccion del usuario.
/// Sustituye al antiguo booleano <c>DefaultEnabled</c>, que no distinguia
/// entre "desactivado" y "bloqueado por politica" (Trabajo).
/// </summary>
public enum GroupDefaultState
{
    /// <summary>Bloqueado por defecto: riesgo Trabajo. Nunca entra en una
    /// seleccion automatica ni en "limpiar todo".</summary>
    Blocked,

    /// <summary>Desactivado por defecto: riesgos Medio e Importante (opt-in).</summary>
    Off,

    /// <summary>Marcado por defecto: solo riesgo Seguro.</summary>
    On,
}
