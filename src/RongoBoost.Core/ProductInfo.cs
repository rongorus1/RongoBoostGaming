namespace RongoBoost.Core;

/// <summary>
/// Metadatos de la aplicación compartidos por las capas.
/// Esta clase es un marcador de la capa Core: todavía no contiene
/// lógica de limpieza ni de análisis de disco.
/// </summary>
public static class ProductInfo
{
    /// <summary>Nombre visible del producto.</summary>
    public const string DisplayName = "Rongo Gaming Boost";

    /// <summary>Identificador corto usado en rutas, logs y ensamblados.</summary>
    public const string ShortName = "RongoBoost";
}
