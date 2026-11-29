# Roadmap

La app se construye por versiones pequeñas y verificables. Nada de lo listado
como futuro está implementado hoy.

## v1 — Limpieza y selección (en desarrollo)

Objetivo: que un usuario pueda liberar espacio de forma segura y reversible en
lo posible.

- [ ] Catálogo de categorías con nivel de riesgo (Seguro / Medio / Importante /
      Trabajo).
- [ ] Análisis de espacio en raíces permitidas, sin atravesar reparse points.
- [ ] Interfaz de selección por categorías con tamaño estimado.
- [ ] Lista de elementos del plan, con rutas completas y nivel.
- [ ] Plan JSON con versión de esquema y validación completa.
- [ ] Ejecutor elevado que aplica solo el plan aprobado.
- [ ] Guardas de rutas: raíces permitidas, prefijos vetados, contención.
- [ ] Informe de resultados por elemento y log local.
- [ ] DryRun.
- [ ] SelfTest con cobertura de todas las guardas.
- [ ] Icono, metadatos y versión en el ejecutable.

Fuera de v1: inicio automático, diagnóstico de hardware, drivers, tweaks de
rendimiento, cualquier función de red.

## v1.1 — Inicio, diagnóstico y drivers

Objetivo: dar contexto al usuario sobre por qué el equipo va lento, sin tocar
nada automáticamente.

- [ ] Vista de diagnóstico: espacio por unidad, uso de memoria, procesos
      pesados (solo lectura).
- [ ] Gestión de programas de inicio (habilitar/deshabilitar), con
      confirmación y registro de cambios.
- [ ] Informe de drivers: versión instalada y fecha, sin descargas.
- [ ] Recomendaciones accionables derivadas del diagnóstico.
- [ ] Historial de limpiezas anteriores.

Criterio de seguridad: ninguna acción de esta versión se ejecuta sin
confirmación; nada se instala ni se descarga.

## v2 — Pulido

Objetivo: producto terminado y mantenible.

- [ ] Tema claro/oscuro y escalado DPI correcto.
- [ ] Accesibilidad: teclado completo, lector de pantalla, contraste.
- [ ] Localización (es/en) y textos centralizados.
- [ ] Actualización manual (sin comprobación automática ni red en la app).
- [ ] Firma de código del ejecutable y verificación de integridad del ejecutor.
- [ ] Instalador y desinstalador limpios.
- [ ] Documentación de usuario final y guía de solución de problemas.

## Ideas aparcadas (sin fecha)

- Programación de limpiezas (requiere un servicio o tarea programada; decisión
  pendiente por impacto en seguridad).
- Complemento de consola para automatización (mismo ejecutor, mismo plan).
- Modo portable sin escritura en `%LOCALAPPDATA%`.

Cualquier idea de esta lista requiere un ADR antes de implementarse.
