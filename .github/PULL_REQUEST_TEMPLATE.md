## Qué cambia

<!-- Una o dos frases. Enlaza el issue: "Closes #123". -->

## Tipo de cambio

- [ ] Corrección de error
- [ ] Nueva funcionalidad
- [ ] Refactor sin cambio de comportamiento
- [ ] Documentación
- [ ] Build / infraestructura

## Cómo verificarlo

```powershell
dotnet build RongoBoost.sln -c Release
dotnet run --project tests\RongoBoost.SelfTest -c Release
```

<!-- Añade los pasos manuales que hiciste y la salida relevante. -->

## Checklist

- [ ] El build queda en 0 errores y 0 advertencias.
- [ ] `SELFTEST OK` y código de salida 0.
- [ ] Actualicé `CHANGELOG.md` dentro de `Unreleased` si el comportamiento cambia.
- [ ] Actualicé la documentación afectada (`README`, `docs/`).
- [ ] No añadí paquetes NuGet externos ni código de red/telemetría.
- [ ] Los `.ps1` son ASCII y los `.md`/`.cs` son UTF-8.

## Seguridad (obligatorio si toca limpieza, rutas o elevación)

- [ ] Solo se opera dentro de raíces permitidas (`docs/SAFETY.md`).
- [ ] Se rechazan los prefijos vetados.
- [ ] No se siguen *reparse points*.
- [ ] No se borra nada sin plan aprobado y validado.
- [ ] Añadí comprobaciones al SelfTest para cada guarda nueva.

<!-- Si no toca ninguna de esas áreas, escribe "No aplica" y explica por qué. -->

## Notas para el revisor

<!-- Decisiones, dudas, partes que quieres que se revisen con más cuidado. -->
