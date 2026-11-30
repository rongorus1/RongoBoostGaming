# Privacidad

Rongo Gaming Boost **no envía datos personales**: no incluye telemetría ni
analítica. Su única conexión saliente es la comprobación de versión contra la API
pública de GitHub, que se puede desactivar; con ella desactivada, no abre ninguna
conexión. Todo lo demás ocurre en el equipo del usuario.

## Resumen

| Pregunta | Respuesta |
| --- | --- |
| ¿Recoge datos personales? | No. |
| ¿Usa telemetría o analítica? | No. |
| ¿Abre conexiones de red? | Solo la comprobación de versión (`api.github.com`), desactivable. |
| ¿Lee el contenido de archivos? | No; solo metadatos (nombre, tamaño, fechas, atributos). |
| ¿Envía logs? | No; se quedan en `%LOCALAPPDATA%`. |
| ¿Se puede usar sin cuenta? | Sí; no hay cuentas ni identificadores. |

## Qué se lee del sistema

Durante el análisis y la página Inicio:

- Listado de directorios y archivos dentro de las raíces del catálogo.
- Metadatos: nombre, tamaño, fecha de modificación y atributos.
- Tipo de entrada (archivo, directorio, *reparse point*).
- Espacio libre del disco del sistema.
- Información del equipo por SMBIOS: fabricante, modelo y tipo de chasis.
- GPU por DXGI y nombre del adaptador.
- Presencia de software de trabajo por rutas conocidas (no por registro ni
  WMI).
- Procesos abiertos necesarios para avisar de que una caché está en uso.
- Existencia de un reinicio pendiente de Windows.

**No se lee el contenido de los archivos.** Tampoco se accede a correo, historial
de navegación, credenciales ni documentos personales.

## Qué se escribe en el equipo

| Ruta | Contenido | ¿Incluye rutas personales? |
| --- | --- | --- |
| `%LOCALAPPDATA%\RongoBoostApp\historial.csv` | Fecha, modo (Real/Simulación), espacio libre antes/después, liberado y número de grupos. | No |
| `%LOCALAPPDATA%\RongoBoostApp\logs\run_*.log` | Resultado por grupo y por entrada, con rutas afectadas y motivos de omisión. | **Sí** |
| `%TEMP%\RongoBoostApp\plan-<guid>\plan.json` | Plan con IDs de grupo, `DryRun` y `AllowProtected`. | No |
| `%TEMP%\RongoBoostApp\plan-<guid>\` (informe) | Informe JSON de la pasada: resultados por grupo y recuentos. | No |
| `%TEMP%\RongoBoostApp\plan-<guid>\` | Se elimina al terminar; si el proceso elevado sigue escribiendo, Windows la limpia después. | — |
| `%LOCALAPPDATA%\RongoBoostApp\settings.json` | Preferencias: comprobar actualizaciones al iniciar y versión omitida. | No |
| `%LOCALAPPDATA%\RongoBoostApp\update-cache.json` | Última respuesta de GitHub: versión, notas, URL y ETag. | No |

No hay base de datos ni más ajustes que los dos archivos anteriores. No se crea
ninguna entrada en el registro, servicio, controlador ni tarea programada.

### Los logs contienen rutas

El log de cada pasada registra qué se borró, qué se omitió y por qué. Es útil
para diagnosticar, pero puede contener `C:\Users\<usuario>\...`. Antes de
adjuntarlo a un issue, ábrelo y elimina las rutas personales.

## Servicios de Windows

El grupo `wu_download` (Descargas de Windows Update) requiere parar
`wuauserv`, `bits` y `dosvc` antes de borrar y volver a arrancarlos después. Solo
ocurre si el usuario marca ese grupo y ejecuta una pasada real; en simulación no
se para nada.

La aplicación no cambia la configuración de los servicios, no los deshabilita y
no modifica su tipo de inicio.

## Red

- La única conexión es un `GET` a
  `https://api.github.com/repos/rongorus1/RongoBoostGaming/releases/latest` con el
  `User-Agent` del producto. Sin cuerpo, sin identificadores y sin cookies.
- Ocurre al iniciar (límite de 6 s) si la comprobación está activa, y al pulsar
  «Buscar actualizaciones». Se desactiva en Acerca de.
- La respuesta se cachea en `update-cache.json` para no repetir la consulta.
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

Esto elimina historial, logs y restos temporales. No afecta a nada más del
sistema.

## Cambios en esta política

Cualquier cambio se anota en
[CHANGELOG.md](https://github.com/rongorus1/RongoBoostGaming/blob/main/CHANGELOG.md).
Si en el futuro se añadiera cualquier otra conexión de red, se documentará aquí
antes de publicarla.

## Contacto

Para dudas de privacidad, usa el canal privado indicado en
[Security](Security.md). No publiques rutas personales en un issue.
