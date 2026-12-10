# Release y publicación

Procedimiento para versionar, compilar y publicar RongoBoost. La fuente de
verdad de la versión es `<Version>` en `Directory.Build.props`; la última
release publicada es la **1.9.1**.

## Versionado

El proyecto sigue [Semantic Versioning 2.0.0](https://semver.org/lang/es/):

| Cambio | Incremento | Ejemplo |
| --- | --- | --- |
| Correcciones compatibles | PATCH | `1.9.1` → `1.9.2` |
| Funcionalidad nueva compatible | MINOR | `1.9.1` → `1.10.0` |
| Cambio incompatible (plan, CLI, formato de historial) | MAJOR | `1.9.1` → `2.0.0` |

Reglas:

- La versión se declara solo en `Directory.Build.props`.
- El tag usa el prefijo `v`: `v1.9.1`.
- El historial vive en [CHANGELOG.md](../CHANGELOG.md).
- Un cambio en el plan o en los códigos de salida de la CLI es un cambio de
  contrato: exige MINOR como mínimo.

## Preparar la versión

1. Actualiza `<Version>` en `Directory.Build.props`.
2. Cierra la sección del `CHANGELOG.md` con fecha.
3. Revisa README, wiki, capturas y `docs/REPO_METADATA.md`.
4. Comprueba que no hay rutas personales en capturas, logs ni documentación.
5. Confirma que `LICENSE`, `PRIVACY.md` y `NOTICE.md` siguen vigentes.

## Compilar y probar

Requisitos: Windows 10/11 x64, .NET SDK 10.0.4xx y PowerShell 5.1+.

```powershell
powershell -File build\build.ps1
```

Criterios:

- 0 errores y **0 advertencias**.
- `SELFTEST OK` y código de salida `0`.
- El árbol de trabajo queda sin residuos de prueba.

## Publicar las dos variantes

El script de release publica, empaqueta y calcula los hashes:

```powershell
# Las dos variantes; necesita los runtime packs en cache o una fuente NuGet
powershell -File build\release.ps1 -NuGetSource https://api.nuget.org/v3/index.json

# Solo la variante ligera (no necesita runtime packs)
powershell -File build\release.ps1 -SkipSelfContained
```

Salida en `release\`:

- `RongoBoost-<versión>-win-x64-self-contained.zip`
- `RongoBoost-<versión>-win-x64-framework-dependent-net10.zip`
- `SHA256SUMS.txt`

Cada ZIP contiene:

- `RongoBoost.exe` (single-file).
- `assets\wallpapers\` (fondos de marca).
- `LICENSE`, `PRIVACY.md`, `NOTICE.md` (MIT exige el aviso en la copia
  distribuida).

La variante `self-contained` no necesita .NET en destino. La
`framework-dependent-net10` exige .NET 10 Desktop Runtime y es la que usa el
actualizador cuando detecta un ejecutable pequeño.

`build\publish.ps1` sigue disponible para publicar solo a `dist\`; también copia
los tres archivos legales.

## Verificar antes de publicar

```powershell
Get-Content release\SHA256SUMS.txt
Get-FileHash release\RongoBoost-<versión>-win-x64-self-contained.zip -Algorithm SHA256
Get-FileHash release\RongoBoost-<versión>-win-x64-framework-dependent-net10.zip -Algorithm SHA256
```

- Los hashes deben coincidir con `SHA256SUMS.txt`.
- Abre cada ZIP y confirma `LICENSE`, `PRIVACY.md`, `NOTICE.md`, `assets\` y el
  ejecutable.
- `ProductVersion` del ejecutable debe incluir el commit del tag:
  `1.9.1+<sha>`.

> **Reproducibilidad:** `ProductVersion` incluye el commit, pero un ZIP
> reconstruido puede no ser byte-idéntico por los metadatos del empaquetado
> single-file. Usa `ProductVersion` y el contenido como prueba de procedencia;
> el SHA-256 publicado corresponde al asset concreto que se descargó.

## Crear el tag y la release

```powershell
$version = "1.9.1"   # el mismo valor de Directory.Build.props
git status
git tag -a "v$version" -m "RongoBoost v$version"
git push origin main
git push origin "v$version"

gh release create "v$version" `
  "release\RongoBoost-$version-win-x64-self-contained.zip" `
  "release\RongoBoost-$version-win-x64-framework-dependent-net10.zip" `
  "release\SHA256SUMS.txt" `
  --title "Rongo Gaming Boost $version" `
  --notes-file RELEASE_NOTES.md
```

Revisa el borrador en GitHub antes de publicarlo. No se sube nada desde los
scripts: la publicación es una decisión explícita.

## Checklist de release

Antes del tag:

- [ ] Versión actualizada en `Directory.Build.props`.
- [ ] `CHANGELOG.md` con sección cerrada y fecha.
- [ ] `powershell -File build\build.ps1` termina en `BUILD OK`.
- [ ] SelfTest imprime `SELFTEST OK` y devuelve `0`.
- [ ] `build\release.ps1` genera los dos ZIP y `SHA256SUMS.txt`.
- [ ] Cada ZIP lleva `LICENSE`, `PRIVACY.md` y `NOTICE.md`.
- [ ] `ProductVersion` incluye el commit que se va a etiquetar.
- [ ] Prueba de humo en una cuenta **sin privilegios**: Inicio, Limpiar
      (`DryRun`), Historial y Avanzado; una simulación no borra nada.
- [ ] UAC: cancelar la elevación no borra nada y se informa.
- [ ] Historial y log contienen la pasada simulada y la real.
- [ ] Red: solo GitHub para comprobar versión y, si el usuario lo pide,
      descargar la actualización. Sin telemetría.
- [ ] README, wiki y capturas coherentes con el estado real.
- [ ] Sin rutas personales ni secretos en el repositorio.
- [ ] `LICENSE` (MIT) y menciones de licencia coherentes.

Después de publicar:

- [ ] Descargar los tres assets y comprobar sus SHA-256.
- [ ] Ejecutar el ZIP self-contained en un equipo sin SDK.
- [ ] Verificar que la release no expone datos personales.
- [ ] Anunciar limitaciones conocidas (sin firma, SmartScreen, BIOS fuera del
      diagnóstico).

## Rollback

1. **No borres el tag** si ya se anunció: publica un PATCH con la corrección.
2. Marca la release anterior como `--latest` solo si retiras la nueva.
3. Si el fallo es de seguridad, publica un aviso en *Security advisories* y
   actualiza [SECURITY.md](../SECURITY.md).
4. Documenta el incidente en `CHANGELOG.md` sin datos personales.

## Automatización pendiente

El workflow [`.github/workflows/ci.yml`](../.github/workflows/ci.yml) compila y
ejecuta el SelfTest con advertencias como errores y build determinista. **No**
crea releases, no firma y no publica artefactos. Añadir un workflow de release
requiere una decisión aparte y revisión de seguridad; mientras tanto, el
procedimiento es `build\release.ps1` + `gh release create`.
