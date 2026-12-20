# Privacidad

RongoBoost **no envía datos personales**: no incluye telemetría ni analítica.
Su única conexión saliente es contra **GitHub**: la comprobación de versión
(`api.github.com`), que se puede desactivar, y la descarga de la actualización
de la app solo si el usuario pulsa «Actualizar». No hay otro destino. Todo lo
demás ocurre en el equipo del usuario, incluido el diagnóstico de Windows
Update y el informe local.

> Estado: v1.10.0 **en desarrollo (16/12/2026), no publicada**; la última
> release publicada es la 1.9.1.

## Resumen

| Pregunta | Respuesta |
| --- | --- |
| ¿Recoge datos personales? | No. |
| ¿Usa telemetría o analítica? | No. |
| ¿Abre conexiones de red? | Solo contra GitHub: comprobación de versión (desactivable) y descarga de la actualización si el usuario pulsa «Actualizar». |
| ¿Lee el contenido de archivos? | No lee documentos personales; solo metadatos y los registros del sistema de Windows Update/CBS descritos abajo. |
| ¿Envía logs? | No; se quedan en `%LOCALAPPDATA%`. |
| ¿Se puede usar sin cuenta? | Sí; no hay cuentas ni identificadores. |

## Qué se lee del sistema

Durante el análisis y la página Inicio:

- Listado de directorios y archivos dentro de las raíces del catálogo.
- Metadatos: nombre, tamaño, fecha de modificación y atributos.
- Tipo de entrada (archivo, directorio, *reparse point*).
- Espacio libre del disco del sistema.
- Información del equipo por SMBIOS: fabricante, modelo y tipo de chasis.
- CPU por registro, placa/chasis y GPU por DXGI con el nombre del adaptador.
- Presencia de software de trabajo por rutas conocidas (no por registro ni
  WMI).
- Procesos abiertos necesarios para avisar de que una caché está en uso.
- Existencia de un reinicio pendiente de Windows.
- En Diagnóstico/Inicio: clase, nombre, proveedor, versión, fecha, identificador
  de hardware y código de problema de los drivers instalados.
- En Windows Update (solo lectura): eventos 19/20/43 del registro de eventos
  (`WindowsUpdateClient`), cola de `ReportingEvents.log`, paquetes `RollupFix`
  del registro de CBS, primera línea `CSI (F)` del `CbsPersist` más reciente
  (solo ante `0x800736B3`), estado de `wuauserv`/`bits`/`cryptsvc`, tamaños de
  `SoftwareDistribution` y `catroot2`, servicing stack, WinRE, espacio y
  reinicio pendiente.

**No se lee el contenido de documentos personales.** Tampoco se accede a correo,
historial de navegación ni credenciales. Los registros de Windows Update/CBS son
logs del sistema y no salen del equipo.

## Qué se escribe en el equipo

| Ruta | Contenido | ¿Incluye rutas personales? |
| --- | --- | --- |
| `%LOCALAPPDATA%\RongoBoostApp\historial.csv` | Fecha, modo (Real/Simulación), espacio libre antes/después, liberado y número de grupos. | No |
| `%LOCALAPPDATA%\RongoBoostApp\logs\run_*.log` | Resultado por grupo y por entrada, con rutas afectadas y motivos de omisión. | **Sí** |
| `%TEMP%\RongoBoostApp\plan-<guid>\plan.json` | Plan con IDs de grupo, `DryRun` y `AllowProtected`. | No |
| `%TEMP%\RongoBoostApp\plan-<guid>\` (informe) | Informe JSON de la pasada: resultados por grupo y recuentos. | No |
| `%TEMP%\RongoBoostApp\plan-<guid>\` | Se elimina al terminar; si el proceso elevado sigue escribiendo, Windows la limpia después. | — |
| `%LOCALAPPDATA%\RongoBoostApp\settings.json` | Preferencias: comprobar actualizaciones al iniciar, versión omitida y tema. | No |
| `%LOCALAPPDATA%\RongoBoostApp\wallpaper.json` | Rutas del fondo aplicado y del fondo anterior, y fecha del cambio. | **Sí** (puede incluir la ruta del fondo anterior) |
| `%LOCALAPPDATA%\RongoBoostApp\update-cache.json` | Última respuesta de GitHub: versión, notas, URL, assets y ETag. | No |
| `%LOCALAPPDATA%\RongoBoostApp\update\staging\` | ZIP descargado y extracción de la actualización, solo si se pulsa «Actualizar»; se reemplaza en la siguiente actualización. | No |
| `%LOCALAPPDATA%\RongoBoostApp\cleaning-profiles.json` | Perfiles de limpieza propios: nombre, descripción e Ids de grupo. | No |
| `%LOCALAPPDATA%\RongoBoostApp\health\` | Resultados JSON de Salud (nombre GUID). | No |
| `%LOCALAPPDATA%\RongoBoostApp\windows-update\` | Resultados JSON con nombre GUID y logs `.log` de la reparación de Windows Update; pueden contener rutas del sistema y líneas de DISM/SFC. | **Sí** (rutas del sistema) |
| Junto al ejecutable (`RongoBoost.exe.old`) | Respaldo del ejecutable anterior tras actualizar dentro de la app; se sustituye en la siguiente actualización. | No |
| Destino elegido por el usuario | Informe diagnóstico HTML/JSON solo si se guarda la vista previa. | Según las opciones de privacidad |

No hay base de datos ni más ajustes que los archivos anteriores. No se crea
ninguna entrada en el registro, servicio, controlador ni tarea programada.

### Los logs contienen rutas

El log de cada pasada registra qué se borró, qué se omitió y por qué. Es útil
para diagnosticar, pero puede contener `C:\Users\<usuario>\...`. Los logs de
Windows Update pueden contener rutas del sistema. Antes de adjuntarlos a un
issue, ábrelos y elimina las rutas personales.

### Reparación de Windows Update y respaldos

La reparación solo modifica archivos tras confirmación explícita del paso y
UAC, y **nunca borra de golpe**: renombra `SoftwareDistribution` y `catroot2`
como `.old-<fecha>`; restaurar conserva la carpeta actual como
`.replaced-<fecha>`. Esos respaldos se quedan junto a las carpetas originales
hasta que el usuario los retire. No se descargan actualizaciones ni ISO y no se
tocan políticas ni el registro de Windows Update. La interfaz de la reparación
está integrada en Diagnóstico en la 1.10.0 (no publicada), pendiente de
validación manual.

### Informe diagnóstico local

El informe HTML + JSON se construye en memoria como vista previa y solo se
escribe si el usuario lo guarda. Es local y voluntario: no hay subida ni uso de
la red. Por defecto oculta nombre del equipo, nombre de usuario y rutas
personales, e incluye historial y Salud solo si se piden. El archivo guardado
puede contener esos datos si se activan las opciones correspondientes. La
interfaz del exportador está integrada en Diagnóstico en la 1.10.0 (no
publicada), pendiente de validación manual.

## Servicios de Windows

El grupo `wu_download` (Descargas de Windows Update) requiere parar
`wuauserv`, `bits` y `dosvc` antes de borrar y volver a arrancarlos después. Solo
ocurre si el usuario marca ese grupo y ejecuta una pasada real; en simulación no
se para nada.

La aplicación no cambia la configuración de los servicios, no los deshabilita y
no modifica su tipo de inicio.

La reparación de Windows Update también detiene y arranca `wuauserv`, `bits` y
`cryptsvc` alrededor del renombrado con respaldo, solo tras confirmar el paso y
con elevación; no cambia su tipo de inicio.

## Red

- Las únicas conexiones son contra GitHub:
  - `GET` a
    `https://api.github.com/repos/rongorus1/RongoBoostGaming/releases/latest` con
    el `User-Agent` del producto, sin cuerpo, sin identificadores y sin cookies.
    Ocurre al iniciar (límite de 6 s) si la comprobación está activa, y al
    pulsar «Buscar actualizaciones». Se desactiva en Acerca de. La respuesta se
    cachea en `update-cache.json`.
  - La descarga del ZIP de la actualización, solo si el usuario pulsa
    «Actualizar», desde la URL del asset publicada en la release de GitHub (con
    redirecciones a hosts de assets de GitHub) y, si la release no trae digest
    SHA-256, de `SHA256SUMS.txt`.
- El diagnóstico de Windows Update, la reparación y el informe diagnóstico no
  usan la red.
- El build es offline: `NuGet.config` no declara fuentes y no hay paquetes.
- Excepción de desarrollo: publicar self-contained puede requerir descargar los
  *runtime packs* de .NET. Eso lo hace `dotnet publish`, no la aplicación.

## Menores y datos sensibles

La aplicación no está dirigida a menores de 13 años y no trata datos
personales, categorías especiales ni datos biométricos.

## Borrar los datos locales

Con la aplicación cerrada:

```powershell
Remove-Item "$env:LOCALAPPDATA\RongoBoostApp" -Recurse -Force
Remove-Item "$env:TEMP\RongoBoostApp" -Recurse -Force -ErrorAction SilentlyContinue
```

Esto elimina historial, logs, perfiles propios, resultados de Salud/Windows
Update, `wallpaper.json`, el staging de actualización y restos temporales. No
afecta a nada más del sistema, salvo los respaldos `.old-<fecha>` /
`.replaced-<fecha>` de la caché de Windows Update si se aplicó o restauró ese
paso (se conservan junto a `SoftwareDistribution` y `catroot2`) y el respaldo
`RongoBoost.exe.old` que la actualización deja junto al ejecutable. Los informes
exportados se quedan donde el usuario los guardó.

## Cambios en esta política

Cualquier cambio se anota en
[CHANGELOG.md](https://github.com/rongorus1/RongoBoostGaming/blob/main/CHANGELOG.md).
Si en el futuro se añadiera cualquier otra conexión de red, se documentará aquí
antes de publicarla.

## Contacto

Para dudas de privacidad, usa el canal privado indicado en
[Security](Security.md). No publiques rutas personales en un issue.
