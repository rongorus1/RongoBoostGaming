# Capturas de pantalla

Guía para capturar, revisar y publicar las imágenes de la aplicación.

## Estado

| Archivo | Página | Estado |
| --- | --- | --- |
| `docs/assets/screenshots/inicio.png` | Inicio | Disponible |
| `docs/assets/screenshots/limpiar.png` | Limpiar | Disponible |
| `docs/assets/screenshots/historial.png` | Historial | Disponible |
| `docs/assets/screenshots/acerca.png` | Acerca de | Disponible |
| `docs/assets/screenshots/avanzado.png` | Avanzado | Disponible |

Las capturas actuales son de la versión 1.1.0, con el tema oscuro corregido y
un tamaño de **1100 × 720**. La de Avanzado se tomó con `PrintWindow` para que
la ventana pueda estar tapada por otras aplicaciones.

La carpeta `docs/assets/screenshots/` existe. No guardes capturas en `assets/`
(esa carpeta contiene el icono de la aplicación).

## Cuándo capturar

1. El tema oscuro esté corregido y revisado (contraste, estados deshabilitados,
   foco de teclado).
2. La página muestre datos reales y representativos, no un estado vacío por
   error.
3. La compilación sea Release y la ventana tenga un tamaño estable.
4. No haya avisos, ventanas de depuración ni diálogos del sistema encima.

Todas las páginas (Inicio, Limpiar, Avanzado, Historial y Acerca de) tienen
captura. Las imágenes se tomaron con `PrintWindow`, de modo que la ventana puede
estar tapada y el marco no incluye escritorio.

## Preparación del entorno

- Usa una **cuenta de pruebas** o un perfil sin datos personales. Las capturas
  publicadas usan el perfil genérico `C:\Users\User`; si recapturas con otro
  perfil, revisa la ruta visible en Historial y Acerca de.
- Cierra correo, mensajería y cualquier ventana con nombres reales.
- Ejecuta la app sin privilegios (la interfaz es `asInvoker`).
- Fija el tamaño de ventana: **1100 × 720**, igual que las capturas actuales; no
  mezcles tamaños.
- Usa el tema oscuro definitivo y el escalado de Windows al 100 % para que el
  texto se lea nítido.
- Si necesitas datos de historial, genera antes una o dos pasadas de
  simulación; nunca captures rutas reales.

## Cómo capturar

Opciones en Windows 10/11:

1. **Recorte y anotación** (`Win` + `Shift` + `S`): selecciona solo la ventana o
   su contenido. Guarda como PNG.
2. **Herramienta Recortes**: modo «ventana» y guarda como PNG.
3. **Alt + Impr Pant**: copia la ventana activa al portapapeles; pégala en
   Paint y guarda como PNG.

Recomendaciones:

- Captura la ventana completa, incluida la barra de título, para dar contexto.
- No incluyas el escritorio, la barra de tareas ni otras aplicaciones.
- Evita el cursor del ratón salvo que señale un control relevante.
- No apliques sombras, marcos decorativos ni texto sobre la imagen.

## Higiene de datos

Antes de guardar, revisa la imagen al 100 %:

- [ ] No aparece el nombre de usuario ni la ruta del perfil.
- [ ] No hay nombres de equipos, dominios, correos ni identificadores.
- [ ] No se ven rutas de `%TEMP%`, `%LOCALAPPDATA%` ni nombres de archivos
      personales.
- [ ] No hay notificaciones, pestañas del navegador ni chats.
- [ ] No se muestran claves, tokens ni direcciones IP.
- [ ] El historial no contiene fechas o tamaños que identifiquen a una persona.

Si una ruta personal es inevitable, difumínala con una caja sólida del color de
fondo; no uses desenfoque parcial que deje leer el texto. Revisa en especial
Historial y Acerca de, que muestran la ruta del CSV.

## Nombres y formato

- Formato: **PNG** sin pérdida.
- Nombres exactos, en minúsculas y sin espacios:

  ```text
  docs/assets/screenshots/inicio.png
  docs/assets/screenshots/limpiar.png
  docs/assets/screenshots/avanzado.png
  docs/assets/screenshots/historial.png
  docs/assets/screenshots/acerca.png
  ```

- Tamaño actual: 1100 × 720 px. Si el equipo es HiDPI, captura al doble y
  mantén la proporción.
- Peso orientativo: menos de 400 KB por imagen. Si pesa más, reduce el número
  de colores o recorta sin perder legibilidad; no uses JPEG.

## Dónde se usan

- **README**: sección [Capturas](../README.md#capturas), con las cinco
  imágenes disponibles y una nota para Avanzado.
- **Wiki**: la portada (`docs/wiki/Home.md`) puede mostrar una captura de
  Inicio; las páginas de uso pueden enlazar las demás.
- **Release**: adjunta capturas solo si aportan y están actualizadas.

Ejemplo de tabla para el README cuando estén todas:

```markdown
| Inicio | Limpiar | Avanzado | Historial |
| --- | --- | --- | --- |
| ![Inicio](docs/assets/screenshots/inicio.png) | ![Limpiar](docs/assets/screenshots/limpiar.png) | ![Avanzado](docs/assets/screenshots/avanzado.png) | ![Historial](docs/assets/screenshots/historial.png) |
```

Añade siempre texto alternativo descriptivo: «Pantalla de Inicio con el resumen
del equipo y los 44 grupos por nivel de riesgo».

## Revisión antes de hacer commit

- [ ] La imagen corresponde a la versión actual de la interfaz.
- [ ] El tema y el tamaño son coherentes con las demás capturas.
- [ ] No hay datos personales ni rutas del perfil.
- [ ] El archivo pesa lo razonable y es PNG.
- [ ] README y wiki enlazan a la ruta correcta.
- [ ] La tabla de Estado está actualizada (5 disponibles).
- [ ] La imagen se revisó en modo claro y oscuro del visor de GitHub.

## Mantenimiento

Cuando cambie la interfaz de forma visible:

1. Reemplaza la captura afectada conservando el nombre.
2. Revisa que el README siga describiendo lo mismo que la imagen.
3. Anota el cambio en `CHANGELOG.md` si afecta a la documentación publicada.
4. Borra capturas antiguas que ya no se usen para no confundir.
