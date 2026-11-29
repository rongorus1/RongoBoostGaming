# Assets

## `rongo.ico`

Icono de la aplicación. Se usa en dos sitios:

- `ApplicationIcon` del proyecto `src\RongoBoost.App\RongoBoost.App.csproj`
  (icono del ejecutable y de la ventana).
- Como referencia visual para la documentación.

Propiedades:

| Campo | Valor |
| --- | --- |
| Formato | ICO (contenedor de mapas de bits de Windows) |
| Tamaño | 32 165 bytes |
| Origen | `RongoGamingBoost\Codigo fuente\rongo.ico` (copia idéntica) |

## Reglas

- No se modifica el archivo en su sitio: si hace falta una versión nueva, se
  añade con otro nombre y se actualiza `ApplicationIcon` en el `.csproj`.
- Se versiona como binario (`*.ico binary` en `.gitattributes`).
- Para que Windows lo muestre nítido conviene que el ICO incluya varios
  tamaños (16, 24, 32, 48, 64, 128, 256 px). El archivo actual no se ha
  modificado en esta entrega.
- Cualquier recurso nuevo (imágenes, fuentes) debe estar libre de derechos o
  ser propiedad del proyecto, y anotarse aquí.
