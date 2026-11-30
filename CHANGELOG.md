# Changelog

Todos los cambios relevantes de este proyecto se documentan en este archivo.

El formato sigue [Keep a Changelog](https://keepachangelog.com/es-ES/1.1.0/)
y el proyecto se adhiere a
[Semantic Versioning](https://semver.org/lang/es/).

## [Unreleased]

### Added

- `SUPPORT.md` con canales de ayuda, qué incluir en un reporte y qué datos no
  publicar.
- `.github/CODEOWNERS` con `@rongorus1` como propietario por defecto.
- `docs/RELEASE.md`: versionado SemVer, build, publicación, empaquetado,
  checksums, checklist de release, notas y rollback.
- `docs/SCREENSHOTS.md`: proceso de captura, higiene de datos, nombres y
  mantenimiento.
- `docs/REPO_METADATA.md`: descripción, *topics*, ajustes de GitHub y comandos
  de `gh`.
- Wiki completa en `docs/wiki/`: portada, primeros pasos, arquitectura,
  seguridad, grupos, privacidad, build y release, FAQ, solución de problemas,
  contribución, seguridad y guía de publicación.
- Capturas `inicio.png`, `limpiar.png`, `avanzado.png`, `historial.png` y
  `acerca.png` en `docs/assets/screenshots/`.
- Identidad de marca en `assets/branding/`: tres propuestas de monograma, un
  logotipo, un lockup, la hoja de contactos, la prueba de legibilidad a 16–48 px,
  el manual `BRAND.md` y un prompt de respaldo para nano banana.

### Changed

- **Icono de la aplicación.** `assets/rongo.ico` pasa a la marca A (`R` en
  curvas sobre baldosa verde‑cian) con siete tamaños de 16 a 256 px y alfa real,
  en lugar del icono heredado. README y `assets/README.md` documentan la marca.
- **Licencia MIT.** `LICENSE` pasa del texto propietario al texto estándar MIT
  (`Copyright (c) 2026 Rongorus`). README, CONTRIBUTING, SECURITY, PRIVACY y la
  wiki se actualizan para reflejarlo.
- README reescrito: estado real, badges, funciones implementadas frente a
  planificadas, capturas, arquitectura, seguridad, privacidad, roadmap y enlaces
  a la wiki.
- CONTRIBUTING, SECURITY y PRIVACY alineados con el estado real: elevación por
  plan, `PlanValidator`, rutas locales exactas y limitaciones conocidas.
- `docs/SAFETY.md`: `C:\Program Files` y `C:\Program Files (x86)` figuran como
  raíces permitidas (necesarias para la caché de Steam); se mantienen vetados
  los datos de usuario, `System32`, `SysWOW64`, `WinSxS`, `Windows\Installer` y
  Windows Defender.

### Fixed

- Contraste y estilos del tema oscuro corregidos en las vistas implementadas.
- Enlaces relativos de README, CONTRIBUTING, SECURITY, PRIVACY, SUPPORT y
  `docs/wiki/*.md` revisados y ajustados a archivos existentes.

## [1.0.0] — 2026-11-29

Primera versión pública. El código de Core está completo y cubierto por el
SelfTest; la interfaz tiene sus páginas implementadas y el tema oscuro
corregido. Publicada en GitHub Releases; sin instalador ni firma de código.

### Added

- Solución `RongoBoost.sln` con tres proyectos: `RongoBoost.Core` (net8.0, sin
  dependencias), `RongoBoost.App` (net8.0-windows, WPF) y
  `RongoBoost.SelfTest` (net8.0, consola).
- Catálogo de **44 grupos** tipados: 13 Seguro, 18 Medio, 3 Importante y 10
  Trabajo, con Id, riesgo, estado por defecto, entradas, exclusiones,
  antigüedad mínima, filtros y condiciones.
- `PathGuard`: normalización canónica, contención por segmento en raíces
  permitidas, prefijos vetados y rechazo de *reparse points*.
- `InventoryScanner`: medición por entrada con exclusiones, edad mínima,
  filtros, recorrido recursivo y motivos de omisión; no sigue enlaces.
- `Cleaner` y `PlanExecutor`: limpieza por entrada, `DryRun`, omisión de
  archivos en uso y resultado por grupo.
- `CleanPlan`, `PlanSerializer` y `PlanValidator`: plan JSON estricto (64 KB),
  versión, antigüedad de 15 minutos, IDs, duplicados, máximo 200, Trabajo
  vetado e Importante condicionado.
- Elevación por plan: interfaz `asInvoker`, plan con IDs, CLI elevada
  `--execute-plan "<plan>" --result "<informe>"` y revalidación en el ejecutor.
- Limpieza profunda: `Windows.old` con `takeown` + `icacls` opcional y
  `dism /Online /Cleanup-Image /StartComponentCleanup`.
- Control de servicios de Windows Update (`wuauserv`, `bits`, `dosvc`) con
  `sc.exe` para el grupo de descargas.
- Historial CSV en `%LOCALAPPDATA%\RongoBoostApp\historial.csv` y log por pasada
  en `%LOCALAPPDATA%\RongoBoostApp\logs`.
- Interfaz WPF con MVVM propio y tema oscuro: Inicio, Limpiar, Avanzado,
  Historial y Acerca de.
- `SelfTest` sin frameworks externos con más de 330 comprobaciones;
  `SELFTEST OK` y código de salida 0.
- Scripts `build\build.ps1` (restore + build + SelfTest) y `build\publish.ps1`
  (publish single-file).
- Integración continua en GitHub Actions (Windows, .NET 8): restore, build
  Release y SelfTest.
- Documentación: README, CHANGELOG, CONTRIBUTING, CODE_OF_CONDUCT, SECURITY,
  PRIVACY, ARCHITECTURE, SAFETY, TESTING, ROADMAP y cuatro ADR.

### Security

- La interfaz nunca se ejecuta elevada; solo el ejecutor del plan se eleva.
- El plan no contiene rutas: solo IDs del catálogo. El ejecutor reconstruye las
  entradas y revalida cada ruta con `PathGuard`.
- Un plan inválido se rechaza completo; no hay ejecución parcial.
- Sin red, sin telemetría y sin paquetes NuGet externos.

### Known limitations

- Sin instalador, sin firma de código y sin actualización automática; Windows
  SmartScreen mostrará un aviso de editor desconocido.
- La interfaz espera el informe elevado un mínimo de 45 minutos (o el timeout de
  DISM más 10), suficiente para la limpieza profunda; el log y el historial
  conservan el desenlace.
- Solo Windows 10/11 x64; no hay build probado para ARM64.
- El vaciado de la papelera no está implementado: el grupo solo se mide.
