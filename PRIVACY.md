# Privacidad

## Resumen

RongoBoost **no envía datos personales**: no incluye telemetría ni
analítica, y no hay cuentas ni identificadores. Solo se conecta a GitHub: para
comprobar la versión, que se puede desactivar, y para descargar la actualización
cuando pulsas «Actualizar». Si no lo pides, no hay descarga.

> Estado: v1.4.0 (30/11/2026). La interfaz tiene nueve secciones, el ejecutor de
> salud, el diagnóstico del equipo y el motor de recomendaciones. Esta política
> describe el comportamiento real del código actual y se actualizará si cambia.

## Qué datos recoge la aplicación

**Ninguno.** No hay identificadores de usuario, de dispositivo ni de
instalación. No se recogen estadísticas de uso ni se crean cuentas.

## Qué datos se transmiten

**Dos operaciones, y solo contra GitHub.** La comprobación de versión hace un
`GET` a `https://api.github.com/repos/rongorus1/RongoBoostGaming/releases/latest`
con el `User-Agent` del producto (`RongoBoost/<versión>`) y las cabeceras
estándar de HTTP. La descarga de una actualización, cuando pulsas «Actualizar»,
pide el ZIP del asset a la URL que publica esa misma release. En ninguno de los
dos casos se envía cuerpo, ni identificadores de usuario, equipo o instalación,
ni cookies, ni parámetros propios.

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

**No se lee el contenido de los archivos.** No se accede a documentos
personales, correo, historial de navegación ni credenciales.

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
| `%LOCALAPPDATA%\RongoBoostApp\settings.json` | Preferencias: comprobar actualizaciones al iniciar y versión omitida. | No |
| `%LOCALAPPDATA%\RongoBoostApp\update-cache.json` | Última respuesta de GitHub: versión, notas, URL y ETag. | No |

La carpeta temporal del plan se elimina al terminar; si el proceso elevado sigue
escribiendo, Windows la limpia después. No hay base de datos ni más ajustes que
los dos archivos anteriores.

### Los logs contienen rutas

El log de cada pasada registra qué se borró, qué se omitió y por qué. Es útil
para diagnosticar, pero puede contener `C:\Users\<usuario>\...`. Antes de
adjuntarlo a un issue, ábrelo y elimina las rutas personales.

## Qué se modifica o borra

- Solo elementos de grupos incluidos en un plan aprobado por el usuario.
- Solo dentro de raíces permitidas y fuera de los prefijos vetados (ver
  [docs/SAFETY.md](docs/SAFETY.md)).
- Cada operación queda registrada en un log local y, si la UI la completa, en el
  historial.

La aplicación no instala servicios, controladores ni tareas programadas, y no
modifica el registro del sistema.

## Servicios de Windows

El grupo `wu_download` (Descargas de Windows Update) requiere parar `wuauserv`,
`bits` y `dosvc` antes de borrar y volver a arrancarlos después. Solo ocurre si
el usuario marca ese grupo y ejecuta una pasada real; en simulación no se para
nada. La aplicación no cambia la configuración de los servicios ni su tipo de
inicio.

## Borrar los datos locales

Con la aplicación cerrada:

```powershell
Remove-Item "$env:LOCALAPPDATA\RongoBoostApp" -Recurse -Force
Remove-Item "$env:TEMP\RongoBoostApp" -Recurse -Force -ErrorAction SilentlyContinue
```

Esto elimina historial, logs y restos temporales. No afecta a nada más del
sistema.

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
