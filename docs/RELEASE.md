# Release y publicación

Procedimiento para versionar, compilar y publicar Rongo Gaming Boost. Nada de
este documento implica que exista una release publicada: a día de hoy la versión
1.0.0 está **en preparación**.

## Versionado

El proyecto sigue [Semantic Versioning 2.0.0](https://semver.org/lang/es/):

| Cambio | Incremento | Ejemplo |
| --- | --- | --- |
| Correcciones compatibles | PATCH | `1.0.0` → `1.0.1` |
| Funcionalidad nueva compatible | MINOR | `1.0.0` → `1.1.0` |
| Cambio incompatible (plan, CLI, formato de historial) | MAJOR | `1.0.0` → `2.0.0` |

Reglas:

- La **fuente de verdad** es `<Version>` en `Directory.Build.props`. No se
  duplica en los `.csproj`.
- El tag de Git usa el prefijo `v`: `v1.0.0`, `v1.1.0`, `v2.0.0`.
- Las preversiones usan el formato `1.1.0-preview.1`.
- El historial de cambios se documenta en [CHANGELOG.md](../CHANGELOG.md) con el
  formato [Keep a Changelog](https://keepachangelog.com/es-ES/1.1.0/).
- Un cambio en el formato del plan o en los códigos de salida de la CLI es un
  cambio de contrato: exige MINOR como mínimo y una nota en el CHANGELOG.

## Preparar la versión

1. Actualiza `Directory.Build.props`:

   ```xml
   <Version>1.0.0</Version>
   ```

2. Mueve en `CHANGELOG.md` lo pendiente de `[Unreleased]` a
   `[1.0.0] — AAAA-MM-DD` y deja `[Unreleased]` vacío.
3. Revisa que la documentación no mencione funciones no implementadas:
   [README](../README.md), [docs/ROADMAP.md](ROADMAP.md),
   [docs/wiki/Home.md](wiki/Home.md) y la página de la versión.
4. Comprueba que no hay rutas personales en capturas, logs de ejemplo ni
   documentación.
5. Confirma la licencia vigente en [LICENSE](../LICENSE) (MIT) y que README y
   wiki la mencionan igual.

## Compilar y probar

Requisitos: Windows 10/11 x64, .NET SDK 8.0.4xx y PowerShell 5.1+.

```powershell
# Build reproducible + SelfTest (aborta en el primer error)
powershell -File build\build.ps1

# Equivalente manual
dotnet restore RongoBoost.sln --nologo
dotnet build RongoBoost.sln -c Release --no-restore --nologo
dotnet run --project tests\RongoBoost.SelfTest -c Release --no-build
```

Criterios de aceptación del build:

- 0 errores y **0 advertencias**.
- `SELFTEST OK` y código de salida `0`.
- El árbol de trabajo queda limpio de residuos de prueba (el SelfTest usa
  `%TEMP%\omega-*` y los borra).

## Publicar el binario

```powershell
powershell -File build\publish.ps1 -Runtime win-x64 -SelfContained $true
```

Genera `dist\RongoBoost.exe` como ejecutable único. Notas:

- **La primera publicación self-contained necesita red** para obtener los
  *runtime packs* (`Microsoft.NETCore.App.Runtime.win-x64`), porque
  `NuGet.config` no declara fuentes. Habilita una fuente oficial de forma
  temporal y retírala después.
- `-SelfContained $false` produce un ejecutable framework-dependent: exige el
  runtime .NET 8 de escritorio instalado en el equipo destino.
- Solo `win-x64` está previsto y probado. No publiques `win-arm64` sin probarlo
  antes en hardware real.
- La aplicación no está firmada. Windows SmartScreen mostrará un aviso de
  editor desconocido; es esperado y debe indicarse en las notas.

### Empaquetar y calcular checksum

```powershell
$version = "1.0.0"
$zip = "dist\RongoBoost-$version-win-x64.zip"
Compress-Archive -Path dist\RongoBoost.exe -DestinationPath $zip -Force
Get-FileHash $zip -Algorithm SHA256 | Format-List
Get-FileHash dist\RongoBoost.exe -Algorithm SHA256 | Format-List
```

Publica como adjuntos:

- `RongoBoost-<versión>-win-x64.zip`
- `RongoBoost.exe` (opcional, si el zip no basta)
- `SHA256SUMS.txt` con una línea por archivo

## Checklist de release

Antes de crear el tag:

- [ ] Versión actualizada en `Directory.Build.props`.
- [ ] `CHANGELOG.md` con sección cerrada, fecha y enlaces.
- [ ] `powershell -File build\build.ps1` termina en `BUILD OK`.
- [ ] SelfTest imprime `SELFTEST OK` y devuelve `0`.
- [ ] `dotnet build` sin advertencias nuevas.
- [ ] Publicación generada y ejecutada en una cuenta **sin privilegios**.
- [ ] Prueba de humo en simulación: Inicio, Limpiar (`DryRun`), Historial y
      Avanzado abren; una simulación no borra nada.
- [ ] Prueba de humo real solo en una máquina de pruebas, con copia de
      seguridad y grupos Seguro.
- [ ] UAC: cancelar la elevación no borra nada y se informa.
- [ ] Historial y log contienen la pasada simulada y la real.
- [ ] Sin telemetría ni conexiones de red (revisión manual; no hay cliente HTTP).
- [ ] README, wiki y capturas coherentes con el estado real.
- [ ] Sin rutas personales ni secretos en el repositorio.
- [ ] `LICENSE` (MIT) y menciones de licencia coherentes.
- [ ] Checksums calculados y verificados.

Después de publicar:

- [ ] Descargar el artefacto publicado y comprobar el SHA-256.
- [ ] Instalar/ejecutar en un equipo limpio (sin SDK) si es self-contained.
- [ ] Verificar que la release no expone datos personales en capturas o notas.
- [ ] Anunciar limitaciones conocidas.

## Crear el tag y la release

```powershell
git status
git tag -a v1.0.0 -m "Rongo Gaming Boost v1.0.0"
git push origin main
git push origin v1.0.0

gh release create v1.0.0 `
  "dist\RongoBoost-1.0.0-win-x64.zip" `
  "dist\SHA256SUMS.txt" `
  --title "Rongo Gaming Boost v1.0.0" `
  --notes-file RELEASE_NOTES.md `
  --latest
```

Si la release es una preversión, añade `--prerelease`. Revisa el borrador en
GitHub antes de publicarlo.

## Plantilla de notas

```markdown
## Rongo Gaming Boost v1.0.0

Primera versión funcional: limpieza por grupos con plan aprobado, simulación,
elevación separada e historial local.

### Incluido
- Catálogo de 44 grupos (13 Seguro, 18 Medio, 3 Importante, 10 Trabajo).
- Escáner, limpieza y `DryRun` en Core.
- Plan JSON con IDs y validación completa; ejecutor elevado con revalidación.
- Limpieza profunda: Windows.old y DISM.
- Historial CSV y log por pasada.

### Limitaciones conocidas
- Sin instalador ni firma de código; SmartScreen avisará.
- Página Avanzado y tema oscuro con ajustes pendientes.
- Solo Windows 10/11 x64.
- No hay actualización automática ni comprobación de red.

### Requisitos
- Windows 10 (1809+) o Windows 11, x64.
- Nada más si usas el paquete self-contained.

### Verificación
SHA-256: `<pegar aquí>`
```

## Rollback

Si una release sale mal:

1. **No borres el tag** si ya se anunció: publica una versión PATCH con la
   corrección.
2. Marca la release anterior como `--latest` solo si la nueva se retira.
3. Si el fallo afecta a seguridad, publica un aviso en *Security advisories* y
   actualiza [SECURITY.md](../SECURITY.md).
4. Documenta el incidente en `CHANGELOG.md` sin datos personales.

## Automatización pendiente

El workflow [`.github/workflows/ci.yml`](../.github/workflows/ci.yml) solo
compila y ejecuta el SelfTest. **No** crea releases, no firma y no publica
artefactos. Añadir un workflow de release requiere una decisión aparte y
revisión de seguridad.
