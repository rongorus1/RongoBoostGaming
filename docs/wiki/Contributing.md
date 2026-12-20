# Contribuir

Gracias por el interés. El proyecto está en desarrollo (la 1.10.0 aún no está
publicada) y las contribuciones más útiles ahora son reportes reproducibles,
pruebas en equipos reales y mejoras de documentación. Esta página resume el
flujo; la guía completa está en
[CONTRIBUTING.md](https://github.com/rongorus1/RongoBoostGaming/blob/main/CONTRIBUTING.md).

## Antes de empezar

1. Lee [Safety](Safety.md) y [Architecture](Architecture.md). Cualquier cambio
   que toque rutas, borrado o elevación se revisa con esos criterios.
2. Revisa el [roadmap](https://github.com/rongorus1/RongoBoostGaming/blob/main/docs/ROADMAP.md)
   y el [CHANGELOG](https://github.com/rongorus1/RongoBoostGaming/blob/main/CHANGELOG.md)
   para no duplicar trabajo.
3. Para cambios grandes, abre antes un issue con la propuesta.
4. Al participar aceptas el
   [Código de Conducta](https://github.com/rongorus1/RongoBoostGaming/blob/main/CODE_OF_CONDUCT.md).

## Entorno

- Windows 10/11 x64.
- .NET SDK 10.0.4xx.
- PowerShell 5.1+.
- Sin paquetes NuGet: no añadas dependencias sin un ADR que lo justifique.

```powershell
git clone https://github.com/rongorus1/RongoBoostGaming.git
cd RongoBoostGaming
dotnet --version
```

## Build y pruebas

```powershell
powershell -File build\build.ps1
```

O por separado:

```powershell
dotnet build RongoBoost.sln -c Release
dotnet run --project tests\RongoBoost.SelfTest -c Release
```

Requisitos para fusionar:

- **0 errores y 0 advertencias.**
- `SELFTEST OK` y código de salida `0`.
- Cobertura nueva en el SelfTest para cada guarda, grupo o regla del plan.
- Sin telemetría ni paquetes externos; la única conexión es con GitHub para la
  comprobación de versión (desactivable) y la descarga voluntaria de la
  actualización y de `SHA256SUMS.txt` solo al pulsar «Actualizar».

### Qué probar según el cambio

| Cambio | Prueba mínima |
| --- | --- |
| Ruta, raíz o veto | SelfTest con rutas válidas e inválidas, incluidas UNC y reparse points |
| Catálogo o grupo | Conteos (44/13/18/3/10), IDs únicos y estados por defecto |
| Plan o validador | Ida y vuelta JSON, versión, antigüedad, duplicados, límite, Trabajo |
| Limpieza | `DryRun` sin efectos y pasada real sobre árboles propios en `%TEMP%` |
| Elevación o CLI | Códigos de salida 0/2/3 y plan inválido sin ejecución |
| UI | Pasos manuales en [docs/TESTING.md](https://github.com/rongorus1/RongoBoostGaming/blob/main/docs/TESTING.md) |

El SelfTest crea sus propios árboles de prueba en `%TEMP%\omega-*` y los borra.
Nunca debe tocar rutas reales fuera de esos árboles.

## Estilo

- C# moderno para `net10.0`, nullable e *implicit usings* activados.
- Sigue `.editorconfig`: 4 espacios, llaves en línea nueva, `var` cuando el tipo
  es evidente, `System` primero.
- Tipos y miembros en inglés; textos de interfaz y documentación en español.
- Sin `async void` salvo manejadores de eventos; sin `.Result` ni `.Wait()` en
  UI.
- Sin `Console` ni `MessageBox` de depuración en producción.
- Scripts `.ps1` en ASCII y CRLF; `.md` y `.cs` en UTF-8.
- Documentación: frases claras, sin promesas de funciones no implementadas y sin
  rutas personales.

## Reglas duras de seguridad

Un PR que toque limpieza debe:

- Operar solo dentro de raíces permitidas.
- Rechazar los prefijos vetados.
- No seguir *reparse points*.
- No borrar sin plan aprobado y validado.
- Añadir cobertura de SelfTest para cada guarda nueva.
- No introducir nuevos destinos de red ni clientes HTTP, telemetría ni
  dependencias externas. La única conexión permitida es con GitHub para la
  comprobación de versión (desactivable) y la descarga voluntaria de la
  actualización y de `SHA256SUMS.txt` solo al pulsar «Actualizar».

Un PR que relaje estas reglas se rechaza aunque el resto esté correcto.

## Commits y PRs

- Commits pequeños y en imperativo (`Añade validación de reparse points`).
- Un PR = un tema. No mezcles refactor, formato y funcionalidad.
- Rellena la
  [plantilla de PR](https://github.com/rongorus1/RongoBoostGaming/blob/main/.github/PULL_REQUEST_TEMPLATE.md).
- Indica cómo verificaste el cambio (comandos y salida relevante).
- Actualiza `CHANGELOG.md` (sección en desarrollo) si cambia el comportamiento.
- Actualiza README, wiki o ADR si cambia una decisión o el uso.
- Si tocas el plan, la CLI o el historial, documenta el cambio de contrato.

## Revisión

Se revisa en este orden: **seguridad → corrección → claridad → estilo**. Los
comentarios de seguridad son bloqueantes. `@rongorus1` es el propietario por
defecto del repositorio (`CODEOWNERS`).

## Documentación y wiki

- La fuente de la wiki está en `docs/wiki/`. Si cambias una página, actualiza
  también el repositorio; no edites solo la wiki publicada.
- Las capturas están en `docs/assets/screenshots/`; las cinco páginas tienen
  captura, incluida Avanzado. Ver [docs/SCREENSHOTS.md](https://github.com/rongorus1/RongoBoostGaming/blob/main/docs/SCREENSHOTS.md).
- No publiques rutas personales, correos ni datos de terceros.

## Licencia de las contribuciones

El proyecto usa **licencia MIT**. Al enviar una contribución aceptas que se
distribuya bajo esa misma licencia y que conservas el copyright de tu aporte.
No se aceptan contribuciones con licencias incompatibles ni código copiado sin
atribución.
