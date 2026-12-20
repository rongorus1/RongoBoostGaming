# Arquitectura

> Estado: v1.10.0 **en desarrollo (no publicada)**; la última release publicada
> es la 1.9.1. La interfaz de Windows Update y del informe diagnóstico está
> integrada en la app, pendiente de validación manual (no se ha lanzado la GUI).

RongoBoost se divide en tres proyectos con una frontera estricta entre
**decidir** (interfaz y plan) y **ejecutar** (proceso elevado). Esta página es un
resumen; el detalle vive en
[docs/ARCHITECTURE.md](https://github.com/rongorus1/RongoBoostGaming/blob/main/docs/ARCHITECTURE.md)
y en los [ADR](https://github.com/rongorus1/RongoBoostGaming/tree/main/docs/ADR).

## Capas

```text
┌───────────────────────────────────────────────────────────────┐
│ RongoBoost.App  (net10.0-windows, WPF)                         │
│  Inicio · Limpiar · Salud · Diagnóstico · Recomendaciones     │
│  Avanzado · Historial · Ajustes · Acerca de                   │
│  MVVM propio, navegación, confirmación del usuario            │
│  CLI: --execute-plan, --health, --wu-repair, --check-updates  │
│  Manifiesto: asInvoker (nunca se eleva a sí misma)            │
└───────────────┬───────────────────────────────────────────────┘
                │ referencia de proyecto
┌───────────────▼───────────────────────────────────────────────┐
│ RongoBoost.Core  (net10.0, sin dependencias)                   │
│  Catalog    · 44 grupos como datos tipados                    │
│  Safety     · PathGuard: raíces, vetos, reparse points        │
│  Services   · escáner, limpieza, plan, validador, ejecutor,   │
│               historial, logs, DISM, servicios, elevación     │
│  Diagnostics· captura compartida y diagnóstico por hardware   │
│  Settings   · ajustes y perfiles de limpieza                  │
│  Recommendations · hechos, reglas y «Listo para jugar»        │
│  Reporting  · informe diagnóstico local HTML + JSON           │
│  WindowsUpdate · diagnóstico y reparación de Windows Update   │
│  Models     · plan, resultados, entorno                       │
└───────────────┬───────────────────────────────────────────────┘
                │ plan JSON con IDs en %TEMP%\RongoBoostApp
┌───────────────▼───────────────────────────────────────────────┐
│ Proceso elevado: el MISMO ejecutable en modo CLI              │
│  --execute-plan "<plan>" --result "<informe>"                 │
│  [--deep-dism] [--takeown]                                    │
│  Revalida PlanValidator + PathGuard y aplica el plan          │
│  --health <id> --result <json>                                │
│  --wu-repair <id> --result <guid.json> [--log] [--dry-run]    │
└───────────────────────────────────────────────────────────────┘

RongoBoost.SelfTest (net10.0, consola) → referencia Core
  1026 comprobaciones (158 de Windows Update); imprime SELFTEST OK y devuelve 0.
```

`App` referencia `Core`; `SelfTest` referencia `Core`; `Core` no referencia a
nadie y no conoce WPF.

## Componentes principales de Core

| Componente | Responsabilidad |
| --- | --- |
| `Catalog/CleaningCatalog` | Los 44 grupos con Id, riesgo, estado por defecto, entradas, exclusiones, antigüedad, filtros y condiciones. No borra. |
| `Safety/PathGuard` | Normaliza rutas, comprueba contención por segmento, veta prefijos y rechaza *reparse points*. |
| `Services/InventoryScanner` | Mide entradas y devuelve tamaños, ejemplos y motivos de omisión. Solo lectura. |
| `Services/Cleaner` | Borra una entrada aplicando guardas, exclusiones y edad mínima; omite lo que está en uso. |
| `Models/CleanPlan` + `PlanSerializer` | Contrato del plan en JSON estricto (64 KB máximo). |
| `Services/PlanValidator` | Valida versión, antigüedad (15 min), IDs, duplicados, límite (200), Trabajo vetado e Importante condicionado. |
| `Services/PlanExecutor` | Aplica el plan, escribe log, historial y el informe JSON. |
| `Services/ElevationLauncher` | Lanza el ejecutor con `runas` y los argumentos del plan. |
| `Services/ServiceControl` | Para y arranca servicios de Windows con `sc.exe` para Windows Update. |
| `Services/DeepCleanService` | DISM y preparación de `Windows.old` con `takeown` + `icacls`. |
| `Services/HistoryStore` / `RunLog` | Historial CSV y log por pasada en `%LOCALAPPDATA%\RongoBoostApp`. |
| `Services/EnvironmentProbe` | Equipo, GPU, espacio, apps abiertas y reinicio pendiente, con degradación segura. |
| `Diagnostics/SharedDiagnosticsCapture` + `Recommendations` | `SharedCaptureSession` cachea diagnóstico y hechos por sesión; Inicio, Diagnóstico y Recomendaciones no repiten `pnputil`/`dotnet` sin un refresco explícito. |
| `Recommendations/ReadinessEvaluator` | «Listo para jugar»: 6 comprobaciones en Correcto / Revisar / Sin datos, sin puntuación; un dato ausente no se asume correcto. |
| `Settings/CleaningProfile*` | Perfiles integrados y propios (`cleaning-profiles.json`); el resolvedor omite desconocidos/protegidos y las guardas del plan no cambian. |
| `Reporting/DiagnosticReport*` | Informe local HTML + JSON `schemaVersion: 1`; vista previa en memoria, redacción por defecto y guardado explícito y atómico. |
| `WindowsUpdate/*` | Diagnóstico de solo lectura (eventos 19/20/43, `ReportingEvents.log`, CBS/CSI), prerrequisitos, planner en escalera, respaldo/restauración `.old-`/`.replaced-`, ejecutor con DryRun, coordinador con confirmación por paso y CLI `--wu-repair` con lista blanca. |

## Flujo de una limpieza

```text
Usuario abre la app (sin privilegios)
        │
        ▼
Analizar: InventoryScanner mide cada grupo y calcula tamaños
        │
        ▼
Seleccionar: el usuario marca grupos; los bloqueados no se pueden marcar
        │
        ▼
Construir plan: IDs + DryRun + AllowProtected + CreatedUtc
        │
        ├── PlanValidator rechaza el plan entero si algo no cuadra
        │
        ▼
Escribir plan en %TEMP%\RongoBoostApp\plan-<guid>\plan.json
        │
        ▼
¿La app está elevada?
   │ sí                                  │ no
   ▼                                     ▼
PlanExecutor en el mismo proceso     UAC + proceso elevado con
                                     --execute-plan / --result
        │                                     │
        └──────────────┬──────────────────────┘
                       ▼
PlanExecutor: revalida plan, reconstruye grupos desde el catálogo,
revalida cada ruta con PathGuard y aplica
                       │
                       ▼
Informe JSON + log por pasada + fila de historial (la añade la UI)
```

Puntos clave:

- El plan **no contiene rutas**: solo IDs del catálogo. El ejecutor reconstruye
  las entradas y no puede recibir una ruta de borrado por línea de comandos.
- Un plan con una sola entrada inválida se rechaza completo. No hay ejecución
  parcial.
- La UI mide el espacio libre antes y después y añade la fila del historial,
  también cuando la pasada la hizo el proceso elevado.
- En simulación el ejecutor recorre y valida, pero no borra ni ejecuta DISM ni
  takeown.

## Contrato del plan

```jsonc
{
  "version": 1,
  "createdUtc": "2026-11-29T10:00:00Z",
  "dryRun": true,
  "allowProtected": false,
  "groupIds": ["temp_usuario", "d3d", "windows_temp"]
}
```

Reglas:

| Regla | Valor |
| --- | --- |
| Versión de esquema | `1`; otra versión se rechaza |
| Tamaño máximo | 64 KB |
| Antigüedad máxima | 15 minutos |
| IDs | Deben existir en el catálogo y no repetirse |
| Máximo de grupos | 200 |
| `AllowProtected` | Obligatorio para grupos Importante |
| Trabajo | Vetado siempre, incluso con `AllowProtected` |
| Miembros desconocidos | Rechazados (`UnmappedMemberHandling = Disallow`) |

## Elevación

1. La interfaz se ejecuta con `asInvoker`.
2. Al confirmar, escribe el plan en una carpeta temporal del usuario.
3. Lanza el mismo ejecutable con el verbo `runas`:
   `--execute-plan "<plan>" --result "<informe>"`.
4. El proceso elevado valida el plan y cada ruta; escribe el informe JSON.
5. Códigos de salida: `0` correcto (el informe existe), `2` plan o argumentos
   inválidos, `3` error inesperado.
6. Si se cancela el UAC, no se ejecuta nada y la UI lo informa.

La UI espera el informe con sondeo de 1 s y un mínimo de 45 minutos (o el timeout de DISM + 10). DISM puede
tardar hasta 30: una limpieza DISM muy larga puede agotar la espera de la UI
aunque el proceso elevado siga trabajando; el log y el historial conservan el
desenlace.

## Fase profunda

Solo para grupos **Importante** y solo con `AllowProtected = true`:

- `windows_old`: vacía el contenido de `C:\Windows.old` conservando la carpeta
  raíz; opcionalmente toma propiedad con `takeown` + `icacls` antes de borrar.
- `dism`: ejecuta `dism.exe /Online /Cleanup-Image /StartComponentCleanup`.
  Tarda entre 10 y 30 minutos, no se puede cancelar y no se ejecuta en
  simulación.

En la página Avanzado, el modo real exige escribir exactamente `BORRAR`.

## Funciones de la versión 1.10.0 (en desarrollo)

- **Salud:** `HealthHostIdentity` acepta `RongoBoost.exe` (publicado) y
  `RongoBoost.App.exe` (desarrollo); otros anfitriones se rechazan sin UAC.
- **Perfiles de limpieza:** Esencial, Gaming, Streaming y Personalizado, más
  perfiles propios guardados en `%LOCALAPPDATA%\RongoBoostApp\cleaning-profiles.json`
  (esquema 1, máximo 20, hasta 64 Ids). Un perfil solo marca filas; no analiza,
  no ejecuta y no relaja `DryRun`, `AllowProtected`, `PlanValidator` ni el veto
  de Trabajo.
- **Antigüedad de drivers:** 365 días para la sugerencia de frescura de
  Recomendaciones y 1095 días para la revisión de Diagnóstico/«Listo para
  jugar»; criterios separados que no afirman que exista una versión nueva.
- **Informe diagnóstico:** `DiagnosticReportExporter` produce una vista previa
  HTML + JSON en memoria y solo escribe en el destino elegido; por defecto
  redacta equipo, usuario y rutas personales. No usa la red; la UI está
  integrada en Diagnóstico, pendiente de validación manual.
- **Windows Update:** el Core lee eventos 19/20/43 y `ReportingEvents.log`,
  clasifica sin datos/sin fallos/puntual/crónico, traduce 8 errores, reúne
  evidencia CBS/CSI, evalúa 6 prerrequisitos y construye un plan en escalera con
  lista blanca de pasos. El paso seguro renombra con respaldo `.old-<fecha>` y
  restaura conservando `.replaced-<fecha>`; DISM/SFC reutilizan Salud; cada paso
  exige confirmación y UAC. Sin descargas, políticas ni edición del registro de
  Windows Update. El CLI y el almacén rechazan *reparse points* (raíz, padres y
  cadena de resultado/log) antes de cualquier efecto y revalidan en cada
  frontera; `Load`/`Save` también. Es una contención estática más revalidación,
  no una apertura atómica: queda TOCTOU residual ante un atacante concurrente
  que intercambie rutas. La UI está integrada en Diagnóstico, pendiente de
  validación manual.

## Red y dependencias

- El único cliente HTTP está en `Core/Updates` y solo habla con GitHub: consulta
  la versión (desactivable desde Acerca de) y, si el usuario pulsa «Actualizar»,
  descarga el ZIP de la actualización. No hay telemetría, sockets ni otro
  destino; la reparación de Windows Update no usa la red.
- No hay paquetes NuGet: `NuGet.config` no declara fuentes.
- Las llamadas nativas (SMBIOS, DXGI, `IsUserAnAdmin`) están encapsuladas y
  degradan a un valor de reserva si fallan.

Ver [Safety](Safety.md) para las reglas que ninguna capa puede saltarse.
