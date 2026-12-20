<div align="center">

<img src="assets/branding/logo.svg" width="104" alt="RongoBoost">

# RongoBoost

**Limpieza y diagnóstico para jugar sin riesgo.**<br>
La app mide, te enseña el plan y espera tu decisión. Nada se borra solo.

> RongoBoost se publica en el repositorio **RongoBoostGaming** y los paquetes
> conservan el nombre `RongoBoost` para no romper las actualizaciones.

[![Build](https://img.shields.io/badge/build-passing-brightgreen)](.github/workflows/ci.yml)
[![Versión](https://img.shields.io/badge/versi%C3%B3n-1.9.1-brightgreen)](https://github.com/rongorus1/RongoBoostGaming/releases/latest)
[![.NET](https://img.shields.io/badge/.NET-10.0-512BD4)](https://dotnet.microsoft.com/download/dotnet/10.0)
[![Windows](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D6)](#requisitos)
[![Licencia](https://img.shields.io/badge/licencia-MIT-green)](LICENSE)
[![Telemetría](https://img.shields.io/badge/telemetr%C3%ADa-ninguna-success)](PRIVACY.md)
[![Red](https://img.shields.io/badge/red-solo%20actualizaciones-success)](PRIVACY.md)

> **En desarrollo:** este árbol prepara la **1.10.0**, que **no está publicada**
> (sin release, tag ni binarios). La última release publicada es la **1.9.1**.

<img src="docs/assets/screenshots/limpiar.png" alt="Pantalla Limpiar con el análisis y la simulación activa" width="880">

</div>

## Qué hace

| | |
|---|---|
| **Limpieza con plan.** 44 grupos en cuatro niveles: 13 Seguro, 18 Medio, 3 Importante y 10 Trabajo. Los de Trabajo están bloqueados por construcción. | **Salud del sistema.** Ocho comandos documentados por Microsoft (SFC, DISM, CHKDSK y powercfg), con riesgo visible y elevación solo al ejecutar. |
| **Diagnóstico.** CPU, placa, GPU y familia de chipset con datos locales; controladores a revisar por problema, driver genérico o antigüedad; enlaces oficiales y redistribuibles. Solo lectura. | **Recomendaciones.** Trece reglas del equipo con fuente, riesgo y reversibilidad, más una nota sobre la herramienta externa WinUtil. Ninguna promete FPS y ninguna se aplica sola. |
| **Actualizaciones.** Aviso al arrancar y botón «Actualizar»: descarga el ZIP de la release de GitHub, verifica su SHA-256 y reinicia. | **Tema claro y oscuro.** Cambio en caliente desde Ajustes, con la paleta clara medida para no perder contraste. |
| **Historial.** Cada pasada en CSV y un log por ejecución, en `%LOCALAPPDATA%\RongoBoostApp`. | **Ajustes.** Datos locales y dos fondos de escritorio de marca, con restauración del anterior. |

### En desarrollo (1.10.0, sin publicar)

- **Perfiles de limpieza** Esencial, Gaming, Streaming y Personalizado, con perfiles propios en JSON local y las mismas guardas de plan.
- **Inicio «Listo para jugar»**: seis comprobaciones en Correcto / Revisar / Sin datos, sin puntuación y sin consultar la red.
- **Informe diagnóstico local** HTML + JSON versionado, con vista previa y privacidad por defecto (interfaz integrada en Diagnóstico, pendiente de validación manual).
- **Diagnóstico y reparación de Windows Update**: lectura de eventos y CBS/CSI, clasificación, prerrequisitos, plan en escalera con DryRun, respaldos `.old-<fecha>` y confirmación por paso (interfaz integrada en Diagnóstico, pendiente de validación manual). Sin descargas ni cambios de políticas o registro de Windows Update.

## Cómo funciona

| 1 · Mide | 2 · Revisa | 3 · Ejecuta |
|:---:|:---:|:---:|
| Escanea los grupos y calcula cuánto se liberaría. | Te muestra el plan: qué se toca y qué no. | Solo con tu confirmación, y con UAC para lo que lo necesita. |

## Seguridad por diseño

| | |
|---|---|
| **El plan es el contrato.** Lo que no está en el plan no se toca, y el plan solo lleva IDs de grupo, nunca rutas. | **La interfaz no se eleva.** Arranca como `asInvoker`; solo el ejecutor pide UAC, y exige que plan e informe sean los dos archivos de su carpeta temporal, sin enlaces, antes de tocar disco. |
| **Guardas en el punto de uso.** `PathGuard` normaliza, contiene por segmento y rechaza enlaces y rutas protegidas. | **Cero dependencias.** Solo BCL y WPF, sin paquetes NuGet. |

## Descarga

**[Última versión](https://github.com/rongorus1/RongoBoostGaming/releases/latest)** · sin instalador, ZIP portable.

| Sabor | Qué necesitas |
|---|---|
| `self-contained` (58 MB) | Nada: descomprimir y ejecutar. |
| `framework-dependent` (1,6 MB) | [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0). |

> El ejecutable no está firmado: SmartScreen avisará de editor desconocido. Comprueba la integridad con `SHA256SUMS.txt`; el hash demuestra que el archivo es el publicado, no quién lo publicó.

### Si Windows muestra el aviso azul

Al abrir `RongoBoost.exe` por primera vez, SmartScreen puede mostrar «Windows protegió su PC».
Es el aviso estándar para un ejecutable **sin firma de código**, no una detección de virus.

1. Pulsa **Más información**.
2. Elige **Ejecutar de todos modos**.

El código es el de este repositorio y el ZIP incluye su `SHA256SUMS.txt` para que compruebes que
no se ha modificado nada por el camino.

## Capturas

<details>
<summary>Ver Salud, Diagnóstico, Recomendaciones, Ajustes y el resto</summary>

| Salud | Diagnóstico |
|:---:|:---:|
| ![Salud](docs/assets/screenshots/salud.png) | ![Diagnóstico](docs/assets/screenshots/diagnostico.png) |

| Recomendaciones | Ajustes |
|:---:|:---:|
| ![Recomendaciones](docs/assets/screenshots/recomendaciones.png) | ![Ajustes](docs/assets/screenshots/ajustes.png) |

| Ajustes en claro | Inicio en claro |
|:---:|:---:|
| ![Ajustes con el tema claro](docs/assets/screenshots/ajustes-claro.png) | ![Inicio con el tema claro](docs/assets/screenshots/inicio-claro.png) |

| Inicio | Avanzado |
|:---:|:---:|
| ![Inicio](docs/assets/screenshots/inicio.png) | ![Avanzado](docs/assets/screenshots/avanzado.png) |

| Historial | Acerca de |
|:---:|:---:|
| ![Historial](docs/assets/screenshots/historial.png) | ![Acerca de](docs/assets/screenshots/acerca.png) |

</details>

## Estado

| Versión | Qué trajo | Estado |
|---|---|---|
| **1.0** | Limpieza con plan, elevación por plan, historial y limpieza profunda. | Publicada |
| **1.1** | Actualizaciones, motores de salud/diagnóstico/recomendaciones y marca nueva. | Publicada |
| **1.4** | Diagnóstico por dispositivos con importancia y actualización, recomendación de WinUtil y logo nuevo en la app y el icono. | Publicada |
| **1.5** | Actualización desde la propia app, con descarga, verificación y reinicio. | Publicada |
| **1.5.2** | El producto pasa a llamarse RongoBoost; repositorio y paquetes conservan RongoBoost. | Publicada |
| **1.6** | Dos comandos de salud más, catálogo de Windows Update y verificación por digest de GitHub. | Publicada |
| **1.7** | Migración a .NET 10 (LTS hasta 2028) con protección del actualizador. | Publicada |
| **1.8** | Vuelta al nombre RongoBoost, aviso de no afiliación y licencia dentro del ZIP. | Publicada |
| **1.8.1** | Cierra el borrado arbitrario del ejecutor elevado y restringe la descarga del actualizador a GitHub. | Publicada |
| **1.8.2** | Revalida cada redirección de descarga y sanea el nombre del asset. | Publicada |
| **1.8.3** | Rechaza nombres de dispositivo reservados y publica binarios trazables al commit. | Publicada |
| **1.8.4** | El aviso actualiza dentro de la app y reconsulta la release sin caché al pulsar «Actualizar». | Publicada |
| **1.8.5** | La caché conserva los assets: el plan de actualización sobrevive a un 304 o un 429. | Publicada |
| **1.9.0** | Diagnóstico por hardware: CPU, placa, GPU y chipset; controladores a revisar con fuentes oficiales. | Publicada |
| **1.9.1** | Conteo completo de drivers, deduplicación de pnputil y GPU de fabricante no reconocido en Medium. | Publicada |
| **1.10.0** | Perfiles de limpieza, «Listo para jugar», informe local y diagnóstico/reparación de Windows Update (interfaz integrada, pendiente de validación manual). | En desarrollo — no publicada |

El detalle vive en [docs/ROADMAP.md](docs/ROADMAP.md).

## Requisitos

- **Windows 10 (1809+) o Windows 11**, 64 bits.
- Para compilar: [**.NET SDK 10.0.4xx**](https://dotnet.microsoft.com/download/dotnet/10.0) y PowerShell 5.1+.
- Sin paquetes NuGet: `NuGet.config` deja las fuentes vacías a propósito.

<details>
<summary><b>Compilar, probar y publicar</b></summary>

```powershell
dotnet build RongoBoost.sln -c Release      # 0 errores, 0 advertencias
dotnet run --project tests\RongoBoost.SelfTest -c Release
powershell -File build\build.ps1             # restore + build + SelfTest
powershell -File build\publish.ps1 -Runtime win-x64
```

Publicar self-contained necesita red la primera vez para los *runtime packs*; compilar y probar, no. Ver [docs/RELEASE.md](docs/RELEASE.md).

</details>

<details>
<summary><b>Estructura del repositorio</b></summary>

```text
RongoBoostApp/
├─ src/
│  ├─ RongoBoost.Core/        # net10.0 · motor, guardas y diagnósticos (sin UI)
│  └─ RongoBoost.App/         # net10.0-windows · WPF, MVVM y CLI
├─ tests/RongoBoost.SelfTest/ # net10.0 · 1026 comprobaciones, sin frameworks
├─ assets/                    # icono y material de marca
├─ docs/                      # arquitectura, seguridad, release, ADR y wiki
├─ build/                     # build.ps1 y publish.ps1
└─ .github/                   # CI, plantillas y CODEOWNERS
```

</details>

## Documentación

| | |
|---|---|
| [Arquitectura](docs/ARCHITECTURE.md) · [Seguridad](docs/SAFETY.md) · [Pruebas](docs/TESTING.md) | [Release](docs/RELEASE.md) · [Roadmap](docs/ROADMAP.md) · [ADR](docs/ADR/) |
| [Wiki](https://github.com/rongorus1/RongoBoostGaming/wiki) · [FAQ](docs/wiki/FAQ.md) | [Privacidad](PRIVACY.md) · [Contribuir](CONTRIBUTING.md) · [Soporte](SUPPORT.md) |

## Privacidad en una línea

**Sin telemetría y sin cuentas.** Solo se conecta a GitHub: para comprobar la versión (desactivable desde *Acerca de*) y, si tú lo pides, para descargar la actualización. Detalle en [PRIVACY.md](PRIVACY.md).

## Licencia

**MIT** · © 2026 Rongorus. Se ofrece «tal cual», sin garantías. Texto completo en [LICENSE](LICENSE).

RongoBoost no está afiliado ni respaldado por Microsoft, NVIDIA, AMD, Intel ni Realtek. Las marcas citadas pertenecen a sus titulares; ver [NOTICE.md](NOTICE.md).
