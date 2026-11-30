# Seguridad de las operaciones (SAFETY)

> Estado: estas reglas son el **objetivo de diseño** de v1. El motor de limpieza
> está planificado; todavía no hay código que borre archivos. Este documento es
> la especificación que debe cumplir cualquier implementación futura.

Borrar archivos es irreversible y, en esta aplicación, ocurre con privilegios
elevados. Por eso las reglas de este documento son **inmutables**: no se
negocian en un PR, no se relajan con banderas de configuración y no dependen de
lo que pida un plan. Si una regla impide una función, la función no se hace.

## Niveles de riesgo

Cada categoría de limpieza tiene un nivel fijo. El usuario ve el nivel antes de
seleccionar y la interfaz exige confirmación adicional a partir de "Medio".

| Nivel | Qué incluye | Confirmación | Valor por defecto |
| --- | --- | --- | --- |
| **Seguro** | Residuos que el sistema regenera sin pérdida: temporales del usuario (`%TEMP%`), caché de la propia app, logs de la app, miniaturas, caché de shaders. | Simple | Preseleccionado |
| **Medio** | Cachés que se reconstruyen pero ralentizan la próxima ejecución: caché de navegadores, instaladores descargados por otros programas, temporales del sistema (`C:\Windows\Temp`, requiere elevación), informes de errores. | Diálogo de confirmación | Deseleccionado |
| **Importante** | Datos que el usuario puede echar en falta: papelera de reciclaje, descargas, puntos de restauración, cachés de launchers. | Confirmación con lista de elementos y aviso explícito | Deseleccionado |
| **Trabajo** | Contenido que puede ser trabajo del usuario o partidas guardadas (proyectos, archivos de guardado, capturas). | Selección manual ítem por ítem + copia de seguridad sugerida | Bloqueado por defecto |

Reglas:

- Ningún nivel "Importante" o superior se ejecuta sin que el usuario haya visto
  la lista de rutas afectadas.
- "Trabajo" nunca se incluye en una selección automática ni en "limpiar todo".
- Un elemento de nivel superior no puede degradarse a un nivel inferior por
  configuración.

## Raíces permitidas

Solo se puede operar dentro de estas raíces (lista cerrada, ampliable solo con
un ADR):

| Raíz | Resolución | Notas |
| --- | --- | --- |
| `UserTemp` | `%TEMP%` | Raíz principal de "Seguro". |
| `LocalAppDataTemp` | `%LOCALAPPDATA%\Temp` | Puede coincidir con `%TEMP%`; se deduplica. |
| `WindowsTemp` | `%WINDIR%\Temp` | Solo con elevación; nivel Medio. |
| `RongoAppData` | `%LOCALAPPDATA%\RongoBoostApp` | Logs, historial e informes propios. |
| `GameFolder:<id>` | Carpeta elegida explícitamente por el usuario | Debe estar fuera de rutas vetadas; se guarda con su ruta canónica. |
| `LauncherCache:<id>` | Caché de launcher detectada | Solo categorías conocidas y con nivel asignado. |

Además de esas raíces conceptuales, `PathGuard.CreateDefault()` declara las
carpetas especiales de Windows: `%LOCALAPPDATA%`, `%APPDATA%`, `%ProgramData%`,
`%ProgramFiles%`, `%ProgramFiles(x86)%`, `Windows.old`, `$WinREAgent` y las dos
ubicaciones de Steam. **`C:\Program Files` y `C:\Program Files (x86)` son raíces
permitidas** porque la caché de Steam vive allí; el catálogo solo declara rutas
de Steam dentro de ellas.

Una ruta es válida si, **después de normalizarse**, está contenida en una raíz
permitida con separador de directorio de por medio (`C:\Temp\x` no contiene
`C:\Temp2`). La comparación es por ruta canónica, no por texto.

## Prefijos vetados

Se rechaza cualquier ruta que esté dentro de (o sea igual a):

```text
C:\                     (raíz de unidad)
C:\Windows\             (excepto C:\Windows\Temp, raíz propia y explícita)
C:\Windows\System32\
C:\Windows\SysWOW64\
C:\Windows\WinSxS\
C:\Windows\Installer\
C:\ProgramData\          (salvo subcarpetas de caché incluidas por ADR)
C:\ProgramData\Microsoft\Windows Defender\
C:\Users\                (perfil: solo lo declarado por el catálogo bajo %LOCALAPPDATA% y %APPDATA%; carpetas personales vetadas aparte)
C:\Users\<usuario>\Documents\
C:\Users\<usuario>\Desktop\
C:\Users\<usuario>\Pictures\
C:\Users\<usuario>\Videos\
C:\Users\<usuario>\Music\
C:\Users\<usuario>\Downloads\   (solo nivel Importante y con confirmación explícita)
C:\Recovery\
C:\Boot\
C:\System Volume Information\
C:\$Recycle.Bin\        (la papelera se vacía por API, no por ruta)
C:\PerfLogs\
C:\EFI\  ·  \\?\ ·  \\.\  ·  \\servidor\recurso
```

`C:\Program Files` y `C:\Program Files (x86)` **no** son prefijos vetados: son
raíces permitidas porque la caché de Steam se declara allí. Eso no habilita a
borrar programas: solo se ejecutan las rutas que el catálogo declara
(`Steam\htmlcache` y `Steam\appcache\httpcache`). Las carpetas personales,
`System32`, `SysWOW64`, `WinSxS`, `Windows\Installer` y Windows Defender siguen
vetados.

También se rechazan:

- Rutas con `..` sin normalizar, rutas relativas y rutas que empiecen por `\`.
- Rutas UNC (`\\servidor\...`) y de dispositivo (`\\.\...`, `\\?\...`).
- Nombres de archivo reservados de Win32 (`CON`, `PRN`, `AUX`, `NUL`, `COM1`…).
- Rutas con puntos o espacios finales en un componente (Win32 los recorta y la
  comparación se rompe).

## Reparse points

Un *reparse point* (junction, symlink, mount point, OneDrive placeholder) puede
apuntar fuera de la raíz permitida y convertir un borrado "seguro" en un
borrado arbitrario.

Reglas:

1. **No se atraviesan.** Al recorrer, un directorio con atributo
   `ReparsePoint` se omite y se informa; no se sigue.
2. **No se borra el propio reparse point** salvo que la categoría lo declare
   explícitamente (v1: nunca).
3. **No se resuelve** la ruta final para "ver a dónde va": se rechaza.
4. Cada ruta del plan se comprueba **componente a componente** desde la raíz
   permitida; si cualquier componente intermedio es un reparse point, se
   rechaza.
5. Justo antes de borrar, se vuelve a comprobar el tipo de entrada; si cambió,
   se omite y se reporta (mitigación de TOCTOU).

## Reglas inmutables

Estas reglas no admiten excepción, ni parámetro, ni "modo avanzado":

1. Nunca se opera fuera de una raíz permitida.
2. Nunca se borra una raíz permitida, ni su carpeta padre.
3. Nunca se sigue un reparse point.
4. Nunca se borra sin un plan aprobado por el usuario y validado por el
   ejecutor.
5. Un plan con una sola entrada inválida se rechaza **completo**; no hay
   ejecución parcial.
6. La interfaz nunca se ejecuta elevada.
7. El ejecutor no acepta rutas de borrado por línea de comandos.
8. No se borran archivos bloqueados a la fuerza; se omiten y se informan.
9. No se borra nada que esté fuera del volumen de la raíz del plan (sin saltos
   entre unidades).
10. Toda operación queda registrada en un log local con resultado por elemento.
11. Sin descargas: el ejecutor no descarga ni valida nada en línea. La
    comprobación de versión vive en el proceso no elevado y es desactivable.
12. Cualquier nueva categoría o raíz requiere revisión de seguridad y un ADR.

## Comprobaciones antes de borrar (por elemento)

```text
[ ] Ruta absoluta y normalizada
[ ] Contenida en una raíz permitida (comparación canónica)
[ ] Fuera de todo prefijo vetado
[ ] Ningún componente es reparse point
[ ] Tipo de entrada coincide con el plan (archivo/directorio)
[ ] Tamaño dentro de la tolerancia esperada (si difiere mucho, omitir)
[ ] No es la raíz ni un ancestro de la raíz
[ ] No está en uso (si lo está: omitir)
```

## Señales de alarma en revisión de código

Un PR que haga cualquiera de estas cosas debe rechazarse:

- Llamar a `Directory.Delete(path, true)` con una ruta que venga de fuera del
  modelo del plan.
- Usar `Path.GetFullPath` como única validación de contención.
- Comparar rutas con `StartsWith` sin separador ni normalización.
- Resolver `FileAttributes.ReparsePoint` solo en el primer nivel.
- Añadir `Process.Start` con `runas` fuera del ejecutor.
- Introducir una dependencia externa o cualquier cliente HTTP.
