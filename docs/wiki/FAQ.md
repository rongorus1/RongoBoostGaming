# Preguntas frecuentes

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

No para funcionar. La aplicación no envía datos a ningún servidor y no tiene
telemetría. Si la comprobación de actualizaciones está activa, hace una petición
`GET` a la API pública de GitHub para leer la última versión publicada; no envía
nada tuyo y puedes desactivarla en Acerca de. Solo el desarrollo necesita red
para clonar el repositorio y, si publicas self-contained, para los *runtime
packs* de .NET.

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
usuario normal (`asInvoker`) y solo el proceso que aplica el plan se eleva.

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
- `%TEMP%\RongoBoostApp\plan-<guid>\` (temporal)

Puedes borrarlos con la app cerrada. Ver [Privacy](Privacy.md).

### ¿El historial guarda rutas?

No. Guarda fecha, modo, espacio libre antes y después, espacio liberado y número
de grupos. Los **logs** sí pueden contener rutas; revísalos antes de compartirlos.

### ¿La app envía mis datos?

No. No hay red, telemetría ni cuentas. Todo se queda en el equipo.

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
