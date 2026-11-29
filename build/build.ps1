[CmdletBinding()]
param(
    [string]$Configuration = "Release",
    [switch]$NoTest
)

# Build reproducible de la solucion RongoBoost.
# Uso: powershell -File build\build.ps1 [-Configuration Release] [-NoTest]
# Aborta con codigo distinto de 0 en el primer error.

$ErrorActionPreference = "Stop"
$repoRoot = Split-Path -Parent $PSScriptRoot
$solution = Join-Path $repoRoot "RongoBoost.sln"
$selfTest = Join-Path $repoRoot "tests\RongoBoost.SelfTest\RongoBoost.SelfTest.csproj"

if (-not (Test-Path $solution)) {
    throw "No se encontro la solucion: $solution"
}

function Invoke-Step {
    param(
        [string]$Name,
        [scriptblock]$Action
    )

    Write-Host ""
    Write-Host "==> $Name" -ForegroundColor Cyan
    & $Action
    if ($LASTEXITCODE -ne 0) {
        throw "El paso '$Name' fallo con codigo $LASTEXITCODE."
    }
}

Push-Location $repoRoot
try {
    Invoke-Step "dotnet restore" {
        dotnet restore $solution --nologo
    }

    Invoke-Step "dotnet build ($Configuration)" {
        dotnet build $solution -c $Configuration --no-restore --nologo
    }

    if ($NoTest) {
        Write-Host ""
        Write-Host "==> SelfTest omitido (-NoTest)" -ForegroundColor Yellow
    }
    else {
        Invoke-Step "SelfTest" {
            dotnet run --project $selfTest -c $Configuration --no-build
        }
    }

    Write-Host ""
    Write-Host "BUILD OK ($Configuration)" -ForegroundColor Green
    exit 0
}
catch {
    Write-Host ""
    Write-Host "BUILD FAILED: $($_.Exception.Message)" -ForegroundColor Red
    exit 1
}
finally {
    Pop-Location
}
