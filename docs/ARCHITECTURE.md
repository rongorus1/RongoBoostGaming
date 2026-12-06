# Arquitectura

> Estado: fundación avanzada. Los modelos de dominio, las guardas de rutas, el
> catálogo de grupos, el plan y su ejecutor ya están implementados en Core; el
> shell de la app existe y las páginas **Inicio**, **Limpiar**, **Avanzado** e
> **Historial** ya están implementadas sobre ese contrato.
> Este documento describe
> la estructura real para que el código futuro no invente otra.

## Principios

1. **Separación estricta entre decidir y ejecutar.** La UI y el planificador no
   tienen privilegios; el ejecutor elevado solo aplica un plan ya validado.
2. **El plan es el contrato.** Lo que no está en el plan no se toca.
3. **Guardas en el punto de uso.** Cada capa que toca disco revalida; no se
   confía en validaciones previas.
4. **Sin dependencias externas.** Solo BCL y WPF.
5. **Una sola conexión, acotada.** Ninguna capa abre conexiones salvo
   `RongoBoost.Core.Updates`, que consulta la API pública de GitHub para
   comprobar la versión; el usuario puede desactivarla.

## Capas

```text
┌──────────────────────────────────────────────┐
│ RongoBoost.App (net10.0-windows, WPF)         │
│  UI, selección del usuario, revisión del plan│
└───────────────┬──────────────────────────────┘
                │ referencia
┌───────────────▼──────────────────────────────┐
│ RongoBoost.Core (net10.0, sin dependencias)   │
│  catálogo · análisis · clasificación ·       │
│  guardas de rutas · modelo y serialización   │
│  del plan · cliente del ejecutor             │
└───────────────┬──────────────────────────────┘
                │ plan JSON en ruta temporal
┌───────────────▼──────────────────────────────┐
│ Ejecutor elevado (planificado)               │
│  valida el plan completo · aplica · registra │
└──────────────────────────────────────────────┘

RongoBoost.SelfTest (net10.0, consola) → referencia Core; ejecuta
comprobaciones de guardas y del modelo del plan sin UI ni elevación.
```

### `RongoBoost.Core`

Contiene todo lo que se puede probar sin interfaz ni privilegios:

- Catálogo de categorías de limpieza y su nivel de riesgo.
- Análisis de espacio (recorrido acotado, sin seguir *reparse points*).
- Clasificación y construcción del plan.
- Guardas de rutas: normalización, contención en raíces permitidas, prefijos
  vetados.
- Modelo del plan y su serialización JSON (sin dependencias: se usará
  `System.Text.Json`, incluido en el runtime).
- Contratos del ejecutor (interfaz), no su implementación.

Regla: Core **no** conoce WPF, ni `MessageBox`, ni el registro de Windows. Si
algo necesita privilegios, va al ejecutor. Única excepción (T6b):
`Services/ElevationLauncher` construye y arranca el proceso `runas` con el plan;
no eleva a Core, solo pide la elevación del ejecutor y no espera su salida.
Desde T6c viven también en Core `ServiceControl` y `DeepCleanService`: son el
brazo del ejecutor (`sc`, `dism`, `takeown`, `icacls`), no los usa la UI, sus
comandos solo tienen efecto con elevación y cualquier fallo se devuelve como
dato (nunca como excepción).

Implementado (ciclo 1 de la app):

- `Models/`: `RiskLevel`, `GroupKind` (incluye `SearchDirectory`),
  `GroupDefaultState`, `GroupEntry`, `GroupDefinition`, `ScanEntry`,
  `GroupScanResult` y `CleanResult`/`CleanStatus`. Los valores por defecto son
  conservadores (riesgo Medium, grupo desactivado, resultado `Skipped`).
- `Safety/PathGuard`: normalización canónica (sin depender del CWD), contención
  por segmento, prefijos vetados, veto del perfil con excepción de
  `LocalAppData`/`AppData` y rechazo de *reparse points* en la ruta o en sus
  padres (`IsSafeToDelete`). `CreateDefault()` deriva las raíces de las carpetas
  especiales: Windows, Windows.old, `$WinREAgent`, LocalAppData, AppData,
  ProgramData, Program Files, Program Files (x86) y Steam.
- `Catalog/CleaningCatalog`: los 44 grupos del script de referencia como datos
  tipados (13 Seguro, 18 Medio, 3 Importante, 10 Trabajo). Cada grupo declara
  `Entries` (lista de `GroupEntry` con `Path`, `Kind`, `Excludes`,
  `MinAgeDays`, `Recursive`, `Filter` y `Note`); `Paths` es una vista derivada
  de esas entradas. Los estados iniciales son 13 `On`, 18 `Off` y 13 `Blocked`
  (`DefaultState`, con `DefaultEnabled` calculado). Conserva
  `RequiresDetection`, `RequiresCondition` (`nvidia`), `RequiresProcess` y
  `Services` (`wu_download`: `wuauserv`, `bits`, `dosvc`). `DeletesWholeRoot`
  es informativo: `winreagent` y `windows_old` declaran una entrada
  `FolderContents` sobre la raíz y solo se borra su contenido. Expone `All`,
  `GetById`, `ByRisk`, `ExecutableGroups` (Seguro/Medio) y `ProtectedGroups`
  (Importante/Trabajo). No contiene lógica de borrado.
- `Models/ScanOptions`, `Models/ScanResult`, `Models/EnvironmentInfo`
  (`ChassisType`, `DeviceInfo`, `EnvironmentSnapshot`) y
  `GroupScanResult.ProcessRunning`: datos del análisis, sin lógica de borrado.
- `Services/WorkSoftwareDetector`: detección de software de trabajo por rutas
  conocidas (sin registro, sin paquetes), con sondas inyectables. Sus 12 Ids
  cubren los 18 grupos con `RequiresDetection` (el mapeo está documentado en el
  propio tipo).
- `Services/EnvironmentProbe` (contrato `IEnvironmentProbe`): equipo por
  SMBIOS (`kernel32!GetSystemFirmwareTable`), GPU por DXGI (`dxgi.dll`),
  espacio del disco del sistema por `DriveInfo`, apps abiertas y
  actualización en curso por `Process`, y reinicio pendiente por
  `%SystemRoot%\WinSxS\pending.xml`. Sin registro, sin WMI, sin paquetes;
  toda consulta degrada a un valor de reserva y nunca lanza.
- `Services/InventoryScanner` (+ `Services/ScanSkipReasons`): mide cada
  `GroupEntry` según su `Kind`, aplica `Excludes`, `MinAgeDays`, `Filter` y
  `Recursive`, ignora puntos de reanálisis, cuenta el acceso denegado sin
  abortar y devuelve los N ejemplos mayores. No borra, no mueve y no requiere
  elevación. La detección y la condición de entorno solo deciden si el grupo
  se mide; `RequiresProcess` solo informa `ProcessRunning`.
- `Models/CleanPlan` + `Services/PlanSerializer` (T6b): plan como contrato
  (versión, `CreatedUtc`, `DryRun`, `AllowProtected` y `GroupIds`; nunca rutas)
  serializado con `System.Text.Json` estricto (`UnmappedMemberHandling =
  Disallow`, nombres sensibles a mayúsculas) y límite de 64 KB.
- `Services/PlanValidator` (T6b): validación total antes de ejecutar (versión,
  antigüedad de 15 minutos, Ids del catálogo, deduplicación, máximo 200,
  Trabajo vetado e Importante solo con permiso) con reloj inyectable.
- `Safety/PlanWorkspacePaths` (1.8.1): el modo elevado solo acepta
  `%TEMP%\RongoBoostApp\plan-<guid>\plan.json` y `result.json`, del mismo lote,
  sin puntos de reanálisis. Se valida antes de borrar el informe anterior: un
  `--result` arbitrario ya no puede hacer que el proceso elevado toque otra ruta.
- `Services/PlanExecutor` (T6b): aplica el plan con `Cleaner`, escribe el
  registro de la pasada, añade la fila del historial y guarda el `CleanReport`
  como JSON de resultado. El plan fija `DryRun` y `AllowProtected`.
- `Services/RunLog` y `Services/HistoryStore` (T6b): registro por pasada
  (`run_yyyyMMdd_HHmmss.log`) e historial CSV invariante con cabecera única, en
  `%LOCALAPPDATA%\RongoBoostApp` por defecto.
- `Services/AdminCheck` y `Services/ElevationLauncher` (T6b): consulta de
  privilegios por `shell32!IsUserAnAdmin` y lanzamiento del ejecutor con
  `--execute-plan "<plan>" --result "<result>"` mediante el verbo `runas`, sin
  esperar su salida.
- `Services/ServiceControl` (T6c, contrato `IServiceControl`): para y arranca
  servicios de Windows con `sc.exe` (sin PowerShell ni shell), espera de 30 s
  por servicio y resultado `Ok`/`Failed`/`NotRunning` sin lanzar. Los argumentos
  se construyen con `BuildScArguments`.
- `Services/DeepCleanService` (T6c, contrato `IDeepCleanService`): limpieza de
  componentes con `dism.exe /Online /Cleanup-Image /StartComponentCleanup` y
  preparación de Windows.old con `takeown` + `icacls` (SID de administradores,
  independiente del idioma), con `PathGuard` como filtro previo y builders
  puros para los argumentos.
- `Services/ProcessRunner` (interno, T6c): ejecución común de herramientas de
  Windows con salida redirigida, ventana oculta, tiempo de espera y `kill` del
  árbol si expira; degrada cualquier fallo a un resultado, nunca a excepción.
- `Models/DeepCleanOptions`, `Models/DeepCleanOutcome`,
  `Models/ServiceControlResult` y `Models/DeepCleanResult` (T6c): opciones
  conservadoras (ambas acciones en `false`), resumen de la fase profunda y
  resultados por servicio/DISM/propiedad. `CleanReport.DeepClean` los expone en
  el JSON de resultado; es `null` en DryRun o si no se pidió nada.
- Nota: Core usa interoperabilidad Win32 (kernel32 y dxgi) para el entorno.
  Sigue sin dependencias NuGet, sin registro y sin WMI; las llamadas nativas
  están encapsuladas en `EnvironmentProbe` y su fallo no afecta al resto.

Decisión: la unidad desnuda (`C:\`) **no** es una raíz permitida. Es solo la
base desde la que se construyen Windows.old y `$WinREAgent`, y una raíz
permitida tampoco se puede borrar entera (solo su contenido). El análisis y el
motor de borrado siguen pendientes. Ver
[ADR 0004](ADR/0004-entradas-por-grupo-y-raices.md).

### `RongoBoost.App`

- Ventana principal, navegación, presentación de resultados.
- Recoge la selección del usuario y pide a Core el plan.
- Muestra el plan y pide confirmación explícita.
- Lanza el ejecutor y muestra el progreso y el informe.
- **Nunca** se ejecuta elevada.

Implementado (ciclo 1 de la app): shell WPF con tema oscuro y MVVM propio
(`Mvvm/`, `Resources/Styles.xaml`), navegación lateral (Inicio, Limpiar,
Avanzado, Historial, Acerca de) con un `DataTemplate` por ViewModel, y
servicios de app inyectables por constructor (`Services/AppServices`). Las
páginas Inicio, Limpiar, Avanzado e Historial están implementadas (ver más
abajo).

El manifiesto `app.manifest` declara **`asInvoker`**: la interfaz arranca
siempre sin privilegios y nunca se eleva a sí misma. La elevación es un
proceso aparte que aplica un plan ya aprobado.

**Modo CLI del propio ejecutable.** Con
`--execute-plan "<plan>" --result "<informe>" [--deep-dism] [--takeown]` la app
no abre ventana: carga el plan, lo valida con `PlanValidator`, resuelve los
grupos y ejecuta `PlanExecutor`. Códigos de salida: `0` correcto (el informe
JSON existe), `2` plan o argumentos inválidos y `3` error inesperado. Ese
contrato es el que construye `ElevationLauncher`.

Flujo: la UI selecciona grupos y escribe un plan que solo contiene **IDs del
catálogo** (nunca rutas); al confirmar lanza ese CLI elevado con `runas`; el
proceso elevado revalida el plan con `PlanValidator` y cada ruta con
`PathGuard` antes de tocar el disco. La UI mide el espacio libre antes y
después, y añade la fila del historial.

#### Páginas Inicio e Historial (implementadas)

`InicioViewModel` + `InicioView` muestran datos reales de solo lectura. En
`Loaded` consultan `EnvironmentProbe` (fabricante, modelo, chasis, GPU y
espacio libre del disco del sistema) y `WorkSoftwareDetector` (Ids traducidos a
nombres legibles), y resumen el catálogo por riesgo
(`CleaningCatalog.ByRisk`): 44 grupos, 13 Seguro, 18 Medio, 3 Importante y 10
Trabajo. También muestran el estado de privilegios y el aviso de que la
limpieza real pedirá UAC. El fallo de una fuente no bloquea la otra: se muestra
un aviso y la página sigue utilizable. «Ir a Limpiar» navega mediante un
callback que entrega `MainViewModel` (la página no conoce la ventana);
«Actualizar» repite la consulta.

`HistorialViewModel` + `HistoryRowViewModel` + `HistorialView` leen
`HistoryStore.Load` al entrar, muestran la ruta real del CSV y una tabla con
fecha, modo (Real/Simulación), espacio libre antes y después, liberado y número
de grupos, de la pasada más reciente a la más antigua. Sin archivo (o sin filas
legibles) se muestra el estado vacío «Sin limpiezas registradas»; «Actualizar»
vuelve a leerlo. La página nunca escribe en el CSV.

#### Refresco del shell (Loaded y F5)

Cada vista que tiene datos que pedir llama a su `LoadAsync` desde `Loaded`, de
modo que entrar en la página muestra datos frescos. Además,
`MainWindow.PreviewKeyDown` captura F5 y llama a
`MainViewModel.RefreshCurrentPageAsync`, que:

1. no hace nada si la página actual implementa `IBusyPage` y está ocupada;
2. recalcula los privilegios (`AppServices.IsElevated`), igual que al navegar;
3. delega en `PageViewModel.RefreshAsync` de la página visible.

`RefreshPageCommand` expone la misma operación para invocaciones programáticas.
En accesibilidad, `NavigationItem.ToString()` devuelve el título y el estilo
`NavItem` fija `AutomationProperties.Name` al mismo texto: los lectores de
pantalla y la automatización de UI anuncian «Inicio», «Limpiar»… en lugar del
nombre del tipo.

#### Página Limpiar (implementada)

`LimpiarViewModel` + `LimpiarView` implementan el flujo completo:

1. **Entrada en la página.** `LimpiarView.Loaded` llama a `LoadAsync`, que
   consulta el equipo (`EnvironmentProbe`), la detección de software de trabajo
   (`WorkSoftwareDetector`) y lanza el primer análisis. Las visitas posteriores
   conservan lo medido; el botón «Analizar» fuerza uno nuevo.
2. **Análisis.** `Task.Run(() => InventoryScanner.ScanAll(...))` con 20
   ejemplos por grupo e `IncludeUndetectedGroups = true`: la tabla muestra
   también los grupos que no aplican y los protegidos, cada uno con su motivo.
   La UI nunca se bloquea: expone `IsBusy` y `ProgressText`.
3. **Selección.** Cada fila (`GroupRowViewModel`) combina el catálogo con la
   medición. Solo los grupos no bloqueados se pueden marcar; el estado inicial
   sale de `GroupDefaultState` (On marcado; Off y Blocked no). «Recomendados»
   deja solo los On, «Todos» marca On+Off y «Ninguno» vacía. El total y
   `CanClean` se recalculan en el ViewModel.
4. **Detalle.** Al elegir una fila se muestran sus 20 `ScanEntry` mayores con
   ruta y tamaño; es solo informativo y nunca se usa para borrar.
5. **Simulación por defecto.** `IsDryRun` arranca en `true`: el botón dice
   «Simular» y el plan se ejecuta con `DryRun = true`. El modo real exige
   desactivar el interruptor, que avisa de que se borrará.
6. **Plan.** Se construye un `CleanPlan` con los Ids marcados, `DryRun`,
   `AllowProtected = false` y `CreatedUtc = UtcNow`, y se valida con
   `PlanValidator` antes de nada. Los grupos Importante y Trabajo no llegan a
   un plan normal porque el catálogo los declara bloqueados.
7. **Ejecución sin privilegios.** Se escribe el plan en
   `%TEMP%\RongoBoostApp\plan-<guid>\plan.json`, se lanza el propio ejecutable
   con `--execute-plan … --result …` mediante `ElevationLauncher` y se espera
   el informe con sondeo de 1 s (mínimo 45 min, o el timeout de DISM + 10;
   cancelable desde la UI). Un UAC cancelado o un timeout se informan sin
   ejecutar nada nuevo.
8. **Ejecución ya elevada.** Si la app corre como administrador no hay UAC ni
   segundo proceso: `PlanExecutor.Execute` en el mismo proceso. En este camino
   la UI escribe el registro de la pasada (`RunLog`) porque no se le pasa
   carpeta de log al ejecutor. La ruta normal (manifest `asInvoker`) es la del
   punto 7.
9. **Resultado e historial.** Se lee el `CleanReport` JSON, se muestra el
   desenlace por grupo (Ok, Simulado, Protegido, Omitido, En uso, Error) y se
   refresca el espacio libre. **La fila del historial la añade siempre la UI**
   (`HistoryStore`), también tras el camino elevado: el CLI no puede medir el
   espacio libre de después. Si la pasada fue real se vuelve a analizar; una
   simulación no cambia el disco y no se remide.
10. **Temporales.** La carpeta del plan se borra al terminar, salvo que el
    proceso elevado siga escribiendo; entonces se deja que Windows la limpie.

#### Página Avanzado (implementada)

`AvanzadoViewModel` + `AvanzadoView` exponen solo la **limpieza profunda** del
catálogo: `windows_old` (vaciar la instalación anterior de Windows) y `dism`
(`dism /Online /Cleanup-Image /StartComponentCleanup`). Ambos son de riesgo
Importante y ninguno se ejecuta por defecto:

1. **Estado al entrar.** `Loaded` llama a `LoadAsync`, que sondea el espacio
   libre del disco del sistema y comprueba si existe la ruta de `windows_old`
   declarada por el catálogo. Si no existe, el interruptor de Windows.old queda
   deshabilitado y se explica por qué. El sondeo nunca borra ni ejecuta DISM.
2. **Selección.** Windows.old, DISM y «tomar propiedad» son independientes;
   «tomar propiedad» (takeown + icacls) solo se puede marcar con Windows.old
   seleccionado. La página nunca ofrece grupos de Trabajo ni grupos Seguro o
   Medio: además, el plan se rechaza si un Id no es Importante.
3. **Simulación por defecto.** `IsDryRun` arranca en `true` y el botón dice
   «Simular». En modo real el botón dice «Limpiar profundo» y `CanRun` exige
   que la confirmación escrita sea exactamente `BORRAR` (comparación
   `StringComparison.Ordinal`, sin recortar espacios).
4. **Plan profundo.** Se construye un `CleanPlan` con `DryRun`, los Ids
   marcados y `AllowProtected = true`, se valida con `PlanValidator` (versión,
   antigüedad, catálogo, Trabajo vetado) y se aplica con `PlanRunner.RunAsync`
   pasando `DeepCleanOptions { RunDism, TakeOwnershipForWindowsOld,
   Timeout = 30 min }`. El plan sigue sin llevar rutas.
5. **Elevación.** La app arranca con `asInvoker`. Sin privilegios,
   `PlanRunner` escribe el plan temporal, pide UAC y espera el informe; ya
   elevada ejecuta `PlanExecutor` en el mismo proceso. Un UAC cancelado se
   muestra como error claro y no borra nada. Los modificadores `--deep-dism` y
   `--takeown` viajan solo en la rama elevada.
6. **Resultados.** Se muestra el desenlace por grupo y, si hubo fase profunda,
   filas adicionales para takeown/icacls y DISM. Después se vuelve a sondear el
   espacio libre y la presencia de Windows.old (si se borró, su interruptor se
   deshabilita). La confirmación se vacía siempre al terminar.
7. **Espera del informe.** `PlanRunner` calcula el timeout como
   `max(DeepCleanOptions.Timeout + 10 min, 45 min)`, de modo que DISM (hasta 30
   min) siempre cabe con margen. Si se agota la espera, la UI deja de sondear
   pero **no mata** el proceso elevado; el historial y el registro conservan el
   desenlace cuando este termina.

La página no modifica Core ni ejecuta DISM/takeown desde el proceso sin
privilegios; en simulación el ejecutor ignora la fase profunda por completo.

### `RongoBoost.SelfTest`

- Aplicación de consola que se ejecuta en CI y en local.
- Sin framework de test externo: comprobaciones con `Console` y código de
  salida (0 = todo bien, distinto de 0 = fallo).
- Debe cubrir, como mínimo: normalización de rutas, contención en raíces,
  rechazo de prefijos vetados, rechazo de *reparse points*, ida y vuelta del
  JSON del plan y rechazo de planes inválidos.

## Flujo de una limpieza

```text
1. Usuario abre la app (sin privilegios)
        │
2. Análisis: Core recorre raíces permitidas y calcula tamaños
        │
3. Selección: usuario elige categorías y elementos
        │
4. Plan: Core valida cada ruta y serializa un plan JSON en %TEMP%\RongoBoost
        │
5. Revisión: la UI muestra el plan (rutas, tamaños, nivel de riesgo)
        │
6. Confirmación explícita del usuario
        │
7. Elevación: se lanza el ejecutor con la ruta del plan (UAC)
        │
8. Ejecutor: valida el plan completo, revalida cada ruta, aplica, registra
        │
9. Informe: resultado por elemento; la UI lo muestra y ofrece el log
```

Puntos clave:

- El paso 6 es obligatorio. No hay ejecución automática ni "modo experto" que
  lo omita en v1.
- El paso 8 es todo o nada: si una entrada del plan no pasa la validación, se
  rechaza el plan entero y no se borra nada.
- El ejecutor no acepta rutas por línea de comandos: solo la ruta a un archivo
  de plan.

## Modelo del plan (propuesta, planificado)

> Nota (T6b): la v1 implementada en Core es más conservadora que este esbozo.
> `CleanPlan` solo lleva `Version`, `CreatedUtc`, `DryRun`, `AllowProtected` y
> `GroupIds` (Ids del catálogo), sin rutas ni tamaños por elemento: el ejecutor
> reconstruye cada entrada desde el catálogo y revalida con `PathGuard`. El
> esquema de abajo sigue siendo el objetivo si algún día el plan debe llevar
> elementos individuales.

```jsonc
{
  "schemaVersion": 1,
  "createdUtc": "2026-11-29T10:00:00Z",
  "productVersion": "1.0.0",
  "levels": ["Safe", "Medium"],
  "items": [
    {
      "path": "%LOCALAPPDATA%\\Temp\\ejemplo.tmp",
      "root": "UserTemp",
      "level": "Safe",
      "kind": "File",
      "sizeBytes": 1234
    }
  ]
}
```

Reglas del contrato:

- `schemaVersion` obligatorio; versión desconocida → rechazo.
- Las rutas se guardan ya normalizadas y absolutas; se rechaza cualquier ruta
  relativa, UNC o con prefijo de dispositivo.
- `root` debe ser una raíz permitida; `path` debe estar contenido en ella.
- Límite de entradas por plan y de tamaño total (valores a fijar en v1).
- El ejecutor recalcula tamaño y tipo antes de borrar; si no coinciden, omite y
  reporta.

## Elevación

- Un único punto de elevación: el ejecutor.
- La solicitud de UAC se hace con el verbo `runas` sobre el ejecutable del
  ejecutor (planificado como modo del mismo binario, `--apply-plan <ruta>`).
  Implementado en T6b como
  `--execute-plan "<plan>" --result "<result>"` (`ElevationLauncher`).
- Si el usuario cancela el UAC, no ocurre nada y la UI lo informa.
- El ejecutor hereda la ruta del plan por argumento; el plan va en una carpeta
  temporal del usuario, no en una ruta escribible por terceros.
- La UI espera el código de salida y lee el resultado desde un archivo de
  informe, no desde stdout (evita mezclar progreso y datos).

Ver [ADR 0002](ADR/0002-elevacion-por-plan.md).

## Seguridad

Resumen; el detalle está en [SAFETY.md](SAFETY.md):

- Raíces permitidas explícitas y prefijos vetados.
- Normalización canónica antes de comparar.
- Rechazo de *reparse points* y de rutas UNC o de dispositivo.
- Validación total del plan antes de cualquier borrado.
- Registro local de la operación.
- Sin telemetría; única conexión acotada a la comprobación de versión, desactivable.

## Decisiones

- [ADR 0001 — WPF sobre .NET 8](ADR/0001-wpf-dotnet8.md)
- [ADR 0002 — Elevación por plan](ADR/0002-elevacion-por-plan.md)
- [ADR 0003 — Sin dependencias externas](ADR/0003-sin-dependencias-externas.md)
- [ADR 0004 — Entradas por grupo y raíces](ADR/0004-entradas-por-grupo-y-raices.md)

## Estructura de la solución

```text
src\RongoBoost.Core\        Core.csproj   net10.0
src\RongoBoost.App\         App.csproj    net10.0-windows, UseWPF
tests\RongoBoost.SelfTest\  SelfTest.csproj net10.0, Exe
```

`App` referencia `Core`; `SelfTest` referencia `Core`. `Core` no referencia a
nadie.
