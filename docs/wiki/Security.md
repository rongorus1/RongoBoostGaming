# Seguridad y reportes

## Versiones soportadas

| Versión | Estado | Soporte de seguridad |
| --- | --- | --- |
| 1.0.x | En preparación, no publicada | No aplica hasta publicar |
| < 1.0 | No publicada | No |

No hay versiones publicadas. Cuando exista la 1.0, solo la última versión menor
recibirá correcciones de seguridad.

## Reportar una vulnerabilidad

**No abras un issue público.** Usa el aviso privado de seguridad del repositorio:

<https://github.com/rongorus1/RongoBoostGaming/security/advisories/new>

Si ese canal no está disponible, contacta con el mantenedor por el medio privado
indicado en el repositorio. Incluye:

- Versión o commit afectado y sistema operativo.
- Pasos mínimos de reproducción.
- Impacto esperado (qué archivo, ruta o privilegio se ve comprometido).
- Prueba de concepto, si existe, sin datos personales.
- Si lo deseas, cómo quieres que se te acredite.

### Qué esperar

- Acuse de recibo orientativo en **5 días laborables**.
- Evaluación inicial y clasificación de severidad.
- Coordinación de la divulgación: se publica el aviso cuando hay corrección
  disponible, salvo acuerdo distinto.
- Crédito en el aviso si lo pides.

No hay programa de recompensas económicas.

## Alcance

Dentro del alcance:

- Escapar de una raíz permitida o saltarse un veto de ruta.
- Conseguir que el ejecutor borre algo que no está en un plan válido.
- Saltarse `PlanValidator` (versión, antigüedad, IDs, límite, Trabajo).
- Elevar privilegios desde la interfaz o desde el plan.
- Provocar borrado arbitrario mediante *reparse points*, rutas UNC, rutas de
  dispositivo o condiciones de carrera.
- Exposición de datos locales por un fallo de la aplicación.
- Inyección de argumentos en `sc`, `dism`, `takeown` o `icacls`.

Fuera del alcance:

- Un atacante con control administrativo previo del equipo.
- Modificación del binario antes de ejecutarlo (no hay firma todavía).
- Falta de firma de código o avisos de SmartScreen.
- *Malware* que ya opera con los mismos privilegios.
- Ingeniería social y phishing.
- Errores de Windows, controladores o herramientas de terceros.
- Falta de funciones todavía no implementadas.

## Modelo de amenaza (resumen)

La aplicación borra archivos con privilegios elevados. Los activos a proteger son
los datos del usuario, la integridad del sistema y la cadena de ejecución.

| Amenaza | Mitigación | Estado |
| --- | --- | --- |
| La UI se eleva y queda expuesta | Manifiesto `asInvoker`; elevación solo del ejecutor | Implementado |
| Plan manipulado o fabricado | JSON estricto, sin rutas, validación completa, rechazo total | Implementado |
| Ruta fuera de raíz | Normalización canónica, contención por segmento, vetos | Implementado |
| *Reparse point* o TOCTOU | Rechazo de enlaces y revalidación antes de borrar | Implementado |
| Borrado parcial con plan inválido | Validación todo o nada | Implementado |
| Dependencia comprometida | Cero paquetes NuGet; Ãºnica salida HTTPS a api.github.com | Implementado |
| Binario sustituido en disco | Instalación en ruta no escribible + firma | **Planificado** |
| Logs con rutas personales | Logs locales; el usuario debe revisarlos antes de compartir | Parcial |
| Plan alterado entre revisión y ejecución | Hash del plan aprobado | **Planificado** |

### Elevación

La interfaz se ejecuta como usuario normal. El ejecutor acepta un plan con
formato estricto y valida cada ruta; no acepta rutas sueltas ni argumentos de
borrado directos. Si el usuario cancela el UAC, no se ejecuta nada.

Riesgo residual: si se sustituye el binario del ejecutor en disco, el atacante
puede ejecutar código con elevación. Se mitiga publicando en una ruta no
escribible por el usuario, firmando el binario y verificando su integridad
(planificado).

### Plan

El plan solo lleva IDs del catálogo, `DryRun`, `AllowProtected`, versión y fecha.
El ejecutor reconstruye las entradas desde el catálogo y revalida con
`PathGuard`. Un plan con versión desconocida, más de 15 minutos, IDs
inexistentes, duplicados, más de 200 grupos o grupos de Trabajo se rechaza
completo.

### Rutas

Se normaliza antes de comparar, se comprueba la contención por segmento y se
rechazan rutas relativas, UNC, de dispositivo y cualquier componente que sea un
*reparse point*. Las carpetas personales y las cachés de desarrollo están
vetadas.

### Condiciones de carrera

Antes de borrar se vuelve a comprobar el tipo de entrada; si cambió, se omite y
se reporta. No se fuerzan archivos bloqueados ni se usa borrado diferido al
reinicio.

## Buenas prácticas para usuarios

- Descarga o compila solo desde el repositorio oficial y verifica el SHA-256 si
  existe release.
- Revisa el plan antes de aprobarlo; no ejecutes planes que no hayas generado.
- No ejecutes la app desde carpetas temporales o compartidas.
- Mantén una copia de seguridad de los datos importantes.
- No desactives SmartScreen, Defender ni el antivirus para usarla.

## Divulgación

Cuando se corrija una vulnerabilidad:

1. Se publica un aviso de seguridad con versiones afectadas y corregidas.
2. Se actualiza `CHANGELOG.md` y, si cambia el modelo, [Safety](Safety.md).
3. Se acredita a quien reportó, si lo autoriza.
4. Si hubo exposición de datos, se indica qué datos y durante cuánto tiempo.
