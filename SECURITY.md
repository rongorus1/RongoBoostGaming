# Política de seguridad

## Versiones soportadas

| Versión | Estado | Soporte de seguridad |
| --- | --- | --- |
| 1.9.x | Publicada | Sí; solo la última menor recibe correcciones |
| < 1.9 | No soportada | No |

La última release es **1.9.1**. Solo la última versión menor recibe correcciones
de seguridad; las anteriores se consideran no soportadas. No hay programa de
recompensas económicas.

## Reportar una vulnerabilidad

**No abras un issue público** para problemas de seguridad.

Usa el aviso privado del repositorio:

<https://github.com/rongorus1/RongoBoostGaming/security/advisories/new>

(*Security* → *Report a vulnerability*). Si ese canal no está disponible,
contacta con el mantenedor por el medio privado indicado en el repositorio.

Incluye, si puedes:

- Versión o commit afectado y sistema operativo.
- Pasos de reproducción mínimos.
- Impacto esperado (qué archivo, ruta o privilegio se ve comprometido).
- Prueba de concepto, si existe, sin datos personales.
- Si lo deseas, cómo quieres que se te acredite.

### Qué esperar

- Acuse de recibo en un plazo orientativo de **5 días laborables**.
- Evaluación inicial y clasificación de severidad.
- Coordinación de la divulgación: se publica el aviso cuando hay corrección
  disponible, salvo acuerdo distinto.
- Crédito en el aviso, si lo deseas.

Este proyecto no tiene programa de recompensas económicas.

## Alcance

Dentro del alcance:

- Escapar de una raíz permitida o saltarse un veto de ruta.
- Conseguir que el ejecutor borre algo que no está en un plan válido.
- Saltarse `PlanValidator` (versión, antigüedad, IDs, límite, Trabajo).
- Elevar privilegios desde la interfaz o desde el plan.
- Borrado arbitrario mediante *reparse points*, rutas UNC, rutas de dispositivo
  o condiciones de carrera.
- Exposición de datos locales por un fallo de la aplicación.
- Inyección de argumentos en `sc`, `dism`, `takeown` o `icacls`.

Fuera del alcance:

- Un atacante con control administrativo previo del equipo.
- Modificación del binario antes de su ejecución (no hay firma todavía).
- Falta de firma de código o avisos de SmartScreen.
- *Malware* que ya opera con los mismos privilegios.
- Ingeniería social y phishing.
- Errores de Windows, controladores o herramientas de terceros.
- Falta de funciones todavía no implementadas.

## Modelo de amenaza (resumen)

La aplicación borra archivos con privilegios elevados. Los activos a proteger
son los datos del usuario, la integridad del sistema operativo y la propia
cadena de ejecución.

| Amenaza | Mitigación | Estado |
| --- | --- | --- |
| La interfaz se eleva y queda expuesta | Manifiesto `asInvoker`; elevación solo del ejecutor | Implementado |
| Plan manipulado o fabricado | JSON estricto, sin rutas, validación completa, rechazo total | Implementado |
| Ruta fuera de raíz | Normalización canónica, contención por segmento, vetos | Implementado |
| *Reparse point* o TOCTOU | Rechazo de enlaces y revalidación antes de borrar | Implementado |
| Borrado parcial con plan inválido | Validación todo o nada | Implementado |
| Dependencia comprometida | Cero paquetes NuGet; solo GitHub: `api.github.com` para la versión y los assets de la release para la descarga, sin cuerpo ni identificadores | Implementado |
| Binario sustituido en disco | Instalación en ruta no escribible + firma | **Planificado** |
| Logs con rutas personales | Logs locales; el usuario debe revisarlos antes de compartir | Parcial |
| Plan alterado entre revisión y ejecución | Hash del plan aprobado | **Planificado** |

### 1. Elevación de privilegios

- **Riesgo:** la interfaz se ejecuta como usuario normal; el ejecutor que aplica
  el plan se eleva. Un atacante que controle la interfaz, el plan o el binario
  del ejecutor podría borrar archivos arbitrarios como administrador.
- **Mitigación aplicada:** la elevación se solicita solo para el ejecutor, que
  acepta un plan con formato estricto y valida cada entrada. El ejecutor no
  acepta rutas sueltas ni argumentos de borrado directos. La interfaz nunca se
  ejecuta elevada.
- **Riesgo residual:** un binario del ejecutor sustituido en disco sigue siendo
  un vector. Se mitiga con instalación en ruta no escribible por el usuario,
  firma de código (planificada) y verificación de integridad (planificada).

### 2. Plan JSON manipulado o fabricado

- **Riesgo:** alguien edita el plan entre la revisión del usuario y la
  ejecución, o fabrica un plan a mano para pedir borrados fuera de alcance.
- **Mitigación aplicada:** el plan solo contiene IDs del catálogo, `DryRun`,
  `AllowProtected`, versión y fecha; no lleva rutas. Se escribe en una carpeta
  temporal del usuario, se valida entero antes de tocar el disco (versión,
  antigüedad de 15 minutos, IDs, duplicados, máximo 200, Trabajo vetado) y cada
  entrada se reconstruye y revalida en el ejecutor con `PathGuard`. Un plan
  inválido se rechaza completo.
- **Pendiente:** hash del plan aprobado para detectar cambios entre revisión y
  ejecución.
- **Riesgo residual:** TOCTOU entre validación y borrado (ver punto 4).

### 3. Guardas de rutas

- **Riesgo:** una ruta maliciosa o mal formada (`..\`, rutas UNC, unidades
  mapeadas, nombres con *trailing dot/space* de Win32, rutas largas con prefijo
  `\\?\`) puede escapar de la raíz permitida.
- **Mitigación aplicada:** normalización canónica antes de comparar, raíces
  permitidas explícitas, lista de prefijos vetados, contención por segmento y
  rechazo de rutas UNC, de dispositivo y de cualquier componente que sea
  *reparse point*.
- **Riesgo residual:** cambios en el sistema de archivos entre la comprobación y
  el borrado; se reduce revalidando justo antes de cada operación y rechazando
  el elemento si cambió.

### 4. Condiciones de carrera y archivos en uso

- **Riesgo:** un archivo se sustituye por un enlace después de validarlo
  (TOCTOU), o se borra algo que otro proceso está usando.
- **Mitigación aplicada:** revalidar el tipo de entrada antes de borrar, omitir
  archivos bloqueados en lugar de forzar y no usar borrado diferido al reinicio
  en v1.
- **Riesgo residual:** una carrera muy estrecha puede provocar que un elemento
  se omita; el diseño prioriza omitir antes que forzar.

### 5. Suministro y dependencias

- **Riesgo:** una dependencia comprometida ejecuta código con los privilegios
  del ejecutor.
- **Mitigación aplicada:** cero paquetes NuGet externos; `NuGet.config` sin
  fuentes. Ver [ADR 0003](docs/ADR/0003-sin-dependencias-externas.md).

### 6. Registro y filtración de datos

- **Riesgo:** los logs locales contienen rutas con nombres de usuario y se
  comparten en un reporte de error.
- **Mitigación aplicada:** logs locales, sin envío a ningún servidor, en
  `%LOCALAPPDATA%\RongoBoostApp\logs`, que el usuario puede borrar.
- **Pendiente:** retención automática limitada y opción de limpiar logs desde la
  interfaz. Mientras tanto, revisa los logs antes de adjuntarlos a un issue.

### Fuera de alcance

- Un atacante con control administrativo previo del equipo.
- Modificación del propio binario antes de su ejecución.
- *Malware* que ya opera con los mismos privilegios.

## Buenas prácticas para usuarios

- Descarga o compila solo desde el canal oficial y verifica el SHA-256 si existe
  una release.
- Revisa el plan antes de aprobarlo; no ejecutes planes que no hayas generado.
- No ejecutes la app desde carpetas temporales o compartidas.
- Mantén una copia de seguridad de los datos importantes.
- No desactives SmartScreen, Defender ni el antivirus para usarla.
