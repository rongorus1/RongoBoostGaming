> **Sustituido por:** [ADR 0005](0005-dotnet10.md) (migración a .NET 10, 2026-12-06).

# ADR 0001 — WPF sobre .NET 8 para la aplicación de escritorio

- **Estado:** Aceptada
- **Fecha:** 2026-11-29
- **Decisores:** Mantenedor del proyecto

## Contexto

La aplicación es una utilidad de escritorio para Windows: necesita una ventana
nativa, icono propio, tema oscuro, listas y tablas de elementos, diálogos de
confirmación y elevación por UAC. El equipo de desarrollo es pequeño y el
objetivo es entregar una v1 funcional sin infraestructura adicional.

Opciones consideradas:

| Opción | Ventajas | Inconvenientes |
| --- | --- | --- |
| **WPF + .NET 8** | Incluido en el SDK de Windows; XAML declarativo; *data binding* maduro; buena integración con UAC y con el shell; sin dependencias externas | Solo Windows; XAML verboso; estilos modernos requieren trabajo manual |
| WinUI 3 | Aspecto moderno, Fluent | Requiere paquetes NuGet/Windows App SDK; despliegue más complejo; rompe el requisito de build offline sin dependencias |
| Windows Forms | Muy simple, incluido en el SDK | UI anticuada; difícil de estilizar; menos adecuado para listas ricas |
| Aplicación web/Electron | Multiplataforma | Pesada, abre red, mala integración con UAC y con el sistema de archivos |

Restricciones:

- Windows 10/11 x64 es el único objetivo razonable para una utilidad de
  limpieza del sistema.
- El build debe funcionar **offline**, sin paquetes NuGet externos
  (ver [ADR 0003](0003-sin-dependencias-externas.md)).
- El proyecto debe abrirse con Visual Studio 2022 y compilar con `dotnet build`.

## Decisión

Usar **WPF sobre `net8.0-windows`** con `UseWPF=true`, sin ningún paquete
externo, y con el icono de la aplicación embebido desde `assets\rongo.ico`.

La capa de UI vive en `src\RongoBoost.App`; toda la lógica va en
`src\RongoBoost.Core` (`net8.0`, sin WPF), de modo que se pueda probar sin
interfaz.

## Consecuencias

**Positivas**

- Build offline y determinista con el SDK estándar.
- Ninguna dependencia que revisar, actualizar o auditar.
- Acceso directo a `System.Windows` para diálogos, portapapeles y UAC.
- `Core` es independiente de la UI y se prueba con el SelfTest de consola.

**Negativas**

- Solo Windows (aceptable: es el objetivo del producto).
- El aspecto visual hay que construirlo a mano; no hay controles Fluent.
- El escalado DPI y la accesibilidad requieren pruebas manuales explícitas
  (ver [TESTING.md](../TESTING.md)).

**Neutrales**

- Migrar a WinUI 3 en el futuro implicaría reescribir la capa `App`, no `Core`.

## Referencias

- `src\RongoBoost.App\RongoBoost.App.csproj`
- [docs/ARCHITECTURE.md](../ARCHITECTURE.md)
