# Contribuir a Rongo Gaming Boost

Gracias por el interés. El proyecto está en preparación (v1.0.0, todavía sin
publicar), así que las contribuciones más útiles ahora son: reportes de errores
reproducibles, pruebas en equipos reales y mejoras de documentación.

## Antes de empezar

1. Lee [docs/SAFETY.md](docs/SAFETY.md) y [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md).
   Cualquier cambio que toque rutas, borrado o elevación se revisa con esos
   criterios.
2. Revisa [docs/ROADMAP.md](docs/ROADMAP.md) y [CHANGELOG.md](CHANGELOG.md)
   para no duplicar trabajo.
3. Para cambios grandes, abre antes un *issue* con la propuesta.

## Setup

Requisitos: Windows 10/11 x64, [.NET SDK 8.0.4xx](https://dotnet.microsoft.com/download/dotnet/8.0)
y PowerShell 5.1+.

```powershell
git clone https://github.com/rongorus1/RongoBoostGaming.git RongoBoostApp
cd RongoBoostApp
dotnet --version   # debe ser 8.0.4xx (global.json fija 8.0.428)
```

No hace falta restaurar paquetes: `NuGet.config` no declara fuentes y el
proyecto no tiene dependencias externas. Si añades una dependencia, la
propuesta debe justificarlo y actualizar el ADR
[0003](docs/ADR/0003-sin-dependencias-externas.md).

## Build y test

```powershell
dotnet build RongoBoost.sln -c Release
dotnet run --project tests\RongoBoost.SelfTest -c Release   # SELFTEST OK
powershell -File build\build.ps1                            # restore + build + SelfTest
```

El build debe quedar en **0 errores y 0 advertencias**. Si tu cambio introduce
una advertencia nueva, resuélvela antes de abrir el PR.

## Estilo

- C# moderno para `net8.0`, *nullable* activado, *implicit usings* activados.
- Sigue [.editorconfig](.editorconfig): 4 espacios, llaves en línea nueva,
  `var` cuando el tipo es evidente, directivas `System` primero.
- Nombres de tipos y miembros en inglés; textos de interfaz y documentación en
  español.
- Sin `async void` (salvo manejadores de eventos), sin `.Result`/`.Wait()` en
  código de UI.
- Sin `Console`/`MessageBox` de depuración en código de producción.
- **Nada de red ni telemetría.** Ni en la app ni en las dependencias.
- Los scripts `.ps1` deben ser ASCII puro y terminar en CRLF.
- Los archivos `.md` y `.cs` se guardan en UTF-8.

### Reglas duras de seguridad

Cualquier PR que toque limpieza debe:

- Operar solo dentro de raíces permitidas.
- Rechazar rutas con prefijos vetados.
- No seguir *reparse points* ni resolver enlaces fuera de la raíz.
- No borrar nada sin un plan aprobado y registrado.
- Añadir cobertura de SelfTest para cada guarda nueva.

Un PR que relaje estas reglas se rechaza, aunque el resto esté correcto.

## Documentación

- La fuente de la wiki está en [`docs/wiki/`](docs/wiki/). Si cambias una
  página, actualízala también en el repositorio; no edites solo la wiki
  publicada.
- Mantén coherentes `README.md`, `docs/ROADMAP.md`, `CHANGELOG.md` y las
  capturas pendientes de [`docs/SCREENSHOTS.md`](docs/SCREENSHOTS.md).
- No publiques rutas personales, correos ni datos de terceros en ejemplos,
  logs o capturas.

## Commits y PRs

- Commits pequeños y con mensaje en imperativo
  (`Añade validación de reparse points`).
- Un PR = un tema. Evita mezclar refactor, formato y funcionalidad.
- Rellena [PULL_REQUEST_TEMPLATE.md](.github/PULL_REQUEST_TEMPLATE.md).
- Indica cómo verificaste el cambio (comandos ejecutados y salida relevante).
- Si el cambio afecta al comportamiento visible, actualiza `CHANGELOG.md`
  dentro de `Unreleased`.
- Si cambia una decisión de arquitectura, añade o actualiza un ADR en
  `docs/ADR/`.

## Revisión

Se revisa en este orden: seguridad → corrección → claridad → estilo. Los
comentarios de seguridad son bloqueantes. Sé paciente: el proyecto tiene pocos
mantenedores.

## Conducta

Al participar aceptas el [Código de Conducta](CODE_OF_CONDUCT.md).

## Licencia de las contribuciones

El proyecto se distribuye bajo **licencia MIT** (ver [LICENSE](LICENSE)). Al
enviar una contribución aceptas que se publique bajo esa misma licencia y que
conservas el copyright de tu aporte. No se aceptan contribuciones con licencias
incompatibles ni código copiado sin la atribución correspondiente.
