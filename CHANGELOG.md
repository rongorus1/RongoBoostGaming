# Changelog

Todos los cambios relevantes de este proyecto se documentan en este archivo.

El formato sigue [Keep a Changelog](https://keepachangelog.com/es-ES/1.1.0/)
y el proyecto se adhiere a
[Semantic Versioning](https://semver.org/lang/es/).

## [1.10.0] — En desarrollo (no publicada) · 2026-12-16

> Esta versión **no está publicada**: no hay release, tag ni binarios
> distribuidos. La última release publicada es la 1.9.1. El estado de
> verificación actual es build 0 errores / 0 advertencias y
> **1026 comprobaciones PASS / 0 FAIL** (158 de ellas de Windows Update), sin
> comandos reales ejecutados. Las interfaces de Windows Update y del informe
> diagnóstico ya están integradas en la app, pendientes de validación manual
> (no se ha lanzado la GUI).

### Added

- **Salud acepta el artefacto publicado.** `HealthHostIdentity` reconoce
  `RongoBoost.exe` (nombre del publish) y `RongoBoost.App.exe` (desarrollo)
  sin distinguir mayúsculas ni depender de la carpeta; rechaza cualquier otro
  anfitrión (`dotnet`, SelfTest, extensiones raras) sin pedir UAC.
- **Perfiles de limpieza.** Integrados **Esencial**, **Gaming**, **Streaming**
  y **Personalizado** (`CleaningProfilePresets`) más perfiles propios en
  `%LOCALAPPDATA%\RongoBoostApp\cleaning-profiles.json` (esquema `version: 1`,
  máximo 20, nombre de hasta 40 caracteres, hasta 64 Ids). `CleaningProfileResolver`
  omite Ids desconocidos o no seleccionables con aviso; los perfiles solo
  marcan filas y conservan intactas las guardas de plan (`DryRun`,
  `AllowProtected`, `PlanValidator`, Trabajo vetado). Un perfil nunca analiza,
  no ejecuta ni toca el disco.
- **Inicio «Listo para jugar».** `ReadinessEvaluator` resume seis puntos
  (dispositivos con problema, controladores a revisar, redistribuibles,
  espacio del disco del sistema, reinicio pendiente y antigüedad del driver de
  GPU) en **Correcto / Revisar / Sin datos**, sin puntuación ni promesas de
  rendimiento. Un dato ausente da «Sin datos», nunca «Correcto»; es solo
  lectura, no consulta la red ni pide UAC, y enlaza a Diagnóstico,
  Recomendaciones o Limpiar.
- **Captura compartida por sesión.** `SharedCaptureSession` cachea diagnóstico
  y hechos (`SharedDiagnosticsCapture`, `SharedFactsCapture`) para que Inicio,
  Diagnóstico y Recomendaciones no repitan `pnputil` ni `dotnet` al cambiar de
  página; un refresco explícito renueva la captura una vez para todas.
- **Informe diagnóstico local HTML + JSON.** `DiagnosticReportExporter` genera
  una vista previa en memoria (sin escribir en disco) con HTML autocontenido y
  JSON versionado (`schemaVersion: 1`). Por defecto redacta nombre del equipo,
  nombre de usuario y rutas personales; historial y salud son secciones
  opcionales desactivadas por defecto. La escritura es explícita, local y
  atómica; no hay subida ni uso de la red. La interfaz está integrada en
  Diagnóstico (ventana de vista previa y guardado), pendiente de validación
  manual.
- **Diagnóstico y reparación de Windows Update (Core).**
  - Lee eventos 19/20/43 del registro de eventos de Windows y
    `ReportingEvents.log`; clasifica **sin datos / sin fallos / puntual /
    crónico** (mismo error en 2+ KB, 2+ intentos o build parado más de 21 días
    si hay fecha).
  - Catálogo cerrado de **8 errores** (`0x800736B3`, `0x800F081F`,
    `0x800F0922`, `0x80070070`, `0x800F0989`, `0x80073712`, `0x8024402C`,
    `0x80242016`) y evidencia local CBS/CSI: paquetes `RollupFix` y primera
    línea `CSI (F)` del `CbsPersist` más reciente (solo ante `0x800736B3`).
  - Seis prerrequisitos (espacio, servicing stack, WinRE, reinicio pendiente,
    servicios y caché) con estado honesto «sin datos» cuando falta el dato.
  - `UpdateRepairPlanner` construye la escalera acotada por patrón y causa
    (seguro → reparador → avanzado, con guías WinRE/ISO solo informativas);
    `UpdateRepairStepCatalog` es la única lista blanca de comandos.
  - `UpdateRepairExecutor` con `DryRun` sin efectos; `UpdateCacheManager`
    renombra `SoftwareDistribution` y `catroot2` con respaldo
    `.old-<fecha>` (nunca borra) y los restaura conservando lo actual como
    `.replaced-<fecha>`; DISM/SFC reutilizan el catálogo de Salud.
  - `UpdateRepairCoordinator` re-evalúa antes de cada paso, exige confirmación
    por paso y se detiene si el patrón desaparece o un paso falla.
  - CLI elevada `--wu-repair <id> --result <guid.json> [--log <ruta.log>]
    [--dry-run]` con lista blanca de pasos, rutas confinadas a
    `%LOCALAPPDATA%\RongoBoostApp\windows-update` y códigos de salida
    0/1/2/3/4. Sin descargas, sin políticas de Windows Update y sin editar su
    registro. La interfaz está integrada en Diagnóstico (tarjeta, plan en
    escalera y confirmación por paso), pendiente de validación manual.

### Changed

- **Antigüedad de drivers separada en dos criterios.** La sugerencia de
  frescura de Recomendaciones usa **365 días** (`GpuDriverRecommendationAgeDays`)
  y la revisión de controladores de Diagnóstico/«Listo para jugar» usa
  **1095 días** (`DriverReviewPolicy.MaxDriverAgeDays`); no se mezclan ni se
  presentan como una versión más nueva.
- La acción `RunCleanup` de Recomendaciones **navega a Limpiar** en lugar de
  indicar la página; no preselecciona ni ejecuta nada.
- `Directory.Build.props` pasa a `1.10.0` (en desarrollo, sin publicar).

### Tests

- **1026 comprobaciones PASS / 0 FAIL** (158 de Windows Update) y build
  0 errores / 0 advertencias. Nuevas suites: `CleaningProfilesSuite`,
  `ReadinessSuite`, `DiagnosticReportSuite` y `WindowsUpdateSuite` (todas
  herméticas, con fixtures, espías y árboles temporales propios); se amplían
  `HealthSuite`, `DiagnosticsSuite` y `RecommendationsSuite`.
- **Correcciones de integración (C1/C2) cubiertas sin inflar el total:** carrera
  de la captura compartida durante la recolección de hechos, redacción de
  perfiles de usuario con espacios, estados «Sin datos» que no se vuelven
  «Correcto», rechazo de reparse points/junctions antes de cualquier efecto en
  el CLI y el almacén de Windows Update (incluidos `Load`/`Save`), XML de
  eventos roto que degrada a `NoData`/`Unknown` sin dar verde, servicios
  incompletos y diagnóstico parcial.
- Ninguna prueba de Windows Update lanza `wevtutil`, `sc`, `dism`, `sfc` ni
  UAC reales; los comandos reales no se han probado en esta tarea.

### Known limitations

- Las interfaces de Windows Update y del informe diagnóstico están integradas
  en la app, pero **no se han validado manualmente** en la GUI ni en un equipo
  limpio.
- Servicing stack: el mínimo de la KB no se conoce sin dato local ni red; el
  prerrequisito queda «sin datos».
- Build parado: la regla de >21 días solo se aplica si hay fecha verificable
  del último cambio de build.
- `CbsPersist`: leer la línea `CSI (F)` puede requerir recorrer un archivo
  grande (cientos de MB); solo se intenta ante `0x800736B3`.
- Sin firma de código, sin instalador y sin release publicada de 1.10.0.

## [1.9.1] — 2026-12-09

### Fixed

- **`ProblemDeviceCount` y `TotalDriverCount`** cuentan la lista completa, antes
  del tope de 12 por clase. Hay prueba con un problema que queda fuera de las
  filas visibles.
- **`pnputil` ya no duplica** una pieza que también está en el registro: si
  coincide por identificador o nombre, se marca la fila existente con su código
  de problema en vez de añadir otra.
- Los reviews ya no vuelven a colapsar filas que el inventario ya deduplicó; dos
  filas con el mismo nombre pero distinto proveedor se revisan por separado.
  Dos dispositivos idénticos siguen siendo una sola fila lógica por diseño.
- Una **GPU de fabricante no reconocido** (SiS, VIA, Qualcomm…) pasa a ser
  **Medium** con un texto de «revisa su web o Windows Update», no Critical.
- El reconocimiento de placa para **HP** y **MSI** es más estricto (evita marcas
  que solo empiezan por esas letras).

### Tests

- **733 comprobaciones.** Nuevas: conteo truncado, deduplicación de `pnputil`,
  `TotalDriverCount` y GPU de fabricante no reconocido.

## [1.9.0] — 2026-12-08

### Added

- **Diagnóstico por hardware.** Identifica CPU (registro), placa base (SMBIOS),
  GPU (DXGI) y familia de chipset (AMD/Intel) sin WMI, sin red y sin elevar.
- **Tarjeta «Equipo y fuentes oficiales»** con los datos concretos y enlaces al
  chipset de AMD/Intel, al soporte del fabricante de la placa y al driver de
  NVIDIA/AMD/Intel. No se construyen URLs por modelo.
- **Lista «Controladores a revisar»** con señales concretas: problema declarado
  por Windows, driver genérico de Microsoft en clases donde el fabricante suele
  publicar uno propio, dispositivo USB no identificado y fecha de más de 3 años
  en clases relevantes. Los adaptadores virtuales (WAN Miniport, Wi-Fi Direct,
  Storage Spaces, VHD, depuración) no generan ruido.
- Los reviews se calculan sobre el inventario completo, antes del tope de 12 por
  clase, y `ProblemDeviceCount` evita que el resumen oculte un problema truncado.

### Changed

- El badge «Desactualizado» pasa a **«Antiguo»**, solo para drivers de
  fabricante con fecha de más de 3 años; no implica que exista una versión nueva.
- El diagnóstico sigue siendo **solo lectura**: no descarga, no instala, no
  consulta webs y no eleva. Los botones abren la fuente oficial o Windows Update.
- **BIOS/UEFI queda fuera del alcance**, con aviso expreso: no es un driver y un
  fallo puede dejar el equipo sin arrancar.
- La app no afirma que haya una versión más nueva: no consulta al fabricante.

### Tests

- **729 comprobaciones.** Nuevas de identidad de CPU AMD/Intel, placa, familia de
  chipset, fuentes por fabricante, reviews (problema, genérico, antigüedad, USB
  no identificado), filtrado de virtuales y cobertura del tope por clase.

## [1.8.5] — 2026-12-07

### Fixed

- **La caché guarda los assets de la release.** Antes, un `304 Not Modified`
  reconstruía la release sin adjuntos: el aviso mostraba la versión nueva pero
  `CanSelfUpdate` daba falso (sin botón en 1.8.1) y, tras un 429, no había
  paquete que reutilizar. Ahora el plan de actualización sobrevive a un 304 y a
  un 429 con caché reciente.

### Tests

- 696 comprobaciones. El 304 con caché conserva los assets y crea el plan de la
  variante; la ida y vuelta de la caché incluye nombre, URL, tamaño y digest.

## [1.8.4] — 2026-12-07

### Changed

- **El aviso de versión nueva ofrece «Actualizar» desde el primer momento** y
  aplica la actualización dentro de la app: descarga, verifica, reemplaza el
  ejecutable y reinicia. Se retira «Ver novedades» del aviso.
- Al pulsar «Actualizar» se **reconsulta la release sin caché ni ETag**. Si el
  aviso apareció mientras los assets aún se estaban subiendo, el primer clic
  funciona igualmente; si la release todavía no trae el paquete de la variante,
  se informa y se puede reintentar.
- Los botones de refresco de Inicio e Historial pasan a **«Refrescar»** para no
  confundirlos con la actualización de la app.

### Tests

- 696 comprobaciones. Dos nuevas: `CheckFreshAsync` ignora el ETag de la caché y
  no reutiliza una release cacheada cuando la red falla.

## [1.8.3] — 2026-12-06

### Security

- **Nombres de dispositivo reservados rechazados como asset.** `CON`, `PRN`,
  `AUX`, `NUL`, `COM1`…`COM9` y `LPT1`…`LPT9`, también con extensión, se
  rechazan al crear el plan y al descargar: construir la ruta de staging con ese
  nombre apuntaría a un dispositivo.

### Build

- Los paquetes de esta versión se compilan **después** del commit, de modo que
  `ProductVersion` embebe el commit exacto del tag. Así el hash publicado se
  puede correlacionar con el código fuente.

## [1.8.2] — 2026-12-06

### Security

- **El actualizador revalida cada redirección.** La allowlist de hosts se
  comprobaba solo en la URL inicial y `HttpClient` seguía redirecciones sin
  revisar el destino. Ahora los saltos se siguen a mano (máximo 5) y cualquier
  `Location` fuera de GitHub cancela la descarga.
- **El nombre del asset se valida como nombre de archivo.** Un nombre con
  separadores, `..`, espacios en los extremos o punto final se rechaza en
  `CreatePlan` y en `DownloadAsync`, antes de construir la ruta de staging.
- `HealthLauncher` borra y guarda con la ruta ya normalizada, no con el texto
  original del argumento.

### Changed

- `PlanRunner` usa `PlanWorkspacePaths.DefaultRoot` para crear el lote: la ruta
  no puede divergir de la que valida el ejecutor elevado.
- Suite: nombres de asset hostiles y `CreatePlan` con nombre de ruta.

## [1.8.1] — 2026-12-06

### Security

- **Cierra una primitiva de borrado arbitrario en el ejecutor elevado.** El
  proceso que aplica un plan aceptaba cualquier ruta en `--result` y borraba el
  archivo anterior **antes** de validar el plan. Un proceso sin privilegios podía
  pedirle que borrase o sobrescribiese un archivo del sistema con solo aceptar el
  UAC. Ahora plan e informe deben ser `plan-<guid>\plan.json` y
  `plan-<guid>\result.json` bajo `%TEMP%\RongoBoostApp`, del mismo lote y sin
  puntos de reanálisis; se valida antes de tocar el disco. Probado con canario:
  `--result` hostil, `--plan` hostil, junction y ruta de sistema devuelven 2 sin
  modificar nada.
- **El actualizador solo descarga por HTTPS desde hosts de GitHub** y desde el
  repositorio del producto; una URL de otro dominio, HTTP, con credenciales o de
  otro repositorio se rechaza.
- **La instalación exige que el ejecutable venga de la carpeta de staging
  propia**, no de una ruta cualquiera.

### Changed

- PRIVACY y NOTICE aclaran que el SHA-256 y el digest verifican integridad, no
  autoría: no hay firma de código.
- README: tamaños de descarga reales y nota de SmartScreen con el mismo límite.

## [1.8.0] — 2026-12-06

### Changed

- **El nombre visible vuelve a ser RongoBoost.** «RigReady» se retira: existe una
  app Windows con ese nombre exacto (`rigready.io`, v2.1.0 del 28-11-2026) y una
  solicitud de marca en clase 9 (USPTO 50007171). «RongoBoost» no tiene
  coincidencias en software. El repositorio y los paquetes no cambian.
- **Aviso de no afiliación** en el README y `NOTICE.md` nuevo, con las marcas de
  Microsoft, NVIDIA, AMD, Intel y Realtek y los componentes externos.
- README: «comandos documentados por Microsoft» en lugar de «oficiales», para
  describir sin insinuar respaldo.

### Fixed

- **`LICENSE`, `PRIVACY.md` y `NOTICE.md` viajan dentro de cada ZIP.** MIT exige
  el aviso en la copia distribuida y el paquete no lo llevaba.
- **La afirmación de red era inexacta.** Decía que la única conexión era
  comprobar la versión; la descarga de la actualización también va a GitHub.
  Corregido en README, PRIVACY, Acerca de y el texto del producto.
- `docs/REPO_METADATA.md`: releases publicadas y .NET 10.
- Procedencia de fondos y logotipo documentada en `assets/README.md`.

## [1.7.0] — 2026-12-06

### Changed

- **Migración a .NET 10** (`net10.0` y `net10.0-windows`), con SDK 10 y CI en
  `10.0.x`. .NET 8 dejó de recibir soporte el 10 de noviembre de 2026; .NET 10 es
  LTS hasta noviembre de 2028.
- El ZIP **framework-dependent pasa a llamarse
  `...-framework-dependent-net10.zip`**. Un cliente 1.6 o anterior busca el nombre
  antiguo y no lo instala: así no se queda una app que no arranca por falta del
  runtime 10. Ese usuario actualiza una vez a mano (instala .NET 10 o usa el ZIP
  self-contained) y recupera el botón.
- La variante self-contained no cambia de nombre ni de comportamiento: no depende
  del runtime y se autoactualiza con normalidad.
- Breaking changes revisados: búsqueda de DLL nativas en single-file (los P/Invoke
  apuntan a DLL del sistema), `Grid` sin definiciones (ninguna) y `DynamicResource`
  con tipo incorrecto (los pinceles son del tipo declarado). Queda como ADR 0005.

## [1.6.0] — 2026-12-06

### Added

- **Salud: dos comandos oficiales más.** `powercfg /energy` (informe de
  eficiencia energética, solo lectura, deja un HTML) y
  `DISM /StartComponentCleanup` (libera el almacén de componentes **sin**
  `/ResetBase`, así que las actualizaciones siguen siendo desinstalables).
- **Diagnóstico: catálogo oficial de Windows Update.** Botón que abre
  `catalog.update.microsoft.com`, donde se buscan drivers a mano. Microsoft no
  publica API para el catálogo, así que no se automatiza.
- **El actualizador verifica el `digest` de GitHub.** La API publica
  `sha256:...` por asset desde junio de 2025; se usa como vía preferente y
  `SHA256SUMS.txt` queda como respaldo si el asset es antiguo.

### Changed

- `X-GitHub-Api-Version` pasa a `2026-03-10` (la anterior sigue soportada hasta
  2028, pero fijar la actual evita un 410 futuro).
- CI: `actions/checkout@v7` y `actions/setup-dotnet@v6`, que ya no arrastran el
  aviso de Node 20.

## [1.5.2] — 2026-12-02

### Changed

- **El producto pasa a llamarse RigReady.** El repositorio, los paquetes y las
  actualizaciones conservan el nombre `RongoBoost` para no romper nada: la app se
  sigue actualizando desde el mismo sitio y los ZIP se llaman igual.
- La marca se mantiene: el monograma R vale para las dos (RigReady también empieza
  por R). Se regeneran el logotipo y el lockup con el nombre nuevo.

## [1.5.1] — 2026-12-02

### Changed

- **Ajustes: fuera los botones «Aplicar» de los fondos.** Se confundían con el
  selector de tema que está justo encima. Ahora la tarjeta entera aplica el fondo
  al pulsarla, con el cursor y el aviso correspondientes, y se mantiene
  «Restaurar el fondo anterior».
- El subtítulo de la sección aclara que contiene dos cosas distintas: el tema de
  la aplicación y los fondos de escritorio.

## [1.5.0] — 2026-11-30

### Added

- **Actualización desde la propia app.** Cuando hay una versión nueva, el aviso
  ofrece «Actualizar»: descarga el ZIP de tu variante **desde la release de
  GitHub**, comprueba su SHA-256 contra `SHA256SUMS.txt`, lo descomprime,
  sustituye el ejecutable en marcha y reinicia. Sin servidor propio y sin
  instalador.
- Si la release no publica el paquete de tu variante o falla la descarga, el
  aviso lo dice y queda el enlace a la release para hacerlo a mano.
- La release expone sus adjuntos al comprobador (`assets[]`), que antes se
  descartaban.

### Changed

- El botón «Ver novedades» pasa a secundario; el primario es «Actualizar».

## [1.4.0] — 2026-11-30

### Added

- **Diagnóstico basado en dispositivos, no en paquetes.** El inventario se lee de
  las claves de clase del registro, como el Administrador de dispositivos: en este
  equipo pasa de 143 entradas a 51, sin las 58 clases `Extension` ni los paquetes
  antiguos. Los duplicados se descartan (161 filas en la captura real).
- **Nivel de importancia por clase**: crítico (GPU, almacenamiento), importante
  (red, audio, Bluetooth, USB), medio (entrada, cámara, monitor) y bajo (impresoras,
  puertos). La lista se agrupa por clase y se recorta con aviso de cuántos quedan.
- **Actualización por driver**: botón que abre la página oficial del fabricante
  (NVIDIA, AMD, Intel) o Windows Update para el resto.
- **WinUtil de Chris Titus** como recomendación informativa (regla 14): explica qué
  es, el comando oficial, el preset `Standard` y enlaza al repositorio. La app no lo
  ejecuta.
- **Variante pequeña del logo** con el marco nuevo: el icono del ejecutable la usa
  desde 24 px y la barra lateral de la app también.

### Changed

- El README explica el aviso azul de SmartScreen y cómo continuar, con el enlace al
  código y a los checksums.

## [1.3.0] — 2026-11-30

### Added

- **Tema claro y oscuro, con cambio en caliente.** Selector en *Ajustes* que se
  aplica sin reiniciar y se recuerda entre sesiones. Los pinceles viven en dos
  diccionarios y el resto de la interfaz los consume de forma dinámica.
- La **barra de título** sigue al tema mediante el modo inmersivo de DWM.
- Paleta clara medida: el acento pasa a `#0E7A4B` porque el verde de marca
  `#38E07B` da 1.73:1 sobre blanco; el contraste renderizado queda en 14.66:1
  (texto/fondo) y 5.38:1 (blanco sobre el botón primario).

### Changed

- **Cultura es-ES al arrancar.** Los tamaños usan coma decimal («4,2 KB») y las
  fechas salen en formato español; antes el proceso corría en inglés.
- El tamaño de los datos locales usa singular y plural correctos.

### Fixed

- **Fondo de escritorio.** Aplicar y restaurar dejaba el fondo de la app puesto
  en algunos flujos; el servicio ahora rechaza enlaces y conserva el original.
- **Salud con informe preexistente.** Devolvía 3 sin escribir el motivo; ahora
  borra el informe previo y devuelve 4 con `RequiresElevation`.

## [1.2.0] — 2026-11-30

### Added

- **Página Salud.** Los seis comandos oficiales (SFC, DISM ×4 y CHKDSK) con riesgo
  visible, confirmación en los que reparan, estado de ejecución, resultado con las
  últimas líneas del registro y camino alternativo cuando se cancela el UAC.
- **Página Diagnóstico.** Drivers agrupados por clase con filtro, antigüedad y
  dispositivos con problema; redistribuibles con estado y enlace oficial.
- **Página Recomendaciones.** Colector de 13 hechos del equipo (Game Mode, HAGS,
  paginación, apps de inicio, efectos visuales, temporales, drivers y runtimes) y
  las 13 reglas del motor, agrupadas por impacto, con fuente y reversibilidad.
- **Página Ajustes.** Datos locales (ruta, tamaño, abrir, borrar con confirmación)
  y dos fondos de escritorio de marca (1920 × 1080) con aplicación y restauración
  del fondo anterior.
- Los fondos viajan con el ejecutable publicado (`assets\wallpapers`).

### Changed

- **Navegación de nueve secciones**: Inicio, Limpiar, Salud, Diagnóstico,
  Recomendaciones, Avanzado, Historial, Ajustes y Acerca de.
- **README rediseñado**: de 377 a 129 líneas, con la marca al frente, captura
  principal, funciones en tabla y el detalle plegado en desplegables.
- El contador de comprobaciones del SelfTest pasa a 633.

## [1.1.0] — 2026-11-30

### Added

- **Comprobación de actualizaciones.** La aplicación consulta la última release en
  GitHub al iniciar y avisa en pantalla si hay una versión nueva, con enlace a las
  notas y opción de omitir esa versión o desactivar la comprobación. El comando
  `--check-updates` permite comprobarlo sin abrir la interfaz.
- **Salud del sistema.** Seis comandos oficiales de Microsoft (SFC, DISM
  CheckHealth/ScanHealth/RestoreHealth/AnalyzeComponentStore y CHKDSK /scan) con
  lista blanca, salida en vivo y elevación por ayudante; ninguno se ejecuta sin
  una acción explícita.
- **Diagnóstico del equipo.** Inventario de drivers por `pnputil` con respaldo por
  registro, detección de dispositivos con problemas y comprobación de los
  redistribuibles que piden los juegos (Visual C++ x64/x86, DirectX heredado,
  .NET Desktop 8 y Media Feature Pack).
- **Recomendaciones.** Trece reglas basadas en el equipo, cada una con su fuente,
  su riesgo y si es reversible; ninguna promete FPS y ninguna se aplica sola.
- **Marca nueva.** Monograma con marco degradado, panel oscuro y cuchilla
  diagonal, en dos niveles de detalle; `assets/rongo.ico` regenerado con siete
  tamaños y transparencia real.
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
  logotipo, un lockup, la hoja de contactos, la prueba de legibilidad a 16–48 px
  y el manual `BRAND.md`.

### Changed

- **Privacidad y red.** La comprobación de versión es la única conexión saliente
  (`api.github.com`, sin cuerpo ni identificadores) y se puede desactivar. README,
  PRIVACY, SECURITY, ARCHITECTURE, SAFETY, la wiki y la interfaz dejan de afirmar
  "sin red" y describen la conexión real.
- **Icono de la aplicación.** `assets/rongo.ico` pasa al monograma con marco
  degradado, panel oscuro y cuchilla diagonal, en dos niveles de detalle (silueta
  simple de 16 a 48 px, marca completa de 64 a 256 px). README, `assets/README.md`
  y `BRAND.md` documentan la marca.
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
