# ADR 0004 — Entradas por grupo, estados de tres valores y raíces por contenido

- **Estado:** Aceptada
- **Fecha:** 2026-11-29
- **Decisores:** Mantenedor del proyecto
- **Sustituye parcialmente:** el modelo de `GroupDefinition` de T3

## Contexto

El catálogo de T3 se portó del script `Limpiar-PC.ps1` aplanando cada grupo en
una sola forma de actuar (`Kind`) y una lista de rutas (`Paths`). Ese modelo no
representa lo que el script sí distingue: un grupo puede mezclar carpetas cuyo
contenido se borra, carpetas que se borran enteras, archivos concretos con
filtro y búsquedas de carpetas por nombre. La revisión de T3 detectó estas
discrepancias:

| Grupo | Qué hace el script | Qué decía el modelo de T3 |
| --- | --- | --- |
| `opencode` | Borra la carpeta que casa con `ai.opencode.desktop.update-*` y, aparte, solo `installer.exe` dentro de `@opencodedesktop-updater` | Un `Pattern` con dos rutas; el filtro `installer.exe` se perdía |
| `dumps` | Borra `MEMORY.DMP` como archivo y el **contenido** de `Minidump` y `LiveKernelReports` | Un `File` con tres rutas |
| `nv_uf` | Busca la carpeta `post-processing` en todo el árbol y borra `*.exe/*.7z/*.zip/*.cab` con más de `-DiasNvidia` días | Un `Pattern` sin filtros ni antigüedad |
| `trabajo_vscode` | `Code\User` por contenido; `.vscode\extensions`, `workspaceStorage` y `Backups` enteros | Todo `FolderContents` |
| `trabajo_vs` | `VisualStudio\*` entero; `.nuget\packages` y `MSBuild` enteros | Todo `Pattern` |
| `trabajo_docker` | `Docker\wsl` entero; `Packages\*WSL*` entero | Todo `FolderPath` |

Además:

- `miniaturas` solo debía tocar `thumbcache_*.db` e `iconcache_*.db`, pero el
  modelo no tenía filtros.
- `wu_download` no declaraba los servicios `wuauserv`, `bits` y `dosvc`.
- `DefaultEnabled` era un booleano: no distinguía "desactivado" de "bloqueado".
- `windows_old` y `winreagent` se marcaban como "borra la raíz entera", lo que
  contradice la regla inmutable de [SAFETY.md](../SAFETY.md): **nunca se borra
  una raíz permitida**, solo su contenido.

## Decisión

### 1. Entradas por grupo

`GroupDefinition` pasa a declarar `Entries`, una lista de `GroupEntry`:

```csharp
public sealed record GroupEntry
{
    public required string Path { get; init; }
    public GroupKind Kind { get; init; } = GroupKind.FolderContents;
    public IReadOnlyList<string> Excludes { get; init; } = Array.Empty<string>();
    public int MinAgeDays { get; init; }
    public bool Recursive { get; init; }
    public string? Filter { get; init; }
    public string? Note { get; init; }
}
```

- **`Entries` es la única fuente de rutas.** `Paths` se conserva como vista
  derivada de solo lectura (`Entries.Select(e => e.Path)`) para los
  consumidores que solo necesitan rutas; no se asigna.
- La antigüedad mínima y las exclusiones viven en cada entrada: un grupo puede
  exigir 30 días en unos registros y 0 en otros, o conservar un archivo solo en
  una de sus carpetas.
- `GroupDefinition.Kind` se mantiene: es el modo de los grupos sin entradas
  (`papelera` → `RecycleBin`, `dism` → `DeepComponent`) y, en los grupos con
  entradas, un resumen de la primera para la interfaz. La ejecución usa
  siempre `GroupEntry.Kind`.

### 2. `GroupKind.SearchDirectory`

Nuevo modo para `I-BuscaDir`: recorre el subárbol de `Path` y trata enteras las
carpetas cuyo nombre coincide con `Filter` (caso real: `post-processing` de
NVIDIA UpdateFramework).

### 3. `Recursive`

`GroupEntry.Recursive` (por defecto `false`) evita perder `I-Arch -Recurse`:

- `File`: el `Filter` se busca recursivamente bajo `Path`.
- `Pattern`: el glob de `Path` puede atravesar separadores; por defecto `*`
  casa con **un solo segmento** (equivalente a `I-DirPat` sin recursión).
- `SearchDirectory`: busca el nombre en todo el subárbol; se marca para
  dejarlo explícito.
- Resto de modos: sin efecto.

### 4. Estados de tres valores

`DefaultEnabled` se sustituye por `DefaultState`:

| Valor | Grupos | Significado |
| --- | --- | --- |
| `On` | 13 (riesgo Seguro) | Marcado al abrir la selección |
| `Off` | 18 (riesgo Medio) | Desactivado; el usuario lo activa |
| `Blocked` | 13 (Importante y Trabajo) | Nunca en una selección automática |

Se conserva `DefaultEnabled => DefaultState == On` como vista calculada para no
romper a los consumidores que solo distinguen marcado/no marcado.

### 5. Raíces por contenido

`DeletesWholeRoot` queda como **metadato informativo** para la interfaz. No
habilita borrar la raíz: `winreagent` y `windows_old` declaran una entrada
`FolderContents` que apunta a la raíz y el motor borra su contenido, conservando
la carpeta. `PathGuard` sigue rechazando `IsSafeToDelete` sobre una raíz
permitida, y el SelfTest lo comprueba.

### 6. Servicios

`GroupDefinition.Services` declara los servicios que hay que parar antes de
tocar el grupo. Solo `wu_download` los usa: `wuauserv`, `bits`, `dosvc`.

### 7. Grupos migrados

| Grupo | Entradas (`Kind` · ruta · filtro/edad) |
| --- | --- |
| `opencode` | `Pattern` · `Programs\ai.opencode.desktop.update-*`; `File` · `@opencodedesktop-updater` · `installer.exe` |
| `dumps` | `File` · `MEMORY.DMP`; `FolderContents` · `Minidump`; `FolderContents` · `LiveKernelReports` |
| `nv_uf` | `SearchDirectory` · `UpdateFramework` · `post-processing` (recursivo); `File` · `UpdateFramework` · `*.exe`, `*.7z`, `*.zip`, `*.cab`, 2 días, recursivo |
| `trabajo_vscode` | `FolderContents` · `Code\User`; `FolderPath` · `.vscode\extensions`; `FolderPath` · `workspaceStorage`; `FolderPath` · `Backups` |
| `trabajo_vs` | `Pattern` · `Microsoft\VisualStudio\*`; `FolderPath` · `.nuget\packages`; `FolderPath` · `MSBuild` |
| `trabajo_docker` | `FolderPath` · `Docker\wsl`; `Pattern` · `Packages\*WSL*` |

`miniaturas` pasa a dos entradas `File` (`thumbcache_*.db`, `iconcache_*.db`).

## Consecuencias

**Positivas**

- El catálogo conserva la semántica del script: filtros, antigüedades,
  exclusiones y mezcla de modos ya no se pierden.
- Un grupo no puede "borrar la raíz" por accidente: la decisión de borrar
  contenido es explícita en el `Kind` de la entrada.
- `Blocked` hace visible en el modelo la política de Trabajo, en vez de
  confundirla con "desactivado".
- Los servicios quedan declarados junto al grupo, no en el motor.

**Negativas**

- `GroupDefinition` y el catálogo son más largos; cada grupo ejecutable debe
  declarar al menos una entrada (el SelfTest lo exige).
- La interfaz tendrá que leer `Entries` cuando quiera mostrar el detalle; el
  `Kind` del grupo ya no describe por sí solo toda la operación.
- `Paths` asigna un array en cada acceso. Con 44 grupos y listas cortas es
  irrelevante; si se convierte en un punto caliente, se cacheará.

**Neutras**

- El nombre del tipo es `GroupDefaultState`, no `DefaultState`, para evitar la
  colisión en C# entre un tipo y la propiedad homónima `DefaultState`.
- `Recursive` no cambia la seguridad: cada elemento se sigue validando con
  `PathGuard` antes de tocarse.

## Cómo verificar el cumplimiento

```powershell
dotnet build RongoBoost.sln -c Release -warnaserror
dotnet run --project tests\RongoBoost.SelfTest -c Release
```

El SelfTest debe imprimir `SELFTEST OK`, devolver 0 y comprobar, entre otras
cosas: 44 grupos con reparto 13/18/3/10, estados 13 `On` / 18 `Off` /
13 `Blocked`, entradas en todos los grupos ejecutables, `Kind` válido por
entrada, `PathGuard` por entrada, raíces marcadas con entrada `FolderContents`,
filtros de `miniaturas`/`opencode`/`nv_uf` y servicios de `wu_download`.

## Referencias

- [SAFETY.md](../SAFETY.md) — reglas inmutables (no se borra una raíz permitida)
- [ARCHITECTURE.md](../ARCHITECTURE.md) — capas y modelos
- [ADR 0002](0002-elevacion-por-plan.md) — el plan es el contrato
- `src/RongoBoost.Core/Models/GroupEntry.cs`, `GroupDefinition.cs`
- `src/RongoBoost.Core/Catalog/CleaningCatalog.cs`
