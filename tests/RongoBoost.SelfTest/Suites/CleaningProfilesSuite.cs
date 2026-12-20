using System.Text;
using RongoBoost.Core.Catalog;
using RongoBoost.Core.Models;
using RongoBoost.Core.Services;
using RongoBoost.Core.Settings;

namespace RongoBoost.SelfTest;

/// <summary>
/// Suite de RB-T3: perfiles de limpieza integrados y personalizados.
///
/// Cubre, siempre sobre archivos temporales propios (nunca sobre
/// <c>%LOCALAPPDATA%</c> real):
/// - Perfiles integrados Esencial, Gaming, Streaming y Personalizado.
/// - Resolución de IDs: mayúsculas, duplicados, desconocidos y protegidos.
/// - Conservación del plan y de las guardas (DryRun, AllowProtected, PlanValidator).
/// - Aplicación de un perfil sin ejecutar ni tocar el disco.
/// - Validación de nombres (vacíos, largos, reservados, duplicados) y límites.
/// - Persistencia JSON versionada, estricta con el formato y tolerante con
///   archivos ausentes, rotos, entradas inválidas e IDs desconocidos.
/// </summary>
[SelfTestSuite]
public static class CleaningProfilesSuite
{
    /// <inheritdoc />
    public static void Run(Action<string, bool, string?> check)
    {
        ArgumentNullException.ThrowIfNull(check);

        var root = Path.Combine(
            Path.GetTempPath(),
            "omega-profiles-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);

        try
        {
            ComprobarIntegrados(check);
            ComprobarResolucion(check);
            ComprobarGuardasDelPlan(check);
            ComprobarAplicacionSinEjecutar(check, root);
            ComprobarNombresYLimites(check);
            ComprobarAlmacen(check, root);
        }
        finally
        {
            BorrarArbol(root);
        }

        check(
            "Perfiles: el arbol temporal de la suite queda limpio",
            !Directory.Exists(root),
            root);
    }

    // ---------------------------------------------------------------------
    // Perfiles integrados
    // ---------------------------------------------------------------------
    private static void ComprobarIntegrados(Action<string, bool, string?> check)
    {
        var integrados = CleaningProfilePresets.All;
        var catalogo = CleaningCatalog.Default;

        check(
            "Perfiles: hay 4 integrados en orden Esencial, Gaming, Streaming, Personalizado",
            integrados.Count == 4 &&
            integrados.Select(p => p.Id).SequenceEqual(new[]
            {
                CleaningProfile.EsencialId,
                CleaningProfile.GamingId,
                CleaningProfile.StreamingId,
                CleaningProfile.PersonalizadoId,
            }) &&
            integrados.Select(p => p.Name).SequenceEqual(new[]
            {
                "Esencial",
                "Gaming",
                "Streaming",
                "Personalizado",
            }),
            string.Join(",", integrados.Select(p => p.Id + ":" + p.Name)));

        check(
            "Perfiles: los integrados son integrados, con Id unico y busqueda por Id",
            integrados.All(p => p.IsBuiltIn) &&
            integrados.Select(p => p.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 4 &&
            CleaningProfilePresets.GetById("GAMING")?.Id == CleaningProfile.GamingId &&
            CleaningProfilePresets.GetById("no-existe") is null &&
            CleaningProfilePresets.GetById(" ") is null,
            string.Join(",", integrados.Select(p => p.Id)));

        var esencial = integrados[0];
        var seguros = catalogo.ByRisk(RiskLevel.Safe)
            .Select(g => g.Id)
            .OrderBy(id => id, StringComparer.Ordinal)
            .ToArray();

        check(
            "Perfiles: Esencial son exactamente los 13 grupos Seguro activos por defecto",
            esencial.GroupIds.Count == 13 &&
            esencial.GroupIds
                .OrderBy(id => id, StringComparer.Ordinal)
                .SequenceEqual(seguros) &&
            esencial.GroupIds.All(id =>
                catalogo.GetById(id) is { DefaultState: GroupDefaultState.On, Risk: RiskLevel.Safe }),
            string.Join(",", esencial.GroupIds));

        foreach (var perfil in new[] { integrados[1], integrados[2] })
        {
            var ids = perfil.GroupIds.ToArray();
            var definiciones = ids.Select(id => catalogo.GetById(id)).ToArray();

            check(
                $"Perfiles: {perfil.Name} solo usa IDs existentes, seleccionables y sin duplicados",
                ids.Length > esencial.GroupIds.Count &&
                ids.Distinct(StringComparer.OrdinalIgnoreCase).Count() == ids.Length &&
                definiciones.All(g =>
                    g is not null &&
                    CleaningProfileResolver.IsSelectable(g)) &&
                ids.All(id => !catalogo.ProtectedGroups.Any(g =>
                    string.Equals(g.Id, id, StringComparison.OrdinalIgnoreCase))),
                string.Join(",", ids.Where(id => catalogo.GetById(id) is null)));

            check(
                $"Perfiles: {perfil.Name} incluye todo Esencial y añade grupos Medio",
                esencial.GroupIds.All(id => ids.Contains(id, StringComparer.OrdinalIgnoreCase)) &&
                ids.Except(esencial.GroupIds, StringComparer.OrdinalIgnoreCase)
                    .All(id => catalogo.GetById(id) is { Risk: RiskLevel.Medium, DefaultState: GroupDefaultState.Off }),
                string.Join(",", ids.Except(esencial.GroupIds, StringComparer.OrdinalIgnoreCase)));
        }

        var personalizado = integrados[3];
        check(
            "Perfiles: Personalizado no fija IDs y conserva la selección actual",
            personalizado.KeepsSelection &&
            personalizado.GroupIds.Count == 0 &&
            personalizado.IsBuiltIn &&
            !esencial.KeepsSelection,
            $"keeps={personalizado.KeepsSelection} ids={personalizado.GroupIds.Count}");
    }

    // ---------------------------------------------------------------------
    // Resolución de IDs
    // ---------------------------------------------------------------------
    private static void ComprobarResolucion(Action<string, bool, string?> check)
    {
        var catalogo = CleaningCatalog.Default;
        var esencial = CleaningProfilePresets.All[0];

        var aplicado = CleaningProfileResolver.Resolve(catalogo, esencial.GroupIds);
        check(
            "Perfiles: aplicar Esencial resuelve los 13 grupos sin avisos",
            aplicado.SelectedIds.Count == 13 &&
            aplicado.SelectedIds.SequenceEqual(esencial.GroupIds) &&
            !aplicado.HasSkipped &&
            !aplicado.HasWarning,
            $"selected={aplicado.SelectedIds.Count} skipped={aplicado.HasSkipped}");

        var mezcla = CleaningProfileResolver.Resolve(catalogo, new[]
        {
            "TEMP_USUARIO",
            "temp_usuario",
            " no_existe ",
            "trabajo_vscode",
            "windows_old",
            "papelera",
            "windows_temp",
            "   ",
            "",
        });

        check(
            "Perfiles: resuelve sin distinguir mayúsculas, deduplica y usa el Id canónico",
            mezcla.SelectedIds.SequenceEqual(new[] { "temp_usuario", "windows_temp" }),
            string.Join(",", mezcla.SelectedIds));

        check(
            "Perfiles: IDs desconocidos se omiten con aviso",
            mezcla.SkippedUnknownIds.SequenceEqual(new[] { "no_existe" }) &&
            mezcla.HasWarning &&
            mezcla.Warning!.Contains("no_existe", StringComparison.Ordinal) &&
            mezcla.Warning!.Contains("desconocidos", StringComparison.Ordinal),
            mezcla.Warning ?? "(sin aviso)");

        check(
            "Perfiles: Trabajo, Importante y papelera se omiten con aviso",
            mezcla.SkippedUnavailableIds
                .OrderBy(id => id, StringComparer.Ordinal)
                .SequenceEqual(new[] { "papelera", "trabajo_vscode", "windows_old" }) &&
            mezcla.Warning!.Contains("no seleccionables", StringComparison.Ordinal) &&
            mezcla.Warning!.Contains("trabajo_vscode", StringComparison.Ordinal) &&
            !mezcla.SelectedIds.Contains("trabajo_vscode", StringComparer.OrdinalIgnoreCase) &&
            !mezcla.SelectedIds.Contains("windows_old", StringComparer.OrdinalIgnoreCase) &&
            !mezcla.SelectedIds.Contains("papelera", StringComparer.OrdinalIgnoreCase),
            string.Join(",", mezcla.SkippedUnavailableIds));

        var protegidos = catalogo.ProtectedGroups.Select(g => g.Id).ToArray();
        var soloProtegidos = CleaningProfileResolver.Resolve(catalogo, protegidos);
        check(
            "Perfiles: un perfil con todos los grupos protegidos no selecciona ninguno",
            soloProtegidos.SelectedIds.Count == 0 &&
            soloProtegidos.SkippedUnavailableIds.Count == protegidos.Length &&
            soloProtegidos.SkippedUnavailableIds.SequenceEqual(protegidos) &&
            soloProtegidos.HasWarning,
            $"selected={soloProtegidos.SelectedIds.Count} unavailable={soloProtegidos.SkippedUnavailableIds.Count}");

        var personalizado = CleaningProfilePresets.All[3];
        var sinIds = CleaningProfileResolver.Resolve(catalogo, personalizado.GroupIds);
        check(
            "Perfiles: Personalizado (sin IDs) no selecciona nada ni avisa",
            sinIds.SelectedIds.Count == 0 && !sinIds.HasSkipped && !sinIds.HasWarning,
            $"selected={sinIds.SelectedIds.Count}");

        var nulos = CleaningProfileResolver.Resolve(catalogo, null);
        check(
            "Perfiles: una lista de IDs nula se trata como vacía sin lanzar",
            nulos.SelectedIds.Count == 0 && !nulos.HasWarning,
            "respuesta inesperada");
    }

    // ---------------------------------------------------------------------
    // Plan y guardas intactos
    // ---------------------------------------------------------------------
    private static void ComprobarGuardasDelPlan(Action<string, bool, string?> check)
    {
        var catalogo = CleaningCatalog.Default;
        var validador = new PlanValidator(catalogo);
        var gaming = CleaningProfilePresets.All[1];

        var aplicado = CleaningProfileResolver.Resolve(catalogo, gaming.GroupIds);
        var planPerfil = new CleanPlan
        {
            DryRun = true,
            AllowProtected = false,
            GroupIds = aplicado.SelectedIds.ToArray(),
        };
        var validacionPerfil = validador.Validate(planPerfil);

        check(
            "Perfiles: la selección resuelta produce un plan válido en simulación y sin AllowProtected",
            validacionPerfil.IsValid &&
            validacionPerfil.Groups.Count == aplicado.SelectedIds.Count &&
            validacionPerfil.Groups.All(g => g.Risk is RiskLevel.Safe or RiskLevel.Medium) &&
            planPerfil.DryRun &&
            !planPerfil.AllowProtected,
            string.Join(" ", validacionPerfil.Issues.Select(i => i.Message)));

        var planTrabajo = new CleanPlan
        {
            DryRun = false,
            AllowProtected = true,
            GroupIds = new[] { "temp_usuario", "trabajo_vscode" },
        };
        var validacionTrabajo = validador.Validate(planTrabajo);
        check(
            "Perfiles: un plan con Trabajo sigue rechazándose aunque AllowProtected sea true",
            !validacionTrabajo.IsValid &&
            validacionTrabajo.Issues.Any(i => i.Code == PlanValidationCode.WorkGroupNotAllowed),
            string.Join(" ", validacionTrabajo.Issues.Select(i => i.Code)));

        var planImportante = new CleanPlan
        {
            DryRun = false,
            AllowProtected = false,
            GroupIds = new[] { "windows_old" },
        };
        var validacionImportante = validador.Validate(planImportante);
        check(
            "Perfiles: un plan con Importante sigue exigiendo AllowProtected",
            !validacionImportante.IsValid &&
            validacionImportante.Issues.Any(i => i.Code == PlanValidationCode.ProtectedGroupNotAllowed),
            string.Join(" ", validacionImportante.Issues.Select(i => i.Code)));

        var planVacio = new CleanPlan
        {
            DryRun = true,
            AllowProtected = false,
            GroupIds = CleaningProfileResolver
                .Resolve(catalogo, catalogo.ProtectedGroups.Select(g => g.Id))
                .SelectedIds
                .ToArray(),
        };
        var validacionVacio = validador.Validate(planVacio);
        check(
            "Perfiles: omitir todos los protegidos no deja un plan ejecutable por accidente",
            !validacionVacio.IsValid &&
            validacionVacio.Issues.Any(i => i.Code == PlanValidationCode.EmptyGroupSelection),
            string.Join(" ", validacionVacio.Issues.Select(i => i.Code)));
    }

    // ---------------------------------------------------------------------
    // Aplicar un perfil no ejecuta ni toca el disco
    // ---------------------------------------------------------------------
    private static void ComprobarAplicacionSinEjecutar(
        Action<string, bool, string?> check,
        string root)
    {
        var directorio = Path.Combine(root, "aplicar-sin-ejecutar");
        Directory.CreateDirectory(directorio);
        var centinela = Path.Combine(directorio, "centinela.txt");
        File.WriteAllText(centinela, "no tocar", Utf8SinBom());
        var escrituraAntes = File.GetLastWriteTimeUtc(centinela);

        var seguro = new GroupDefinition
        {
            Id = "sintetico_seguro",
            Name = "Sintetico seguro",
            Risk = RiskLevel.Safe,
            DefaultState = GroupDefaultState.On,
            Kind = GroupKind.FolderContents,
            Entries = new[] { new GroupEntry { Path = directorio, Kind = GroupKind.FolderContents } },
        };
        var trabajo = new GroupDefinition
        {
            Id = "sintetico_trabajo",
            Name = "Sintetico trabajo",
            Risk = RiskLevel.Work,
            DefaultState = GroupDefaultState.Blocked,
            Kind = GroupKind.FolderContents,
            Entries = new[] { new GroupEntry { Path = directorio, Kind = GroupKind.FolderContents } },
        };
        var catalogoSintetico = new CleaningCatalog(new[] { seguro, trabajo });
        var perfil = new CleaningProfile
        {
            Id = "custom-prueba",
            Name = "Prueba",
            GroupIds = new[] { "sintetico_seguro", "sintetico_trabajo", "fantasma" },
            IsBuiltIn = false,
        };

        var resultado = CleaningProfileResolver.Resolve(catalogoSintetico, perfil.GroupIds);
        check(
            "Perfiles: aplicar un perfil solo resuelve IDs seleccionables y omite protegidos/desconocidos",
            resultado.SelectedIds.SequenceEqual(new[] { "sintetico_seguro" }) &&
            resultado.SkippedUnavailableIds.SequenceEqual(new[] { "sintetico_trabajo" }) &&
            resultado.SkippedUnknownIds.SequenceEqual(new[] { "fantasma" }) &&
            resultado.HasWarning,
            $"sel={string.Join(",", resultado.SelectedIds)} " +
            $"unav={string.Join(",", resultado.SkippedUnavailableIds)} " +
            $"unk={string.Join(",", resultado.SkippedUnknownIds)}");

        check(
            "Perfiles: aplicar un perfil no ejecuta ni toca el disco",
            File.Exists(centinela) &&
            File.ReadAllText(centinela, Encoding.UTF8) == "no tocar" &&
            File.GetLastWriteTimeUtc(centinela) == escrituraAntes &&
            Directory.GetFiles(directorio).Length == 1,
            $"existe={File.Exists(centinela)}");

        var plan = new CleanPlan
        {
            DryRun = true,
            AllowProtected = false,
            GroupIds = resultado.SelectedIds.ToArray(),
        };
        var validacion = new PlanValidator(catalogoSintetico).Validate(plan);
        check(
            "Perfiles: tras aplicar el perfil, el plan simulado sigue siendo válido y conserva DryRun",
            validacion.IsValid &&
            plan.DryRun &&
            !plan.AllowProtected &&
            validacion.Groups.Count == 1 &&
            validacion.Groups[0].Id == "sintetico_seguro" &&
            File.Exists(centinela),
            string.Join(" ", validacion.Issues.Select(i => i.Message)));
    }

    // ---------------------------------------------------------------------
    // Nombres, duplicados y límites
    // ---------------------------------------------------------------------
    private static void ComprobarNombresYLimites(Action<string, bool, string?> check)
    {
        var existentes = new List<CleaningProfile>
        {
            new()
            {
                Id = "custom-1",
                Name = "Mi perfil",
                GroupIds = new[] { "temp_usuario" },
                IsBuiltIn = false,
            },
            new()
            {
                Id = "custom-2",
                Name = "Sesión de edición",
                GroupIds = new[] { "d3d" },
                IsBuiltIn = false,
            },
        };

        check(
            "Perfiles: un nombre válido se normaliza con Trim y admite acentos",
            CleaningProfileRules.NormalizeName("  Mi perfil 2  ") == "Mi perfil 2" &&
            CleaningProfileRules.ValidateName("  Sesión de edición ", existentes, ignoreProfileId: "custom-2") is null &&
            CleaningProfileRules.ValidateName("  Otro nombre  ", existentes) is null,
            "validacion de nombres inesperada");

        check(
            "Perfiles: nombres vacíos, demasiado largos o con caracteres de control se rechazan",
            CleaningProfileRules.ValidateName(null, existentes) is not null &&
            CleaningProfileRules.ValidateName("", existentes) is not null &&
            CleaningProfileRules.ValidateName("   ", existentes) is not null &&
            CleaningProfileRules.ValidateName(
                new string('a', CleaningProfileRules.MaxNameLength + 1),
                existentes) is not null &&
            CleaningProfileRules.ValidateName(
                new string('a', CleaningProfileRules.MaxNameLength),
                existentes) is null &&
            CleaningProfileRules.ValidateName("a\nb", existentes) is not null &&
            CleaningProfileRules.ValidateName("a\tb", existentes) is not null,
            "se acepto un nombre invalido o se rechazo uno valido");

        check(
            "Perfiles: los nombres integrados están reservados sin distinguir mayúsculas ni espacios",
            new[] { "Esencial", "gaming", " STREAMING ", "personalizado" }
                .All(nombre =>
                    CleaningProfileRules.IsReservedName(nombre) &&
                    CleaningProfileRules.ValidateName(nombre, existentes) is not null) &&
            !CleaningProfileRules.IsReservedName("Mi esencial") &&
            CleaningProfileRules.ValidateName("Mi esencial", existentes) is null,
            "reserva de nombres inesperada");

        check(
            "Perfiles: nombres personalizados duplicados se rechazan sin distinguir mayúsculas",
            CleaningProfileRules.ValidateName("mi perfil", existentes) is not null &&
            CleaningProfileRules.ValidateName(" MI PERFIL ", existentes) is not null &&
            CleaningProfileRules.ValidateName("sesión de edición", existentes) is not null &&
            CleaningProfileRules.ValidateName("Mi perfil", existentes, ignoreProfileId: "custom-1") is null &&
            CleaningProfileRules.ValidateName(
                "Sesión de edición",
                existentes,
                ignoreProfileId: "custom-1") is not null,
            "deteccion de duplicados inesperada");

        var lleno = Enumerable.Range(0, CleaningProfileRules.MaxCustomProfiles)
            .Select(i => new CleaningProfile
            {
                Id = $"c-{i}",
                Name = $"Perfil {i}",
                GroupIds = new[] { "temp_usuario" },
                IsBuiltIn = false,
            })
            .ToList();

        check(
            "Perfiles: se rechaza crear más allá del máximo de perfiles personalizados",
            CleaningProfileRules.ValidateNew("Otro", new[] { "temp_usuario" }, lleno) is not null &&
            CleaningProfileRules.ValidateNew(
                "Otro",
                new[] { "temp_usuario" },
                lleno.Take(CleaningProfileRules.MaxCustomProfiles - 1)) is null &&
            CleaningProfileRules.ValidateUpdate(
                "c-0",
                "Perfil 0",
                new[] { "temp_usuario", "d3d" },
                lleno) is null,
            "limite de perfiles inesperado");

        var demasiados = Enumerable.Range(0, CleaningProfileRules.MaxGroupIds + 1)
            .Select(i => $"g{i}")
            .ToArray();

        check(
            "Perfiles: una selección vacía o con demasiados IDs se rechaza",
            CleaningProfileRules.ValidateNew("Nuevo", Array.Empty<string>(), Array.Empty<CleaningProfile>()) is not null &&
            CleaningProfileRules.ValidateNew("Nuevo", new[] { " ", "" }, Array.Empty<CleaningProfile>()) is not null &&
            CleaningProfileRules.ValidateNew("Nuevo", demasiados, Array.Empty<CleaningProfile>()) is not null &&
            CleaningProfileRules.ValidateNew(
                "Nuevo",
                demasiados.Take(CleaningProfileRules.MaxGroupIds),
                Array.Empty<CleaningProfile>()) is null &&
            CleaningProfileRules.ValidateUpdate("c-1", "Perfil 1", demasiados, lleno) is not null,
            "limite de IDs inesperado");

        var saneados = CleaningProfileRules.SanitizeGroupIds(
            new[] { " temp_usuario ", "TEMP_USUARIO", "", "   ", "d3d", "d3d" }
                .Concat(Enumerable.Range(0, 100).Select(i => $"extra{i}")));

        check(
            "Perfiles: los IDs se sanean (Trim, sin vacíos ni duplicados) y se limitan al máximo",
            saneados.Take(3).SequenceEqual(new[] { "temp_usuario", "d3d", "extra0" }) &&
            saneados.Count == CleaningProfileRules.MaxGroupIds &&
            CleaningProfileRules.SanitizeGroupIds(null).Count == 0,
            $"count={saneados.Count}");

        check(
            "Perfiles: actualizar un perfil inexistente se rechaza y renombrar al propio se permite",
            CleaningProfileRules.ValidateUpdate(
                "no-existe",
                "Nombre",
                new[] { "temp_usuario" },
                existentes) is not null &&
            CleaningProfileRules.ValidateUpdate(
                "custom-1",
                "Mi perfil",
                new[] { "temp_usuario", "d3d" },
                existentes) is null &&
            CleaningProfileRules.ValidateUpdate(
                "custom-1",
                "Sesión de edición",
                new[] { "temp_usuario" },
                existentes) is not null,
            "validacion de actualizacion inesperada");
    }

    // ---------------------------------------------------------------------
    // Persistencia JSON
    // ---------------------------------------------------------------------
    private static void ComprobarAlmacen(
        Action<string, bool, string?> check,
        string root)
    {
        var rutaPorDefecto = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "RongoBoostApp",
            "cleaning-profiles.json");

        check(
            "Perfiles: la ruta por defecto es %LOCALAPPDATA%\\RongoBoostApp\\cleaning-profiles.json",
            CleaningProfileStore.DefaultPath.Equals(rutaPorDefecto, StringComparison.OrdinalIgnoreCase) &&
            CleaningProfileStore.FileName == "cleaning-profiles.json" &&
            CleaningProfileStore.SchemaVersion == 1,
            CleaningProfileStore.DefaultPath);

        var rutaIda = Path.Combine(root, "ida", "sub", "cleaning-profiles.json");
        var almacenIda = new CleaningProfileStore(rutaIda);
        var personalizados = new List<CleaningProfile>
        {
            new()
            {
                Id = "custom-a",
                Name = "Mi perfil",
                Description = "Descripción A",
                GroupIds = new[] { "temp_usuario", "d3d" },
                IsBuiltIn = false,
            },
            new()
            {
                Id = "custom-b",
                Name = "Sesión de edición",
                GroupIds = new[] { "navegadores", "discord", "no_existe" },
                IsBuiltIn = false,
            },
        };

        var guardado = almacenIda.Save(personalizados);
        var leidos = almacenIda.Load();
        check(
            "Perfiles: ida y vuelta conserva Id, nombre, descripción e IDs en orden",
            guardado &&
            File.Exists(rutaIda) &&
            leidos.Count == 2 &&
            leidos[0].Id == "custom-a" &&
            leidos[0].Name == "Mi perfil" &&
            leidos[0].Description == "Descripción A" &&
            leidos[0].GroupIds.SequenceEqual(new[] { "temp_usuario", "d3d" }) &&
            leidos[1].Id == "custom-b" &&
            leidos[1].Name == "Sesión de edición" &&
            leidos[1].Description == CleaningProfileRules.DefaultCustomDescription &&
            leidos[1].GroupIds.SequenceEqual(new[] { "navegadores", "discord", "no_existe" }) &&
            leidos.All(p => !p.IsBuiltIn && !p.KeepsSelection),
            $"guardado={guardado} existe={File.Exists(rutaIda)} leidos={leidos.Count}");

        var json = File.Exists(rutaIda) ? File.ReadAllText(rutaIda, Encoding.UTF8) : string.Empty;
        check(
            "Perfiles: el JSON es versionado, camelCase y no persiste integrados",
            json.Contains("\"version\": 1", StringComparison.Ordinal) &&
            json.Contains("\"profiles\"", StringComparison.Ordinal) &&
            json.Contains("\"groupIds\"", StringComparison.Ordinal) &&
            !json.Contains("\"isBuiltIn\"", StringComparison.Ordinal) &&
            !json.Contains("Esencial", StringComparison.Ordinal),
            json.Length > 160 ? json[..160] : json);

        var rutaSoloCustom = Path.Combine(root, "solo-custom", "cleaning-profiles.json");
        var almacenSolo = new CleaningProfileStore(rutaSoloCustom);
        var guardadoSolo = almacenSolo.Save(new[]
        {
            CleaningProfilePresets.All[0],
            personalizados[0],
        });
        var leidosSolo = almacenSolo.Load();
        check(
            "Perfiles: Save ignora los perfiles integrados y solo persiste los personalizados",
            guardadoSolo &&
            leidosSolo.Count == 1 &&
            leidosSolo[0].Id == "custom-a",
            $"guardado={guardadoSolo} leidos={leidosSolo.Count}");

        // Archivo ausente, vacío, corrupto o raíz equivocada: lista vacía, sin lanzar.
        var rutaAusente = Path.Combine(root, "ausente", "cleaning-profiles.json");
        var rutaVacia = Path.Combine(root, "vacia", "cleaning-profiles.json");
        EscribirArchivo(rutaVacia, "   \r\n\t");
        var rutaRota = Path.Combine(root, "rota", "cleaning-profiles.json");
        EscribirArchivo(rutaRota, "{ \"version\": 1, \"profiles\": [ roto...");
        var rutaRaiz = Path.Combine(root, "raiz", "cleaning-profiles.json");
        EscribirArchivo(rutaRaiz, "[]");

        var ausencia = new CleaningProfileStore(rutaAusente).Load();
        var vacio = new CleaningProfileStore(rutaVacia).Load();
        var roto = new CleaningProfileStore(rutaRota).Load();
        var raiz = new CleaningProfileStore(rutaRaiz).Load();

        check(
            "Perfiles: archivo ausente, vacío, corrupto o raíz no-objeto da lista vacía sin lanzar",
            ausencia.Count == 0 && vacio.Count == 0 && roto.Count == 0 && raiz.Count == 0,
            $"ausente={ausencia.Count} vacio={vacio.Count} roto={roto.Count} raiz={raiz.Count}");

        // Formato estricto y versión exacta: cualquier campo desconocido o
        // versión distinta invalida el documento entero.
        var rutaCampoDoc = Path.Combine(root, "campo-doc", "cleaning-profiles.json");
        EscribirArchivo(
            rutaCampoDoc,
            "{\"version\":1,\"profiles\":[{\"id\":\"c\",\"name\":\"Válido\",\"groupIds\":[\"temp_usuario\"]}],\"campoRaro\":true}");
        var rutaCampoEntrada = Path.Combine(root, "campo-entrada", "cleaning-profiles.json");
        EscribirArchivo(
            rutaCampoEntrada,
            "{\"version\":1,\"profiles\":[{\"id\":\"c\",\"name\":\"Válido\",\"groupIds\":[\"temp_usuario\"],\"extra\":1}]}");
        var rutaVersion2 = Path.Combine(root, "version-2", "cleaning-profiles.json");
        EscribirArchivo(
            rutaVersion2,
            "{\"version\":2,\"profiles\":[{\"id\":\"c\",\"name\":\"Válido\",\"groupIds\":[\"temp_usuario\"]}]}");
        var rutaVersionCero = Path.Combine(root, "version-0", "cleaning-profiles.json");
        EscribirArchivo(
            rutaVersionCero,
            "{\"version\":0,\"profiles\":[{\"id\":\"c\",\"name\":\"Válido\",\"groupIds\":[\"temp_usuario\"]}]}");
        var rutaSinVersion = Path.Combine(root, "sin-version", "cleaning-profiles.json");
        EscribirArchivo(
            rutaSinVersion,
            "{\"profiles\":[{\"id\":\"c\",\"name\":\"Válido\",\"groupIds\":[\"temp_usuario\"]}]}");

        check(
            "Perfiles: campo desconocido o versión no admitida invalida el archivo entero sin lanzar",
            new CleaningProfileStore(rutaCampoDoc).Load().Count == 0 &&
            new CleaningProfileStore(rutaCampoEntrada).Load().Count == 0 &&
            new CleaningProfileStore(rutaVersion2).Load().Count == 0 &&
            new CleaningProfileStore(rutaVersionCero).Load().Count == 0 &&
            new CleaningProfileStore(rutaSinVersion).Load().Count == 0,
            "se acepto un documento no valido");

        // Tolerancia con datos desconocidos o entradas inválidas: se conservan
        // las entradas válidas saneadas y se omiten las demás.
        var rutaMixta = Path.Combine(root, "mixta", "cleaning-profiles.json");
        EscribirArchivo(
            rutaMixta,
            """
            {
              "version": 1,
              "profiles": [
                { "id": "ok-1", "name": "  Bueno  ", "description": "", "groupIds": [" temp_usuario ", "TEMP_USUARIO", "", "d3d"] },
                { "id": "sin-nombre", "name": "   ", "groupIds": ["temp_usuario"] },
                { "id": "dup-nombre", "name": "bueno", "groupIds": ["d3d"] },
                { "id": "ok-1", "name": "Otro id", "groupIds": ["d3d"] },
                { "id": "reservado", "name": "Gaming", "groupIds": ["d3d"] },
                { "id": "sin-ids", "name": "Sin ids", "groupIds": [" ", ""] },
                { "id": "ok-2", "name": "Segundo", "groupIds": ["navegadores", "fantasma", "trabajo_vscode"] },
                null
              ]
            }
            """);

        var leidosMixtos = new CleaningProfileStore(rutaMixta).Load();
        check(
            "Perfiles: tolera entradas inválidas o duplicadas y conserva las válidas saneadas",
            leidosMixtos.Count == 2 &&
            leidosMixtos[0].Id == "ok-1" &&
            leidosMixtos[0].Name == "Bueno" &&
            leidosMixtos[0].GroupIds.SequenceEqual(new[] { "temp_usuario", "d3d" }) &&
            leidosMixtos[0].Description == CleaningProfileRules.DefaultCustomDescription &&
            leidosMixtos[1].Id == "ok-2" &&
            leidosMixtos[1].GroupIds.SequenceEqual(new[] { "navegadores", "fantasma", "trabajo_vscode" }),
            $"leidos={leidosMixtos.Count}");

        var aplicadoFantasma = CleaningProfileResolver.Resolve(
            CleaningCatalog.Default,
            leidosMixtos.Count > 1 ? leidosMixtos[1].GroupIds : Array.Empty<string>());
        check(
            "Perfiles: un perfil guardado con IDs desconocidos o protegidos los omite con aviso al aplicarse",
            aplicadoFantasma.SelectedIds.SequenceEqual(new[] { "navegadores" }) &&
            aplicadoFantasma.SkippedUnknownIds.SequenceEqual(new[] { "fantasma" }) &&
            aplicadoFantasma.SkippedUnavailableIds.SequenceEqual(new[] { "trabajo_vscode" }) &&
            aplicadoFantasma.HasWarning,
            $"sel={string.Join(",", aplicadoFantasma.SelectedIds)} " +
            $"unk={string.Join(",", aplicadoFantasma.SkippedUnknownIds)} " +
            $"unav={string.Join(",", aplicadoFantasma.SkippedUnavailableIds)}");

        // Límite de perfiles también al persistir.
        var rutaLimite = Path.Combine(root, "limite", "cleaning-profiles.json");
        var muchosPerfiles = Enumerable.Range(0, CleaningProfileRules.MaxCustomProfiles + 5)
            .Select(i => new CleaningProfile
            {
                Id = $"c{i}",
                Name = $"Perfil {i}",
                GroupIds = new[] { "temp_usuario" },
                IsBuiltIn = false,
            })
            .ToList();
        var almacenLimite = new CleaningProfileStore(rutaLimite);
        var guardadoLimite = almacenLimite.Save(muchosPerfiles);
        var leidosLimite = almacenLimite.Load();
        check(
            "Perfiles: la persistencia respeta el máximo de perfiles personalizados",
            guardadoLimite &&
            leidosLimite.Count == CleaningProfileRules.MaxCustomProfiles &&
            leidosLimite[0].Id == "c0" &&
            leidosLimite[^1].Id == $"c{CleaningProfileRules.MaxCustomProfiles - 1}",
            $"guardado={guardadoLimite} leidos={leidosLimite.Count}");

        // Guardado sin permisos: contrato de mejor esfuerzo, no lanza y no
        // altera el archivo anterior.
        var rutaBloqueada = Path.Combine(root, "bloqueada", "cleaning-profiles.json");
        Directory.CreateDirectory(Path.GetDirectoryName(rutaBloqueada)!);
        var almacenBloqueado = new CleaningProfileStore(rutaBloqueada);
        almacenBloqueado.Save(new[] { personalizados[0] });

        var lanzo = false;
        var guardadoBloqueado = true;
        try
        {
            File.SetAttributes(rutaBloqueada, FileAttributes.ReadOnly);
            guardadoBloqueado = almacenBloqueado.Save(personalizados);
        }
        catch (Exception)
        {
            lanzo = true;
        }
        finally
        {
            try
            {
                File.SetAttributes(rutaBloqueada, FileAttributes.Normal);
            }
            catch (Exception)
            {
                // La limpieza final también sabe quitar el atributo.
            }
        }

        var trasFallo = almacenBloqueado.Load();
        check(
            "Perfiles: Save sin permisos devuelve false, no lanza y no altera el archivo anterior",
            !lanzo &&
            !guardadoBloqueado &&
            trasFallo.Count == 1 &&
            trasFallo[0].Id == "custom-a" &&
            trasFallo[0].Name == "Mi perfil",
            $"lanzo={lanzo} guardado={guardadoBloqueado} leidos={trasFallo.Count}");
    }

    // ---------------------------------------------------------------------
    // Utilidades de la suite
    // ---------------------------------------------------------------------
    private static void EscribirArchivo(string path, string content)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllText(path, content, Utf8SinBom());
    }

    private static UTF8Encoding Utf8SinBom() => new(encoderShouldEmitUTF8Identifier: false);

    private static void BorrarArbol(string raiz)
    {
        try
        {
            if (!Directory.Exists(raiz))
            {
                return;
            }

            foreach (var archivo in Directory.GetFiles(raiz, "*", SearchOption.AllDirectories))
            {
                try
                {
                    File.SetAttributes(archivo, FileAttributes.Normal);
                }
                catch (Exception)
                {
                    // Si no se puede, Directory.Delete lo informara y se ignora.
                }
            }

            Directory.Delete(raiz, recursive: true);
        }
        catch (Exception)
        {
            // Un residuo en %TEMP% no debe tumbar el SelfTest.
        }
    }
}
