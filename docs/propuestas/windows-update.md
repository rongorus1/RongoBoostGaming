# Reparación de Windows Update — diagnóstico y solución (implementada en 1.10.0)

> Estado: **implementada en Core** para la **v1.10.0 en desarrollo (no
> publicada)**; la última release publicada es la 1.9.1. Fecha: 2026-12-16.
> Encaje: Core de diagnóstico/reparación de Windows Update; la interfaz está
> integrada en Diagnóstico y pendiente de validación manual (no se ha lanzado
> la GUI). Se mantienen los principios
> de `docs/ARCHITECTURE.md`: solo lectura por defecto, el plan es el contrato,
> sin dependencias externas y red solo GitHub (esta función no usa la red).

## Qué es

Una función que vigila Windows Update, detecta cuando una actualización falla
—una vez o de forma repetida—, averigua la causa y **aplica el plan de
reparación** con el mismo patrón que ya usan Limpieza y Salud: propone, tú
confirmas, se ejecuta con UAC y queda registro.

## Por qué

Caso real de este equipo (diciembre de 2026): del 24-nov al 16-dic fallaron
KB5132057, KB5135566 y KB5143899, siempre con `0x800736B3`, y el build se quedó
congelado en 26300.9818 durante un mes. Nadie lo explicaba. El origen era un
resto huérfano de la vista previa de noviembre (`10.0.26100.9974`) en el almacén
de componentes: el instalador nuevo intentaba desmontar un TLC que «no fue
marcado por este instalador». La app detecta ese patrón por sí sola y propone
cómo resolverlo, sin que el usuario tenga que abrir un log de 500 MB.

## 1. Detección (solo lectura, en cada análisis)

- **Historial de intentos:** lee los eventos de Windows Update (ID 19 correcta /
  20 fallida / 43 inicio) y `ReportingEvents.log`: fecha, KB, código de error.
  La instantánea se construye en `RongoBoost.Core.WindowsUpdate`
  (`WindowsUpdateSnapshotCollector`), degradando por fuente: lo que no se pudo
  leer queda como «sin datos».
- **Clasificación del fallo:** `WindowsUpdateDiagnosis.Analyze` distingue
  *Sin datos*, *Sin fallos*, *Puntual* (un solo fallo, actualización distinta o
  reintento posterior con éxito) y *Crónico* (mismo error en 2+ actualizaciones
  distintas, 2+ intentos fallidos de la misma, o build sin actualizar más de 21
  días).
- **Causa probable:** traduce el código y lo contrasta con evidencia local:
  - `0x800736B3` → ensamblado de componentes ausente o resto huérfano → busca el
    paquete `RollupFix` en estado anómalo y la primera línea `CSI (F)` del
    `CbsPersist` más reciente («TLC … was not marked by this installer»).
  - `0x800F081F` origen no encontrado · `0x800F0922` partición de sistema/WinRE ·
    `0x80070070` sin espacio · `0x800F0989` almacén incoherente ·
    `0x80073712` corrupción · `0x8024402C` red/descarga · `0x80242016` a medio
    aplicar.
  - Cualquier otro código queda como causa desconocida; no se adivina.
- **Prerrequisitos:** espacio libre, servicing stack frente al mínimo de la KB,
  WinRE, reinicios pendientes, servicios de Windows Update y tamaño de la caché
  (`UpdatePrerequisitesEvaluator`); un dato ausente queda como «Sin datos».

## 2. Plan de reparación en escalera (plan ejecutable, no solo texto)

`UpdateRepairPlanner` construye el plan según el patrón y la causa, con pasos
tomados siempre de `UpdateRepairStepCatalog` (lista blanca cerrada). El plan se
aplica **paso a paso**, re-evaluando después de cada uno; si el patrón
desaparece, se detiene.

| Nivel | Pasos | Riesgo |
|---|---|---|
| 1. Seguro | Comprobar espacio; renombrar `SoftwareDistribution` y `catroot2` con respaldo fechado `.old-<fecha>`; reiniciar servicios `wuauserv`/`bits`/`cryptsvc`; restaurar el respaldo si existe | Seguro, reversible |
| 2. Reparador | `DISM /Online /Cleanup-Image /CheckHealth → /ScanHealth → /RestoreHealth`; `sfc /scannow` | Medio, sin pérdida de datos |
| 3. Avanzado | `DISM /StartComponentCleanup`; guía de `RevertPendingActions` desde WinRE | Importante, explicado antes |
| 4. Último recurso | Guía de actualización in-place con ISO oficial (conservar archivos) — la app no descarga ni instala la ISO | Solo informativa |

Cada paso incluye: comandos exactos, precondición, duración estimada, qué toca,
confirmación y **cómo verificar el resultado** (nuevo análisis: UBR, estado del
paquete, evento 19).

Alcance real del planner: sin datos o sin fallos no propone pasos; fallo puntual
solo nivel 1; crónico según causa (1→2→3 + guía, 2→3 + guía o solo 1 si es
espacio/red); causa no identificada se acota a niveles 1 y 2 + guía.

## 3. Ejecución y seguridad (implementado en Core e integrado en la interfaz)

- Nada se ejecuta sin confirmación del usuario; `UpdateRepairCoordinator` pide
  confirmación **por paso**, re-evalúa el diagnóstico antes de cada uno y se
  detiene si el patrón desaparece o un paso falla. El botón/UI pide UAC solo
  al confirmar (interfaz integrada en Diagnóstico, pendiente de validación
  manual).
- Lo único que modifica archivos es **renombrar con respaldo** (`.old-<fecha>`),
  nunca borrar de golpe; al restaurar, la carpeta actual se conserva como
  `.replaced-<fecha>`. DISM y SFC son los comandos documentados que ya usa la
  página Salud.
- `UpdateRepairExecutor` con `DryRun` muestra los comandos y no toca servicios,
  carpetas ni archivos; sin elevación devuelve `RequiresElevation` sin efectos;
  las guías informativas no se ejecutan.
- CLI elevada: `--wu-repair <id> --result <guid.json> [--log <ruta.log>]
  [--dry-run]`, con id de la lista blanca y rutas confinadas a
  `%LOCALAPPDATA%\RongoBoostApp\windows-update`. Códigos de salida: 0 éxito o
  simulación, 1 paso fallido, 2 petición/ruta inválida, 3 error interno, 4
  elevación requerida.
- No descarga actualizaciones, no toca políticas de Windows Update, no edita el
  registro de WU y no usa la red. Los resultados y logs viven bajo
  `%LOCALAPPDATA%\RongoBoostApp\windows-update`.
- **Contención de reparse y límite TOCTOU:** antes de cualquier efecto (borrar
  el resultado previo, crear la raíz, abrir el log o ejecutar el paso), el CLI
  `--wu-repair` y el almacén rechazan puntos de reanálisis en la raíz, sus
  padres y la cadena del resultado/log, y revalidan en cada frontera; `Load` y
  `Save` también rechazan cruzar un reparse. Son comprobaciones estáticas
  previas más revalidación, no una apertura atómica: un atacante concurrente
  que intercambie rutas entre la validación y la operación puede quedar fuera
  del alcance (TOCTOU residual); no se declara mitigación total.
- Sin dependencias nuevas (BCL/WPF). Sin admin, la detección funciona igual y
  los pasos que lo requieren se marcan como tales.

## 4. Interfaz

La interfaz de Windows Update (tarjeta, plan y confirmación por paso) está
**integrada en Diagnóstico** en la 1.10.0 (no publicada) y **pendiente de
validación manual**: el Core está completo y probado, pero la GUI no se ha
lanzado ni validado manualmente. Este documento no describe detalles visuales
no confirmados.

## Criterios de aceptación: estado

- **Cumplido en Core:** `WindowsUpdateDiagnosis`, `UpdateRepairPlanner`,
  `UpdateRepairStepCatalog`, `UpdateRepairExecutor`, `UpdateRepairCoordinator`,
  `WindowsUpdateSnapshotCollector`, `WindowsUpdateCliParser` y
  `WindowsUpdateRepairCli`, con suite `WindowsUpdateSuite`.
- **Cumplido en pruebas:** historial vacío → sin fallos; un fallo → puntual; tres
  KB con el mismo código → crónico con causa y escalera. El caso real
  (KB5132057 + KB5135566 + KB5143899, `0x800736B3`, resto `.9974`) se reproduce
  con fixtures: detecta crónico, nombra el paquete huérfano y propone los pasos
  1→2→3.
- **Cumplido en pruebas:** ningún paso se ejecuta sin confirmación; DryRun
  muestra los comandos sin efectos; tras renombrar queda respaldo
  `.old-<fecha>` y se puede restaurar conservando `.replaced-<fecha>`.
- **Verificación actual:** build 0 errores / 0 advertencias y **1026
  comprobaciones PASS / 0 FAIL** (158 de Windows Update), **sin comandos reales
  ejecutados**. Incluye las correcciones C1/C2 (contención de reparse/junction
  antes de efectos y `Load`/`Save`, XML roto `NoData`/`Unknown`, servicios y
  parcialidad), sin inflar el total.
- **Pendiente:** validación manual de la interfaz ya integrada.
- **Fuera de alcance (respetado):** descargar KBs o ISO, pausar actualizaciones,
  cambiar políticas de Windows Update y editar su registro.

## Limitaciones reales

- **Servicing stack mínimo desconocido:** el mínimo exigido por la KB no se
  conoce sin un dato local ni red; el prerrequisito queda como «Sin datos», no
  como correcto.
- **Build de más de 21 días:** solo se detecta como crónico si existe una fecha
  verificable del último cambio de build; sin ella se advierte de que el patrón
  puntual podría ser crónico, sin afirmarlo.
- **`CbsPersist` puede requerir recorrido amplio:** localizar la línea `CSI (F)`
  puede implicar leer un archivo de cientos de MB; solo se intenta ante
  `0x800736B3` y la lectura es de solo lectura.
- **UI pendiente de validación manual:** la interfaz de Windows Update está
  integrada en Diagnóstico pero no se ha lanzado la GUI ni validado
  manualmente; la suite no ejecuta comandos reales (`wevtutil`, `sc`, `dism`,
  `sfc`, UAC).
- **Sin release:** la 1.10.0 está en desarrollo y no se ha publicado.

## Referencia: el script que resolvió el caso real

`omega/reparar-wu-2026-12-16.ps1` (en Default Project) es el ejemplo de lo que
la app generaliza: DISM `/RestoreHealth`, `sfc /scannow` y renombrado de la
caché con respaldo, con log. La app lo decide a partir de la causa detectada y
solo lo ejecuta si el usuario confirma cada paso.
