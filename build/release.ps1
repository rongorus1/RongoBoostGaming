[CmdletBinding()]
param(
    [string]$Configuration = "Release",
    [string]$Runtime = "win-x64",
    [string]$NuGetSource = "",
    [switch]$SkipSelfContained,
    [switch]$SkipFrameworkDependent
)

# Construye las dos variantes, mete LICENSE/PRIVACY/NOTICE en cada ZIP y
# escribe release\SHA256SUMS.txt. No publica en GitHub: eso lo decide el usuario.
#
# Uso normal:
#   powershell -File build\release.ps1
#   powershell -File build\release.ps1 -SkipSelfContained
#   powershell -File build\release.ps1 -NuGetSource https://api.nuget.org/v3/index.json
#
# La variante self-contained necesita los runtime packs. Si no estan en la
# cache local, pasa -NuGetSource y el script habilitara una fuente temporal,
# restaurando NuGet.config al terminar.

$ErrorActionPreference = "Stop"
$repoRoot = Split-Path -Parent $PSScriptRoot
$project = Join-Path $repoRoot "src\RongoBoost.App\RongoBoost.App.csproj"
$distRoot = Join-Path $repoRoot "dist"
$releaseDir = Join-Path $repoRoot "release"
$propsPath = Join-Path $repoRoot "Directory.Build.props"
$nugetConfig = Join-Path $repoRoot "NuGet.config"
$legalFiles = @("LICENSE", "PRIVACY.md", "NOTICE.md")

if (-not (Test-Path $project)) {
    throw "No se encontro el proyecto: $project"
}

if (-not (Test-Path $propsPath)) {
    throw "No se encontro Directory.Build.props"
}

[xml]$props = Get-Content $propsPath
$version = ($props.Project.PropertyGroup |
    ForEach-Object { $_.Version } |
    Where-Object { -not [string]::IsNullOrWhiteSpace($_) } |
    Select-Object -First 1)

if ([string]::IsNullOrWhiteSpace($version)) {
    throw "Directory.Build.props no declara <Version>."
}

foreach ($legal in $legalFiles) {
    if (-not (Test-Path (Join-Path $repoRoot $legal))) {
        throw "Falta el archivo legal obligatorio: $legal"
    }
}

$nugetBackup = $null
if (-not [string]::IsNullOrWhiteSpace($NuGetSource)) {
    if (-not (Test-Path $nugetConfig)) {
        throw "No se encontro NuGet.config para la fuente temporal."
    }

    $nugetBackup = [IO.File]::ReadAllBytes($nugetConfig)
    $temporaryConfig = @"
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="release-temp" value="$NuGetSource" />
  </packageSources>
</configuration>
"@
    [IO.File]::WriteAllText(
        $nugetConfig,
        $temporaryConfig,
        (New-Object System.Text.UTF8Encoding($false)))
}

function Publish-Variant {
    param(
        [bool]$SelfContained,
        [string]$Suffix
    )

    $publishDir = Join-Path $distRoot $Suffix
    if (Test-Path $publishDir) {
        Remove-Item $publishDir -Recurse -Force
    }

    New-Item -ItemType Directory -Path $publishDir -Force | Out-Null
    $selfContainedArg = if ($SelfContained) { "true" } else { "false" }

    Write-Host "==> publicando $Suffix (self-contained=$selfContainedArg)" -ForegroundColor Cyan
    $publishOutput = & dotnet publish $project `
        -c $Configuration `
        -r $Runtime `
        --self-contained $selfContainedArg `
        -p:PublishSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:DebugType=none `
        -p:UseAppHost=true `
        -o $publishDir `
        --nologo 2>&1
    $publishOutput | Out-Host

    if ($LASTEXITCODE -ne 0) {
        throw "dotnet publish fallo para $Suffix con codigo $LASTEXITCODE."
    }

    # El ensamblado se llama RongoBoost.App; el artefacto distribuido debe
    # llamarse RongoBoost.exe, igual que en las releases publicadas.
    $publishedExe = Get-ChildItem $publishDir -Filter "*.exe" | Select-Object -First 1
    if ($null -eq $publishedExe) {
        throw "dotnet publish no genero ningun ejecutable para $Suffix."
    }

    $finalExe = Join-Path $publishDir "RongoBoost.exe"
    if ($publishedExe.FullName -ne $finalExe) {
        Move-Item $publishedExe.FullName $finalExe -Force
    }

    foreach ($legal in $legalFiles) {
        Copy-Item (Join-Path $repoRoot $legal) (Join-Path $publishDir $legal) -Force
    }

    $zipName = "RongoBoost-$version-win-x64-$Suffix.zip"
    $zipPath = Join-Path $releaseDir $zipName
    Compress-Archive -Path (Join-Path $publishDir "*") -DestinationPath $zipPath -Force

    return [PSCustomObject]@{
        Name = $zipName
        Path = $zipPath
        Hash = (Get-FileHash $zipPath -Algorithm SHA256).Hash.ToLowerInvariant()
    }
}

try {
    if (Test-Path $distRoot) {
        Remove-Item $distRoot -Recurse -Force
    }

    if (Test-Path $releaseDir) {
        Remove-Item $releaseDir -Recurse -Force
    }

    New-Item -ItemType Directory -Path $releaseDir -Force | Out-Null

    $artifacts = @()
    if (-not $SkipSelfContained) {
        $artifacts += Publish-Variant -SelfContained $true -Suffix "self-contained"
    }

    if (-not $SkipFrameworkDependent) {
        $artifacts += Publish-Variant -SelfContained $false -Suffix "framework-dependent-net10"
    }

    if ($artifacts.Count -eq 0) {
        throw "No se publico ninguna variante."
    }

    $lines = $artifacts | ForEach-Object { "{0}  {1}" -f $_.Hash, $_.Name }
    [IO.File]::WriteAllText(
        (Join-Path $releaseDir "SHA256SUMS.txt"),
        (($lines -join "`r`n") + "`r`n"),
        (New-Object System.Text.UTF8Encoding($false)))

    Write-Host ""
    Write-Host "RELEASE OK ($version)" -ForegroundColor Green
    foreach ($artifact in $artifacts) {
        "  {0}  {1:N0} bytes  {2}" -f $artifact.Name, (Get-Item $artifact.Path).Length, $artifact.Hash
    }
    "  SHA256SUMS.txt"
    Write-Host "Sube los tres archivos con gh release create; no se sube nada automaticamente." -ForegroundColor Yellow
    exit 0
}
catch {
    Write-Host ""
    Write-Host "RELEASE FAILED: $($_.Exception.Message)" -ForegroundColor Red
    exit 1
}
finally {
    if ($null -ne $nugetBackup) {
        [IO.File]::WriteAllBytes($nugetConfig, $nugetBackup)
    }
}
