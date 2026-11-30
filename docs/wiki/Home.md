# Rongo Gaming Boost — Wiki

Documentación de usuario y de proyecto de **Rongo Gaming Boost**, una utilidad
de escritorio para Windows que libera espacio eliminando residuos del sistema
con un plan que el usuario revisa y aprueba.

> **Versión 1.4.0 publicada el 30/11/2026.** Descarga el ZIP portable desde
> [Releases](https://github.com/rongorus1/RongoBoostGaming/releases/latest).
> No hay instalador: `self-contained` no requiere .NET; `framework-dependent`
> requiere .NET 8 Desktop Runtime.

## Por dónde empezar

| Si quieres… | Lee |
| --- | --- |
| Instalar, compilar y hacer la primera limpieza | [Getting-Started](Getting-Started.md) |
| Entender cómo está construido | [Architecture](Architecture.md) |
| Saber qué se puede borrar y qué no | [Safety](Safety.md) |
| Consultar los 44 grupos del catálogo | [Groups](Groups.md) |
| Saber qué datos se quedan en el equipo | [Privacy](Privacy.md) |
| Compilar y publicar una versión | [Build-and-Release](Build-and-Release.md) |
| Resolver una duda rápida | [FAQ](FAQ.md) |
| Solucionar un problema | [Troubleshooting](Troubleshooting.md) |
| Contribuir al proyecto | [Contributing](Contributing.md) |
| Reportar una vulnerabilidad | [Security](Security.md) |

## Qué hace

- Mide el espacio que ocupan 44 grupos de residuos: temporales, cachés de
  shaders, cachés de launchers y navegadores, registros antiguos, volcados,
  restos de instalaciones y datos de aplicaciones.
- Muestra qué se va a borrar y cuánto ocupa, con simulación (`DryRun`) como
  modo inicial de la página Limpiar.
- Ejecuta solo lo aprobado, con elevación separada y revalidación de cada ruta.
- Ofrece limpieza profunda explícita de `Windows.old` y del almacén de
  componentes con DISM.
- Guarda un historial y un log local de cada pasada.

## Qué no hace

- No envía datos, no incluye telemetría y no usa la red.
- No aplica *tweaks* de rendimiento, registro, servicios ni energía.
- No desinstala programas ni toca controladores.
- No borra documentos, partidas guardadas, proyectos ni datos de trabajo.
- No vacía la papelera por ruta ni recupera lo borrado.

## Principios

1. **El plan es el contrato.** Solo se borra lo que está en un plan aprobado.
2. **La UI no tiene privilegios.** La elevación es un proceso aparte que aplica
   el plan.
3. **Guardas en el punto de uso.** El ejecutor revalida plan y rutas antes de
   tocar el disco.
4. **Sin telemetría ni dependencias NuGet.** La única conexión es la comprobación
   de versión, desactivable. Solo BCL y WPF.

## Enlaces del repositorio

- [README](https://github.com/rongorus1/RongoBoostGaming/blob/main/README.md)
- [Arquitectura detallada](https://github.com/rongorus1/RongoBoostGaming/blob/main/docs/ARCHITECTURE.md)
- [Especificación de seguridad](https://github.com/rongorus1/RongoBoostGaming/blob/main/docs/SAFETY.md)
- [Pruebas](https://github.com/rongorus1/RongoBoostGaming/blob/main/docs/TESTING.md)
- [Roadmap](https://github.com/rongorus1/RongoBoostGaming/blob/main/docs/ROADMAP.md)
- [Historial de cambios](https://github.com/rongorus1/RongoBoostGaming/blob/main/CHANGELOG.md)

## Licencia

MIT. Copyright (c) 2026 Rongorus. Consulta el archivo
[LICENSE](https://github.com/rongorus1/RongoBoostGaming/blob/main/LICENSE).
