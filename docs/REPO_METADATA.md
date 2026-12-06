# Metadatos del repositorio

Valores sugeridos para la página de GitHub
<https://github.com/rongorus1/RongoBoostGaming>. Son propuestas editables: no se
aplican automáticamente desde el repositorio.

## Descripción (About)

Texto recomendado (152 caracteres):

```text
Utilidad WPF (.NET 10) para liberar espacio en Windows con plan aprobado, simulación, elevación separada y sin telemetría. Publicada en GitHub Releases.
```

Alternativas más cortas:

```text
Limpieza segura para Windows: plan aprobado, simulación y sin telemetría.
```

```text
Libera espacio en Windows 10/11 con un plan que tú revisas. WPF, .NET 10, sin telemetría.
```

Evita en la descripción: promesas de FPS, «optimizador», «todo en uno»,
comparaciones con otras herramientas y afirmaciones de rendimiento no medidas.

## Topics

Máximo 20, en minúsculas, sin espacios y sin `#`:

```text
windows
windows-10
windows-11
wpf
dotnet
dotnet10
csharp
desktop-app
cleanup
disk-space
maintenance
gaming
privacy
no-telemetry
safe-deletion
```

Criterio: los cinco primeros describen plataforma y tecnología; el resto,
función y valores del proyecto. No añadas topics de terceros, de marketing ni
de tecnologías que no se usen.

## Comandos de `gh`

Con [GitHub CLI](https://cli.github.com/) autenticado como propietario:

```powershell
gh repo edit rongorus1/RongoBoostGaming `
  --description "Utilidad WPF (.NET 10) para liberar espacio en Windows con plan aprobado, simulación, elevación separada y sin telemetría. Publicada en GitHub Releases." `
  --add-topic windows,windows-10,windows-11,wpf,dotnet,dotnet10,csharp,desktop-app,cleanup,disk-space,maintenance,gaming,privacy,no-telemetry,safe-deletion `
  --enable-issues `
  --enable-wiki
```

Comprueba las opciones disponibles en tu versión con `gh repo edit --help`.
`--enable-wiki` crea el wiki vacío; el contenido se publica aparte (ver
[docs/wiki/README.md](wiki/README.md)).

Si el repositorio aún no existe:

```powershell
gh repo create rongorus1/RongoBoostGaming --private --source . --remote origin
```

Decide **privado o público** antes de subir nada: el repositorio contiene
documentación de seguridad y no debe publicarse con datos personales.

## Página principal (Homepage)

Solo cuando la wiki esté publicada:

```powershell
gh repo edit rongorus1/RongoBoostGaming `
  --homepage "https://github.com/rongorus1/RongoBoostGaming/wiki"
```

Mientras no haya wiki publicada, deja la homepage vacía antes que apuntar a una
URL rota.

## Imagen social (Social preview)

- Formato: PNG o JPG, **1280 × 640 px** como mínimo.
- Contenido: nombre del producto, una frase corta y el icono `assets/rongo.ico`
  ampliado; sin capturas con datos.
- Se sube a mano en *Settings → General → Social preview*.
- No se guarda en el repositorio salvo que se decida documentarla.

## Características del repositorio

| Ajuste | Valor sugerido | Motivo |
| --- | --- | --- |
| Issues | Activados | Canal de errores y dudas. |
| Wiki | Activada | Publica `docs/wiki/`. |
| Discussions | Opcional | Solo si hay volumen de dudas; si no, issues. |
| Projects | Desactivado | El roadmap vive en `docs/ROADMAP.md`. |
| Sponsorships | Desactivado | No hay programa. |
| Preserve this repository | Desactivado | No es un archivo histórico. |

## Ramas y protección

- Rama por defecto: **`main`**.
- Protege `main`:
  - Requerir *pull request* antes de fusionar.
  - Requerir al menos **1 aprobación** y que se resuelvan las conversaciones.
  - Requerir el check **`build-and-selftest`** del workflow CI.
  - Bloquear *force push* y borrado de la rama.
- No se permite fusionar con el build en rojo.
- Los cambios de seguridad (rutas, plan, elevación) requieren revisión de
  `.github/CODEOWNERS` (`@rongorus1`).

## Etiquetas

Crear con `gh label create` o desde la interfaz:

| Etiqueta | Color | Uso |
| --- | --- | --- |
| `bug` | `d73a4a` | Fallo reproducible. |
| `enhancement` | `a2eeef` | Mejora o función nueva. |
| `documentation` | `0075ca` | README, wiki, ADR. |
| `security` | `b60205` | Solo para avisos ya coordinados; los reportes van en privado. |
| `question` | `d876e3` | Duda de uso o compilación. |
| `triage` | `fbca04` | Pendiente de clasificar. |
| `good first issue` | `7057ff` | Tarea acotada y documentada. |
| `help wanted` | `008672` | Se acepta colaboración. |
| `wontfix` | `ffffff` | Fuera de alcance o decisión contraria. |

## Seguridad del repositorio

- Activa **Private vulnerability reporting** (*Settings → Code security*) para
  que [SECURITY.md](../SECURITY.md) tenga un canal real.
- Activa **secret scanning** y **push protection** si el plan lo permite.
- Dependabot no aporta hoy: no hay dependencias NuGet. Si se añade alguna,
  habilita alertas antes de fusionar.
- Revisa que las releases no incluyan logs, planes ni capturas con rutas
  personales.

## Release y paquetes

- Hay releases publicadas desde la 1.0.0; la última es la 1.8.3.
- El procedimiento está en [docs/RELEASE.md](RELEASE.md).
- No publiques paquetes en GitHub Packages: el producto se distribuye como
  ejecutable/zip.
- Marca como *pre-release* cualquier versión que no haya pasado el checklist
  completo.

## Checklist de publicación del repositorio

- [ ] Descripción y topics aplicados.
- [ ] README renderiza bien y los enlaces relativos funcionan.
- [ ] Wiki publicada desde `docs/wiki/` y enlazada desde el README.
- [ ] `LICENSE` (MIT) visible en la portada de GitHub.
- [ ] CODEOWNERS reconocido (*Settings → Code owners* sin errores).
- [ ] Plantillas de issue y PR visibles al crear uno.
- [ ] CI verde en `main`.
- [ ] Aviso privado de seguridad activado.
- [ ] Sin secretos, rutas personales ni capturas pendientes mal enlazadas.
- [ ] Imagen social subida.
- [ ] Releases y tags coherentes con `Directory.Build.props`.
