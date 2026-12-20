# Pruebas

> Estado: **2026-12-16, v1.10.0 en desarrollo (no publicada)**. El `SelfTest`
> cubre modelos, guardas, catálogo, inventario, entorno y el motor de limpieza
> de Core (ejecución por entrada, DryRun y guardas), además del plan JSON con su
> validador y ejecutor, el historial CSV, el registro de ejecución, el lanzador
> de elevación, la fase profunda, salud, diagnóstico por hardware,
> recomendaciones, perfiles de limpieza, «Listo para jugar», informe diagnóstico
> local, diagnóstico/reparación de Windows Update, actualizaciones y ajustes.
> Son **1026 comprobaciones PASS / 0 FAIL** (158 de Windows Update) y build
> 0 errores / 0 advertencias, sin comandos reales ejecutados. La interfaz de
> las versiones publicadas se validó con capturas y QA manual en ciclos
> anteriores; su automatización sigue pendiente. Las interfaces de Windows
> Update e informe de la 1.10.0 están integradas en Diagnóstico, pero no se han
> validado manualmente (no se ha lanzado la GUI).

## Estrategia

| Nivel | Herramienta | Qué cubre | Estado |
| --- | --- | --- | --- |
| Humo / build | `dotnet build` + `build\build.ps1` | Que la solución compila sin advertencias | Implementado |
| SelfTest | `tests\RongoBoost.SelfTest` | Invariantes de Core, inventario, entorno y limpieza | Implementado |
| Pruebas de guardas | SelfTest, con carpetas temporales reales | Contención, prefijos vetados, reparse points | Implementado (medición y borrado) |
| Limpieza real | SelfTest sobre árboles propios en `%TEMP%` | Borrado por entrada, en uso, DryRun, grupos protegidos | Implementado (motor, sin UI) |
| Plan y ejecución | SelfTest sobre `%TEMP%\omega-plan-<guid>` | JSON estricto, validación, DryRun y pasada real, historial y log | Implementado (Core, sin UI) |
| Fase profunda | SelfTest con espías de `IServiceControl`/`IDeepCleanService` | Orden stop → limpieza → start, DISM y takeown condicionados, builders de `sc`/`dism`/`takeown`/`icacls` | Implementado (Core, sin UI; no ejecuta herramientas reales) |
| DryRun | Motor de Core invocado desde el SelfTest | Plan completo sin borrar | Implementado en Core y en la UI |
| Perfiles de limpieza | `CleaningProfilesSuite` | Integrados, resolución de Ids, reglas, JSON versionado y guardas | Implementado (Core, sin UI) |
| Listo para jugar y captura | `ReadinessSuite` | 6 comprobaciones, estados, umbrales 365/1095 y captura compartida | Implementado (Core, sin UI) |
| Informe diagnóstico | `DiagnosticReportSuite` | Modelo versionado, redacción, HTML/JSON, escritura atómica y XSS | Implementado (Core, sin UI) |
| Windows Update | `WindowsUpdateSuite` (158) | Errores, parsers, diagnóstico, prerrequisitos, plan, respaldo/restore, ejecutor, coordinador, CLI, contención de reparse points, `Load`/`Save`, XML roto, servicios/parcialidad y colector | Implementado (Core, sin comandos reales) |
| QA manual | Checklist de abajo | UI y flujo completo | Checklist documentado; UI existente validada en ciclos previos; WU/informe integrados en Diagnóstico, pendientes de validación manual |

No se usan frameworks de test externos (xUnit, NUnit, MSTest) para mantener el
build offline y sin paquetes. Si en el futuro se adopta uno, requiere ADR y
revisar [ADR 0003](ADR/0003-sin-dependencias-externas.md).

## SelfTest

```powershell
dotnet run --project tests\RongoBoost.SelfTest -c Release
```

Contrato:

- Imprime `SELFTEST OK` y devuelve **0** si todo pasa.
- Devuelve distinto de 0 ante cualquier fallo, e indica qué comprobación falló.
- No requiere elevación, ni red, ni datos del usuario.
- Las comprobaciones que necesiten disco crean sus propias carpetas de prueba
  bajo `%TEMP%` y las eliminan al terminar.

Comprobaciones actuales:

1. `ProductInfo`: nombre visible y nombre corto.
2. Modelos de dominio: valores por defecto y conservación de datos.
3. `PathGuard`: raíces permitidas, prefijos vetados, normalización y trucos de
   ruta (`..`, `C:`, separadores dobles, mayúsculas).
4. Catálogo: 44 grupos, distribución 13/18/3/10, Ids únicos, valores por
   defecto, antigüedad mínima, fase profunda, papelera informativa, detección y
   condición de entorno.
5. Catálogo y seguridad: cada ruta base de un grupo Seguro/Medio pasa
   `PathGuard` y no cae en carpetas personales, cachés de trabajo ni árboles
   del sistema; los grupos de Trabajo no son ejecutables.
6. Inventario (T5): reglas por `GroupKind` (`FolderContents`, `FolderPath`,
   `File`, `Pattern`, `SearchDirectory`), filtros glob separados por `;`,
   recursión, antigüedad mínima, exclusiones, top N, reloj inyectable y puntos
   de reanálisis (un junction real creado con `mklink /J` cuando el sistema lo
   permite; si no, se omite y se documenta).
7. Entorno (T5): `WorkSoftwareDetector` con sondas sintéticas y cobertura de
   las 12 detecciones que usan los 18 grupos del catálogo; `EnvironmentProbe`
   con `pending.xml` en una raíz temporal, espacio libre > 0 y `DeviceInfo`
   capturado sin excepciones.
8. Limpieza (T6a): motor `Cleaner` sobre árboles sintéticos
   `%TEMP%\omega-clean-<guid>` — borrado por `GroupKind`, exclusión por
   antigüedad, DryRun sin efectos, grupos Trabajo/Importante protegidos,
   archivo en uso, junction y ruta fuera de raíces.
9. Plan, historial y elevación (T6b): ida y vuelta JSON de `CleanPlan` con
   opciones estrictas (`UnmappedMemberHandling = Disallow` y nombres sensibles
   a mayúsculas), límite de 64 KB, reglas de `PlanValidator` (versión, reloj de
   15 minutos, Ids desconocidos, Trabajo, Importante con y sin permiso,
   duplicados deduplicados, máximo 200 y selección vacía), CSV de
   `HistoryStore` (cabecera única y decimales invariantes), `RunLog`,
   `PlanExecutor` en DryRun y real sobre `%TEMP%\omega-plan-<guid>` (result
   JSON parseable, historial y log) y argumentos de `ElevationLauncher` con
   rutas entrecomilladas. `AdminCheck.IsElevated` solo se comprueba que no
   lanza: no se exige ni se provoca elevación.
10. Fase profunda (T6c): builders de `sc stop|start`, `dism`, `takeown` e
    `icacls` comparados cadena a cadena (incluidas rutas con espacios);
    `DeepCleanOptions` con ambos interruptores en `false` por defecto;
    `PlanExecutor` con dobles de `IServiceControl` e `IDeepCleanService` en
    `%TEMP%\omega-deep-<guid>`: DryRun con 0 llamadas, orden stop → limpieza →
    start, arranque aunque falle la parada, DISM solo con su grupo seleccionado
    y `RunDism=true` (después de limpiar) y takeown solo para `windows_old` con
    `AllowProtected`. Ninguna comprobación ejecuta `sc`, `dism`, `takeown` ni
    `icacls`; solo se construyen argumentos y se usan espías.

11. Perfiles de limpieza (`CleaningProfilesSuite`): integrados Esencial,
    Gaming, Streaming y Personalizado; resolvedor de Ids (mayúsculas,
    duplicados, desconocidos y protegidos); que un perfil solo cambia marcas y
    no salta `DryRun`, `AllowProtected`, `PlanValidator` ni el veto de Trabajo;
    validación de nombres reservados, duplicados y longitudes; límites (20
    perfiles, 64 Ids); persistencia JSON `version: 1` estricta y tolerante con
    archivo ausente, roto, entradas inválidas e Ids desconocidos, siempre sobre
    carpetas temporales propias.
12. «Listo para jugar» y captura compartida (`ReadinessSuite`):
    `ReadinessEvaluator` con los estados `Ready` / `Review` / `NoData` y las seis
    comprobaciones; un dato ausente nunca da `Ready`; frontera de 1095 días
    (1095 sigue en Correcto, 1096 pasa a Revisar) separada de los 365 días de
    frescura de Recomendaciones; `SharedCaptureSession` cachea diagnóstico y
    hechos, no repite la captura sin refresco y la renueva con refresco
    explícito; regresión determinista de concurrencia (un refresco de
    diagnóstico durante la recolección de hechos no deja hechos viejos
    cacheados como actuales), usando dobles sin lanzar `pnputil`, `dotnet` ni
    UAC.
13. Informe diagnóstico (`DiagnosticReportSuite`): documento versionado
    (`schemaVersion: 1`) con todas las secciones y secciones opcionales
    desactivadas por defecto; privacidad por defecto redacta nombre de equipo,
    usuario y rutas personales en todo el documento (incluidas listas, objetos
    anidados y perfiles de usuario con espacios); datos ausentes dejan las
    secciones sin inventar `No`/`0`; HTML autocontenido que escapa cargas
    script/HTML; JSON parseable; vista previa sin tocar disco;
    `SaveHtml`/`SaveJson`/`SaveBoth` escriben en carpetas temporales propias y
    rechazan rutas o nombres inválidos. No lee el registro ni consulta la red.
14. Windows Update (`WindowsUpdateSuite`, 158 comprobaciones): catálogo de 8
    errores; parsers de eventos 19/20/43, `ReportingEvents.log`, estados de
    paquetes y línea CSI; XML de eventos no interpretable no se convierte en
    «sin fallos» y degrada a `NoData`/`Unknown`; diagnóstico sobre fixtures (sin
    datos, sin fallos, puntual, crónico, el caso real KB5132057 + KB5135566 +
    KB5143899 con `0x800736B3` y resto `.9974`, fuentes parciales); prerrequisitos
    con «sin datos» cuando falta el dato (incluido servicing stack sin mínimo,
    servicios obligatorios ausentes o estado sin datos que no da `Ok` parcial y
    build sin fecha); planner por patrón/causa; catálogo cerrado de pasos
    (guías informativas no ejecutables); parser CLI estricto; respaldo,
    restauración y conservación `.old-<fecha>` / `.replaced-<fecha>` sobre
    árboles temporales con dobles de sistema de archivos y servicios; ejecutor
    con `DryRun` sin efectos, sin elevación no toca nada y pasos informativos
    rechazados; coordinador con confirmación por paso, parada si desaparece el
    patrón o falla un paso; almacén de resultados (`Load`/`Save` rechazan cruzar
    un reparse y el archivo parcial se devuelve como ausente) y colector
    degradando por fuente; contención de reparse points (junctions reales en
    `%TEMP%`) en raíz, padre y log del CLI, rechazada antes de borrar el
    resultado previo, abrir el log o ejecutar, sin escribir fuera. **Ninguna
    prueba lanza `wevtutil`, `sc`, `dism`, `sfc` ni UAC reales; los comandos
    reales no se han ejecutado.**

### Limpieza (T6a)

- El motor reenumera cada entrada con `FileWalker` (el mismo recorrido que usa
  el escáner) en el momento de borrar: no confía en un inventario anterior.
  Así el tamaño y los candidatos son los del instante de la operación.
- `GroupKind.FolderContents` borra los hijos y conserva la carpeta raíz;
  `FolderPath` borra la carpeta completa; `File`, `Pattern` y
  `SearchDirectory` borran cada coincidencia.
- Antes de tocar cada elemento se consulta `PathGuard.IsSafeToDelete`; si lo
  rechaza se omite y se cuenta en `SkippedCount` (nunca se libera ese tamaño).
  Los grupos de riesgo `Work` no se ejecutan jamás; `Important` solo con
  `CleanOptions.AllowProtected`. La papelera (informativa) no se ejecuta.
- Un archivo en uso (`IOException`/acceso denegado) se cuenta en
  `FailedCount` y el grupo sigue; queda `InUse` solo si no se pudo borrar
  nada. Un fallo inesperado deja el grupo en `Error` sin abortar la pasada.
- `DryRun` enumera, suma candidatos y devuelve `Simulated` con
  `FreedBytes` = suma de candidatos, sin tocar el disco. Sin candidatos el
  estado es `Skipped`, nunca `Simulated` con 0 bytes.
- Los subárboles se borran de abajo arriba sin seguir ni borrar puntos de
  reanálisis; una carpeta con contenido omitido no se puede quitar y se
  cuenta como fallo (el resto del árbol ya se liberó).
- Las comprobaciones con disco usan su propio árbol
  `%TEMP%\omega-clean-<guid>`, que se borra al final. El SelfTest falla si
  queda algún residuo o si aparece una ruta `C:\ZZ_<guid>` (declarada a
  propósito fuera de las raíces y nunca creada).
- Un path de entrada se valida según lo que se borra: las entradas de
  contenedor (contenido, búsqueda, patrón o filtro) exigen estar dentro de una
  raíz permitida y no vetadas; las que borran la ruta entera exigen
  `IsSafeToDelete`.

### Plan, historial y elevación (T6b)

- Formato del plan (`CleanPlan`): `Version` (1), `CreatedUtc`, `DryRun`,
  `AllowProtected` y `GroupIds` (Ids del catálogo, nunca rutas). JSON con
  `UnmappedMemberHandling = Disallow`, nombres sensibles a mayúsculas y sangría;
  un campo desconocido, un nombre con otra capitalización o un tipo incorrecto
  rechazan el plan completo. Límite de 64 KB comprobado antes y después de leer.
- `PlanValidator` es todo o nada y usa reloj inyectable: versión exacta,
  `CreatedUtc` no futuro y no más de 15 minutos, Ids existentes, duplicados
  deduplicados sin error, máximo 200 Ids, selección no vacía, riesgo `Work`
  rechazado siempre y `Important` solo con `AllowProtected`. Devuelve los grupos
  resueltos en el orden del plan o la lista de motivos tipados.
- Historial (`%LOCALAPPDATA%\RongoBoostApp\historial.csv` por defecto): cabecera
  `Fecha;Modo;LibreAntesGB;LibreDespuesGB;LiberadoGB;Grupos`, una sola vez;
  `Modo` es `Real` o `Simulacion`; decimales con `.` por cultura invariante.
  `Load` omite líneas mal formadas y no falla si el archivo no existe.
- Registro (`run_yyyyMMdd_HHmmss.log` en la carpeta configurada, por defecto
  `%LOCALAPPDATA%\RongoBoostApp\logs`): UTF-8 sin BOM y tolerante a fallos: si
  no se puede escribir, la limpieza continúa.
- `PlanExecutor` filtra los grupos por los Ids del plan, fuerza `DryRun` y
  `AllowProtected` desde el plan, delega el borrado en `Cleaner` (que revalida
  cada ruta con `PathGuard`), escribe el log, añade la fila del historial y
  guarda el `CleanReport` como JSON en la ruta de resultado. Un fallo de log o
  historial no interrumpe; un fallo al escribir el resultado sí se propaga.
- `ElevationLauncher.BuildArguments` produce
  `--execute-plan "<plan>" --result "<result>"` con comillas para rutas con
  espacios; `Launch` usa `runas` y no espera. Las pruebas no lanzan UAC: solo
  comprueban los argumentos y que el ejecutable por defecto sea el del proceso.
- `PlanWorkspacePaths` exige que plan e informe sean `plan-<guid>\plan.json` y
  `plan-<guid>\result.json` bajo `%TEMP%\RongoBoostApp`, del mismo lote y sin
  puntos de reanálisis, y se valida antes de borrar nada. `PlanWorkspaceSuite`
  cubre `..`, UNC, `\\?\`, `C:ruta`, subcarpetas, GUID inválido, junction y
  nombres cambiados. La verificación de release añade un canario: un `--result`
  hostil devuelve 2 y el archivo sigue intacto.
- Las pruebas con disco usan `%TEMP%\omega-plan-<guid>`, que se borra al final;
  el SelfTest falla si queda algún residuo. No se toca ninguna ruta real fuera
  de `%TEMP%` ni el historial o los logs del usuario.

### Servicios y limpieza profunda (T6c)

- `ServiceControl` ejecuta `sc.exe stop|start "<servicio>"` con
  `UseShellExecute=false`, salida y error redirigidos, ventana oculta y espera
  de 30 s por servicio. Nunca lanza: cada servicio devuelve `Ok`, `Failed` o
  `NotRunning` (este último cuando `sc` informa de que ya estaba parado; 1062 es
  estable entre idiomas). Al arrancar, un servicio que ya estaba en marcha
  cuenta como `Ok` (1056).
- `DeepCleanService` ejecuta DISM (`/Online /Cleanup-Image
  /StartComponentCleanup`) y, para Windows.old, `takeown /f "<ruta>" /r /d y` e
  `icacls "<ruta>" /grant "*S-1-5-32-544:F" /t /c /q`. Antes de tocar permisos
  comprueba `PathGuard` (raíz permitida y no vetada). Los argumentos se
  construyen en métodos puros `Build*`, que son lo que prueban los tests.
- `DeepCleanOptions` nace con `RunDism=false`, `TakeOwnershipForWindowsOld=false`
  y `Timeout` de 30 minutos (solo para DISM/takeown; los servicios usan 30 s).
- `PlanExecutor` con opciones profundas, en pasada real y en este orden:
  1. para los servicios declarados por los grupos seleccionados y ejecutables
     (Trabajo y Importante sin permiso no aportan servicios), una sola vez y sin
     duplicados;
  2. si se pidió, toma propiedad de las entradas de `windows_old` (solo con
     `AllowProtected`);
  3. limpia con `Cleaner`;
  4. arranca los servicios que se intentaron parar, aunque la parada fallara
     (arrancar uno ya en marcha no tiene efecto);
  5. ejecuta DISM al final, solo si `RunDism=true`, el plan trae
     `AllowProtected` y el grupo `DeepComponent` está seleccionado.
  El resultado queda en `CleanReport.DeepClean` (`DeepCleanOutcome`) y en el
  log. En DryRun no se para nada, no se toman permisos y no se ejecuta DISM.
- Las comprobaciones usan `%TEMP%\omega-deep-<guid>`, que se borra al final; el
  SelfTest falla si queda residuo o una ruta `omega-deep-*`. Los espías
  observan si el archivo existía al parar (sí) y al arrancar (no), lo que prueba
  el orden stop → limpieza → start sin depender de tiempos.

### Inventario y entorno (T5)

- Todas las comprobaciones con disco usan un árbol propio
  `%TEMP%\omega-selftest-<guid>` que se borra al final; el SelfTest falla si
  queda algún residuo. Los enlaces se retiran antes de la limpieza recursiva.
- Semántica de glob: `*` casa cualquier secuencia y `?` un carácter, sin
  distinguir mayúsculas y sin clases `[...]`. En `Pattern`, `*` casa un solo
  segmento salvo `Recursive`, que permite atravesar separadores.
- Un punto de reanálisis no se atraviesa ni se cuenta, ni en la ruta medida ni
  en el subárbol. El acceso denegado se cuenta y no detiene el análisis.
- `ScanOptions.NowUtc` fija el reloj para las reglas de antigüedad;
  `TopEntries` limita los ejemplos sin alterar los totales e
  `IncludeUndetectedGroups` decide si los grupos sin detección/condición
  aparecen con su `SkippedReason`.
- `EnvironmentProbe` no usa registro ni WMI: SMBIOS (`kernel32`), DXGI para la
  GPU, `DriveInfo` para el disco y `Process` para las apps abiertas. Si una
  fuente falla, devuelve su valor de reserva sin lanzar.

Comprobaciones de guardas ya incluidas:

- Normalización: `..`, separadores mezclados, puntos/espacios finales.
- Contención: `C:\Temp\x` dentro de `C:\Temp`, fuera de `C:\Temp2`.
- Vetados: `C:\Windows\System32`, `C:\Program Files`, raíz de unidad, UNC.
- Reparse points en el plan: un junction dentro de la raíz que apunta fuera se
  rechaza al validar el plan (el análisis de inventario ya no los atraviesa).
- Las comprobaciones de plan, límites de entradas y tamaño ya están cubiertas
  en la sección «Plan, historial y elevación (T6b)».

## DryRun

Objetivo: ejecutar el flujo completo (análisis → plan → validación) sin tocar el
disco.

- El motor de Core (`Cleaner` con `CleanOptions.DryRun`) enumera, suma tamaños y
  devuelve `Simulated` sin borrar nada; `PlanExecutor` escribe log, historial y
  resultado JSON en una pasada simulada.
- La UI muestra el plan, permite confirmarlo y no solicita elevación para
  simular.
- Informa por grupo: `FreedBytes` (candidatos), `DeletedCount` (candidatos),
  `FailedCount` y `SkippedCount`.
- Es el modo por defecto en CI y en las pruebas de guardas.

Criterio de aceptación del DryRun: para un mismo árbol de prueba, el conjunto
de elementos "WouldDelete" coincide exactamente con lo que borraría una
ejecución real en ese árbol. Hoy el SelfTest comprueba que en DryRun no se
borra nada y que los tamaños reportados son > 0; la comparación exacta
elemento a elemento se hará cuando exista el plan por elemento.

## Checklist manual de QA

Ejecutar antes de cada entrega, en una máquina virtual o perfil desechable.

### Build y arranque

- [ ] `dotnet build RongoBoost.sln -c Release` → 0 errores, 0 advertencias.
- [ ] `powershell -File build\build.ps1` → `BUILD OK`.
- [ ] `dotnet run --project src\RongoBoost.App -c Release` abre la ventana.
- [ ] El título de la ventana es "RongoBoost".
- [ ] El icono de la barra de tareas y del ejecutable es `rongo.ico`.
- [ ] La ventana se redimensiona sin recortes y se centra al abrir.
- [ ] Cerrar la ventana termina el proceso (sin procesos huérfanos).

### Flujo completo (implementado)

- [ ] El análisis termina y muestra tamaños coherentes con el Explorador.
- [ ] Cancelar el análisis no deja la UI bloqueada.
- [ ] Los elementos de nivel Seguro vienen preseleccionados; el resto no.
- [ ] "Trabajo" no aparece en "limpiar todo".
- [ ] El plan muestra los grupos y las rutas que se tocarán antes de confirmar.
- [ ] Cancelar el UAC no borra nada y la UI lo informa.
- [ ] Un plan manipulado a mano (ruta fuera de raíz) se rechaza completo.
- [ ] Un junction dentro de la raíz no se atraviesa.
- [ ] Un archivo bloqueado se omite y se informa, sin error fatal.
- [ ] El log local refleja el resultado por elemento.
- [ ] La app solo se conecta a GitHub para comprobar la versión y, si se pulsa Actualizar, descargar el ZIP; sin telemetría (verificar con Monitor de recursos).
- [ ] Ejecutar dos veces seguidas no falla ni duplica el trabajo.

### Windows Update e informe (integrados, validación manual pendiente)

- [ ] Validar manualmente la tarjeta/plan de Windows Update ya integrada y el
      flujo de confirmación por paso (la GUI no se ha lanzado todavía).
- [ ] Validar manualmente el exportador de informe ya integrado: vista previa,
      privacidad por defecto y guardado local.
- [ ] En máquina virtual o perfil desechable: DryRun muestra comandos sin
      efectos; un paso real pide UAC; el respaldo `.old-<fecha>` existe tras el
      renombrado; restaurar conserva `.replaced-<fecha>`; las guías WinRE/ISO no
      se ejecutan.
- [ ] Sin fuentes de historial disponibles, el diagnóstico muestra «Sin datos»
      y no inventa un veredicto.

### Accesibilidad y DPI

- [ ] La UI se ve correctamente al 100 %, 150 % y 200 % de escalado.
- [ ] Se puede navegar con teclado (Tab, Enter, Esc).
- [ ] Los textos no se solapan al cambiar el tamaño de la ventana.
- [ ] El contraste de texto cumple lo razonable en el tema oscuro.

## Integración continua

`.github\workflows\ci.yml` ejecuta en `windows-latest`:

1. `dotnet build RongoBoost.sln -c Release`
2. `dotnet run --project tests\RongoBoost.SelfTest -c Release`

Si el SelfTest falla, el pipeline falla. La publicación no se ejecuta en CI.

## Verificación de la rama 1.10.0

- `dotnet build RongoBoost.sln -c Release`: **0 errores, 0 advertencias**.
- `dotnet run --project tests\RongoBoost.SelfTest -c Release`:
  **1026 PASS / 0 FAIL** (158 de Windows Update), `SELFTEST OK`.
- Incluye las correcciones C1/C2: contención de reparse/junction antes de
  efectos y `Load`/`Save` en Windows Update, XML roto `NoData`/`Unknown`,
  servicios y parcialidad, carrera de la captura compartida, perfiles de
  usuario con espacios y estados «Sin datos»; el total verificable es 1026.
- Sin comandos reales (`wevtutil`, `sc`, `dism`, `sfc`, UAC) ejecutados por la
  suite; no se lanzó la GUI, así que la validación manual de la interfaz de
  Windows Update y del informe queda pendiente.
- Sin commits ni release en esta tarea.
