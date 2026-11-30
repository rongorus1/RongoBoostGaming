namespace RongoBoost.Core.Diagnostics;

/// <summary>
/// Evidencia reunida para evaluar los redistribuibles, ya extraida del equipo.
/// Es un dato puro: permite que la evaluacion sea determinista y que las
/// pruebas inyecten cualquier combinacion sin tocar el registro ni ejecutar
/// comandos.
///
/// Un valor <c>null</c> significa "no se pudo comprobar", que no es lo mismo
/// que "no esta instalado" (<c>false</c>).
/// </summary>
public sealed record RuntimeEvidence
{
    /// <summary>VC++ x64: el DWORD <c>Installed</c> del registro.</summary>
    public bool? VcRuntimeX64Installed { get; init; }

    /// <summary>VC++ x64: el valor <c>Version</c> (p. ej. <c>v14.52.37029.00</c>).</summary>
    public string? VcRuntimeX64Version { get; init; }

    /// <summary>VC++ x86: el DWORD <c>Installed</c> del registro.</summary>
    public bool? VcRuntimeX86Installed { get; init; }

    /// <summary>VC++ x86: el valor <c>Version</c>.</summary>
    public string? VcRuntimeX86Version { get; init; }

    /// <summary>Existe <c>d3dx9_43.dll</c> en System32 o SysWOW64.</summary>
    public bool? D3dx9Present { get; init; }

    /// <summary>Existe <c>d3dcompiler_47.dll</c> en System32 o SysWOW64.</summary>
    public bool? D3dCompiler47Present { get; init; }

    /// <summary>Lineas crudas de <c>dotnet --list-runtimes</c>.</summary>
    public IReadOnlyList<string> DotnetRuntimes { get; init; } = Array.Empty<string>();

    /// <summary><c>dotnet --list-runtimes</c> respondio correctamente.</summary>
    public bool DotnetProbeAvailable { get; init; }

    /// <summary>
    /// Pista secundaria: alguna vista del registro declara un
    /// Microsoft.WindowsDesktop.App 8.0.x. Solo se usa si el sondeo directo no
    /// esta disponible.
    /// </summary>
    public bool? DotnetDesktop8InRegistry { get; init; }

    /// <summary>Valor <c>EditionID</c> de Windows (p. ej. "Professional", "CoreN").</summary>
    public string? WindowsEditionId { get; init; }
}
