# Arquitectura

> Estado: **2026-12-16, v1.10.0 en desarrollo (no publicada)**. La última
> release publicada es la 1.9.1. Este documento describe la arquitectura
> vigente del árbol de trabajo. Las decisiones históricas y sus alternativas
> están en [`docs/ADR/`](ADR/); el detalle de cambios, en el `CHANGELOG.md`.

## Principios

1. **Decidir y ejecutar están separados.** La interfaz corre sin privilegios;
   solo los ejecutores de limpieza, salud y reparación de Windows Update piden
   UAC.
2. **El plan es el contrato.** Lo que no está en el plan no se toca. El plan
   lleva IDs de grupo, nunca rutas.
3. **Guardas en el punto de uso.** Cada capa que toca disco revalida; no se
   confía en la validación anterior.
4. **Sin dependencias externas.** Solo BCL y WPF; cero paquetes NuGet.
5. **Red solo GitHub.** Se comprueba la versión y, si el usuario lo pide, se
   descarga la actualización de la app. No hay telemetría ni otro destino.
6. **Solo lectura por defecto.** Diagnóstico, salud, recomendaciones y
   diagnóstico de Windows Update no modifican nada; la limpieza exige un plan
   aprobado y la reparación de Windows Update, confirmación por paso.
7. **Honestidad con los datos ausentes.** Un dato que no se pudo leer es «sin
   datos», nunca un valor inventado ni un «correcto» implícito.

## Capas

```text
RongoBoost.App (net10.0-windows, WPF)
  UI, MVVM, navegación, temas, aviso de actualización
  CLI: --execute-plan, --health, --wu-repair, --check-updates
        │ referencia
RongoBoost.Core (net10.0, sin WPF)
  catálogo, guardas, plan, ejecución, salud, diagnóstico,
  recomendaciones, actualizaciones, ajustes, perfiles,
  captura compartida, informe diagnóstico y Windows Update
        │ APIs de Windows (registro, SMBIOS, DXGI, servicios, archivos)
Windows 10/11 x64

RongoBoost.SelfTest (net10.0, consola)
  referencia Core; 1026 comprobaciones sin UI ni elevación
  (158 de ellas de Windows Update)
```

- **App**: 9 páginas (Inicio, Limpiar, Salud, Diagnóstico, Recomendaciones,
  Avanzado, Historial, Ajustes, Acerca de). `AppServices` compone las
  dependencias, incluida la captura compartida de sesión; `MainViewModel`
  mantiene navegación, privilegios y aviso de versión. El manifiesto es
  `asInvoker` con DPI PerMonitorV2.
- **Core**: no conoce WPF. Para el diagnóstico usa el registro, SMBIOS y DXGI a
  través de costuras inyectables (`IRegistryReader`, `IEnvironmentProbe`,
  `ICommandRunner`), de modo que el SelfTest no toca el equipo real. Windows
  Update usa costuras equivalentes (`IWindowsUpdateEvidenceReader`,
  `IUpdateRepairStepExecutor`, `IUpdateFileSystem`).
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

## Perfiles de limpieza

- `CleaningProfile` es un dato: `Id`, `Name`, `Description`, `GroupIds`,
  `IsBuiltIn` y `KeepsSelection`. No mide, no ejecuta y no toca el disco.
- `CleaningProfilePresets` define los integrados **Esencial**, **Gaming**,
  **Streaming** y **Personalizado**. El último conserva la selección actual.
- `CleaningProfileResolver` traduce los Ids contra el catálogo: ignora
  mayúsculas, deduplica, omite desconocidos y grupos protegidos o no
  seleccionables (Trabajo, Importante o bloqueados) con aviso, y devuelve la
  selección efectiva. Un perfil nunca puede marcar lo que la UI no deja marcar.
- `CleaningProfileStore` persiste solo los perfiles personalizados en
  `%LOCALAPPDATA%\RongoBoostApp\cleaning-profiles.json`: `version: 1`, JSON
  estricto (`UnmappedMemberHandling.Disallow`), escritura atómica y tolerancia a
  archivo ausente/roto (lista vacía, sin lanzar).
- `CleaningProfileRules` fija los límites: nombre de hasta 40 caracteres, no
  vacío, sin caracteres de control, no reservado ni duplicado; máximo 20
  perfiles propios; entre 1 y 64 Ids por perfil.
- Aplicar un perfil solo cambia marcas de filas existentes. Las condiciones del
  catálogo, `DryRun`, `AllowProtected`, `PlanValidator` y el veto de Trabajo
  siguen aplicándose igual.

## Captura compartida y «Listo para jugar»

- `SharedCaptureSession` es el punto de entrada único por sesión: contiene
  `SharedDiagnosticsCapture` (envuelve `ISystemDiagnostics`) y
  `SharedFactsCapture` (reutiliza `SystemFactsCollector`). Inicio, Diagnóstico y
  Recomendaciones comparten la captura, de modo que `pnputil` y `dotnet` no se
  vuelven a lanzar al cambiar de página.
- Un refresco explícito (`F5`, «Refrescar» o «Analizar») renueva la captura una
  sola vez y sube su versión; los hechos derivados se recalculan si cambió.
- `ReadinessEvaluator` es lógica pura sobre la captura y produce
  `ReadinessReport`: estado global `Ready` / `Review` / `NoData` (etiquetas
  visibles **Correcto / Revisar / Sin datos**), resumen sin puntuación y seis
  comprobaciones con evidencia y página de destino:
  1. dispositivos con problema (`pnputil`);
  2. controladores a revisar;
  3. redistribuibles faltantes;
  4. espacio libre del disco del sistema (aviso por debajo del 10 %);
  5. reinicio pendiente;
  6. antigüedad del driver de GPU (revisión a partir de **1095 días**).
- Si falta un dato, la comprobación queda en `NoData`; el estado global solo es
  `Ready` si todas están en `Ready`. No consulta red, no pide UAC y no modifica
  nada.
- La sugerencia de frescura del motor de recomendaciones usa **365 días**
  (`RecommendationEngine.GpuDriverRecommendationAgeDays`) y la revisión de
  controladores usa **1095 días** (`DriverReviewPolicy.MaxDriverAgeDays`). Son
  criterios separados y documentados; ninguno afirma que exista una versión
  nueva.

## Salud

- `HealthCommandCatalog`: 8 comandos documentados por Microsoft (SFC, DISM,
  CHKDSK, `powercfg /energy` y limpieza de componentes), con riesgo visible y
  elevación solo al ejecutar.
- `HealthHostIdentity` acepta como anfitrión del ayudante elevado
  `RongoBoost.exe` (artefacto publicado) y `RongoBoost.App.exe` (desarrollo),
  sin distinguir mayúsculas ni depender de la carpeta; cualquier otro proceso
  (SelfTest, `dotnet` u otro) se rechaza sin pedir UAC.
- `HealthPaths` confina resultados e informes a
  `%LOCALAPPDATA%\RongoBoostApp\health\` con nombre GUID y sin puntos de
  reanálisis en el camino; `HealthResultStore` los lee y escribe.
- CLI: `--health <id> --result <ruta-guid.json>` (ver `HealthCliParser`).

## Informe diagnóstico local

- `DiagnosticReportInput` reúne los datos ya capturados (hechos, diagnóstico,
  recomendaciones, avisos, historial/salud opcionales y versión de la app).
- `DiagnosticReportOptions` define las secciones y la privacidad. Por defecto
  oculta nombre del equipo, nombre de usuario y rutas personales; historial y
  salud están desactivados salvo petición expresa.
- `DiagnosticReportDocument` es el contrato versionado del JSON
  (`schemaVersion: 1`) con las secciones `system`, `hardware`, `diagnostics`,
  `advice`, `driversToReview`, `runtimes`, `recommendations`, `warnings` y,
  opcionalmente, `history` y `health`.
- `DiagnosticReportBuilder` proyecta la entrada al documento sin leer el
  sistema; `DiagnosticReportRedactor` recorre todas las cadenas (listas y
  objetos anidados) y sustituye variantes de la ruta del perfil, carpetas de
  usuarios, nombre de usuario y nombre del equipo por `%USERPROFILE%`,
  `[usuario]` y `[equipo]` cuando están ocultos.
- `DiagnosticReportJson` serializa en camelCase con cultura invariante;
  `DiagnosticReportHtml` renderiza un HTML autocontenido y escapa el contenido.
- `DiagnosticReportExporter.CreatePreview` construye HTML y JSON **en memoria**
  sin tocar disco. `SaveHtml`, `SaveJson` y `SaveBoth` escriben de forma
  explícita, en UTF-8 sin BOM y con temporal + movimiento atómico en el destino
  elegido por el usuario. Es local y voluntario: no hay subida ni uso de la
  red.
- La interfaz del exportador está integrada en Diagnóstico (ventana con vista
  previa HTML/JSON, opciones de privacidad y guardado), pendiente de validación
  manual; este documento no describe detalles visuales no confirmados.

## Diagnóstico y reparación de Windows Update

Todo el núcleo vive en `RongoBoost.Core.WindowsUpdate` y es de solo lectura hasta
que el usuario confirma un paso ejecutable.

- **Entrada y fuentes.** `WindowsUpdateSnapshotCollector` construye una
  `WindowsUpdateSnapshot` degradando por fuente: eventos 19/20/43 del registro
  de eventos (`wevtutil`, máximo 300), cola de `ReportingEvents.log` (máximo
  4 MB), paquetes `RollupFix` del registro de CBS, y la primera línea `CSI (F)`
  del `CbsPersist_*.log` más reciente solo si hay un fallo `0x800736B3`.
  También lee datos del sistema (espacio, build, reinicio pendiente, WinRE,
  servicing stack, estado de servicios y tamaños de caché). Cada fuente que
  falla queda como no disponible y se refleja en `Availability` y notas.
- **Clasificación.** `WindowsUpdateDiagnosis.Analyze` normaliza y deduplica los
  eventos (`WindowsUpdateParsers`, `WindowsUpdateHistory`, `ReportingEventsParser`)
  y produce `NoData`, `NoFailures`, `Isolated` (un fallo, actualización distinta
  o reintento posterior con éxito) o `Chronic` (mismo error en 2+ KB, 2+
  intentos o build parado más de 21 días si hay fecha) con semáforo
  `Unknown` / `Ok` / `Warning` / `Critical`.
- **Errores y evidencia.** `WindowsUpdateErrorCatalog` traduce 8 códigos
  (`0x800736B3`, `0x800F081F`, `0x800F0922`, `0x80070070`, `0x800F0989`,
  `0x80073712`, `0x8024402C`, `0x80242016`); un código fuera del catálogo queda
  como causa desconocida. Para `0x800736B3` adjunta evidencia del paquete
  `RollupFix` anómalo y de la línea CSI. `UpdatePrerequisitesEvaluator` evalúa
  seis prerrequisitos (espacio, servicing stack, WinRE, reinicio pendiente,
  servicios, caché) con estados `Ok` / `Warning` / `Missing` / `Unknown`.
- **Plan.** `UpdateRepairPlanner.CreatePlan` acota la escalera según patrón y
  causa: sin datos/sin fallos no propone pasos; puntual solo nivel 1; crónico
  según causa (1→2→3, 2→3 o solo 1) y guía informativa de último recurso.
  Niveles: 1 Seguro, 2 Reparador, 3 Avanzado, 4 Último recurso (solo guía).
- **Lista blanca.** `UpdateRepairStepCatalog` es la única fuente de comandos.
  Ids ejecutables: `wu-check-space`, `wu-reset-cache`, `wu-restore-cache`,
  `dism-checkhealth`, `dism-scanhealth`, `dism-restorehealth`, `sfc-scannow`
  y `dism-startcleanup` (los cinco de DISM/SFC reutilizan
  `HealthCommandCatalog`). Las guías `wu-guide-winre-revert` y
  `wu-guide-inplace-upgrade` son informativas y no se ejecutan nunca.
- **Respaldo y restauración.** `UpdateCacheManager` (con `IUpdateFileSystem` y
  `IServiceControl`) detiene `wuauserv`, `bits` y `cryptsvc`, renombra
  `SoftwareDistribution` y `catroot2` a `.old-<fecha>` (nunca borra), y vuelve a
  arrancar los servicios aunque falle un renombrado. Restaurar devuelve el
  respaldo `.old-<fecha>` más reciente y conserva la carpeta actual como
  `.replaced-<fecha>`. Las rutas derivan de `WindowsUpdateLocations`, nunca de
  la línea de comandos.
- **Ejecución.** `UpdateRepairExecutor` (interfaz `IUpdateRepairStepExecutor`)
  aplica un paso: en `DryRun` muestra los comandos y no llama a ningún
  colaborador; sin elevación, un paso que requiere administrador devuelve
  `RequiresElevation` sin tocar nada; los pasos informativos no se ejecutan.
  DISM/SFC usan `IHealthCommandRunner`; el reinicio de servicios, el catálogo de
  comandos y las guías salen de Core.
- **Sesión por pasos.** `UpdateRepairCoordinator` ejecuta el plan ejecutable
  re-evaluando el diagnóstico antes de cada paso, exige `Confirm` (sin
  confirmación no se ejecuta nada), se detiene si el patrón desaparece o un paso
  falla, y limita la sesión (por defecto 20 pasos).
- **CLI elevada.** `WindowsUpdateCliParser` acepta únicamente
  `--wu-repair <id> --result <guid.json> [--log <ruta.log>] [--dry-run]`; el id
  debe estar en la lista blanca y las rutas son directamente hijas de
  `%LOCALAPPDATA%\RongoBoostApp\windows-update` (resultado `.json` con nombre
  GUID de 32 hex; log `.log` con caracteres seguros, hasta 80). No hay rutas
  libres, argumentos desconocidos ni duplicados. Antes de cualquier efecto
  (borrar el resultado previo, crear la raíz, abrir el log o ejecutar el paso)
  rechaza puntos de reanálisis en la raíz, sus padres y la cadena del
  resultado/log, y revalida en cada frontera. `WindowsUpdateRepairCli` deja
  resultado JSON y log, con códigos de salida `0` éxito/simulación, `1` paso
  fallido, `2` petición/ruta inválida, `3` error interno y `4` elevación
  requerida. `WindowsUpdateResultStore` confina resultados y registros con
  `WindowsUpdatePaths`; `Load` y `Save` también rechazan cruzar un reparse. La
  contención de reparse es estática y revalidada, no una apertura atómica:
  queda TOCTOU residual ante un atacante concurrente que intercambie rutas
  entre la comprobación y la operación.
- **Límites.** Sin descargas de actualizaciones o ISO, sin pausar
  actualizaciones, sin políticas de Windows Update y sin editar su registro.
  La interfaz de Windows Update está integrada en Diagnóstico (tarjeta, plan en
  escalera, confirmación por paso y apertura elevada del CLI), pendiente de
  validación manual (no se ha lanzado la GUI); no se describen aquí detalles
  visuales no confirmados.

## Seguridad

- **PathGuard**: normalización canónica, contención por segmento, raíces
  permitidas, prefijos vetados y rechazo de reparse points/UNC/`\\?\`.
- **PlanValidator**: IDs del catálogo, sin duplicados, máximo 200, ventana de
  15 minutos y veto de grupos de trabajo.
- **PlanWorkspacePaths**: confina el ejecutor elevado a su lote temporal y
  valida antes de borrar.
- **Salud / Windows Update**: listas blancas cerradas de comandos, sin shell,
  con elevación solo al ejecutar; resultados y logs confinados a
  `%LOCALAPPDATA%\RongoBoostApp\health` y `...\windows-update`, con nombres GUID
  o seguros y rechazo de puntos de reanálisis.
- **Reparación de Windows Update**: renombrado con respaldo `.old-<fecha>`,
  nunca borrado; restauración conserva `.replaced-<fecha>`; los pasos
  informativos no se lanzan; el ejecutor elevado no usa la red.
- **Informe**: local y voluntario; redacción por defecto; sin subida; escritura
  atómica solo en el destino elegido.
- **Actualizador**: solo HTTPS de GitHub y del repositorio; digest SHA-256 o
  `SHA256SUMS.txt`; nombre de asset saneado; redirecciones revalidadas; staging
  propio; el ejecutable debe venir de ese staging.
- **Límites honestos**: sin firma Authenticode (SmartScreen avisa; el hash no
  acredita autoría), TOCTOU residual en la carpeta temporal y en el almacén de
  Windows Update (las validaciones previas y la revalidación de reparse no son
  una apertura atómica frente a un atacante concurrente que intercambie rutas),
  hardlinks no detectados y elevación con credenciales de otro administrador
  que falla cerrada porque `%TEMP%` no coincide.

## Actualizaciones de la aplicación

- `GitHubReleaseFeed` consulta `api.github.com` con ETag y User-Agent.
- `UpdateChecker` decide SemVer y `UpdateCache` guarda release, ETag y assets.
- El aviso del shell muestra **Actualizar**; al pulsarlo, `CheckFreshAsync`
  ignora caché/ETag y `SelfUpdateService` descarga, verifica, descomprime,
  reemplaza el ejecutable y reinicia.
- Variantes: `self-contained` (sin requisitos) y
  `framework-dependent-net10` (exige .NET 10 Desktop). El nombre del ZIP es la
  puerta de compatibilidad para clientes antiguos.

## Diagnóstico y recomendaciones

- `SystemDiagnostics` lee dispositivos del registro, problemas con `pnputil` y
  redistribuibles; `EnvironmentProbe` aporta SMBIOS/DXGI.
- `HardwareInfo` reúne CPU (registro), placa/chasis (SMBIOS), GPU (DXGI) y
  familia de chipset (AMD/Intel). El modelo exacto del chipset no se inventa.
- `HardwareAdvice` enlaza al chipset de AMD/Intel, al soporte de la placa y al
  driver de la GPU. `DriverReview` marca señales concretas (problema, driver
  genérico, USB no identificado, fecha >3 años), filtra virtuales y se calcula
  sobre la lista completa antes del tope de 12/clase.
- `RecommendationEngine`: 13 reglas con fuente, riesgo y reversibilidad. No
  promete FPS y no aplica nada sola.
- No consulta webs, no descarga y no ofrece BIOS/UEFI. En portátiles, el OEM
  tiene prioridad.

## Datos

- `%LOCALAPPDATA%\RongoBoostApp`: ajustes, historial CSV, logs, caché de versión,
  fondos, perfiles propios (`cleaning-profiles.json`), resultados de salud
  (`health\`) y de Windows Update (`windows-update\`).
- `%TEMP%\RongoBoostApp\plan-<guid>`: plan, informe y lote temporal.
- `%LOCALAPPDATA%\RongoBoostApp\update\staging`: descarga y extracción de la
  actualización.
- Respaldos de caché de Windows Update: `.old-<fecha>` y `.replaced-<fecha>`
  junto a `SoftwareDistribution` y `catroot2` (solo si el usuario confirma o
  restaura ese paso).
- Informe diagnóstico: solo en el destino que elija el usuario.

## Pruebas y CI

- `dotnet build` en Release: 0 errores, 0 advertencias.
- `RongoBoost.SelfTest`: **1026 comprobaciones** (incluidas 158 de Windows
  Update; modelos, PathGuard, catálogo, plan, ejecutor, salud, diagnóstico,
  recomendaciones, perfiles, «Listo para jugar», informe, actualizaciones,
  ajustes y tema). Las pruebas de Windows Update no lanzan comandos reales.
- CI: `windows-latest`, .NET 10, build determinista con advertencias como
  errores y SelfTest. No publica artefactos, no firma y no ejecuta UI.
- Las capturas y la QA manual de ciclos anteriores cubren la interfaz existente;
  la automatización de UI sigue pendiente y las interfaces de Windows Update e
  informe de la 1.10.0 están integradas, pendientes de validación manual (no se
  lanzó la GUI).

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
- Windows Update: servicing stack mínimo desconocido sin dato local ni red;
  build parado >21 días solo con fecha disponible; `CbsPersist` puede requerir
  recorrido amplio; interfaz integrada, pendiente de validación manual.
- WPF está en modo mantenimiento; .NET 10 LTS tiene soporte hasta 2028.
