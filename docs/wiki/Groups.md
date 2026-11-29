# Grupos de limpieza

El catálogo contiene **44 grupos**: 13 Seguro, 18 Medio, 3 Importante y 10
Trabajo. Los estados iniciales son 13 activados, 18 desactivados y 13
bloqueados. Los datos viven en
`src/RongoBoost.Core/Catalog/CleaningCatalog.cs` y cualquier cambio allí es un
cambio de comportamiento del producto.

## Cómo leer la tabla

- **Riesgo**: nivel fijo del grupo. Ver [Safety](Safety.md).
- **Defecto**: estado al abrir la página Limpiar (`On`, `Off` o `Bloqueado`).
- **Antigüedad**: edad mínima de los elementos para poder borrarse. Un guion
  significa que no hay filtro de edad.
- **Condición / protección**: detección de software, proceso que conviene
  cerrar, servicios implicados o exclusiones internas.

«Detección» significa que el grupo solo se mide si se encuentra el software
correspondiente. «Cerrar X» es un aviso: el motor omite lo que está en uso, no
cierra aplicaciones.

## Usuario

| # | Id | Nombre | Riesgo | Defecto | Antigüedad | Condición / protección |
| --- | --- | --- | --- | --- | --- | --- |
| 1 | `temp_usuario` | Temporales de usuario (%TEMP%) | Seguro | On | 7 días | Excluye `opencode`; no toca lo que está en uso |
| 2 | `d3d` | Caché de shaders DirectX (D3DSCache) | Seguro | On | — | Se regenera al abrir juegos |
| 3 | `gpu_nvidia` | Cachés NVIDIA (DX, GL y NV_Cache) | Seguro | On | — | Requiere NVIDIA |
| 4 | `nv_logs_user` | Registros de la app NVIDIA | Seguro | On | — | Requiere NVIDIA |
| 5 | `fortnite_logs` | Fortnite (registros) | Seguro | On | — | — |
| 6 | `ea_fc27` | EA SPORTS FC 27 (temporales) | Medio | Off | — | Se regeneran; el próximo arranque tarda más |
| 7 | `fortnite_crashes` | Fortnite (informes de fallo) | Medio | Off | — | Guarda el informe si el juego falló |
| 8 | `opencode` | OpenCode (restos de actualización) | Medio | Off | — | Patrón `update-*` e `installer.exe`; cerrar OpenCode |

## Sistema

| # | Id | Nombre | Riesgo | Defecto | Antigüedad | Condición / protección |
| --- | --- | --- | --- | --- | --- | --- |
| 9 | `cbs` | Registros de CBS | Medio | Off | — | Conserva `CBS.log` |
| 10 | `wu_download` | Descargas de Windows Update | Medio | Off | — | Servicios `wuauserv`, `bits`, `dosvc`; no usar con actualizaciones pendientes |
| 11 | `winreagent` | Restos de instalación ($WinREAgent) | Medio | Off | — | Solo el contenido; no con reinicio pendiente |
| 12 | `windows_temp` | Temporales del sistema (Windows\Temp) | Seguro | On | 7 días | Requiere elevación |
| 13 | `delivery_opt` | Optimización de entrega | Seguro | On | — | Caché de Delivery Optimization |
| 14 | `wer` | Informes de errores (WER) | Seguro | On | — | Cola, archivo y temporales |
| 15 | `windows_logs` | Registros viejos de Windows | Seguro | On | 30 días | DISM, MoSetup, WindowsUpdate, SIH y Panther |
| 16 | `dumps` | Volcados de memoria (DMP) | Medio | Off | — | `MEMORY.DMP`, `Minidump`, `LiveKernelReports` |
| 17 | `nv_uf` | NVIDIA UpdateFramework | Medio | Off | 2 días (instaladores) | Requiere NVIDIA; `post-processing`; `.exe`, `.7z`, `.zip`, `.cab` |
| 18 | `nv_logs_sys` | Registros de NVIDIA (sistema) | Seguro | On | — | Requiere NVIDIA |

## Aplicaciones

| # | Id | Nombre | Riesgo | Defecto | Antigüedad | Condición / protección |
| --- | --- | --- | --- | --- | --- | --- |
| 19 | `discord` | Caché de Discord | Seguro | On | — | Cerrar Discord |
| 20 | `steam` | Caché de Steam | Seguro | On | — | Cerrar Steam |
| 21 | `epic` | Caché web de Epic Games | Medio | Off | — | Solo carpetas `webcache*` |
| 22 | `navegadores` | Caché de navegadores | Seguro | On | — | Cerrar Brave/Chrome/Edge; no toca cookies, contraseñas ni sesiones |
| 23 | `miniaturas` | Caché de miniaturas e iconos | Medio | Off | — | Reinicia el Explorador |
| 24 | `papelera` | Papelera de reciclaje | Importante | Bloqueado | — | Solo medición; nunca se vacía por ruta |

## Trabajo (protegido, nunca se borra)

| # | Id | Nombre | Riesgo | Defecto | Antigüedad | Condición / protección |
| --- | --- | --- | --- | --- | --- | --- |
| 25 | `trabajo_vscode` | VS Code: ajustes, extensiones y estado | Trabajo | Bloqueado | — | Detección; incluye `Backups` y `workspaceStorage` |
| 26 | `trabajo_vs` | Visual Studio: ajustes, NuGet y MSBuild | Trabajo | Bloqueado | — | Detección; incluye carpetas `.vs` |
| 27 | `trabajo_jetbrains` | JetBrains: ajustes y opciones | Trabajo | Bloqueado | — | Detección |
| 28 | `trabajo_build` | Dependencias de desarrollo (.gradle, .m2, pnpm, .cargo) | Trabajo | Bloqueado | — | Detección; re-descargarlas cuesta tiempo y datos |
| 29 | `trabajo_python` | Python: entornos conda y paquetes | Trabajo | Bloqueado | — | Detección |
| 30 | `trabajo_ollama` | Modelos de Ollama | Trabajo | Bloqueado | — | Detección; modelos descargados |
| 31 | `trabajo_docker` | Docker y WSL (datos y distros) | Trabajo | Bloqueado | — | Detección; tampoco `\\wsl$` |
| 32 | `trabajo_adobe` | Adobe: ajustes, proyectos y autoguardados | Trabajo | Bloqueado | — | Detección; Premiere y After Effects |
| 33 | `trabajo_resolve` | DaVinci Resolve: bases de datos de proyecto | Trabajo | Bloqueado | — | Detección |
| 34 | `trabajo_ofimatica` | Office: autorecuperación y plantillas | Trabajo | Bloqueado | — | Detección; son documentos del usuario |

## Trabajo opcional (cachés reconstruibles, riesgo Medio)

| # | Id | Nombre | Riesgo | Defecto | Antigüedad | Condición / protección |
| --- | --- | --- | --- | --- | --- | --- |
| 35 | `op_vscode` | VS Code: caché y registros | Medio | Off | — | Detección; cerrar VS Code; no toca `User`, `workspaceStorage` ni `Backups` |
| 36 | `op_jetbrains` | JetBrains: cachés de índices | Medio | Off | — | Detección; cerrar IDE; reindexa al abrir |
| 37 | `op_pip` | pip: caché de paquetes | Medio | Off | — | Detección de Python; se re-descarga |
| 38 | `op_npm` | npm: caché de paquetes | Medio | Off | — | Detección de Node; se re-descarga |
| 39 | `op_nuget` | NuGet: caché http | Medio | Off | — | Detección de Visual Studio; **no** toca `.nuget\packages` |
| 40 | `op_adobe_media` | Adobe: Media Cache | Medio | Off | — | Detección; cerrar aplicaciones; re-conformar puede tardar horas |
| 41 | `op_resolve` | DaVinci Resolve: CacheClip | Medio | Off | — | Detección; cerrar Resolve; se regenera |
| 42 | `op_capcut` | CapCut: caché | Medio | Off | — | Detección; cerrar CapCut; no toca proyectos |

## Solo limpieza profunda (Avanzado)

| # | Id | Nombre | Riesgo | Defecto | Antigüedad | Condición / protección |
| --- | --- | --- | --- | --- | --- | --- |
| 43 | `windows_old` | Windows.old | Importante | Bloqueado | — | Solo Avanzado; vacía el contenido y conserva la carpeta; `takeown` opcional; pierdes la vuelta atrás |
| 44 | `dism` | Componentes viejos de Windows (DISM) | Importante | Bloqueado | — | Solo Avanzado; 10-30 min; no se puede cancelar |

## Protecciones transversales

- **Trabajo** se rechaza en `PlanValidator` aunque el plan diga
  `AllowProtected = true`.
- **Importante** exige `AllowProtected = true` y confirmación escrita en la UI.
- **Edad mínima** se comprueba con la fecha de modificación; los elementos más
  recientes no entran en el plan.
- **Exclusiones** como `CBS.log` u `opencode` se aplican durante el escaneo y
  durante el borrado.
- **Servicios**: solo `wu_download` declara servicios, y solo se paran si el
  grupo se ejecuta en modo real.
- **Reparse points**: cualquier entrada que sea o cruce un enlace se omite.

Los detalles de rutas exactas están en el catálogo y en
[docs/SAFETY.md](https://github.com/rongorus1/RongoBoostGaming/blob/main/docs/SAFETY.md).
