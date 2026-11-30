# Arquitectura

Rongo Gaming Boost se divide en tres proyectos con una frontera estricta entre
**decidir** (interfaz y plan) y **ejecutar** (proceso elevado). Esta página es un
resumen; el detalle vive en
[docs/ARCHITECTURE.md](https://github.com/rongorus1/RongoBoostGaming/blob/main/docs/ARCHITECTURE.md)
y en los [ADR](https://github.com/rongorus1/RongoBoostGaming/tree/main/docs/ADR).

## Capas

```text
┌───────────────────────────────────────────────────────────────┐
│ RongoBoost.App  (net8.0-windows, WPF)                         │
│  Inicio · Limpiar · Avanzado · Historial · Acerca de          │
│  MVVM propio, navegación, confirmación del usuario            │
│  Manifiesto: asInvoker (nunca se eleva a sí misma)            │
└───────────────┬───────────────────────────────────────────────┘
                │ referencia de proyecto
┌───────────────▼───────────────────────────────────────────────┐
│ RongoBoost.Core  (net8.0, sin dependencias)                   │
│  Catalog    · 44 grupos como datos tipados                    │
│  Safety     · PathGuard: raíces, vetos, reparse points        │
│  Services   · escáner, limpieza, plan, validador, ejecutor,   │
│               historial, logs, DISM, servicios, elevación     │
│  Models     · plan, resultados, entorno                       │
└───────────────┬───────────────────────────────────────────────┘
                │ plan JSON con IDs en %TEMP%\RongoBoostApp
┌───────────────▼───────────────────────────────────────────────┐
│ Proceso elevado: el MISMO ejecutable en modo CLI              │
│  --execute-plan "<plan>" --result "<informe>"                 │
│  [--deep-dism] [--takeown]                                    │
│  Revalida PlanValidator + PathGuard y aplica el plan          │
└───────────────────────────────────────────────────────────────┘

RongoBoost.SelfTest (net8.0, consola) → referencia Core
  Más de 330 comprobaciones; imprime SELFTEST OK y devuelve 0.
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

## Una sola conexión y sin dependencias

- El único cliente HTTP está en `Core/Updates` y solo consulta la API pública de
  GitHub para comprobar la versión; se desactiva desde Acerca de. No hay sockets
  ni actualizador automático.
- No hay paquetes NuGet: `NuGet.config` no declara fuentes.
- Las llamadas nativas (SMBIOS, DXGI, `IsUserAnAdmin`) están encapsuladas y
  degradan a un valor de reserva si fallan.

Ver [Safety](Safety.md) para las reglas que ninguna capa puede saltarse.
