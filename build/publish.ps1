[CmdletBinding()]
param(
    [string]$Configuration = "Release",
    [string]$Runtime = "win-x64",
    [switch]$FrameworkDependent
)

# Publica RongoBoost.App como ejecutable unico en <raiz>\dist.
# Uso: powershell -File build\publish.ps1 [-Configuration Release] [-Runtime win-x64] [-FrameworkDependent]
# Por defecto publica self-contained; -FrameworkDependent genera la variante ligera.
#
# NOTA: con self-contained, dotnet necesita los runtime packs
# (Microsoft.NETCore.App.Runtime.<RID>). Si no estan en la cache local de NuGet,
# la publicacion requiere red y fallara en un entorno offline. Ademas, el
# NuGet.config de este repositorio no declara fuentes: para publicar hay que
# habilitar temporalmente una fuente oficial. El build normal y el SelfTest
# NO requieren esos packs.

$ErrorActionPreference = "Stop"
$repoRoot = Split-Path -Parent $PSScriptRoot
$project = Join-Path $repoRoot "src\RongoBoost.App\RongoBoost.App.csproj"
$distDir = Join-Path $repoRoot "dist"

if (-not (Test-Path $project)) {
    throw "No se encontro el proyecto: $project"
}

$selfContainedArg = if ($FrameworkDependent) { "false" } else { "true" }

Push-Location $repoRoot
try {
    if (Test-Path $distDir) {
        Write-Host "Limpiando $distDir" -ForegroundColor Yellow
        Remove-Item $distDir -Recurse -Force
    }

    Write-Host "==> dotnet publish ($Configuration, $Runtime, self-contained=$selfContainedArg)" -ForegroundColor Cyan

    dotnet publish $project `
        -c $Configuration `
        -r $Runtime `
        --self-contained $selfContainedArg `
        -p:PublishSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:DebugType=none `
        -p:UseAppHost=true `
        -o $distDir `
        --nologo

    if ($LASTEXITCODE -ne 0) {
        throw "dotnet publish fallo con codigo $LASTEXITCODE. Si faltan runtime packs, ejecuta la publicacion con acceso a NuGet."
    }

    # El nombre del ensamblado es RongoBoost.App; el artefacto distribuido se
    # llama RongoBoost.exe, como indican README y las notas de release.
    $publishedExe = Get-ChildItem $distDir -Filter "*.exe" | Select-Object -First 1
    if ($null -eq $publishedExe) {
        throw "dotnet publish no genero ningun ejecutable en $distDir."
    }

    $finalExe = Join-Path $distDir "RongoBoost.exe"
    if ($publishedExe.FullName -ne $finalExe) {
        Move-Item $publishedExe.FullName $finalExe -Force
    }

    # MIT exige el aviso en la copia distribuida. Van junto al ejecutable para
    # que cualquier ZIP que se construya desde dist los incluya.
    foreach ($legal in @("LICENSE", "PRIVACY.md", "NOTICE.md")) {
        $source = Join-Path $repoRoot $legal
        if (-not (Test-Path $source)) {
            throw "Falta el archivo legal obligatorio: $source"
        }

        Copy-Item $source (Join-Path $distDir $legal) -Force
    }

    Write-Host ""
    Write-Host "PUBLISH OK -> $distDir" -ForegroundColor Green
    exit 0
}
catch {
    Write-Host ""
    Write-Host "PUBLISH FAILED: $($_.Exception.Message)" -ForegroundColor Red
    exit 1
}
finally {
    Pop-Location
}
