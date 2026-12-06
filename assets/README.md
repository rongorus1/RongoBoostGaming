# Assets

## `rongo.ico`

Icono de la aplicación. Se usa en dos sitios:

- `ApplicationIcon` del proyecto `src\RongoBoost.App\RongoBoost.App.csproj`
  (icono del ejecutable y de la ventana).
- Como referencia visual para la documentación.

| Campo | Valor |
| --- | --- |
| Formato | ICO con 7 entradas PNG (16, 24, 32, 48, 64, 128, 256 px) |
| Tamaño | 32 127 bytes |
| Alfa | Sí, esquinas transparentes reales |
| Origen | `branding/logo.svg` (marca completa) y `logo-compact.svg` (16–48 px), rasterizados con WPF |

Se regenera desde el vector, no se edita a mano. El comando y los criterios de
verificación están en [branding/BRAND.md](branding/BRAND.md).

## `branding/`

Identidad de la marca. Resumen:

| Archivo | Función |
| --- | --- |
| `logo.svg` | Marca de producción completa: marco degradado, panel oscuro, R y cuchilla |
| `logo-compact.svg` | Variante compacta para 16–48 px |
| `concept-a-r-tile.svg` | Concepto A aprobado, con la R como texto editable |
| `concept-b-r-chevrons.svg` · `concept-c-r-gauge.svg` | Alternativas descartadas para el icono |
| `wordmark.svg` · `lockup.svg` | Logotipo y lockup horizontal |
| `BRAND.md` | Manual: paleta, construcción, tamaños mínimos, espacio de respeto, usos prohibidos |
| `contact-sheet.png` · `legibility-test.png` · `icon-sizes.png` | Evidencia visual (propuestas, 16–48 px, 7 tamaños del icono) |

## Reglas

- La fuente de verdad es `branding/logo.svg`. `rongo.ico` es una exportación:
  si cambia el logo, se regenera el ICO completo.
- Se versionan como binarios (`*.ico binary`, `*.png binary` en `.gitattributes`).
- Cualquier recurso nuevo (imágenes, fuentes) debe estar libre de derechos o
  ser propiedad del proyecto, y anotarse aquí.
- Los SVG de logotipo y lockup usan Segoe UI como `<text>`; para publicarlos
  fuera de Windows hay que convertirlos a curvas. La marca de la aplicación ya
  está en curvas.

## Procedencia

- **Logotipo e icono**: diseño propio del proyecto. El concepto inicial del
  monograma lo aportó el propietario y se adaptó aquí (marco, panel, cuchilla y
  variantes de tamaño). El SVG de producción está en curvas.
- **Fondos de escritorio** (`assets/wallpapers/`): generados por el propio
  proyecto a partir del logotipo, con el degradado y la R de la marca. No
  proceden de terceros.
- **Tipografías**: los SVG de logotipo y lockup nombran Segoe UI, del sistema; no
  se distribuye ningún archivo de fuente.
- **Capturas**: tomadas en el equipo de pruebas del proyecto.
