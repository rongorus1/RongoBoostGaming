# Seguridad de las operaciones

> Estado: v1.10.0 **en desarrollo (16/12/2026), no publicada**; la última
> release publicada es la 1.9.1.

Borrar archivos es irreversible y, en esta aplicación, el proceso que borra se
ejecuta con privilegios elevados. Esta página resume el modelo de seguridad y
las reglas que ninguna versión puede relajar. La especificación completa está en
[docs/SAFETY.md](https://github.com/rongorus1/RongoBoostGaming/blob/main/docs/SAFETY.md).

## Niveles de riesgo

| Nivel | Qué incluye | Estado por defecto | Confirmación |
| --- | --- | --- | --- |
| **Seguro** | Residuos que el sistema regenera: temporales con antigüedad, cachés de shaders, logs de aplicaciones, caché de entrega. | Activado | Selección normal y simulación disponible |
| **Medio** | Cachés que se reconstruyen pero ralentizan el próximo arranque: navegadores, launchers, Windows Update, volcados, restos de instalación. | Desactivado | El usuario debe marcarlo |
| **Importante** | `Windows.old`, componentes de DISM y papelera (solo medición). | Bloqueado | Página Avanzado + escribir `BORRAR` en modo real |
| **Trabajo** | Ajustes, proyectos, entornos, modelos y datos de aplicaciones de trabajo. | Bloqueado | **Nunca** se ejecuta |

Reglas:

- Un grupo Importante o Trabajo nunca se incluye en una selección automática.
- `PlanValidator` veta cualquier plan que contenga un grupo de Trabajo, incluso
  con `AllowProtected = true`.
- Un grupo Importante solo se ejecuta si el plan lleva `AllowProtected = true` y
  la UI ha pedido confirmación explícita.
- El nivel no se puede degradar por configuración.

## Raíces permitidas

`PathGuard.CreateDefault()` deriva las raíces de las carpetas especiales de
Windows, nunca del directorio actual:

| Raíz | Origen |
| --- | --- |
| Carpeta de Windows | `%SystemRoot%` |
| `Windows.old` | Unidad del sistema |
| `$WinREAgent` | Unidad del sistema |
| Datos locales del usuario | `%LOCALAPPDATA%` |
| Datos móviles del usuario | `%APPDATA%` |
| Datos de programa | `%ProgramData%` |
| Program Files | `%ProgramFiles%` |
| Program Files (x86) | `%ProgramFiles(x86)%` |
| Steam | `Program Files\Steam` y `Program Files (x86)\Steam` |

La **unidad desnuda (`C:\`) no es una raíz permitida**. Solo es la base desde la
que se construyen `Windows.old` y `$WinREAgent`. Una raíz permitida tampoco se
borra entera: como máximo se vacía su contenido cuando el grupo lo declara.

Una ruta es válida si, tras normalizarse, está contenida en una raíz con
separador de directorio de por medio (`C:\Temp\x` no contiene `C:\Temp2`). La
comparación es por ruta canónica, no por texto.

## Vetos incondicionales

`PathGuard` rechaza cualquier ruta dentro de:

- **Carpetas personales:** Documentos, Escritorio, Descargas, Imágenes, Música,
  Vídeos y OneDrive (resueltas por carpeta especial, aunque estén redirigidas).
- **Cachés y datos de desarrollo:** `.nuget`, `.gradle`, `.m2`, `.ollama`,
  `miniconda3`, `anaconda3`, `.conda`.
- **Docker/WSL:** `%LOCALAPPDATA%\Docker\wsl`.
- **Árboles del sistema:** `System32`, `SysWOW64`, `WinSxS`,
  `Windows\Installer` y `%ProgramData%\Microsoft\Windows Defender`.

También se rechazan:

- Rutas relativas, `C:ruta` (relativa a la unidad) y rutas con `..` sin
  normalizar.
- Rutas UNC (`\\servidor\...`) y de dispositivo (`\\.\...`, `\\?\...`).
- Cualquier componente que sea un *reparse point* (junction, symlink, mount
  point) en la ruta o en sus padres.

> La lista de `docs/SAFETY.md` es el objetivo de diseño del producto; la lista
> implementada es la que aplica `PathGuard` en cada versión. Si discrepan, se
> corrige la implementación o se actualiza la especificación con un ADR, nunca al
> revés.

## Reparse points

Un junction o symlink puede apuntar fuera de la raíz y convertir un borrado
«seguro» en un borrado arbitrario. Por eso:

1. No se atraviesan al recorrer: se omiten y se informan.
2. No se borra el propio *reparse point* (v1: nunca).
3. No se resuelve el destino para «ver a dónde va»: se rechaza.
4. Cada componente de la ruta se comprueba desde la raíz permitida.
5. Justo antes de borrar se vuelve a comprobar el tipo de entrada; si cambió, se
   omite y se reporta. Es una mitigación parcial: validar y revalidar no forman
   una apertura atómica contra un atacante concurrente que intercambie la ruta
   entre ambas comprobaciones; el TOCTOU residual no se elimina.

## Reglas inmutables

1. Nunca se opera fuera de una raíz permitida.
2. Nunca se borra una raíz permitida ni su carpeta padre.
3. Nunca se sigue un *reparse point*.
4. Nunca se borra sin un plan aprobado y validado por el ejecutor.
5. Un plan con una entrada inválida se rechaza **completo**.
6. La interfaz nunca se ejecuta elevada.
7. El ejecutor no acepta rutas de borrado por línea de comandos.
8. No se fuerzan archivos bloqueados: se omiten y se informan.
9. No se salta entre unidades respecto a la raíz del plan.
10. Toda operación queda en un log local con resultado por grupo.
11. Sin descargas: el ejecutor no descarga ni valida nada en línea. La
    comprobación de versión no se ejecuta en el proceso elevado; la descarga de
    una actualización de la app solo ocurre si el usuario pulsa «Actualizar» en
    el proceso normal y siempre contra GitHub.
12. Toda categoría o raíz nueva exige revisión de seguridad y un ADR.
13. La reparación de Windows Update no borra: renombra con respaldo fechado,
    exige confirmación por paso y no descarga ni cambia políticas o el registro
    de Windows Update.

## Reparación de Windows Update

- **Diagnóstico de solo lectura:** eventos 19/20/43 del registro de eventos,
  `ReportingEvents.log`, registro de CBS (paquetes `RollupFix`) y, solo ante
  `0x800736B3`, primera línea `CSI (F)` del `CbsPersist` más reciente. Una
  fuente no legible queda como «Sin datos»; no se inventa una causa.
- **Lista blanca cerrada:** `UpdateRepairStepCatalog` es la única fuente de
  comandos; el CLI `--wu-repair` solo acepta IDs ejecutables y rutas confinadas a
  `%LOCALAPPDATA%\RongoBoostApp\windows-update` (resultado `.json` con nombre
  GUID y log `.log` con caracteres seguros). Las guías de WinRE y de ISO son
  informativas y no se ejecutan.
- **Confirmación por paso:** `UpdateRepairCoordinator` re-evalúa antes de cada
  paso y no ejecuta nada sin confirmación; si el patrón desaparece o un paso
  falla, se detiene. `DryRun` no toca servicios, carpetas ni archivos.
- **Respaldo, no borrado:** el paso seguro detiene `wuauserv`, `bits` y
  `cryptsvc`, renombra `SoftwareDistribution` y `catroot2` a `.old-<fecha>` y
  vuelve a arrancarlos. Restaurar devuelve el respaldo y conserva la carpeta
  actual como `.replaced-<fecha>`. DISM/SFC reutilizan el catálogo de Salud.
- **Rechazo de reparse antes de efectos:** antes de cualquier efecto (borrar el
  resultado previo, crear la raíz, abrir el log o ejecutar el paso), el CLI
  `--wu-repair` y el almacén rechazan *reparse points* en la raíz, sus padres y
  la cadena del resultado/log, y revalidan en cada frontera; `Load`/`Save`
  también rechazan cruzar un reparse. Es una comprobación estática más
  revalidación, no una apertura atómica: un atacante concurrente que intercambie
  rutas entre la validación y la operación puede quedar fuera del alcance
  (TOCTOU residual); no se declara mitigación total.
- **No usa la red y no toca políticas:** no descarga actualizaciones ni ISO, no
  pausa actualizaciones y no edita políticas o el registro de Windows Update.

## Informe diagnóstico local

- Es voluntario y local: la vista previa HTML + JSON se crea en memoria y solo
  se escribe si el usuario elige guardar; no hay subida ni uso de la red.
- Por defecto redacta nombre del equipo, nombre de usuario y rutas personales;
  historial y Salud solo se incluyen si se piden. El contenido se escapa en HTML
  y la escritura es explícita y atómica en el destino elegido.

## Qué nunca se toca

- Documentos, escritorio, descargas, imágenes, música, vídeos y OneDrive.
- Partidas guardadas, proyectos, ajustes de IDE y entornos de desarrollo.
- `System32`, `SysWOW64`, `WinSxS`, `Windows\Installer` y Windows Defender.
- Controladores, servicios distintos de los declarados por un grupo o por la
  reparación de Windows Update (`wuauserv`, `bits`, `dosvc`, `cryptsvc`) y el
  registro del sistema.
- La papelera por ruta: solo se mide; el motor actual no la vacía.
- `Windows.old` salvo que se pida explícitamente en Avanzado, en modo real.
- Cualquier cosa fuera del equipo local: la limpieza y la reparación de Windows
  Update no usan la red; la única conexión de la app es contra GitHub para
  versión y actualización de la propia app, con consentimiento del usuario.

## Comprobaciones antes de borrar

Por cada elemento, el ejecutor comprueba:

```text
[ ] Ruta absoluta y normalizada
[ ] Contenida en una raíz permitida (comparación canónica)
[ ] Fuera de todo prefijo vetado
[ ] Ningún componente es reparse point
[ ] Tipo de entrada coincide con el esperado (archivo/directorio)
[ ] No es la raíz ni un ancestro de la raíz
[ ] Respeta exclusiones, filtros y antigüedad mínima
[ ] No está en uso; si lo está, se omite y se informa
```

## Señales de alarma en una revisión

Un cambio debe rechazarse si:

- Borra con una ruta que no venga del catálogo y del plan.
- Usa `Path.GetFullPath` como única validación de contención.
- Compara rutas con `StartsWith` sin separador ni normalización.
- Resuelve `ReparsePoint` solo en el primer nivel.
- Añade `Process.Start` con `runas` fuera del ejecutor.
- Introduce una dependencia externa o cualquier cliente HTTP.
- Relaja una regla de esta página «por compatibilidad» o con una bandera.

Para reportar un problema de seguridad, sigue [Security](Security.md).
