# Soporte

Gracias por usar Rongo Gaming Boost. Este documento explica dónde y cómo pedir
ayuda para que el tiempo de todos se aproveche.

## Antes de preguntar

1. Comprueba que cumples los [requisitos](README.md#requisitos): Windows 10
   (1809+) o Windows 11 de 64 bits y, si compilas, .NET SDK 8.0.4xx.
2. Revisa la wiki, en especial
   [Troubleshooting](docs/wiki/Troubleshooting.md) y las
   [preguntas frecuentes](docs/wiki/FAQ.md).
3. Busca en los *issues* existentes: puede estar reportado y resuelto.
4. Si el problema es de seguridad, **no abras un issue público**: sigue
   [SECURITY.md](SECURITY.md).

## Dónde pedir ayuda

| Necesidad | Canal |
| --- | --- |
| Error reproducible | [Issue de bug](https://github.com/rongorus1/RongoBoostGaming/issues/new?template=bug_report.md) |
| Idea o mejora | [Issue de funcionalidad](https://github.com/rongorus1/RongoBoostGaming/issues/new?template=feature_request.md) |
| Duda de uso o de compilación | [Issue de bug](https://github.com/rongorus1/RongoBoostGaming/issues/new?template=bug_report.md) indicando «Duda» en el título, o una discusión si están habilitadas |
| Vulnerabilidad | Aviso privado de seguridad (ver [SECURITY.md](SECURITY.md)) |
| Conducta | Canal privado indicado en [CODE_OF_CONDUCT.md](CODE_OF_CONDUCT.md) |

No hay correo de soporte, foro ni chat oficiales. Tampoco hay soporte
comercial: el proyecto lo mantiene una sola persona y se distribuye «tal cual»
bajo licencia MIT.

## Cómo escribir un buen reporte

Incluye:

- **Versión** (o commit si compilaste tú) y si ejecutaste como administrador.
- **Windows**: edición, versión y compilación (`winver`).
- **Pasos mínimos** para reproducir, en orden.
- **Resultado esperado** y **resultado actual**.
- **Modo**: simulación (`DryRun`) o limpieza real, y qué grupos estaban
  marcados.
- **Mensajes o códigos** de error completos, no solo «falló».
- **Capturas** si ayudan, sin nombres de usuario ni rutas personales.

### Datos que no debes publicar

- Rutas con tu nombre de usuario, correo o nombre real.
- Planes JSON generados con rutas privadas.
- Volcados de memoria o logs completos sin revisar.
- Credenciales, tokens o claves, aunque parezcan de prueba.

Los logs locales están en `%LOCALAPPDATA%\RongoBoostApp\logs\`. Antes de
adjuntarlos, ábrelos y elimina cualquier ruta personal.

## Tiempos de respuesta

- Acuse de recibo orientativo: **5 días laborables** para seguridad; el resto de
  issues se revisan cuando hay disponibilidad.
- No hay SLA ni garantía de resolución.
- Los reportes que no se puedan reproducir o que pidan funciones fuera del
  alcance pueden cerrarse con una explicación.

## Qué entra en el alcance

- Errores de la aplicación y de la documentación.
- Problemas de compilación con el SDK indicado.
- Dudas sobre el modelo de seguridad, el plan o la elevación.
- Propuestas alineadas con [docs/ROADMAP.md](docs/ROADMAP.md).

Fuera del alcance: Soporte de Windows o de terceros, recuperación de datos
borrados, *tweaks* de rendimiento ajenos al catálogo, instalación en equipos
gestionados por una organización sin permiso del administrador.

## Antes de borrar: haz una copia

La limpieza es irreversible. Si vas a reportar un problema tras una limpieza
real, conserva antes el historial (`historial.csv`) y el log de la pasada. Si
sospechas que se borró algo que necesitas, detén el uso del equipo y recurre a
tu copia de seguridad: la aplicación no implementa recuperación.
