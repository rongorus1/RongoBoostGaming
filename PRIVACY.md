# Privacidad

## Resumen

RongoBoost **no envía datos personales**: no incluye telemetría ni
analítica, y no hay cuentas ni identificadores. Solo se conecta a GitHub: para
comprobar la versión, que se puede desactivar, y para descargar la actualización
cuando pulsas «Actualizar». Si no lo pides, no hay descarga.

> Estado: v1.10.0 **en desarrollo** (16/12/2026), no publicada; la última
> release publicada es la 1.9.1. La política describe el comportamiento del
> código actual, incluida la lectura local de registros de Windows Update/CBS y
> el exportador local de informes, y se actualizará si cambia.

## Qué datos recoge la aplicación

**Ninguno.** No hay identificadores de usuario, de dispositivo ni de
instalación. No se recogen estadísticas de uso ni se crean cuentas.

## Qué datos se transmiten

**Dos operaciones, y solo contra GitHub.** La comprobación de versión hace un
`GET` a `https://api.github.com/repos/rongorus1/RongoBoostGaming/releases/latest`
con el `User-Agent` del producto (`RongoBoost/<versión>`) y las cabeceras
estándar de HTTP. La descarga de una actualización, cuando pulsas «Actualizar»,
pide el ZIP del asset a la URL que publica esa misma release (con redirecciones
a hosts de assets de GitHub) y, si la release no trae digest SHA-256, también
`SHA256SUMS.txt`. En ninguno de los dos casos se envía cuerpo, ni
identificadores de usuario, equipo o instalación, ni cookies, ni parámetros
propios.

Cuándo ocurre: al iniciar la aplicación, si la comprobación está activa, con un
límite de 6 segundos; cuando pulsas «Buscar actualizaciones» en Acerca de; y, solo
si pulsas «Actualizar», al descargar el paquete. GitHub ve la dirección IP de
origen, como en cualquier petición web. La respuesta de la comprobación se guarda
en caché local (`update-cache.json`) para no repetirla.

Cómo se desactiva: interruptor «Comprobar actualizaciones al iniciar» en Acerca
de, o el botón «Desactivar» del aviso de versión nueva. Con la comprobación
desactivada no se consulta la versión; la descarga solo existe si pulsas el botón.

No hay ningún otro cliente HTTP, socket, SDK de terceros ni actualización
silenciosa: nunca se descarga ni se instala nada sin una acción tuya. Las únicas
comunicaciones restantes son las de las herramientas de
desarrollo al construir el proyecto (`dotnet restore`, `dotnet build`,
`dotnet publish`); el repositorio no declara fuentes NuGet, así que el build es
offline, y publicar self-contained puede requerir descargar los *runtime packs*
de .NET, decisión explícita del desarrollador.

### Actualizaciones: integridad, no autoría

El ZIP se verifica con el digest SHA-256 de GitHub o con `SHA256SUMS.txt` antes de
descomprimirse, y solo se descarga por HTTPS desde el repositorio del producto.
Eso detecta corrupción o una descarga alterada por el camino. **No acredita quién
publicó el binario**: sin firma de código, el hash no demuestra autoría. Si el
repositorio o la cuenta de GitHub se comprometieran, quien los controlara podría
publicar un ZIP y su hash. La actualización solo se aplica cuando pulsas
«Actualizar».

## Qué se lee del sistema

Durante el análisis y la página Inicio:

- Listado de directorios y archivos dentro de las raíces del catálogo.
- Metadatos: nombre, tamaño, fecha de modificación y atributos.
- Tipo de entrada (archivo, directorio, *reparse point*).
- Espacio libre del disco del sistema.
- Información del equipo por SMBIOS: fabricante, modelo, placa base y tipo de chasis.
- CPU por registro: nombre comercial y fabricante.
- GPU por DXGI y nombre del adaptador.
- En Diagnóstico: clase, nombre, proveedor, versión, fecha, identificador de hardware y código de problema de los drivers instalados.
- Presencia de software de trabajo por rutas conocidas (sin registro ni WMI).
- Procesos abiertos necesarios para avisar de que una caché está en uso.
- Existencia de un reinicio pendiente de Windows.

En el diagnóstico de **Windows Update** (solo lectura):

- Eventos 19, 20 y 43 del registro de eventos de Windows (proveedor
  `WindowsUpdateClient`, mediante `wevtutil`) y la cola de
  `%SystemRoot%\SoftwareDistribution\ReportingEvents.log`.
- Paquetes `RollupFix` del registro de CBS y, solo si hay un fallo
  `0x800736B3`, la primera línea `CSI (F)` del `CbsPersist_*.log` más reciente.
- Estado de los servicios `wuauserv`, `bits` y `cryptsvc`, tamaño de
  `SoftwareDistribution` y `catroot2`, versión del servicing stack, presencia de
  WinRE, espacio libre y reinicio pendiente.

Estos registros son logs del sistema, no documentos personales. **No se lee el
contenido de documentos personales**, correo, historial de navegación ni
credenciales. Los logs de Windows Update/CBS pueden contener nombres de
actualizaciones, identificadores de paquetes y rutas del sistema; no salen del
equipo.

**El diagnóstico no consulta webs ni envía datos.** Los botones de drivers solo
abren la página oficial o Windows Update en el navegador; la app no descarga,
no instala y no comprueba si existe una versión más nueva.

## Qué se escribe en el equipo

| Ruta | Contenido | ¿Incluye rutas personales? |
| --- | --- | --- |
| `%LOCALAPPDATA%\RongoBoostApp\historial.csv` | Fecha, modo (Real/Simulación), espacio libre antes y después, espacio liberado y número de grupos. | No |
| `%LOCALAPPDATA%\RongoBoostApp\logs\run_*.log` | Resultado por grupo y por entrada, con rutas afectadas y motivos de omisión. | **Sí** |
| `%TEMP%\RongoBoostApp\plan-<guid>\plan.json` | Plan con IDs de grupo, `DryRun`, `AllowProtected`, versión y fecha. | No |
| `%TEMP%\RongoBoostApp\plan-<guid>\` (informe) | Informe JSON: resultados por grupo y recuentos. | No |
| `%LOCALAPPDATA%\RongoBoostApp\settings.json` | Preferencias: comprobar actualizaciones al iniciar, versión omitida y tema. | No |
| `%LOCALAPPDATA%\RongoBoostApp\wallpaper.json` | Rutas del fondo aplicado y del fondo anterior, y fecha del cambio. | **Sí** (puede incluir la ruta del fondo anterior) |
| `%LOCALAPPDATA%\RongoBoostApp\update-cache.json` | Última respuesta de GitHub: versión, notas, URL, assets y ETag. | No |
| `%LOCALAPPDATA%\RongoBoostApp\update\staging\` | ZIP descargado y extracción de la actualización, solo si se pulsa «Actualizar»; se reemplaza en la siguiente actualización. | No |
| `%LOCALAPPDATA%\RongoBoostApp\cleaning-profiles.json` | Perfiles de limpieza propios: nombre, descripción e Ids de grupo. | No |
| `%LOCALAPPDATA%\RongoBoostApp\health\` | Resultados JSON de los comandos de Salud, con nombre GUID y sin puntos de reanálisis. | No |
| `%LOCALAPPDATA%\RongoBoostApp\windows-update\` | Resultados JSON con nombre GUID y registros `.log` de la reparación de Windows Update; pueden incluir rutas del sistema y líneas de DISM/SFC. | **Sí** (rutas del sistema) |
| Junto al ejecutable (`RongoBoost.exe.old`) | Respaldo del ejecutable anterior tras actualizar dentro de la app; se sustituye en la siguiente actualización. | No |
| Destino que elija el usuario para el informe | HTML y/o JSON del informe diagnóstico, solo si el usuario guarda la vista previa. | Depende de las opciones de privacidad |

La carpeta temporal del plan se elimina al terminar; si el proceso elevado sigue
escribiendo, Windows la limpia después. No hay base de datos ni más ajustes que
los archivos anteriores.

### Los logs contienen rutas

El log de cada pasada registra qué se borró, qué se omitió y por qué. Es útil
para diagnosticar, pero puede contener `C:\Users\<usuario>\...`. Los registros
de reparación de Windows Update pueden incluir rutas del sistema. Antes de
adjuntarlos a un issue, ábrelos y elimina las rutas personales.

### Informe diagnóstico local

El informe HTML + JSON es **voluntario y local**: se genera una vista previa en
memoria, no se sube a ningún servidor y no usa la red. Por defecto oculta el
nombre del equipo, el nombre de usuario y las rutas personales (las sustituye
por marcadores como `[equipo]`, `[usuario]` y `%USERPROFILE%`); el historial y
los resultados de Salud solo se incluyen si el usuario lo pide. Solo se escribe
en el destino que el usuario elija al guardar, y el archivo resultante puede
contener esos datos si se activan las opciones correspondientes. La interfaz
del exportador está integrada en Diagnóstico en la 1.10.0 (no publicada),
pendiente de validación manual.

## Qué se modifica o borra

- Solo elementos de grupos incluidos en un plan aprobado por el usuario.
- Solo dentro de raíces permitidas y fuera de los prefijos vetados (ver
  [docs/SAFETY.md](docs/SAFETY.md)).
- Cada operación queda registrada en un log local y, si la UI la completa, en el
  historial.
- **Reparación de Windows Update:** solo con confirmación explícita por paso y
  UAC. El paso seguro **renombra con respaldo** `SoftwareDistribution` y
  `catroot2` como `.old-<fecha>` (no borra ni sobrescribe); restaurar devuelve
  el respaldo y conserva la carpeta actual como `.replaced-<fecha>`. DISM y SFC
  son los comandos documentados del catálogo de Salud. No se descargan
  actualizaciones, no se tocan políticas de Windows Update y no se edita su
  registro. La interfaz de esta función está integrada en Diagnóstico en la
  1.10.0 (no publicada), pendiente de validación manual.
- **Actualización de la app:** solo si pulsas «Actualizar», sustituye el
  ejecutable y la carpeta `assets` por los de la nueva release y deja el
  binario anterior como `RongoBoost.exe.old` junto al ejecutable.

La aplicación no instala servicios, controladores ni tareas programadas, y no
modifica el registro del sistema (solo lo lee para CBS y ajustes).

## Servicios de Windows

El grupo `wu_download` (Descargas de Windows Update) requiere parar `wuauserv`,
`bits` y `dosvc` antes de borrar y volver a arrancarlos después. Solo ocurre si
el usuario marca ese grupo y ejecuta una pasada real; en simulación no se para
nada. La aplicación no cambia la configuración de los servicios ni su tipo de
inicio.

La reparación de Windows Update también detiene y vuelve a arrancar `wuauserv`,
`bits` y `cryptsvc` alrededor del renombrado con respaldo, solo tras confirmar
ese paso y con elevación. No cambia el tipo de inicio ni la configuración de los
servicios.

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
paso —se conservan junto a `SoftwareDistribution` y `catroot2` hasta que el
usuario los retire— y el respaldo `RongoBoost.exe.old` que la actualización deja
junto al ejecutable. Los informes exportados se quedan en la carpeta que el
usuario haya elegido.

## Menores y datos sensibles

La aplicación no está dirigida a menores de 13 años y no trata datos personales,
categorías especiales de datos ni datos biométricos.

## Cambios en esta política

Cualquier cambio se anota en [CHANGELOG.md](CHANGELOG.md). Si en el futuro se
añadiera cualquier forma de conexión de red, se documentará aquí y requerirá
consentimiento explícito del usuario.

## Contacto

Para dudas de privacidad, usa el canal privado indicado en
[SECURITY.md](SECURITY.md). No publiques rutas personales en un issue.
