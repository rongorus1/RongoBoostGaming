# ADR 0002 — Elevación por plan para las operaciones de borrado

- **Estado:** Aceptada
- **Fecha:** 2026-11-29
- **Decisores:** Mantenedor del proyecto

> Implementación pendiente: esta decisión fija el diseño; el ejecutor elevado
> está planificado para v1.

## Contexto

Borrar cachés del sistema (`C:\Windows\Temp`) y limpiar restos de otros
programas requiere privilegios de administrador. Hay varias formas de
conseguirlos y cada una tiene un perfil de riesgo distinto:

1. **Ejecutar toda la app como administrador.** Simple, pero la interfaz, el
   analizador y cualquier error de UI corren con privilegios máximos. Un fallo
   de validación en la UI se convierte en borrado arbitrario.
2. **Elevar cada operación por separado.** Muchos UAC, mal rendimiento,
   lógica de validación duplicada en varios sitios.
3. **Proceso auxiliar elevado que recibe el plan.** La UI decide, el ejecutor
   aplica. La superficie elevada es pequeña y auditable.

La app analiza el disco (requiere leer muchos directorios) y luego borra un
conjunto ya conocido. El trabajo privilegiado es corto y acotado; el trabajo
largo (análisis y UI) no necesita privilegios.

## Decisión

**La elevación se limita a un ejecutor que aplica un plan JSON aprobado.**

- La UI y el planificador se ejecutan como el usuario, sin privilegios.
- El plan se serializa en `%TEMP%\RongoBoost\plan-<id>.json` con las rutas ya
  normalizadas y el nivel de riesgo de cada elemento.
- La UI pide confirmación explícita, luego lanza el ejecutor con UAC
  (`runas`) pasando **solo la ruta del plan**.
- El ejecutor:
  1. Carga el plan y valida el esquema completo.
  2. Revalida cada ruta con las mismas guardas de
     [SAFETY.md](../SAFETY.md) (raíces permitidas, prefijos vetados, reparse
     points).
  3. Si una sola entrada es inválida, aborta **sin borrar nada**.
  4. Aplica las operaciones, omite lo bloqueado y escribe un informe por
     elemento.
  5. Devuelve un código de salida y deja el informe en disco; la UI lo lee.
- El ejecutor **no** acepta rutas sueltas por línea de comandos, ni modos
  interactivos, ni "borrar todo".
- La UI nunca se eleva, ni siquiera para instalar o actualizar.

## Consecuencias

**Positivas**

- Superficie elevada mínima: un único punto de entrada, con un único formato de
  entrada validable.
- El plan es auditable: se puede guardar, revisar y comparar (hash).
- Un fallo en la UI no puede borrar nada por sí mismo.
- Las guardas viven en `Core` y se prueban sin elevación.

**Negativas**

- Un UAC adicional por limpieza (aceptable: una vez por operación).
- Hay que mantener el contrato del plan y su versionado.
- El ejecutor es un objetivo atractivo: requiere firma de código y ruta de
  instalación no escribible por el usuario (v2).
- Riesgo de TOCTOU entre la validación del planificador y la ejecución: se
  mitiga revalidando en el ejecutor y comprobando el tipo de entrada justo
  antes de borrar.

**Neutrales**

- El mismo ejecutor puede servir para una futura CLI de automatización.

## Alternativas descartadas

- **App completa elevada:** rechazada por superficie de ataque.
- **Servicio de Windows elevado:** rechazada por instalación, ciclo de vida y
  superficie permanente; no se justifica para una limpieza puntual.
- **Programador de tareas elevado:** rechazada por las mismas razones y por
  persistencia innecesaria.

## Referencias

- [docs/ARCHITECTURE.md](../ARCHITECTURE.md) — flujo completo
- [docs/SAFETY.md](../SAFETY.md) — guardas y reglas inmutables
- [SECURITY.md](../../SECURITY.md) — modelo de amenaza
