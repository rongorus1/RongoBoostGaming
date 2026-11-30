namespace RongoBoost.Core.Diagnostics;

/// <summary>
/// Ids estables de los redistribuibles que revisa el diagnostico. Son parte del
/// contrato publico: la UI los usa para ordenar, filtrar y enlazar.
/// </summary>
public static class RuntimeIds
{
    /// <summary>Visual C++ 2015-2022, arquitectura x64.</summary>
    public const string VcRuntimeX64 = "vcpp-x64";

    /// <summary>Visual C++ 2015-2022, arquitectura x86.</summary>
    public const string VcRuntimeX86 = "vcpp-x86";

    /// <summary>DirectX heredado (d3dx9_43.dll y d3dcompiler_47.dll).</summary>
    public const string DirectXLegacy = "directx-legacy";

    /// <summary>Microsoft Windows Desktop Runtime 8.</summary>
    public const string DotnetDesktop8 = "dotnet-desktop-8";

    /// <summary>Media Feature Pack (solo ediciones N de Windows).</summary>
    public const string MediaFeaturePack = "media-feature-pack";
}

/// <summary>
/// Un redistribuible que los juegos o sus launchers suelen necesitar.
/// <see cref="Detected"/> significa "presente en este equipo". El producto nunca
/// instala ni descarga nada: <see cref="DownloadUrl"/> es para que el usuario
/// decida.
/// </summary>
public sealed record RuntimeInfo
{
    /// <summary>Id estable, uno de <see cref="RuntimeIds"/>.</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>Nombre para mostrar.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>La ausencia del redistribuible suele impedir jugar.</summary>
    public bool RequiredForGaming { get; init; }

    /// <summary>El redistribuible esta presente en este equipo.</summary>
    public bool Detected { get; init; }

    /// <summary>
    /// Version declarada por Windows, si la hay: el valor del registro para
    /// VC++ (p. ej. <c>v14.52.37029.00</c>) o la version del runtime para .NET.
    /// </summary>
    public string? Version { get; init; }

    /// <summary>Enlace oficial de descarga (el producto no descarga nada).</summary>
    public string DownloadUrl { get; init; } = string.Empty;

    /// <summary>Motivo en lenguaje llano: por que importa y que se ha visto.</summary>
    public string Why { get; init; } = string.Empty;

    /// <summary>
    /// Solo para VC++: la version instalada es anterior a 14.30 (VS 2022).
    /// Campo adicional al contrato base; el valor por defecto es false.
    /// </summary>
    public bool IsOutdated { get; init; }
}
