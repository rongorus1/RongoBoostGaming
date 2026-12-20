# Primeros pasos

Esta página explica cómo obtener, compilar y ejecutar RongoBoost, y cómo
hacer una primera pasada **sin borrar nada**.

## Descargar (sin compilar)

> La **1.10.0 está en desarrollo y no está publicada**. La última release
> publicada es la **1.9.1**; descarga siempre desde
> [Releases](https://github.com/rongorus1/RongoBoostGaming/releases/latest).

Descarga el ZIP portable de la última release publicada (1.9.1):

- `RongoBoost-1.9.1-win-x64-self-contained.zip`: no requiere instalar .NET.
- `RongoBoost-1.9.1-win-x64-framework-dependent-net10.zip`: requiere .NET 10 Desktop Runtime.

Descomprime y ejecuta **`RongoBoost.exe`** (el nombre del ejecutable publicado;
al compilar en desarrollo se genera `RongoBoost.App.exe`). La app arranca sin
administrador; pedirá UAC al limpiar. Si SmartScreen avisa, usa
«Más información → Ejecutar de todas formas».

## Requisitos

| Elemento | Mínimo |
| --- | --- |
| Sistema operativo | Windows 10 (1809 o superior) o Windows 11, 64 bits |
| SDK (solo para compilar) | [.NET SDK 10.0.4xx](https://dotnet.microsoft.com/download/dotnet/10.0) |
| PowerShell | 5.1 o superior |
| Editor (opcional) | Visual Studio 2022 17.8+ o VS Code con extensión de C# |
| Red | La app solo se conecta a GitHub para comprobar la versión (desactivable) y, si se pulsa «Actualizar», descargar la actualización; para compilar, solo para clonar y, si publicas self-contained, para los *runtime packs* |

No hace falta restaurar paquetes NuGet: el repositorio no declara fuentes y el
código no tiene dependencias externas.

Comprueba el SDK:

```powershell
dotnet --version
```

Debe empezar por `10.0.4`. `global.json` fija `10.0.100` con
`rollForward: latestFeature`, así que una versión superior de la misma banda
también sirve.

## Obtener el código

```powershell
git clone https://github.com/rongorus1/RongoBoostGaming.git RongoBoostApp
cd RongoBoostApp
```

Si no usas Git, descarga el ZIP del repositorio y descomprímelo en una carpeta
local. No ejecutes la aplicación desde una carpeta temporal o compartida.

## Compilar y probar

```powershell
dotnet build RongoBoost.sln -c Release
dotnet run --project tests\RongoBoost.SelfTest -c Release
```

El SelfTest debe terminar con `SELFTEST OK` y código de salida `0`. Cubre
**1026 comprobaciones** (incluidas 158 de Windows Update) de guardas, catálogo,
inventario, plan, limpieza, salud, diagnóstico, recomendaciones, perfiles,
«Listo para jugar», informe local y Windows Update, sin ejecutar comandos
reales.

Script todo en uno:

```powershell
powershell -File build\build.ps1
```

## Ejecutar la aplicación

```powershell
dotnet run --project src\RongoBoost.App -c Release
```

La ventana arranca **sin privilegios** (`asInvoker`). Es lo correcto: la
elevación se pide solo al ejecutar un plan.

También puedes compilar y abrir el ejecutable generado en desarrollo (el
publicado en `dist\` se llama `RongoBoost.exe`):

```powershell
dotnet build src\RongoBoost.App -c Release
.\src\RongoBoost.App\bin\Release\net10.0-windows\RongoBoost.App.exe
```

## Primera limpieza con `DryRun`

El objetivo de esta primera pasada es ver qué se mediría sin tocar el disco.

1. Abre la aplicación y entra en **Inicio**. Verás el resumen del equipo, la
   GPU, el espacio libre y los 44 grupos por nivel de riesgo. Es solo lectura.
2. Ve a **Limpiar**. La página analiza automáticamente; si ya había datos,
   pulsa **Analizar** para forzar un análisis nuevo.
3. Revisa la tabla. Cada fila muestra el grupo, su riesgo, el tamaño medido y el
   estado. Los grupos bloqueados (Trabajo) no se pueden marcar.
4. Deja la selección recomendada o usa **Ninguno** y marca solo grupos
   **Seguro**.
5. Comprueba que el interruptor de simulación está activo. El botón debe decir
   **Simular**.
6. Pulsa **Simular**. Si la app no está elevada, Windows pedirá UAC: el proceso
   elevado valida el plan y recorre las entradas, pero **no borra nada**.
7. Revisa el resultado por grupo: `Simulado`, `Omitido`, `En uso`, `Protegido` o
   `Error`. El espacio libre no cambia.
8. Entra en **Historial**: la pasada aparece marcada como simulación.

Solo después de revisar la simulación, y con una copia de seguridad, considera
una pasada real: desactiva la simulación (el botón pasa a **Limpiar**), revisa
otra vez la selección y confirma.

> **La limpieza real es irreversible.** Empieza por grupos Seguro y evita
> Importante hasta entender qué contiene cada carpeta.

## Dónde quedan los datos

| Ruta | Contenido | Se puede borrar |
| --- | --- | --- |
| `%LOCALAPPDATA%\RongoBoostApp\historial.csv` | Historial de pasadas | Sí, con la app cerrada |
| `%LOCALAPPDATA%\RongoBoostApp\logs\run_*.log` | Log por pasada | Sí |
| `%TEMP%\RongoBoostApp\plan-<guid>\` | Plan e informe temporales | La app los limpia al terminar |
| `%LOCALAPPDATA%\RongoBoostApp\cleaning-profiles.json` | Perfiles de limpieza propios | Sí, con la app cerrada |
| `%LOCALAPPDATA%\RongoBoostApp\health\` | Resultados JSON de Salud | Sí |
| `%LOCALAPPDATA%\RongoBoostApp\windows-update\` | Resultados y logs de reparación de Windows Update | Sí |
| `%LOCALAPPDATA%\RongoBoostApp\wallpaper.json` | Rutas del fondo aplicado y del anterior | Sí, con la app cerrada |
| `%LOCALAPPDATA%\RongoBoostApp\update\staging\` | ZIP y extracción de la actualización de la app | Sí, con la app cerrada |

No hay telemetría ni envío de datos. Ver [Privacy](Privacy.md).

## Publicar un ejecutable

Si quieres un único `.exe` para llevar a otro equipo:

```powershell
powershell -File build\publish.ps1 -Runtime win-x64
```

El resultado queda en `dist\`. La primera publicación self-contained necesita
red para los *runtime packs*. Detalle en [Build-and-Release](Build-and-Release.md).

## Desinstalar

La aplicación no se instala: no crea servicios, tareas programadas ni entradas
de registro. Para dejarlo todo limpio:

1. Cierra la aplicación.
2. Borra la carpeta donde compilaste o publicaste.
3. Borra `%LOCALAPPDATA%\RongoBoostApp` si no quieres conservar historial ni
   logs.

## Siguientes pasos

- [Architecture](Architecture.md): cómo encajan UI, plan y ejecutor.
- [Safety](Safety.md): qué se puede borrar y qué nunca.
- [Groups](Groups.md): los 44 grupos y su riesgo.
- [Troubleshooting](Troubleshooting.md): UAC, SmartScreen y bloqueos.
