# Prompt profesional para nano banana — logo Rongo Gaming Boost

Uso: si ninguna de las propuestas de `assets/branding/` convence. nano banana (Gemini 2.5 Flash
Image) devuelve **raster**, no vector; el objetivo del prompt es conseguir una base limpia y plana
que luego se vectorice, no un logo terminado.

---

## 1. Ajustes

| Ajuste | Valor |
|---|---|
| Modelo | nano banana (Gemini 2.5 Flash Image) |
| Relación de aspecto | `1:1` |
| Resolución | 1024 × 1024 (o la máxima disponible; luego se reduce) |
| Candidatos | 4 por tirada, misma semilla no: variar para elegir |
| Fondo | transparente si el modelo lo permite; si no, `#0B1220` |

---

## 2. Prompt principal (copiar tal cual)

```text
Design a flat vector app icon, 1:1 square, for a Windows PC optimization tool called
"Rongo Gaming Boost".

Composition: a single bold capital letter R, in a heavy geometric grotesque sans-serif
(black/900 weight, tight spacing, flat terminals), ink color #06121F, optically centered
on a rounded-square tile. The tile occupies 95% of the canvas with a 24% corner radius
(soft squircle, not a circle). Tile fill: a smooth 135-degree linear gradient from mint
green #38E07B at the top-left to cyan #35C2D6 at the bottom-right. Add one very subtle
gloss: a white highlight at 20% opacity at the top edge, fading to fully transparent by
55% of the tile height. No other lighting.

Style: flat vector, crisp hard edges, solid shapes, no outline, no stroke, no border.
Professional software branding, minimal, confident, high contrast (10.9:1 between the R
and the tile). Legible when shrunk to 16 x 16 pixels: thick strokes, generous counters,
no fine detail.

Strictly no text: the only glyph is the letter R. No wordmark, no labels, no signature,
no watermark. No 3D, no bevel, no drop shadow, no glow, no neon, no reflection, no
texture, no grain, no gradient mesh, no photorealism, no mockup, no perspective, no
device frame, no background scene.
```

**Negativos** (si la interfaz tiene campo aparte):

```text
text, letters besides R, wordmark, watermark, signature, 3D, bevel, emboss, drop shadow,
glow, neon, reflection, texture, grain, noise, gradient mesh, photo, mockup, perspective,
device, frame, hand, desk, multiple logos, grid, dashed line, thin strokes, outline
```

## 3. Traducción (para revisar antes de enviar)

Diseña un icono de app vectorial plano, cuadrado 1:1, para una herramienta de optimización de PC
para Windows llamada “Rongo Gaming Boost”. Una única R mayúscula, en una grotesca geométrica muy
gruesa (peso 900, terminales planos), color `#06121F`, centrada ópticamente sobre una baldosa
cuadrada de esquinas redondeadas que ocupa el 95 % del lienzo con radio del 24 % (squircle suave,
no círculo). Relleno: degradado lineal a 135° de `#38E07B` a `#35C2D6`. Un solo brillo sutil:
blanco al 20 % arriba que desaparece al 55 % de la altura. Sin más iluminación. Estilo plano,
bordes nítidos, sin contorno, sin sombra, sin 3D, sin textura, sin maqueta, sin fondo. Contraste
10.9:1. Legible a 16 px. Ningún texto salvo la letra R.

---

## 4. Variantes

**B — R con chevrones** (sustituye el párrafo *Composition*):

```text
Composition: a bold capital letter R in #E6EDF7 on the left (about 55% of the tile width),
and two thick forward chevrons pointing right on the right side, drawn in #38E07B with
round caps, 54px stroke, the second chevron at 45% opacity. Dark tile: 135-degree gradient
from #16233A to #0B1220, 24% corner radius, 1.5% inset hairline border in #24344F.
```

**C — R dentro de un indicador**:

```text
Composition: a capital letter R in #E6EDF7 centered inside a 75%-complete circular gauge
ring. Ring stroke 64px, round caps; the filled arc runs from #38E07B to #35C2D6, the
remaining 25% track is #1E2C44. A 26px dot in #38E07B marks the start of the arc at the
upper right. Dark tile #16233A to #0B1220, 24% corner radius.
```

**D — Logotipo horizontal** (relación `3:1`):

```text
Horizontal wordmark on transparent background: "RONGO" in heavy geometric sans, all caps,
#E6EDF7, with a 14px-wide vertical accent bar in #38E07B to its left. Under it, much
smaller, "GAMING BOOST" in uppercase with wide letter-spacing, #38E07B. Flat vector, no
effects, perfectly aligned left edges, no other text.
```

---

## 5. Criterios de aceptación

Antes de dar una imagen por buena:

1. **Hex exactos.** Muestrear el archivo: el verde debe ser `#38E07B` (±2) y el cian `#35C2D6`.
   Los modelos suelen desviar el verde hacia `#4AE58A` o el cian hacia `#3FC9E0`; se corrige en el
   vectorizado, no se acepta.
2. **Una sola R.** Sin letras fantasma, sin “Rongo” repetido, sin firmas.
3. **Simetría del margen.** La baldosa debe dejar el mismo aire por los cuatro lados.
4. **Prueba de 16 px.** Reducir a 16 × 16 y ampliar: la R debe seguir leyéndose. Si no, la imagen
   tiene demasiado detalle para ser un icono.
5. **Bordes limpios.** Sin halos, sin ruido alrededor de la silueta.

## 6. Del raster al vector

1. Abrir en Inkscape → `Trazado > Vectorizar imagen` → modo **Color**, 8 colores, umbral 0.45.
2. Eliminar el fondo y los nodos sobrantes; quedarse con 3 formas: baldosa, degradado, R.
3. Sustituir los colores muestreados por los hex de `BRAND.md` §1.
4. Rehacer el degradado como `linearGradient` a 135° y el radio como `rx` exacto (23.8 % del lado).
5. Exportar SVG a 1024² y comparar contra `concept-a-r-tile.svg` en la prueba de 16 px.

Si el resultado se parece a A pero peor, A era la respuesta: es el riesgo real de pedirle un logo
a un modelo de imagen.
