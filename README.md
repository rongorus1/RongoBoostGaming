# Rongo Gaming Boost

Aplicación de escritorio para Windows que libera espacio y elimina residuos del
sistema con un objetivo acotado: dejar el equipo en mejor forma para jugar sin
poner en riesgo los datos del usuario. El usuario elige qué limpiar, revisa el
plan y solo entonces se ejecuta, con elevación mínima y guardas de seguridad
explícitas.

[![Build](https://img.shields.io/badge/build-passing-brightgreen)](#compilar-y-ejecutar)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4)](https://dotnet.microsoft.com/download/dotnet/8.0)
[![Windows](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D6)](#requisitos)
[![Versión](https://img.shields.io/badge/versi%C3%B3n-1.1.0-brightgreen)](https://github.com/rongorus1/RongoBoostGaming/releases/latest)
[![Licencia](https://img.shields.io/badge/licencia-MIT-green)](LICENSE)
[![Privacidad](https://img.shields.io/badge/telemetr%C3%ADa-ninguna-success)](PRIVACY.md)
[![Red](https://img.shields.io/badge/red-solo%20actualizaciones-success)](PRIVACY.md)

> **Estado: v1.1.0 publicada el 30/11/2026.** Limpieza con plan, salud del sistema
> (SFC/DISM/CHKDSK), diagnóstico de drivers y redistribuibles, recomendaciones con
> fuente y comprobación de actualizaciones desde GitHub. Descarga en
> [Releases](https://github.com/rongorus1/RongoBoostGaming/releases/latest);
> sin instalador (ZIP portable). Ver [Estado](#estado).

---

## Contenido

- [Qué es](#qué-es)
- [Qué no es](#qué-no-es)
- [Estado](#estado)
- [Capturas](#capturas)
- [Requisitos](#requisitos)
- [Compilar y ejecutar](#compilar-y-ejecutar)
- [Estructura del repositorio](#estructura-del-repositorio)
- [Arquitectura](#arquitectura)
- [Modelo de seguridad](#modelo-de-seguridad)
- [Privacidad](#privacidad)
- [Hoja de ruta](#hoja-de-ruta)
- [Marca](#marca)
- [Documentación y wiki](#documentación-y-wiki)
- [Contribuir](#contribuir)
- [Soporte](#soporte)
- [Licencia](#licencia)

---

## Qué es

Rongo Gaming Boost es una utilidad de mantenimiento para equipos Windows
orientada a jugadores. Mide y elimina residuos que se acumulan con el uso
—temporales, cachés de shaders, cachés de launchers y navegadores, registros
antiguos, volcados de memoria o restos de instalaciones— y permite vaciar
`Windows.old` o limpiar el almacén de componentes con DISM como acciones
explícitas de riesgo alto.

Principios de diseño:

- **Nada se borra sin un plan aprobado.** La app mide, propone y muestra el
  plan; el usuario decide. La simulación (`DryRun`) es el modo inicial de la
  página Limpiar.
- **Alcance acotado.** Solo se opera dentro de raíces permitidas y nunca sobre
  rutas protegidas del sistema.
- **Elevación mínima y separada.** La interfaz arranca siempre como usuario
  normal (`asInvoker`); solo el ejecutor del plan se eleva, y lo hace con un
  plan que contiene **IDs de grupo, nunca rutas**.
- **Guardas en el punto de uso.** El proceso elevado revalida el plan completo
  y cada ruta antes de tocar el disco.
- **Sin telemetría y sin paquetes NuGet.** La única salida es la comprobación de
  versión contra GitHub, desactivable. Solo BCL y WPF.

## Qué no es

- **No es un "optimizador" mágico.** No promete más FPS ni aplica *tweaks* de
  registro, servicios o plan de energía.
- **No borra archivos personales.** Documentos, escritorio, imágenes, vídeos,
  música, partidas guardadas y proyectos quedan fuera por diseño; los grupos
  de trabajo están protegidos y bloqueados.
- **No desinstala programas** ni modifica controladores.
- **No descarga nada** ni comprueba actualizaciones desde la aplicación.
- **No vacía la papelera por ruta.** La mide y la informa, pero el vaciado no
  forma parte del motor actual.
- **No ofrece soporte comercial ni garantías.** Se distribuye «tal cual», bajo
  licencia MIT; consulta [LICENSE](LICENSE).

## Estado

Versión: **1.1.0**, publicada el **30/11/2026** en
[GitHub Releases](https://github.com/rongorus1/RongoBoostGaming/releases/latest)
(portable, sin instalador).

### Implementado

| Área | Detalle |
| --- | --- |
| Catálogo | 44 grupos tipados: 13 Seguro, 18 Medio, 3 Importante y 10 Trabajo (estos últimos protegidos). |
| Guardas de rutas | `PathGuard`: normalización canónica, contención por segmento en raíces permitidas, prefijos vetados y rechazo de *reparse points*. |
| Escáner | `InventoryScanner`: mide cada entrada según su tipo, con exclusiones, antigüedad mínima, filtros y recorrido recursivo; no sigue enlaces y cuenta el acceso denegado. |
| Limpieza | `Cleaner` + `PlanExecutor`: ejecución por entrada, `DryRun`, omisión de archivos en uso y resultado por grupo. |
| Plan | `CleanPlan` + `PlanSerializer`: JSON estricto (64 KB máximo) con versión, fecha, `DryRun`, `AllowProtected` e IDs del catálogo. `PlanValidator` comprueba versión, antigüedad (15 min), IDs, duplicados y límite de 200. |
| Elevación | Interfaz `asInvoker` → plan temporal → CLI elevada `--execute-plan "<plan>" --result "<informe>"` con `runas`. El ejecutor revalida plan y rutas. |
| Fase profunda | `windows_old` (takeown + icacls opcional) y `dism /Online /Cleanup-Image /StartComponentCleanup`, solo con riesgo Importante y confirmación. |
| Servicios de Windows Update | Parada y arranque de `wuauserv`, `bits` y `dosvc` con `sc.exe` para las descargas de Windows Update. |
| Historial y registros | Historial CSV en `%LOCALAPPDATA%\RongoBoostApp\historial.csv` y un log por pasada en `%LOCALAPPDATA%\RongoBoostApp\logs`. |
| Interfaz | Shell WPF con MVVM propio y navegación: **Inicio**, **Limpiar**, **Avanzado**, **Historial** y **Acerca de**, con tema oscuro. |
| Pruebas | `RongoBoost.SelfTest` sin frameworks externos: más de 330 comprobaciones, `SELFTEST OK` y código de salida 0. |
| Integración continua | GitHub Actions en Windows con .NET 8: restore, build Release y SelfTest. |

### Planificado

Marcado como futuro, no implementado:

- Instalador y desinstalador limpios, firma de código del ejecutable y
  verificación de integridad del ejecutor.
- Diagnóstico de solo lectura, gestión de inicio y revisión de drivers (v1.1).
- Localización es/en y textos centralizados (v2).
- Accesibilidad completa y escalado DPI revisado (v2).

El detalle vive en [docs/ROADMAP.md](docs/ROADMAP.md).

## Capturas

Capturas reales de la versión 1.1.0 en un equipo de pruebas. El proceso y la
lista de comprobación están en [docs/SCREENSHOTS.md](docs/SCREENSHOTS.md).

| Inicio | Limpiar |
| --- | --- |
| ![Pantalla de Inicio con el resumen del equipo y los 44 grupos por riesgo](docs/assets/screenshots/inicio.png) | ![Pantalla de Limpiar con el análisis y la simulación activa](docs/assets/screenshots/limpiar.png) |

| Historial | Acerca de |
| --- | --- |
| ![Pantalla de Historial con el estado vacío y la ruta del CSV](docs/assets/screenshots/historial.png) | ![Pantalla Acerca de con versión, catálogo y modo elevado](docs/assets/screenshots/acerca.png) |

| Avanzado |
| --- |
| ![Pantalla Avanzado con los avisos de riesgo y la confirmación BORRAR](docs/assets/screenshots/avanzado.png) |

## Requisitos

- **Windows 10 (1809 o superior) o Windows 11**, 64 bits.
- [**.NET SDK 8.0.4xx**](https://dotnet.microsoft.com/download/dotnet/8.0) para
  compilar. `global.json` fija `8.0.428` con `rollForward: latestFeature`.
- **PowerShell 5.1 o superior** para los scripts de `build\`.
- Para editar: Visual Studio 2022 (17.8+) o VS Code con la extensión de C#.

No hacen falta paquetes NuGet: `NuGet.config` deja la lista de fuentes vacía a
propósito y todo el código compila con lo que incluye el SDK.

## Compilar y ejecutar

```powershell
# Compilar la solución en Release (0 errores y 0 advertencias)
dotnet build RongoBoost.sln -c Release

# Ejecutar el SelfTest (imprime SELFTEST OK y devuelve 0)
dotnet run --project tests\RongoBoost.SelfTest -c Release

# Abrir la aplicación WPF
dotnet run --project src\RongoBoost.App -c Release
```

Script de build completo (restore + build + SelfTest, aborta en el primer
error):

```powershell
powershell -File build\build.ps1
powershell -File build\build.ps1 -Configuration Debug
powershell -File build\build.ps1 -NoTest
```

Publicación de un ejecutable único en `dist\`:

```powershell
powershell -File build\publish.ps1 -Runtime win-x64 -SelfContained $true
```

> **Publicar self-contained requiere red la primera vez.** `dotnet publish`
> necesita los *runtime packs* de .NET (`Microsoft.NETCore.App.Runtime.win-x64`)
> y `NuGet.config` no declara fuentes. Si no están en la caché local, hay que
> habilitar temporalmente una fuente oficial. Compilar y ejecutar el SelfTest
> **no** necesitan red. Ver [docs/RELEASE.md](docs/RELEASE.md).

## Estructura del repositorio

```text
RongoBoostApp/
├─ RongoBoost.sln
├─ global.json                  # SDK fijado (8.0.428)
├─ Directory.Build.props        # versión, nullable, determinismo
├─ NuGet.config                 # sin fuentes externas (build offline)
├─ .editorconfig · .gitattributes · .gitignore
├─ LICENSE
├─ README.md · CHANGELOG.md · CONTRIBUTING.md · CODE_OF_CONDUCT.md
├─ SECURITY.md · PRIVACY.md · SUPPORT.md
├─ .github/
│  ├─ CODEOWNERS
│  ├─ workflows/ci.yml
│  ├─ ISSUE_TEMPLATE/{bug_report.md,feature_request.md}
│  └─ PULL_REQUEST_TEMPLATE.md
├─ assets/
│  ├─ rongo.ico                 # icono de la aplicación (7 tamaños, alfa)
│  ├─ branding/                 # logo, logotipo, lockup y manual de marca
│  └─ README.md
├─ docs/
│  ├─ ARCHITECTURE.md · SAFETY.md · TESTING.md · ROADMAP.md
│  ├─ RELEASE.md · SCREENSHOTS.md · REPO_METADATA.md
│  ├─ ADR/{0001…0004}
│  ├─ assets/screenshots/       # capturas de la interfaz
│  └─ wiki/                     # fuente de la wiki del repositorio
├─ src/
│  ├─ RongoBoost.Core/          # net8.0, sin dependencias (motor y guardas)
│  └─ RongoBoost.App/           # net8.0-windows, WPF (UI y CLI de ejecución)
├─ tests/
│  └─ RongoBoost.SelfTest/      # net8.0, consola, SELFTEST OK
└─ build/
   ├─ build.ps1                 # restore + build + SelfTest
   └─ publish.ps1               # publish single-file
```

## Arquitectura

Tres proyectos y una frontera estricta entre decidir y ejecutar:

```text
RongoBoost.App (WPF, asInvoker)          RongoBoost.SelfTest
        │ selecciona y revisa                     │
        ▼                                          ▼
RongoBoost.Core (net8.0, sin dependencias: catálogo, escáner,
                guardas, plan, validador, ejecutor, historial)
        │ plan JSON con IDs en %TEMP%\RongoBoostApp\plan-<guid>
        ▼
Proceso elevado (mismo ejecutable, CLI --execute-plan/--result)
        │ revalida PlanValidator + PathGuard y aplica el plan
        ▼
Informe JSON + log local + fila de historial (la añade la UI)
```

- La UI **nunca** se ejecuta elevada y no recibe privilegios.
- El plan no contiene rutas: solo IDs del catálogo. El ejecutor reconstruye
  cada entrada desde el catálogo y revalida antes de borrar.
- `Core` no conoce WPF ni `MessageBox`; las únicas llamadas nativas están
  encapsuladas (`EnvironmentProbe`, `ElevationLauncher`, `AdminCheck`).

Detalle completo en [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) y en la wiki:
[Architecture](docs/wiki/Architecture.md).

## Modelo de seguridad

Borrar es irreversible y el proceso que borra está elevado. Por eso:

- **Niveles de riesgo fijos:** Seguro, Medio, Importante y Trabajo. La UI parte
  de estados conservadores (13 grupos activos, 18 desactivados, 13 bloqueados).
- **Trabajo nunca se ejecuta.** Los grupos de trabajo están bloqueados y
  `PlanValidator` veta cualquier plan que los incluya.
- **Importante exige confirmación explícita.** En Avanzado se pide escribir
  `BORRAR` para ejecutar en modo real.
- **Raíces permitidas y vetos explícitos.** Cada grupo se limita a rutas
  derivadas de carpetas especiales de Windows. Se vetan Documentos, Escritorio,
  Descargas, Imágenes, Música, Vídeos, OneDrive, `System32`, `SysWOW64`,
  `WinSxS`, `Installer`, Windows Defender y las cachés de desarrollo
  protegidas (`.nuget`, `.gradle`, `.m2`, `.ollama`, conda, Docker/WSL).
- **No se atraviesan *reparse points*** (junctions, symlinks, mount points).
- **Un plan inválido se rechaza completo.** No hay ejecución parcial.
- **Todo queda registrado** en un log local y en el historial.

Reglas inmutables, listas de raíces y comprobaciones por elemento en
[docs/SAFETY.md](docs/SAFETY.md) y
[wiki/Safety](docs/wiki/Safety.md). Para reportar una vulnerabilidad, sigue
[SECURITY.md](SECURITY.md).

## Privacidad

**Sin telemetría y sin analítica.** La única conexión es la comprobación de
versión contra la API pública de GitHub, desactivable desde Acerca de; no se
envía ningún dato tuyo. Todo lo demás ocurre en el equipo local.

Datos locales que puede generar:

| Ruta | Contenido |
| --- | --- |
| `%LOCALAPPDATA%\RongoBoostApp\historial.csv` | Historial de pasadas (fecha, modo, espacio antes/después, grupos). |
| `%LOCALAPPDATA%\RongoBoostApp\logs\run_*.log` | Registro por pasada con resultado por grupo. |
| `%TEMP%\RongoBoostApp\plan-<guid>\` | Plan temporal e informe; se elimina al terminar. |
| `%LOCALAPPDATA%\RongoBoostApp\settings.json` | Preferencias de actualización y versión omitida. |
| `%LOCALAPPDATA%\RongoBoostApp\update-cache.json` | Última respuesta de GitHub, para no repetir la consulta. |

Se leen metadatos (nombres, tamaños, fechas y atributos), nunca el contenido de
los archivos. Detalle en [PRIVACY.md](PRIVACY.md).

## Hoja de ruta

| Versión | Objetivo | Estado |
| --- | --- | --- |
| **1.0** | Limpieza segura, plan, elevación, historial y limpieza profunda. | **Publicada (29/11/2026)** |
| **1.1** | Diagnóstico de solo lectura, programas de inicio y revisión de drivers. | Planificado |
| **2.0** | Accesibilidad, localización, instalador, firma y pulido. | Planificado |

Nada de lo planificado está implementado. Ver [docs/ROADMAP.md](docs/ROADMAP.md).

## Marca

<p align="center">
  <img src="assets/branding/lockup.png" alt="Rongo Gaming Boost: monograma R sobre baldosa verde y cian, con el nombre" width="420">
</p>

La identidad se construye con la paleta de la propia aplicación, no con una
paleta paralela: fondo `#0B1220`, superficie `#16233A`, verde `#38E07B`, cian
`#35C2D6` y texto `#E6EDF7`. La R sobre la baldosa queda en 10.88:1
(`#06121F` sobre `#38E07B`) y el par más bajo de la paleta es 8.48:1, el texto
secundario sobre el fondo: todos por encima de AA.

El icono de la aplicación es el monograma con marco degradado, panel oscuro y
cuchilla diagonal: la marca completa de 64 a 256 px y una variante compacta
—baldosa y R, sin marco— de 16 a 48 px, que es el tamaño al que Windows dibuja
la barra de tareas. `assets/rongo.ico` incluye los siete tamaños con
transparencia real.

- Marca de producción: [assets/branding/logo.svg](assets/branding/logo.svg) y su
  variante compacta [logo-compact.svg](assets/branding/logo-compact.svg).
- Logotipo y lockup: `wordmark.svg` y `lockup.svg`.
- Manual completo —construcción, tamaños mínimos medidos, espacio de respeto y
  usos prohibidos— en [assets/branding/BRAND.md](assets/branding/BRAND.md).

## Documentación y wiki

| Documento | Contenido |
| --- | --- |
| [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) | Capas, flujo UI → plan → ejecutor elevado. |
| [docs/SAFETY.md](docs/SAFETY.md) | Niveles, raíces, prefijos vetados y reglas inmutables. |
| [docs/TESTING.md](docs/TESTING.md) | SelfTest, DryRun y checklist manual de QA. |
| [docs/ROADMAP.md](docs/ROADMAP.md) | Plan de versiones. |
| [docs/RELEASE.md](docs/RELEASE.md) | Versionado, build, publicación y checklist de release. |
| [docs/SCREENSHOTS.md](docs/SCREENSHOTS.md) | Cómo capturar y dónde guardar las imágenes. |
| [docs/REPO_METADATA.md](docs/REPO_METADATA.md) | Descripción y *topics* sugeridos para GitHub. |
| [docs/ADR/](docs/ADR/) | Decisiones de arquitectura. |
| [docs/wiki/Home.md](docs/wiki/Home.md) | Wiki completa (instalación, arquitectura, grupos, FAQ…). |
| [SUPPORT.md](SUPPORT.md) | Cómo pedir ayuda. |
| [CONTRIBUTING.md](CONTRIBUTING.md) | Setup, estilo, pruebas y PRs. |
| [CHANGELOG.md](CHANGELOG.md) | Historial de cambios. |
| [SECURITY.md](SECURITY.md) · [PRIVACY.md](PRIVACY.md) | Seguridad y privacidad. |

La wiki se publica desde `docs/wiki/`; las instrucciones están en
[docs/wiki/README.md](docs/wiki/README.md). Una vez publicada:
<https://github.com/rongorus1/RongoBoostGaming/wiki>.

## Contribuir

Las contribuciones más útiles ahora son reportes reproducibles, pruebas en
equipos reales y mejoras de documentación. Antes de abrir un PR:

1. Lee [CONTRIBUTING.md](CONTRIBUTING.md) y [docs/SAFETY.md](docs/SAFETY.md).
2. Ejecuta `powershell -File build\build.ps1` y confirma `BUILD OK`.
3. Añade cobertura al SelfTest si tocas guardas, plan o limpieza.
4. Rellena la plantilla de PR.

Al participar aceptas el [Código de Conducta](CODE_OF_CONDUCT.md).

## Soporte

- **Dudas y errores:** abre un *issue* con la plantilla correspondiente y
  revisa antes [SUPPORT.md](SUPPORT.md) y la
  [wiki/Troubleshooting](docs/wiki/Troubleshooting.md).
- **Seguridad:** no uses un issue público; sigue [SECURITY.md](SECURITY.md).
- **Privacidad:** consulta [PRIVACY.md](PRIVACY.md).

No hay soporte comercial ni versiones publicadas todavía.

## Licencia

**MIT License.** Copyright (c) 2026 Rongorus.

Se concede permiso, de forma gratuita, a cualquier persona que obtenga una copia
de este software y de sus archivos de documentación asociados, para usar,
copiar, modificar, fusionar, publicar, distribuir, sublicenciar y/o vender
copias del software, con la única condición de incluir el aviso de copyright y
este permiso en todas las copias o partes sustanciales del software.

El software se proporciona «tal cual», sin garantía de ningún tipo. El texto
oficial completo está en [LICENSE](LICENSE).
