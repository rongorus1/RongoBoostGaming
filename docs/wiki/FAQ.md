# Preguntas frecuentes

> Estado: la **v1.10.0 está en desarrollo (16/12/2026) y no está publicada**;
> la última release publicada es la **1.9.1**. Las interfaces de Windows Update
> y del informe diagnóstico están integradas en Diagnóstico, pero no se han
> validado manualmente.

## Uso general

### ¿La aplicación va a borrar mis archivos?

Solo borra lo que esté en un plan que tú apruebes. La página Limpiar empieza en
modo **simulación** (`DryRun`): recorre y mide, pero no borra. Además, los
grupos de Trabajo están bloqueados y las carpetas personales (Documentos,
Escritorio, Descargas, Imágenes, Música, Vídeos, OneDrive) están vetadas.

### ¿Es gratis?

Sí. Se distribuye bajo **licencia MIT**: puedes usar, copiar, modificar y
redistribuir el software conservando el aviso de copyright y la licencia. No hay
soporte comercial ni garantías. Ver
[LICENSE](https://github.com/rongorus1/RongoBoostGaming/blob/main/LICENSE).

### ¿Necesita internet?

No para funcionar. La aplicación no envía datos personales a ningún servidor y
no tiene telemetría ni cuentas. Solo se conecta a **GitHub**: hace una petición
`GET` a la API pública para leer la última versión publicada —si la comprobación
está activa, desactivable en Acerca de— y descarga el ZIP de la actualización
**solo** si pulsas «Actualizar». No envía nada tuyo y no hay otro destino. El
diagnóstico de Windows Update, la reparación y el informe local no usan la red.
Solo el desarrollo necesita red para clonar el repositorio y, si publicas
self-contained, para los *runtime packs* de .NET.

### ¿Funciona en Windows 10 y 11?

Sí, en ediciones de 64 bits (x64), Windows 10 1809 o superior y Windows 11. No
hay build probado para ARM64.

### ¿Por qué no hay instalador?

Todavía no. La v1 se distribuye como ejecutable tras compilar o publicar. Un
instalador limpio, la firma de código y la desinstalación están en el roadmap de
v2.

### ¿Puedo usar la app como administrador?

Puede funcionar, pero el diseño es que la interfaz corra **sin** privilegios y
que solo el ejecutor se eleve. Ejecutar todo como administrador amplía el impacto
de cualquier error y no es el camino recomendado.

## Seguridad y UAC

### ¿Por qué pide UAC?

Porque borrar en `C:\Windows\Temp`, `Windows.old`, componentes de DISM o
servicios de Windows Update requiere privilegios. La interfaz arranca como
usuario normal (`asInvoker`) y solo el proceso que aplica el plan se eleva. La
reparación de Windows Update también pide UAC al confirmar cada paso ejecutable.

### ¿Por qué pide UAC incluso al simular?

Porque, si la app no está elevada, el plan se ejecuta siempre en el proceso
elevado, también en simulación. Ese proceso valida el plan y recorre las
entradas, pero con `DryRun = true` **no borra nada** ni ejecuta DISM.

### ¿Qué contiene el plan? ¿Puedo editarlo?

El plan es un JSON con versión, fecha, `dryRun`, `allowProtected` e IDs de grupo;
**no contiene rutas**. Puedes inspeccionarlo, pero si lo editas el ejecutor lo
rechazará o aplicará solo lo que sea válido: versión desconocida, IDs
inexistentes, duplicados, más de 200 grupos, planes de más de 15 minutos o con
grupos de Trabajo se rechazan completos.

### ¿Un plan inválido borra la parte válida?

No. La validación es todo o nada: si una entrada no pasa, no se ejecuta nada.

### ¿Puedo recuperar lo borrado?

No desde la aplicación. El motor borra directamente; no mueve a la papelera ni
implementa recuperación. Si borraste algo que necesitas, detén el uso del equipo
y recurre a una copia de seguridad o a herramientas de recuperación de terceros.

### ¿Por qué no vacía la papelera?

La papelera aparece en el catálogo como grupo **Importante**, pero solo se mide.
Vaciarla por ruta es peligroso y el motor actual no lo hace; el vaciado queda
fuera de alcance.

### ¿Qué significa que un grupo esté «bloqueado»?

Que no se puede marcar en la interfaz y que `PlanValidator` rechaza cualquier
plan que lo incluya. Es el estado de los 10 grupos de Trabajo y de la papelera,
`Windows.old` y DISM.

## Limpieza

### ¿Por qué la simulación es el modo por defecto?

Porque borrar es irreversible. La simulación permite ver qué se mediría, cuánto
ocupa y qué se omitiría antes de decidir. El modo real exige desactivar el
interruptor de forma consciente.

### ¿Por qué algunos grupos aparecen con 0 bytes?

Porque no existen en tu equipo, no se detectó el software correspondiente, la
ruta requiere elevación o todo su contenido está en uso o es más reciente que la
antigüedad mínima. La tabla indica el motivo cuando lo hay.

### ¿Por qué no puedo marcar un grupo de trabajo?

Por diseño. Ajustes de IDE, proyectos, entornos de Python, modelos de Ollama,
Docker/WSL, documentos de Office y autoguardados de Adobe nunca se borran.

### ¿Qué son los perfiles de limpieza?

Son selecciones predefinidas —**Esencial**, **Gaming**, **Streaming** y
**Personalizado**— más perfiles propios que se guardan en
`%LOCALAPPDATA%\RongoBoostApp\cleaning-profiles.json` (esquema 1, máximo 20
perfiles y hasta 64 Ids). Un perfil solo marca filas en Limpiar: no analiza, no
ejecuta nada y no relaja `DryRun`, `AllowProtected`, `PlanValidator` ni el veto
de Trabajo. Si un perfil incluye un Id desconocido o no seleccionable, se omite
con aviso. Es una función de la 1.10.0 (en desarrollo).

### ¿Qué es «Listo para jugar»?

Es el resumen de Inicio de la 1.10.0 (en desarrollo): seis comprobaciones
—dispositivos con problema, controladores a revisar, redistribuibles, espacio
del disco del sistema, reinicio pendiente y antigüedad del driver de GPU— en
**Correcto / Revisar / Sin datos**. No da puntuación ni promete rendimiento; un
dato ausente queda en «Sin datos», nunca en «Correcto». Es solo lectura, no
consulta la red ni pide UAC, y enlaza a Diagnóstico, Recomendaciones o Limpiar.

### ¿Qué es `Windows.old` y por qué es peligroso?

Es la copia de la instalación anterior de Windows que queda tras una
actualización. Ocupa mucho, pero borrarla elimina la posibilidad de volver a la
versión anterior. Solo se ofrece en **Avanzado**, en modo real, escribiendo
`BORRAR`, y opcionalmente tomando propiedad de los archivos antes.

### ¿Qué hace DISM?

Ejecuta `dism /Online /Cleanup-Image /StartComponentCleanup`, que limpia
componentes antiguos del almacén de Windows. Puede tardar entre 10 y 30 minutos,
no se puede cancelar y no se ejecuta en simulación. No lo uses con un reinicio
pendiente.

### ¿Puedo cerrar la app mientras limpia?

No es recomendable. Si cierras la interfaz durante una pasada elevada, el
proceso elevado puede seguir trabajando y el historial podría no reflejar el
resultado final. Espera al informe.

### ¿La app desinstala programas o limpia el registro?

No. Solo borra las rutas declaradas por el catálogo. No desinstala, no cambia el
registro y no aplica *tweaks* de rendimiento.

## Datos y registros

### ¿Dónde están el historial y los logs?

- `%LOCALAPPDATA%\RongoBoostApp\historial.csv`
- `%LOCALAPPDATA%\RongoBoostApp\logs\run_*.log`
- `%LOCALAPPDATA%\RongoBoostApp\cleaning-profiles.json` (perfiles propios)
- `%LOCALAPPDATA%\RongoBoostApp\health\` (resultados de Salud)
- `%LOCALAPPDATA%\RongoBoostApp\windows-update\` (resultados y logs de Windows Update)
- `%TEMP%\RongoBoostApp\plan-<guid>\` (temporal)

Puedes borrarlos con la app cerrada. Ver [Privacy](Privacy.md).

### ¿El historial guarda rutas?

No. Guarda fecha, modo, espacio libre antes y después, espacio liberado y número
de grupos. Los **logs** de limpieza sí pueden contener rutas personales, y los
de Windows Update pueden incluir rutas del sistema y líneas de DISM/SFC;
revísalos antes de compartirlos.

### ¿La app envía mis datos?

No. No hay telemetría ni cuentas. La única conexión de red es contra GitHub: la
comprobación de versión, desactivable en Acerca de, y —solo si pulsas
«Actualizar»— la descarga de la actualización de la propia app. Historial,
Salud, Windows Update y el informe local se quedan en el equipo.

### ¿Qué es el informe diagnóstico local?

Es una vista previa en memoria con HTML autocontenido y JSON versionado
(`schemaVersion: 1`) que solo se escribe si tú lo guardas, en la carpeta que
elijas. Por defecto oculta el nombre del equipo, el nombre de usuario y las
rutas personales; el historial y los resultados de Salud solo se incluyen si se
piden. No se sube a ningún servidor ni usa la red. La interfaz está integrada
en Diagnóstico en la 1.10.0 (no publicada), pendiente de validación manual (no
se ha lanzado la GUI).

## Windows Update (1.10.0 en desarrollo)

### ¿Qué hace el diagnóstico de Windows Update?

Lee en tu equipo, en solo lectura, eventos 19/20/43 del registro de eventos
(`WindowsUpdateClient`), la cola de `ReportingEvents.log`, los paquetes
`RollupFix` de CBS y, solo ante `0x800736B3`, la primera línea `CSI (F)` del
`CbsPersist` más reciente. Clasifica el estado (sin datos, sin fallos, puntual o
crónico), reconoce un catálogo cerrado de 8 errores y evalúa seis
prerrequisitos. Si una fuente no se puede leer, el resultado es «Sin datos»: no
se inventa una causa. No usa la red, no pide UAC y no modifica nada.

### ¿La reparación de Windows Update borra archivos o descarga actualizaciones?

No. Cada paso exige confirmación explícita y UAC, y el nivel seguro **renombra
con respaldo** `SoftwareDistribution` y `catroot2` como `.old-<fecha>` (nunca
borra); restaurar conserva la carpeta actual como `.replaced-<fecha>`. DISM y
SFC son los comandos del catálogo de Salud. No se descargan actualizaciones ni
ISO, no se pausan actualizaciones y no se tocan políticas ni el registro de
Windows Update. Las guías de WinRE y de ISO son solo informativas.

### ¿Por qué el servicing stack aparece como «Sin datos»?

Porque el mínimo que exige la KB no se conoce sin un dato local ni red; la app
muestra la versión detectada y deja el estado en «Sin datos» en lugar de suponer
que cumple. Lo mismo pasa con la regla de build parado más de 21 días si no hay
una fecha verificable del último cambio de build.

### ¿Dónde se guardan los resultados y los respaldos?

- Resultados y logs: `%LOCALAPPDATA%\RongoBoostApp\windows-update\` (JSON con
  nombre GUID y `.log`).
- Respaldos de caché: junto a `SoftwareDistribution` y `catroot2`, con nombres
  `.old-<fecha>` o `.replaced-<fecha>`. No se borran solos; retíralos tú si ya
  no los necesitas.

### ¿La interfaz de Windows Update está terminada?

El Core está implementado y cubierto por pruebas herméticas (sin ejecutar
`wevtutil`, `sc`, `dism`, `sfc` ni UAC reales) y la interfaz está integrada en
Diagnóstico en la 1.10.0 (no publicada), pendiente de validación manual (no se
ha lanzado la GUI). La 1.10.0 no está publicada.

## Problemas

### SmartScreen dice «editor desconocido». ¿Es normal?

Sí. El ejecutable no está firmado. Solo descarga o compila desde el repositorio
oficial y verifica el SHA-256 si existe una release.

### ¿Por qué el antivirus avisa?

Una herramienta que borra archivos con elevación puede parecer sospechosa a
heurísticas genéricas. Compila desde el código si no confías en un binario, y no
desactives la protección del sistema para ejecutarla.

### La app no arranca y pide .NET

Si usas un build framework-dependent, instala el **.NET 10 Desktop Runtime**.
También puedes publicar self-contained, que es el modo por defecto de `build\publish.ps1`; usa `-FrameworkDependent` para la variante ligera.

### ¿Dónde reporto un fallo?

En los issues del repositorio, con la plantilla de bug. Para seguridad, usa el
canal privado de [Security](Security.md).
