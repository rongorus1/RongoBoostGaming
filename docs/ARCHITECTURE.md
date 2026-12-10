# Arquitectura

> Estado: **2026-12-09, v1.9.1**. Este documento describe la arquitectura
> vigente. Las decisiones históricas y sus alternativas están en
> [`docs/ADR/`](ADR/); el detalle de cambios, en el `CHANGELOG.md`.

## Principios

1. **Decidir y ejecutar están separados.** La interfaz corre sin privilegios;
   solo el ejecutor de limpieza y el de salud piden UAC.
2. **El plan es el contrato.** Lo que no está en el plan no se toca. El plan
   lleva IDs de grupo, nunca rutas.
3. **Guardas en el punto de uso.** Cada capa que toca disco revalida; no se
   confía en la validación anterior.
4. **Sin dependencias externas.** Solo BCL y WPF; cero paquetes NuGet.
5. **Red solo GitHub.** Se comprueba la versión y, si el usuario lo pide, se
   descarga la actualización. No hay telemetría ni otro destino.
6. **Solo lectura por defecto.** Diagnóstico, salud y recomendaciones no
   modifican nada; la limpieza exige un plan aprobado.

## Capas

```text
RongoBoost.App (net10.0-windows, WPF)
  UI, MVVM, navegación, temas, aviso de actualización
        │ referencia
RongoBoost.Core (net10.0, sin WPF)
  catálogo, guardas, plan, ejecución, salud, diagnóstico,
  recomendaciones, actualizaciones y ajustes
        │ APIs de Windows (registro, SMBIOS, DXGI, servicios, archivos)
Windows 10/11 x64

RongoBoost.SelfTest (net10.0, consola)
  referencia Core; 733 comprobaciones sin UI ni elevación
```

- **App**: 9 páginas (Inicio, Limpiar, Salud, Diagnóstico, Recomendaciones,
  Avanzado, Historial, Ajustes, Acerca de). `AppServices` compone las
  dependencias; `MainViewModel` mantiene navegación, privilegios y aviso de
  versión. El manifiesto es `asInvoker` con DPI PerMonitorV2.
- **Core**: no conoce WPF. Para el diagnóstico usa el registro, SMBIOS y DXGI a
  través de costuras inyectables (`IRegistryReader`, `IEnvironmentProbe`,
  `ICommandRunner`), de modo que el SelfTest no toca el equipo real.
- **SelfTest**: consola sin frameworks externos. Descubre suites por atributo y
  ejecuta comprobaciones herméticas; la UI se valida aparte con capturas y
  pruebas manuales.

## Flujo de limpieza

```text
UI (sin privilegios)
  └─ PlanRunner escribe %TEMP%\RongoBoostApp\plan-<guid>\plan.json
       └─ UAC (runas) → RongoBoost.exe --execute-plan … --result …
            ├─ PlanWorkspacePaths valida lote, nombres y reparse points
            ├─ PlanSerializer carga JSON estricto (64 KB, sin campos extra)
            ├─ PlanValidator valida versión, 15 min, IDs, máximo 200, Trabajo
            ├─ PlanExecutor aplica con Cleaner y PathGuard en cada entrada
            └─ informe JSON → la UI lo lee y añade historial
```

- La UI nunca se eleva.
- El ejecutor no acepta rutas libres: solo `plan-<guid>\plan.json` y
  `result.json` bajo `%TEMP%\RongoBoostApp`.
- Un plan inválido se rechaza entero; no hay ejecución parcial.

## Seguridad

- **PathGuard**: normalización canónica, contención por segmento, raíces
  permitidas, prefijos vetados y rechazo de reparse points/UNC/`\\?\`.
- **PlanValidator**: IDs del catálogo, sin duplicados, máximo 200, ventana de
  15 minutos y veto de grupos de trabajo.
- **PlanWorkspacePaths**: confina el ejecutor elevado a su lote temporal y
  valida antes de borrar.
- **Salud**: lista blanca cerrada de 8 comandos, sin shell, con elevación solo
  al ejecutar y ruta de informe GUID bajo `%LOCALAPPDATA%`.
- **Actualizador**: solo HTTPS de GitHub y del repositorio; digest SHA-256 o
  `SHA256SUMS.txt`; nombre de asset saneado; redirecciones revalidadas; staging
  propio; el ejecutable debe venir de ese staging.
- **Límites honestos**: sin firma Authenticode (SmartScreen avisa; el hash no
  acredita autoría), TOCTOU estrecho en la carpeta temporal, hardlinks no
  detectados y elevación con credenciales de otro administrador que falla
  cerrada porque `%TEMP%` no coincide.

## Actualizaciones

- `GitHubReleaseFeed` consulta `api.github.com` con ETag y User-Agent.
- `UpdateChecker` decide SemVer y `UpdateCache` guarda release, ETag y assets.
- El aviso del shell muestra **Actualizar**; al pulsarlo, `CheckFreshAsync`
  ignora caché/ETag y `SelfUpdateService` descarga, verifica, descomprime,
  reemplaza el ejecutable y reinicia.
- Variantes: `self-contained` (sin requisitos) y
  `framework-dependent-net10` (exige .NET 10 Desktop). El nombre del ZIP es la
  puerta de compatibilidad para clientes antiguos.

## Diagnóstico

- `SystemDiagnostics` lee dispositivos del registro, problemas con `pnputil` y
  redistribuibles; `EnvironmentProbe` aporta SMBIOS/DXGI.
- `HardwareInfo` reúne CPU (registro), placa/chasis (SMBIOS), GPU (DXGI) y
  familia de chipset (AMD/Intel). El modelo exacto del chipset no se inventa.
- `HardwareAdvice` enlaza al chipset de AMD/Intel, al soporte de la placa y al
  driver de la GPU. `DriverReview` marca señales concretas (problema, driver
  genérico, USB no identificado, fecha >3 años), filtra virtuales y se calcula
  sobre la lista completa antes del tope de 12/clase.
- No consulta webs, no descarga y no ofrece BIOS/UEFI. En portátiles, el OEM
  tiene prioridad.

## Salud y recomendaciones

- `HealthCommandCatalog`: 8 comandos documentados por Microsoft (SFC, DISM,
  CHKDSK, `powercfg /energy` y limpieza de componentes), con riesgo visible.
- `RecommendationEngine`: 13 reglas con fuente, riesgo y reversibilidad. No
  promete FPS y no aplica nada sola.

## Datos

- `%LOCALAPPDATA%\RongoBoostApp`: ajustes, historial CSV, logs, caché de versión,
  fondos y datos de salud.
- `%TEMP%\RongoBoostApp\plan-<guid>`: plan, informe y lote temporal.
- `%LOCALAPPDATA%\RongoBoostApp\update\staging`: descarga y extracción de la
  actualización.

## Pruebas y CI

- `dotnet build` en Release: 0 errores, 0 advertencias.
- `RongoBoost.SelfTest`: **733 comprobaciones** (modelos, PathGuard, catálogo,
  plan, ejecutor, salud, diagnóstico, actualizaciones, ajustes y tema).
- CI: `windows-latest`, .NET 10, build determinista con advertencias como
  errores y SelfTest. No publica artefactos, no firma y no ejecuta UI.
- Las capturas y la QA manual cubren la interfaz; la automatización de UI sigue
  pendiente.

## ADRs

- [0001 — WPF sobre .NET 8](ADR/0001-wpf-dotnet8.md) (sustituido por 0005)
- [0002 — Elevación por plan](ADR/0002-elevacion-por-plan.md)
- [0003 — Sin dependencias externas](ADR/0003-sin-dependencias-externas.md)
- [0004 — Entradas por grupo y raíces](ADR/0004-entradas-por-grupo-y-raices.md)
- [0005 — Migración a .NET 10](ADR/0005-dotnet10.md)

## Límites conocidos

- Sin firma de código: SmartScreen avisa y el hash no acredita autoría.
- TOCTOU y hardlinks: el alcance está acotado, no eliminado.
- Elevación con credenciales de otro administrador: falla cerrada.
- Chipset: solo familia; el modelo exacto depende de la placa.
- Sin comparación automática con la última versión de cada driver.
- BIOS/UEFI fuera del diagnóstico.
- WPF está en modo mantenimiento; .NET 10 LTS tiene soporte hasta 2028.
