# Rongo Gaming Boost — identidad de marca

Manual corto y verificable. Todo lo que aparece como *medido* se comprobó sobre los archivos de
esta carpeta; lo que es *regla de diseño* se marca como tal.

- Hoja de contactos: [`contact-sheet.png`](contact-sheet.png) (fuente: `contact-sheet.html`)
- Prueba de tamaño real: [`legibility-test.png`](legibility-test.png)

---

## 1. Paleta

Tokens reales de la app (`src/RongoBoost.App/Resources/Styles.xaml`), no una paleta paralela.

| Token | Hex | Uso en marca |
|---|---|---|
| `Brush.Background` | `#0B1220` | Fondo de la marca B/C y de los lienzos |
| `Brush.Surface` | `#16233A` | Inicio del degradado de fondo de B/C |
| `Brush.Accent` | `#38E07B` | Inicio del degradado de A, chevrones, subtítulo |
| `Brush.Cyan` | `#35C2D6` | Fin del degradado de A, anillo de C |
| `Brush.Text` | `#E6EDF7` | R de B/C, texto del logotipo |
| `Brush.OnAccent` | `#06121F` | R sobre la baldosa verde‑cian (nunca negro puro) |

Contraste WCAG calculado con la fórmula de luminancia relativa:

| Combinación | Ratio | AA texto | AA grande |
|---|---:|---|---|
| `#06121F` sobre `#38E07B` | 10.88:1 | Sí | Sí |
| `#E6EDF7` sobre `#16233A` | 13.34:1 | Sí | Sí |
| `#E6EDF7` sobre `#0B1220` | 15.89:1 | Sí | Sí |
| `#9FB0C7` sobre `#0B1220` | 8.48:1 | Sí | Sí |
| `#35C2D6` sobre `#0B1220` | 8.77:1 | Sí | Sí |

Ninguna combinación de la identidad baja de 4.5:1: no hace falta texto alternativo por contraste.

---

## 2. Marca primaria — A · R Tile

Es la marca recomendada porque es la única que sobrevive a 16 px (ver §5), y a 16 px se dibuja el
icono en la barra de tareas.

**Construcción** (`concept-a-r-tile.svg`, lienzo 1024 × 1024):

| Elemento | Valor |
|---|---|
| Baldosa | `x=24 y=24 w=976 h=976`, radio `232` (23.8 % del lado) → margen de 24 px, 2.3 % |
| Relleno | degradado lineal 135° `#38E07B` → `#35C2D6` |
| Brillo | blanco al 20 % que cae a 0 % al 55 % de altura (una sola pasada, sin relieve) |
| Monograma | `R` en curvas (`logo.svg`), tinta `#06121F`, caja 328.1–695.9 × 297.7–726.3 |
| Centrado | márgenes 304.07 px (lados) y 273.74 px (arriba/abajo): la tinta, no el avance, queda en el centro |

El radio no es arbitrario: 232/976 ≈ 0.238, la proporción de las baldosas del propio tema. A 16 px
el icono sigue siendo un cuadrado redondeado reconocible, no un punto.

---

## 3. Alternativas

| Marca | Tesis | Cuándo usarla | Límite |
|---|---|---|---|
| **B · R Boost** (`concept-b-r-chevrons.svg`) | R + dos chevrones `>>`: avance, velocidad | Splash, web, redes; donde la marca se ve grande | No usar por debajo de **24 px** |
| **C · R Gauge** (`concept-c-r-gauge.svg`) | Anillo de progreso al 75 % con R: rendimiento | Material técnico, documentación, gráficas | No usar por debajo de **32 px** |

B y C comparten lienzo y márgenes con A, así que se pueden intercambiar sin retocar el lockup.

---

## 4. Logotipo y lockup

**D · Logotipo** (`wordmark.svg`, 1000 × 440). Márgenes medidos sobre el PNG a 2× con alfa ≥ 128:
34 px izquierda y 33.5 px derecha a escala 1×; superior 100, inferior 101 (el borde antialiasado
mueve ±0.5 px). Barra de acento `#38E07B` de 14 × 176, `RONGO` en Segoe UI Black 226 con tracking
+10, `GAMING BOOST` en Segoe UI Bold 54 con tracking +17.

**E · Lockup** (`lockup.svg`, 800 × 420). Baldosa de 240 px, texto a 96 px de la baldosa. Márgenes
medidos con el mismo método: 40 izquierda, 41.5 derecha, 90 arriba y 90.5 abajo. Es la versión
para README, cabecera y web.

Reglas:

- El lockup se usa completo. No se separa la baldosa del texto ni se reordena.
- Relación baldosa/texto fija: la altura de `Rongo` es 0.47× la baldosa. No reescalar por separado.
- Sobre fondo oscuro de la app, ambos funcionan tal cual; sobre fondo claro, usar la variante
  monocroma (§7), nunca el degradado sobre blanco.

---

## 5. Tamaños mínimos (medido)

`legibility-test.png` reduce cada marca a 16, 24, 32 y 48 px y la amplía con vecino más cercano:

| Marca | 16 px | 24 px | 32 px | 48 px | Mínimo |
|---|---|---|---|---|---|
| A · R Tile | R limpia | limpia | limpia | limpia | **16 px** |
| B · R Boost | chevrones ilegibles | aceptable | buena | buena | **24 px** |
| C · R Gauge | anillo roto | aceptable | buena | buena | **32 px** |

- Icono de app / barra de tareas / favicon: **A**.
- Logotipo D: no por debajo de **200 px de ancho** (el subtítulo bajaría de 10 px).
- Lockup E: no por debajo de **240 px de ancho**.

---

## 6. Espacio de respeto

`X = 25 % del lado de la baldosa`.

- Icono de 48 px → 12 px libres por cada lado.
- Icono de 256 px → 64 px libres.
- Lockup: `X = 25 % de la altura de la baldosa` (60 px en el SVG de 420).

Dentro de `X` no entra nada: ni texto, ni bordes, ni otro icono. El margen interno de 24 px del SVG
(2.3 %) **no** cuenta como espacio de respeto; es solo el aire del propio dibujo.

---

## 7. Variantes monocromas

Aún no existen como archivo; se derivan de A cuando haga falta:

- **Sobre oscuro:** baldosa sólida `#38E07B`, R en `#06121F` (sin degradado).
- **Sobre claro:** baldosa sólida `#0B1220`, R en `#FFFFFF`.
- **Una tinta:** silueta de la baldosa + R en negativo, para serigrafía o marca de agua.

Pedirlas junto con el `.ico` final para no generarlas dos veces.

---

## 8. Usos prohibidos

1. Rotar, inclinar o aplicar perspectiva.
2. Deformar: la baldosa es siempre cuadrada.
3. Cambiar los hex fuera de §1, incluido “un verde más vivo”.
4. Degradados superpuestos, sombras, biseles, neón o relieves.
5. Poner la marca sobre una foto o sobre `#38E07B` (el contraste cae a 1:1).
6. Usar la R sola como logo sin la baldosa en contextos de app.
7. Añadir texto dentro de la baldosa.
8. Recolorear la R de A en blanco: sobre el degradado no llega a 4.5:1.

---

## 9. Archivos

| Archivo | Formato | Tamaño | Función |
|---|---|---|---|
| `logo.svg` | SVG | 1024² | **Marca de producción**: R en curvas, sin dependencia de fuente |
| `concept-a-r-tile.svg` | SVG | 1024² | Concepto A aprobado (R como texto, editable) |
| `concept-b-r-chevrons.svg` | SVG | 1024² | Alternativa B |
| `concept-c-r-gauge.svg` | SVG | 1024² | Alternativa C |
| `wordmark.svg` | SVG | 1000×440 | Logotipo D |
| `lockup.svg` | SVG | 800×420 | Lockup E |
| `contact-sheet.png` | PNG | 1600×1280 | Presentación |
| `legibility-test.png` | PNG | 424×320 | Evidencia de tamaños mínimos |
| `icon-sizes.png` | PNG | 1296×428 | Los 7 tamaños del icono sobre fondo oscuro y claro |
| `rongo.ico` | ICO | 16–256 | Icono de la aplicación (`assets/rongo.ico`) |

`logo.svg` y `concept-a-r-tile.svg` son el mismo dibujo: el primero con la R convertida a curvas
(generada con la geometría real de Segoe UI Black) y el segundo con `<text>` para poder retocar.
Las dos versiones centran la tinta en la baldosa y coinciden dentro de 1 px.

**Estado de producción:** la R ya está en curvas y `assets/rongo.ico` contiene los 7 tamaños
16/24/32/48/64/128/256 con entradas PNG y alfa real. El logotipo D y el lockup E siguen usando
`<text>`: si se publican como SVG fuera de Windows, convertirlos con el mismo método.

Nota de licencia: Segoe UI es una fuente de Microsoft. Para un proyecto personal y una app de
Windows es correcto; si la marca crece fuera de Windows, sustituir por una grotesca con licencia
abierta (Inter, Archivo Black) y regenerar el logotipo con las mismas medidas.

---

## 10. Reproducir los PNG

```powershell
$edge = 'C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe'
$b = 'C:\Users\User\Desktop\RongoBoostApp\assets\branding'
& $edge --headless=new --disable-gpu --hide-scrollbars `
        --default-background-color=0B1220FF --window-size=1000,440 `
        --force-device-scale-factor=2 `
        --screenshot="$b\wordmark.png" "file:///$($b -replace '\\','/')/wordmark.svg"
```

Mismo patrón para el resto: `--window-size` igual al `viewBox` y
`--force-device-scale-factor=2` para exportar a 2×.
