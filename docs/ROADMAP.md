# Roadmap

> Estado: **2026-12-16**. La versión **1.10.0 está en desarrollo y no está
> publicada** (sin release, tag ni binarios). La última release publicada es la
> **1.9.1**. Lo que figura como pendiente no está implementado hoy.

La app se construye por versiones pequeñas y verificables. Esta página separa
lo ya implementado de lo pendiente; el detalle de cambios vive en
[`CHANGELOG.md`](../CHANGELOG.md).

## Implementado

### Publicado hasta 1.9.1

- Limpieza con plan: catálogo de 44 grupos (13 Seguro, 18 Medio, 3 Importante y
  10 Trabajo), análisis en raíces permitidas, plan JSON estricto, ejecutor
  elevado con `PathGuard`, DryRun, informe por grupo, historial CSV y log local.
- Tema claro/oscuro con cambio en caliente y fondos de escritorio de marca.
- Salud con ocho comandos documentados por Microsoft, riesgo visible y
  elevación solo al ejecutar.
- Diagnóstico por hardware y dispositivos, controladores a revisar con señales
  concretas, redistribuibles y fuentes oficiales; solo lectura.
- Recomendaciones con 13 reglas basadas en el equipo, fuente, riesgo y
  reversibilidad.
- Actualizaciones: aviso de versión, descarga y verificación desde la release de
  GitHub, actualización dentro de la app con reinicio; sin cuentas ni
  telemetría y red solo contra GitHub.
- Endurecimiento del ejecutor elevado y del actualizador (rutas confinadas,
  redirecciones revalidadas, nombres de asset saneados, sin nombres de
  dispositivo reservados).
- Migración a .NET 10 (LTS) y artefactos trazables al commit.

### En desarrollo: 1.10.0 (no publicada)

- **Salud:** reconocimiento del ejecutable publicado `RongoBoost.exe` y del de
  desarrollo `RongoBoost.App.exe` (`HealthHostIdentity`), rechazando otros
  anfitriones sin pedir UAC.
- **Recomendaciones:** la acción `RunCleanup` navega a Limpiar sin
  preseleccionar ni ejecutar nada.
- **Antigüedad de drivers:** criterios separados, 365 días para la sugerencia de
  frescura y 1095 días para la revisión de controladores/«Listo para jugar».
- **Captura compartida por sesión:** `SharedCaptureSession` evita repetir
  capturas de diagnóstico (`pnputil`, `dotnet`) entre Inicio, Diagnóstico y
  Recomendaciones; el refresco explícito la renueva.
- **Inicio «Listo para jugar»:** seis comprobaciones en Correcto / Revisar /
  Sin datos, sin puntuación, sin consultas de red y sin cambios; un dato ausente
  no se presenta como correcto.
- **Perfiles de limpieza:** Esencial, Gaming, Streaming y Personalizado, con
  perfiles propios en JSON local y las mismas guardas de plan.
- **Informe diagnóstico local:** exportador HTML + JSON versionado, vista
  previa en memoria y privacidad por defecto; la interfaz está integrada en
  Diagnóstico, pendiente de validación manual.
- **Windows Update:** lectura de eventos 19/20/43 y
  `ReportingEvents.log`, clasificación, catálogo de 8 errores, evidencia
  CBS/CSI, prerrequisitos, plan en escalera, DryRun, reset/restore con respaldo
  `.old-<fecha>` / `.replaced-<fecha>`, DISM/SFC desde el catálogo de Salud,
  confirmación por paso y CLI elevada con lista blanca. Sin descargas, políticas
  ni edición del registro de Windows Update. La interfaz está integrada en
  Diagnóstico, pendiente de validación manual.

Verificación actual de la rama: build **0 errores / 0 advertencias** y
**1026 comprobaciones PASS / 0 FAIL** (158 de Windows Update), sin comandos
reales ejecutados. La validación manual de la GUI sigue pendiente.

## Pendiente

- [ ] Validar manualmente la interfaz de Windows Update ya integrada (tarjeta de
      diagnóstico, plan en escalera, confirmación por paso y resultado).
- [ ] Validar manualmente la interfaz del exportador de informe ya integrada
      (vista previa, opciones de privacidad y guardado).
- [ ] Pruebas manuales de la reparación real de Windows Update en máquina
      virtual o perfil desechable, incluidos respaldo y restauración.
- [ ] Validación manual del flujo completo de perfiles en Limpiar y de «Listo
      para jugar» en Inicio.
- [ ] Automatización de pruebas de interfaz.
- [ ] Accesibilidad: recorrido completo con teclado, lector de pantalla y
      contraste revisado.
- [ ] Localización (es/en) y textos centralizados.
- [ ] Firma de código del ejecutable y verificación de autoría (el hash solo
      acredita integridad).
- [ ] Instalador y desinstalador limpios.
- [ ] Publicar la 1.10.0 tras completar la validación manual y el checklist de
      release.

## Limitaciones conocidas de 1.10.0

- Servicing stack: el mínimo exigido por la KB no se conoce sin dato local ni
  red; el prerrequisito queda como «Sin datos».
- Build parado más de 21 días: solo se detecta si hay fecha verificable del
  último cambio de build.
- `CbsPersist`: localizar la línea `CSI (F)` puede requerir recorrer un archivo
  grande (cientos de MB); solo se intenta ante `0x800736B3`.
- La interfaz de Windows Update y del informe diagnóstico aún no está validada
  manualmente.

## Ideas aparcadas (sin fecha)

- Programación de limpiezas (requiere un servicio o tarea programada; decisión
  pendiente por impacto en seguridad).
- Complemento de consola para automatización (mismo ejecutor, mismo plan).
- Modo portable sin escritura en `%LOCALAPPDATA%`.

Cualquier idea nueva que amplíe raíces, categorías o capacidades de red requiere
un ADR antes de implementarse.
