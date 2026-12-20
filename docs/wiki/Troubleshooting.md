# Solución de problemas

Busca tu síntoma. Si no aparece, revisa la [FAQ](FAQ.md) y abre un issue con la
plantilla de bug.

## La aplicación no arranca

### «You must install .NET Desktop Runtime»

El build es **framework-dependent** y el equipo no tiene el runtime. Instala
[.NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/10.0)
o usa una publicación self-contained:

```powershell
powershell -File build\publish.ps1
```

### «No se encuentra dotnet» o versión incorrecta

- Instala el **.NET SDK 10.0.4xx**, no solo el runtime.
- Comprueba `dotnet --version`; debe empezar por `10.0.4`.
- `global.json` fija `10.0.100` con `rollForward: latestFeature`. Si tienes una
  banda distinta (por ejemplo 8.x o 9.x), instala la 10.0 o ajusta el archivo
  con criterio.

### Se abre y se cierra sin mensaje

Ejecuta desde una terminal para ver la salida:

```powershell
dotnet run --project src\RongoBoost.App -c Debug
```

Revisa también el Visor de eventos (*Registros de Windows → Aplicación*) y
confirma que no haya una política de grupo bloqueando la ejecución.

### ¿RongoBoost.exe o RongoBoost.App.exe?

El artefacto **publicado** se llama `RongoBoost.exe` (es el que va dentro del
ZIP y el que usa la actualización dentro de la app). Al compilar en desarrollo
el ejecutable es `RongoBoost.App.exe`. Ayudantes como el de Salud aceptan ambos
nombres; cualquier otro proceso (SelfTest, `dotnet`) se rechaza sin pedir UAC.

### El ejecutable está bloqueado o «en uso»

Cierra la app antes de recompilar o publicar. Si el antivirus puso el archivo en
cuarentena, restáuralo solo si confías en el origen; lo más seguro es compilar
desde el código.

## UAC y permisos

### Cancelo el UAC y no pasa nada

Es lo correcto: un UAC cancelado no ejecuta el plan y no borra nada. La UI debe
mostrarlo como error. Vuelve a intentarlo cuando estés listo.

### Pide UAC incluso para simular

Esperado si la app no está elevada. El plan se aplica en el proceso elevado
también en simulación, pero con `DryRun = true` no se borra nada ni se ejecuta
DISM. Si ya ejecutas la app como administrador, no hay segundo proceso.

### «Acceso denegado» al analizar grupos del sistema

`C:\Windows\Temp`, `Windows.old`, `$WinREAgent`, Windows Update y DISM requieren
privilegios. Sin elevación, el escáner cuenta el acceso denegado y sigue; el
grupo puede aparecer con 0 bytes o con motivos de omisión. Ejecuta la limpieza
normal y deja que el ejecutor elevado haga el trabajo.

## SmartScreen y antivirus

### «Windows protegió tu PC» / editor desconocido

El binario no está firmado. Es esperado. Si compilaste tú o descargaste del
repositorio oficial, usa *Más información → Ejecutar de todas formas*. No
desactives SmartScreen de forma permanente.

### El antivirus bloquea o elimina el ejecutable

Una herramienta que borra archivos con elevación activa heurísticas. Opciones:

1. Compila desde el código y compara el hash.
2. Añade una exclusión **solo** para la carpeta de compilación, si confías en el
   origen.
3. Reporta el falso positivo al fabricante del antivirus.

No ejecutes la app con la protección desactivada.

## Análisis y limpieza

### El análisis tarda mucho

Es normal la primera vez: recorre 44 grupos, algunos con muchos archivos
(temporales, cachés de navegadores, `Windows.old`). Evita analizar mientras el
disco está saturado. La UI muestra progreso y no se bloquea.

### Un grupo aparece con 0 bytes

Motivos habituales:

- La ruta no existe en tu equipo.
- No se detectó el software (NVIDIA, Discord, Steam, VS Code, etc.).
- El contenido es más reciente que la antigüedad mínima (7 o 30 días).
- Todo está en uso o no tienes permisos para medirlo.
- La entrada es un *reparse point* y se omite por seguridad.

### «En uso» o archivos que no se borran

El motor no fuerza el borrado. Cierra la aplicación implicada:

| Grupo | Qué cerrar |
| --- | --- |
| `discord`, `steam`, `epic`, `navegadores` | El cliente o navegador correspondiente |
| `op_vscode` | VS Code |
| `op_jetbrains` | El IDE de JetBrains |
| `op_adobe_media`, `trabajo_adobe` | Premiere, After Effects, Media Encoder |
| `op_resolve`, `trabajo_resolve` | DaVinci Resolve |
| `op_capcut` | CapCut |
| `miniaturas` | Reinicia el Explorador o el equipo |
| `wu_download` | Windows Update en curso: espera a que termine |

Si persiste, reinicia y vuelve a intentarlo. No uses «modo seguro» para forzar
borrados que la app omite.

### El grupo de Windows.old está deshabilitado

La carpeta `C:\Windows.old` no existe. Solo aparece tras una actualización de
Windows que conserve la instalación anterior. Si existe y sigue deshabilitado,
revisa que estés en la página Avanzado y que el análisis haya terminado.

### DISM falla o no termina

- Comprueba si hay un reinicio pendiente:

  ```powershell
  Test-Path "$env:SystemRoot\WinSxS\pending.xml"
  ```

  Si existe, reinicia antes de reintentar.
- Revisa el resultado por grupo en el informe: el código de salida de DISM se
  conserva.
- Consulta el log de Windows: `%SystemRoot%\Logs\DISM\dism.log`.
- DISM puede tardar 10-30 minutos. No lo canceles ni cierres la sesión.
- Si el error persiste, no ejecutes comandos de reparación a ciegas: abre un
  issue con el código de salida y el tramo relevante del log (sin rutas
  personales).

### La UI deja de esperar antes de que acabe DISM

La interfaz espera el informe un mínimo de 45 minutos (o el timeout de DISM + 10); DISM puede tardar 30. Si
se agota la espera, el proceso elevado puede seguir trabajando. Consulta el log
de la pasada (`%LOCALAPPDATA%\RongoBoostApp\logs`) y el historial antes de
repetir la operación. Es una limitación conocida de la v1.

## Windows Update e informe

### Windows Update aparece como «Sin datos»

El diagnóstico de Windows Update solo lee fuentes locales: eventos 19/20/43 del
registro de eventos (`WindowsUpdateClient`), `ReportingEvents.log`, paquetes
`RollupFix` de CBS y, ante `0x800736B3`, la línea `CSI (F)` del `CbsPersist`
más reciente. Si ninguna fuente de historial se puede leer, el resultado es
**Sin datos** y no se inventa un veredicto. Revisa permisos de lectura o vuelve
a intentarlo tras un reinicio.

### El diagnóstico de Windows Update tarda

Puede ocurrir si hay que revisar un `CbsPersist` grande (cientos de MB); la
lectura de esa línea solo se intenta ante `0x800736B3`. El resto de fuentes es
de solo lectura y rápida.

### ¿La reparación de Windows Update borra algo o descarga actualizaciones?

No. El nivel seguro **renombra con respaldo** `SoftwareDistribution` y
`catroot2` como `.old-<fecha>` (nunca borra) y vuelve a arrancar
`wuauserv`/`bits`/`cryptsvc`. Restaurar devuelve el respaldo y conserva la
carpeta actual como `.replaced-<fecha>`. DISM/SFC son los comandos documentados
de Salud. No se descargan actualizaciones ni ISO, no se pausan actualizaciones y
no se tocan políticas ni el registro de Windows Update. Las guías de WinRE y de
ISO son solo informativas y la app no las ejecuta.

### ¿Por qué el prerrequisito de servicing stack dice «Sin datos»?

Porque el mínimo exigido por la KB no se conoce sin un dato local ni red. La
app muestra la versión detectada y deja el estado como «Sin datos» en lugar de
suponer que cumple. Lo mismo ocurre con la regla de build parado más de 21 días
si no hay una fecha verificable del último cambio de build.

### ¿Dónde quedan los respaldos y los resultados de Windows Update?

- Resultados y logs: `%LOCALAPPDATA%\RongoBoostApp\windows-update\`
  (resultados `.json` con nombre GUID y logs `.log`).
- Respaldos de caché: junto a `SoftwareDistribution` y `catroot2`, con nombres
  `.old-<fecha>` o `.replaced-<fecha>`. No se borran solos; retíralos tú si ya
  no los necesitas.

### ¿El informe diagnóstico se envía a algún sitio?

No. Se genera en memoria como vista previa HTML + JSON y solo se escribe si tú
lo guardas en una carpeta. Por defecto oculta nombre del equipo, usuario y rutas
personales; puedes revisar la vista previa antes de guardar. No hay subida ni
uso de la red. La interfaz del exportador está integrada en Diagnóstico en la
1.10.0 (no publicada), pendiente de validación manual.

## Historial y registros

### El historial está vacío

- Aún no hay pasadas registradas.
- El CSV está en `%LOCALAPPDATA%\RongoBoostApp\historial.csv`; si no existe, la
  página muestra el estado vacío.
- Las líneas mal formadas se omiten en silencio. Abre el archivo y comprueba que
  la cabecera sea `Fecha;Modo;LibreAntesGB;LibreDespuesGB;LiberadoGB;Grupos`.
- Si el archivo está bloqueado o sin permisos, la escritura puede fallar; revisa
  que tu usuario pueda escribir en `%LOCALAPPDATA%`.

### No encuentro el log de la pasada

Está en `%LOCALAPPDATA%\RongoBoostApp\logs\` con el nombre
`run_yyyyMMdd_HHmmss.log`. Si la carpeta no existe, la pasada no llegó a
escribir registro. Los planes temporales viven en `%TEMP%\RongoBoostApp` y se
borran al terminar.

## Interfaz

### Colores o contraste raros

El tema oscuro está implementado. Si ves texto ilegible, controles
deshabilitados sin contraste o fondos inconsistentes, es un fallo: indica la
página y una captura (sin datos personales) en un issue.

### La ventana no recuerda el tamaño o la posición

No implementado. La app no guarda preferencias de ventana.

### F5 no actualiza

F5 refresca la página actual salvo que esté ocupada (por ejemplo, analizando).
Espera a que termine o usa el botón de actualizar de la página.

## Build y publicación

### `dotnet build` falla por `global.json`

Instala el SDK 10.0.4xx. No cambies `global.json` para usar una versión no
probada sin actualizar la documentación y el CI.

### `dotnet publish` falla con NU1101 o «runtime pack not found»

Falta `Microsoft.NETCore.App.Runtime.win-x64` en la caché y `NuGet.config` no
tiene fuentes. Habilita temporalmente una fuente oficial:

```powershell
dotnet nuget add source https://api.nuget.org/v3/index.json -n temporal
powershell -File build\publish.ps1
dotnet nuget remove source temporal
```

No hagas commit de ese cambio en `NuGet.config`.

### El build deja advertencias

El listón es 0 advertencias. Corrige la causa; no silencies con
`NoWarn` salvo que sea un falso positivo documentado y aprobado en revisión.

## Cómo pedir ayuda

Incluye:

1. Versión o commit.
2. Windows (`winver`) y arquitectura.
3. Si ejecutaste como administrador y si era simulación o real.
4. Pasos exactos y grupos marcados.
5. Mensaje o código de error completo.
6. El tramo relevante del log, **sin rutas personales**.

Para seguridad, no abras un issue público: usa [Security](Security.md).
