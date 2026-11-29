# Publicar la wiki

`docs/wiki/` es la **fuente** de la wiki del repositorio. GitHub guarda cada wiki
en un repositorio Git aparte (`RongoBoostGaming.wiki.git`), no en `main`; por eso
los cambios no aparecen solos: hay que copiarlos y hacer *push*.

## Contenido

```text
docs/wiki/
├─ Home.md               # portada
├─ _Sidebar.md           # navegación lateral (archivo especial)
├─ _Footer.md            # pie de página (archivo especial)
├─ Getting-Started.md    # requisitos, build, primera limpieza
├─ Architecture.md       # capas, flujo, plan y elevación
├─ Safety.md             # niveles, raíces, vetos, reglas inmutables
├─ Groups.md             # los 44 grupos del catálogo
├─ Privacy.md            # sin red ni telemetría; datos locales
├─ Build-and-Release.md  # build, publish, CI y versionado
├─ FAQ.md                # dudas típicas
├─ Troubleshooting.md    # UAC, SmartScreen, DISM, runtime
├─ Contributing.md       # flujo de contribución
├─ Security.md           # reporte responsable y modelo de amenaza
└─ README.md             # este documento (no se publica como página)
```

`Home.md` es la portada. `_Sidebar.md` y `_Footer.md` son especiales: GitHub los
usa como navegación y pie en todas las páginas. Los demás `.md` se convierten en
páginas con su nombre de archivo.

## Antes de publicar

1. Decide si el repositorio será público o privado. La wiki hereda la
   visibilidad del repositorio.
2. Activa la wiki: *Settings → Features → Wikis*.
3. Comprueba que no hay datos personales, rutas de usuario ni capturas sin
   revisar.
4. Revisa que los enlaces internos usan el nombre de la página
   (`Getting-Started.md`). GitHub resuelve el `.md` como página de la wiki.

## Opción A: desde la interfaz de GitHub

1. Abre la pestaña **Wiki** del repositorio.
2. Pulsa **Create the first page**.
3. Crea `Home` y pega el contenido de `docs/wiki/Home.md`.
4. Crea una página por cada archivo restante, con el mismo nombre sin `.md`:
   `Getting-Started`, `Architecture`, `Safety`, `Groups`, `Privacy`,
   `Build-and-Release`, `FAQ`, `Troubleshooting`, `Contributing`, `Security`.
5. Crea `_Sidebar` y `_Footer` con el contenido de los archivos especiales.

Es manual y fácil de desincronizar; úsalo solo para la primera publicación o
para una corrección puntual.

## Opción B: clonar el repositorio de la wiki

Requiere que la wiki tenga al menos una página creada (GitHub no crea el
repositorio de la wiki hasta entonces).

```powershell
# 1. Clonar la wiki en una carpeta hermana
git clone https://github.com/rongorus1/RongoBoostGaming.wiki.git ..\RongoBoostGaming.wiki

# 2. Copiar las páginas (sin README.md)
Copy-Item docs\wiki\*.md ..\RongoBoostGaming.wiki\ -Exclude README.md

# 3. Publicar
cd ..\RongoBoostGaming.wiki
git status
git add .
git commit -m "Publica la wiki desde docs/wiki"
git push
```

Notas:

- No copies `README.md`: crearía una página «README» sin utilidad.
- Si el clon falla con «repository not found», crea antes la portada desde la
  interfaz y vuelve a intentarlo.
- La autenticación es la misma que uses para el repositorio principal (HTTPS con
  token o SSH).
- No edites la wiki publicada a mano salvo para una urgencia: el siguiente
  volcado sobrescribiría el cambio.

## Verificar

- [ ] La portada muestra título, estado y tabla de navegación.
- [ ] La barra lateral aparece en todas las páginas.
- [ ] El pie muestra la versión y la licencia MIT.
- [ ] Todos los enlaces internos abren una página existente.
- [ ] Los enlaces al repositorio apuntan a `main` y funcionan.
- [ ] No hay rutas personales ni capturas pendientes mal enlazadas.
- [ ] La página `Security` enlaza al aviso privado correcto.

## Mantenimiento

- Considera `docs/wiki/` la fuente de verdad. Cambia ahí, revisa en el PR y
  publica después.
- Si cambias el nombre de una página, actualiza `_Sidebar.md` y todos los
  enlaces.
- Si una captura aún no existe, no la enlaces: usa el estado «Pendiente» como en
  el README.
- La wiki no se compila ni se prueba en CI; revísala a mano antes de publicar.

## Enlaces útiles

- Wiki publicada: <https://github.com/rongorus1/RongoBoostGaming/wiki>
- Documentación del repositorio:
  <https://github.com/rongorus1/RongoBoostGaming/tree/main/docs>
- Guía de GitHub sobre wikis:
  <https://docs.github.com/es/communities/documenting-your-project-with-wikis>
