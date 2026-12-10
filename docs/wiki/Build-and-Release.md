# Build y release

Cómo compilar, probar y publicar RongoBoost. El procedimiento completo,
con checklist y plantilla de notas, está en
[docs/RELEASE.md](https://github.com/rongorus1/RongoBoostGaming/blob/main/docs/RELEASE.md).

## Entorno

- Windows 10 (1809+) o Windows 11, 64 bits.
- .NET SDK 10.0.4xx (`global.json` fija `10.0.100`).
- PowerShell 5.1+.
- Sin paquetes NuGet: `NuGet.config` no declara fuentes.

## Build local

```powershell
# Todo en uno: restore + build Release + SelfTest
powershell -File build\build.ps1

# Variantes
powershell -File build\build.ps1 -Configuration Debug
powershell -File build\build.ps1 -NoTest
```

El script aborta en el primer error y termina con `BUILD OK` o `BUILD FAILED`.

Equivalente manual:

```powershell
dotnet restore RongoBoost.sln --nologo
dotnet build RongoBoost.sln -c Release --no-restore --nologo
dotnet run --project tests\RongoBoost.SelfTest -c Release --no-build
```

Criterios:

- 0 errores y **0 advertencias**.
- `SELFTEST OK` y código de salida `0`.
- Sin residuos de prueba en `%TEMP%` (el SelfTest los limpia).

## Integración continua

[`.github/workflows/ci.yml`](https://github.com/rongorus1/RongoBoostGaming/blob/main/.github/workflows/ci.yml)
se ejecuta en `windows-latest` con .NET 10:

1. checkout;
2. `dotnet restore`;
3. `dotnet build -c Release`;
4. SelfTest.

Solo compila y prueba. **No** publica artefactos, no firma y no crea releases.

## Publicar

```powershell
# Las dos variantes, con los archivos legales y SHA256SUMS
powershell -File build\release.ps1 -NuGetSource https://api.nuget.org/v3/index.json

# Solo la variante ligera (no necesita runtime packs)
powershell -File build\release.ps1 -SkipSelfContained

# Solo a dist\, sin ZIP (por defecto self-contained)
powershell -File build\publish.ps1 -Runtime win-x64

# Variante ligera framework-dependent
powershell -File build\publish.ps1 -FrameworkDependent
```

`build\release.ps1` genera en `release\`:

- `RongoBoost-<versión>-win-x64-self-contained.zip`
- `RongoBoost-<versión>-win-x64-framework-dependent-net10.zip`
- `SHA256SUMS.txt`

Cada ZIP incluye `RongoBoost.exe`, `assets\wallpapers\`, `LICENSE`,
`PRIVACY.md` y `NOTICE.md`. `build\publish.ps1` también copia los tres archivos
legales a `dist\`.

### Self-contained frente a framework-dependent

| Modo | Ventaja | Inconveniente |
| --- | --- | --- |
| `self-contained` | Funciona sin instalar .NET. | Más pesado; la primera publicación necesita los *runtime packs*. |
| `framework-dependent-net10` | ZIP de ~1,6 MB. | Exige .NET 10 Desktop Runtime en el equipo destino. |

> **Aviso de red:** con self-contained, si los *runtime packs* no están en la
> caché local, `dotnet publish` fallará porque no hay fuentes NuGet. Pasa
> `-NuGetSource` a `release.ps1`; el script restaura `NuGet.config` al terminar.
> El build normal no necesita red.

## Versionado

- Fuente de verdad: `<Version>` en `Directory.Build.props`.
- Formato: [SemVer](https://semver.org/lang/es/) `MAJOR.MINOR.PATCH`.
- Tag: `v1.9.1`, `v1.10.0`, `v2.0.0`.
- Cada release actualiza `CHANGELOG.md` y mueve lo pendiente de `Unreleased`.
- Un cambio en el plan, la CLI o el historial es un cambio de contrato: MINOR
  como mínimo.

## Empaquetar y verificar

`build\release.ps1` ya empaqueta las dos variantes, copia `LICENSE`,
`PRIVACY.md` y `NOTICE.md`, y escribe `release\SHA256SUMS.txt`. Comprueba:

```powershell
Get-Content release\SHA256SUMS.txt
Get-FileHash release\RongoBoost-<versión>-win-x64-self-contained.zip -Algorithm SHA256
Get-FileHash release\RongoBoost-<versión>-win-x64-framework-dependent-net10.zip -Algorithm SHA256
```

Abre cada ZIP y confirma el ejecutable, `assets\` y los tres archivos legales.
Comprueba el hash después de descargar el artefacto publicado.

## Checklist mínimo de release

- [ ] Versión y CHANGELOG actualizados.
- [ ] Build en `BUILD OK`, SelfTest en `SELFTEST OK`.
- [ ] Sin advertencias nuevas.
- [ ] `build\release.ps1` genera los dos ZIP y `SHA256SUMS.txt`.
- [ ] Cada ZIP lleva `LICENSE`, `PRIVACY.md` y `NOTICE.md`.
- [ ] `ProductVersion` incluye el commit del tag.
- [ ] Publicación ejecutada en una cuenta sin privilegios.
- [ ] Simulación revisada; una pasada real solo en máquina de pruebas.
- [ ] UAC cancelado no borra nada.
- [ ] Historial y log correctos.
- [ ] Sin rutas personales en capturas, notas ni documentos.
- [ ] Licencia MIT coherente en README, LICENSE y wiki.
- [ ] Checksums calculados y verificados tras la descarga.

## Firma de código

**No implementada.** Windows SmartScreen mostrará un aviso de editor
desconocido. No prometas en las notas una firma que no existe. La firma y la
verificación de integridad del ejecutor están en el roadmap de v2.

## Distribución

- Canal previsto: releases de GitHub con un zip y su SHA-256.
- No hay instalador, autoactualización ni paquetes en GitHub Packages.
- No publiques builds desde una carpeta con datos personales o logs.
