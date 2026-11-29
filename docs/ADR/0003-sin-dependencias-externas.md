# ADR 0003 — Sin dependencias externas (build offline)

- **Estado:** Aceptada
- **Fecha:** 2026-11-29
- **Decisores:** Mantenedor del proyecto

## Contexto

La aplicación se ejecuta con privilegios elevados para borrar archivos. Cada
dependencia de terceros es código que corre con esos privilegios, que hay que
auditar, actualizar y cuya cadena de suministro puede verse comprometida.

Además, el entorno de desarrollo debe poder compilar **sin red**:

- El build se ejecuta en una máquina con el SDK instalado y sin acceso a
  NuGet.
- La integración continua instala solo el SDK (`actions/setup-dotnet`).
- La publicación self-contained requiere *runtime packs*, que no forman parte
  del build normal.

La funcionalidad necesaria (leer el sistema de archivos, serializar JSON,
mostrar una UI WPF) está cubierta por la BCL y por WPF, ambos incluidos en el
SDK.

## Decisión

**Cero paquetes NuGet externos.**

- Solo se usan `Microsoft.NET.Sdk` y `Microsoft.NET.Sdk` con `UseWPF` (ambos
  parte del SDK).
- `System.Text.Json` (incluido en el runtime) se usará para el plan.
- `NuGet.config` deja la lista de fuentes **vacía** (`<clear />`) para que
  cualquier dependencia nueva falle de forma explícita en vez de descargarse.
- No se usan frameworks de test externos: el SelfTest es una consola con
  código de salida.
- No se usan analizadores, generadores de código ni paquetes de UI de terceros.
- La publicación self-contained es la única operación que puede requerir la
  red (runtime packs), y se hace de forma manual y documentada.

## Consecuencias

**Positivas**

- Superficie de suministro reducida al SDK y al runtime de Microsoft.
- Build reproducible y offline; CI simple.
- Nada que actualizar ni auditar fuera del SDK.
- Menos código ejecutándose con privilegios elevados.

**Negativas**

- Sin framework de test: hay que escribir las comprobaciones a mano (aserciones
  y código de salida). Aceptable para un SelfTest acotado.
- Sin librerías de utilidades: serialización, logging y utilidades de rutas se
  implementan sobre la BCL.
- Sin controles de UI modernos: el estilo se construye con XAML propio.
- `dotnet publish --self-contained` no funciona sin habilitar una fuente NuGet
  temporalmente.

**Neutrales**

- Una dependencia futura exige justificación, revisión de seguridad y un nuevo
  ADR que modifique este.

## Cómo verificar el cumplimiento

```powershell
# No debe haber PackageReference ni fuentes externas
Get-ChildItem -Recurse -Filter *.csproj | Select-String "PackageReference"
Test-Path NuGet.config
dotnet build RongoBoost.sln -c Release   # debe funcionar sin red
```

## Referencias

- `NuGet.config`
- [CONTRIBUTING.md](../../CONTRIBUTING.md) — estilo y reglas duras
- [docs/TESTING.md](../TESTING.md) — SelfTest sin frameworks
