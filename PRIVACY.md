# Privacidad

## Resumen

Rongo Gaming Boost funciona **sin conexión**: no envía datos a ningún servidor,
no incluye telemetría ni analítica y no comprueba actualizaciones. Todo el
procesamiento ocurre en el equipo del usuario.

> Estado: v1.0.0 en preparación. El motor de limpieza está completo y la interfaz
> tiene Inicio, Limpiar e Historial implementadas; Avanzado sigue en
> implementación. Esta política describe el comportamiento real del código
> actual y se actualizará si cambia.

## Qué datos recoge la aplicación

**Ninguno.** No hay identificadores de usuario, de dispositivo ni de
instalación. No se recogen estadísticas de uso ni se crean cuentas.

## Qué datos se transmiten

**Ninguno.** La aplicación no abre conexiones de red: no hay cliente HTTP, ni
sockets, ni actualizador. Tampoco se incluyen SDK de terceros que puedan
hacerlo.

Las únicas comunicaciones posibles son las de las herramientas de desarrollo al
construir el proyecto (`dotnet restore`, `dotnet build`, `dotnet publish`). Este
repositorio no declara fuentes NuGet, así que el build es offline; publicar
self-contained puede requerir descargar los *runtime packs* de .NET, y eso es una
decisión explícita del desarrollador.

## Qué se lee del sistema

Durante el análisis y la página Inicio:

- Listado de directorios y archivos dentro de las raíces del catálogo.
- Metadatos: nombre, tamaño, fecha de modificación y atributos.
- Tipo de entrada (archivo, directorio, *reparse point*).
- Espacio libre del disco del sistema.
- Información del equipo por SMBIOS: fabricante, modelo y tipo de chasis.
- GPU por DXGI y nombre del adaptador.
- Presencia de software de trabajo por rutas conocidas (sin registro ni WMI).
- Procesos abiertos necesarios para avisar de que una caché está en uso.
- Existencia de un reinicio pendiente de Windows.

**No se lee el contenido de los archivos.** No se accede a documentos
personales, correo, historial de navegación ni credenciales.

## Qué se escribe en el equipo

| Ruta | Contenido | ¿Incluye rutas personales? |
| --- | --- | --- |
| `%LOCALAPPDATA%\RongoBoostApp\historial.csv` | Fecha, modo (Real/Simulación), espacio libre antes y después, espacio liberado y número de grupos. | No |
| `%LOCALAPPDATA%\RongoBoostApp\logs\run_*.log` | Resultado por grupo y por entrada, con rutas afectadas y motivos de omisión. | **Sí** |
| `%TEMP%\RongoBoostApp\plan-<guid>\plan.json` | Plan con IDs de grupo, `DryRun`, `AllowProtected`, versión y fecha. | No |
| `%TEMP%\RongoBoostApp\plan-<guid>\` (informe) | Informe JSON: resultados por grupo y recuentos. | No |

La carpeta temporal del plan se elimina al terminar; si el proceso elevado sigue
escribiendo, Windows la limpia después. No hay archivo de ajustes ni base de
datos.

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
