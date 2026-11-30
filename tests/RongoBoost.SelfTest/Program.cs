using System.Diagnostics;
using System.Text.Json;
using RongoBoost.Core;
using RongoBoost.Core.Catalog;
using RongoBoost.Core.Models;
using RongoBoost.Core.Safety;
using RongoBoost.Core.Services;

// SelfTest minimo, sin frameworks externos.
// Imprime "SELFTEST OK" y devuelve 0 si todas las comprobaciones pasan.
// Cubre los modelos de dominio y las guardas de rutas (PathGuard).

var failures = 0;
var checks = 0;

// ---------------------------------------------------------------------
// ProductInfo (comprobacion preexistente)
// ---------------------------------------------------------------------
Check("ProductInfo.DisplayName tiene valor", !string.IsNullOrWhiteSpace(ProductInfo.DisplayName));
Check("ProductInfo.ShortName tiene valor", !string.IsNullOrWhiteSpace(ProductInfo.ShortName));

// ---------------------------------------------------------------------
// Modelos de dominio
// ---------------------------------------------------------------------
var grupoMinimo = new GroupDefinition { Id = "min", Name = "Minimo" };
Check(
    "GroupDefinition nace Medium, desactivado y sin rutas",
    grupoMinimo.Risk == RiskLevel.Medium &&
    !grupoMinimo.DefaultEnabled &&
    grupoMinimo.Paths.Count == 0);
Check(
    "GroupDefinition nace con estado Off y sin entradas",
    grupoMinimo.DefaultState == GroupDefaultState.Off &&
    grupoMinimo.Entries.Count == 0 &&
    grupoMinimo.Services.Count == 0);

var grupoDemo = new GroupDefinition
{
    Id = "demo",
    Name = "Demo",
    Section = "SEGURO",
    Risk = RiskLevel.Safe,
    DefaultState = GroupDefaultState.On,
    Kind = GroupKind.FolderContents,
    Entries = new[] { new GroupEntry { Path = @"C:\Windows\Temp" } },
    Description = "Grupo de prueba",
};
Check(
    "GroupDefinition conserva identidad, riesgo y rutas",
    grupoDemo.Id == "demo" &&
    grupoDemo.Risk == RiskLevel.Safe &&
    grupoDemo.Kind == GroupKind.FolderContents &&
    grupoDemo.Paths.Count == 1 &&
    grupoDemo.Paths[0] == @"C:\Windows\Temp");
Check(
    "GroupEntry nace como contenido, sin filtros, exclusiones ni edad",
    grupoDemo.Entries[0].Kind == GroupKind.FolderContents &&
    grupoDemo.Entries[0].Excludes.Count == 0 &&
    grupoDemo.Entries[0].MinAgeDays == 0 &&
    grupoDemo.Entries[0].Filter is null &&
    grupoDemo.Entries[0].Note is null &&
    !grupoDemo.Entries[0].Recursive);
Check(
    "Paths es una vista derivada de las entradas",
    grupoDemo.Entries.Select(entrada => entrada.Path).SequenceEqual(grupoDemo.Paths));

var scanDemo = new GroupScanResult { GroupId = "demo", SizeBytes = 1024, FileCount = 2 };
Check(
    "GroupScanResult admite Entries null y sin motivo de omision",
    scanDemo.Entries is null && scanDemo.SkippedReason is null);

var cleanDemo = new CleanResult
{
    GroupId = "demo",
    FreedBytes = 1024,
    Status = CleanStatus.Simulated,
};
Check(
    "CleanResult conserva estado de simulacion",
    cleanDemo.Status == CleanStatus.Simulated && cleanDemo.FreedBytes == 1024);

// ---------------------------------------------------------------------
// PathGuard: rutas permitidas
// ---------------------------------------------------------------------
var guard = PathGuard.CreateDefault();
var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
var programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);

var oneDrive = Environment.GetEnvironmentVariable("OneDrive");
if (string.IsNullOrWhiteSpace(oneDrive))
{
    oneDrive = Path.Combine(profile, "OneDrive");
}

Check(@"C:\Windows\Temp esta permitida", guard.IsUnderAllowedRoot(@"C:\Windows\Temp"));
Check(@"C:\Windows\Temp no esta bloqueada", !guard.IsBlocked(@"C:\Windows\Temp"));
Check(@"C:\Windows.old esta permitida", guard.IsUnderAllowedRoot(@"C:\Windows.old"));
Check(@"C:\$WinREAgent esta permitida", guard.IsUnderAllowedRoot(@"C:\$WinREAgent"));
Check(
    @"C:\Windows\SoftwareDistribution\Download esta permitida",
    guard.IsUnderAllowedRoot(@"C:\Windows\SoftwareDistribution\Download"));

var programFilesSample = Path.Combine(programFiles, "Ejemplo", "x");
Check(
    "Program Files queda cubierta como raiz",
    guard.IsUnderAllowedRoot(programFilesSample) && !guard.IsBlocked(programFilesSample));

var localAppDataSample = Path.Combine(localAppData, "Temp", "x");
Check(
    "LocalAppData esta exenta del veto del perfil",
    guard.IsUnderAllowedRoot(localAppDataSample) && !guard.IsBlocked(localAppDataSample));

var tempSample = Path.Combine(Path.GetTempPath(), "ejemplo.txt");
Check("%TEMP%\\ejemplo.txt esta permitida", guard.IsUnderAllowedRoot(tempSample));
Check("%TEMP%\\ejemplo.txt no esta bloqueada", !guard.IsBlocked(tempSample));

// ---------------------------------------------------------------------
// PathGuard: rutas vetadas del sistema
// ---------------------------------------------------------------------
Check(@"C:\Windows\System32\config esta bloqueada", guard.IsBlocked(@"C:\Windows\System32\config"));
Check(@"C:\Windows\SysWOW64\x esta bloqueada", guard.IsBlocked(@"C:\Windows\SysWOW64\x"));
Check(@"C:\Windows\WinSxS\x esta bloqueada", guard.IsBlocked(@"C:\Windows\WinSxS\x"));
Check(@"C:\Windows\Installer\x esta bloqueada", guard.IsBlocked(@"C:\Windows\Installer\x"));
Check(
    @"ProgramData\Microsoft\Windows Defender esta bloqueada",
    guard.IsBlocked(Path.Combine(programData, "Microsoft", "Windows Defender", "x")));
Check(
    @"C:\Windows\System32\config no es segura de borrar",
    !guard.IsSafeToDelete(@"C:\Windows\System32\config"));

// ---------------------------------------------------------------------
// PathGuard: datos del usuario y de trabajo
// ---------------------------------------------------------------------
Check(
    "Documentos esta bloqueada",
    guard.IsBlocked(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "x")));
Check(
    "Descargas esta bloqueada",
    guard.IsBlocked(Path.Combine(profile, "Downloads", "x")));
Check(
    "Escritorio esta bloqueado",
    guard.IsBlocked(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "x")));
Check("OneDrive esta bloqueado", guard.IsBlocked(Path.Combine(oneDrive, "x")));
Check(".nuget esta bloqueado", guard.IsBlocked(Path.Combine(profile, ".nuget", "packages")));
Check(".gradle esta bloqueado", guard.IsBlocked(Path.Combine(profile, ".gradle", "caches")));
Check(".m2 esta bloqueado", guard.IsBlocked(Path.Combine(profile, ".m2", "repository")));
Check(".ollama esta bloqueado", guard.IsBlocked(Path.Combine(profile, ".ollama", "models")));
Check(
    @"Docker\wsl esta bloqueado bajo LocalAppData",
    guard.IsBlocked(Path.Combine(localAppData, "Docker", "wsl", "data")));
Check("conda (miniconda3) esta bloqueado", guard.IsBlocked(Path.Combine(profile, "miniconda3", "pkgs")));

// ---------------------------------------------------------------------
// PathGuard: contencion, normalizacion y trucos de ruta
// ---------------------------------------------------------------------
var inventada = Path.Combine(@"C:\", "ZZ_NoPermitida_" + Guid.NewGuid().ToString("N"), "x");
Check(
    "Una ruta inventada fuera de las raices no se permite",
    !guard.IsUnderAllowedRoot(inventada) && !guard.IsSafeToDelete(inventada));

Check("El CWD no es una raiz permitida", !guard.IsUnderAllowedRoot(Environment.CurrentDirectory));

Check(
    "'C:' normaliza a la raiz 'C:\\'",
    PathGuard.TryNormalize("C:", out var unidadDesnuda) && unidadDesnuda == @"C:\");
Check(
    "'C:\\' normaliza a la raiz 'C:\\'",
    PathGuard.TryNormalize(@"C:\", out var raiz) && raiz == @"C:\");
Check(
    "La unidad desnuda no es raiz ni es borrable",
    !guard.IsUnderAllowedRoot("C:") && !guard.IsSafeToDelete(@"C:\"));

Check(
    "'..' no permite escapar a System32",
    guard.IsBlocked(@"C:\Windows\Temp\..\System32\x") &&
    !guard.IsSafeToDelete(@"C:\Windows\Temp\..\System32\x"));

Check(
    "Los separadores dobles se normalizan",
    PathGuard.TryNormalize(@"C:\Windows\\Temp", out var doble) &&
    doble == @"C:\Windows\Temp");

Check(
    "Las comparaciones no distinguen mayusculas",
    guard.IsUnderAllowedRoot(@"c:\windows\temp") &&
    guard.IsBlocked(@"C:\WINDOWS\SYSTEM32\x"));

// ---------------------------------------------------------------------
// Catalogo de grupos (T3): estructura, riesgos y seguridad
// ---------------------------------------------------------------------
var catalogo = CleaningCatalog.Default;
var todos = catalogo.All;
var idsCatalogo = todos.Select(g => g.Id).ToArray();

Check("El catalogo tiene exactamente 44 grupos", todos.Count == 44, $"Hay {todos.Count}");
Check("13 grupos de riesgo Seguro", catalogo.ByRisk(RiskLevel.Safe).Count == 13);
Check("18 grupos de riesgo Medio", catalogo.ByRisk(RiskLevel.Medium).Count == 18);
Check("3 grupos de riesgo Importante", catalogo.ByRisk(RiskLevel.Important).Count == 3);
Check("10 grupos de riesgo Trabajo", catalogo.ByRisk(RiskLevel.Work).Count == 10);

Check(
    "Reparto por seccion 8/10/6/10/8/2",
    todos.Count(g => g.Section == "USUARIO") == 8 &&
    todos.Count(g => g.Section == "SISTEMA") == 10 &&
    todos.Count(g => g.Section == "APLICACIONES") == 6 &&
    todos.Count(g => g.Section == "TRABAJO (PROTEGIDO)") == 10 &&
    todos.Count(g => g.Section == "TRABAJO (OPCIONAL, MEDIO)") == 8 &&
    todos.Count(g => g.Section == "SOLO CON -PROFUNDO") == 2);

Check("Ningun Id esta vacio", idsCatalogo.All(id => !string.IsNullOrWhiteSpace(id)));
Check(
    "Los 44 Ids son unicos",
    idsCatalogo.Distinct(StringComparer.OrdinalIgnoreCase).Count() == idsCatalogo.Length);
Check("GetById encuentra los 44 grupos", idsCatalogo.All(id => catalogo.GetById(id) is not null));
Check("GetById no distingue mayusculas", catalogo.GetById("TEMP_USUARIO")?.Id == "temp_usuario");
Check("GetById devuelve null si el Id no existe", catalogo.GetById("no_existe") is null);
Check(
    "Todos los grupos tienen nombre y descripcion",
    todos.All(g => !string.IsNullOrWhiteSpace(g.Name) && !string.IsNullOrWhiteSpace(g.Description)));

Check(
    "Los 31 grupos ejecutables son Seguro o Medio",
    catalogo.ExecutableGroups.Count == 31 &&
    catalogo.ExecutableGroups.All(g => g.Risk is RiskLevel.Safe or RiskLevel.Medium));
Check(
    "Los 13 grupos protegidos son Importante o Trabajo",
    catalogo.ProtectedGroups.Count == 13 &&
    catalogo.ProtectedGroups.All(g => g.Risk is RiskLevel.Important or RiskLevel.Work));
Check(
    "Ningun grupo Importante o Trabajo es ejecutable",
    !catalogo.ExecutableGroups.Any(g => g.Risk is RiskLevel.Important or RiskLevel.Work));

Check(
    "Los 13 grupos Seguro vienen marcados por defecto",
    catalogo.ByRisk(RiskLevel.Safe).All(g => g.DefaultEnabled));
Check(
    "Ningun grupo Medio viene marcado por defecto",
    catalogo.ByRisk(RiskLevel.Medium).All(g => !g.DefaultEnabled));
Check(
    "Ningun grupo Importante o Trabajo viene marcado por defecto",
    catalogo.ProtectedGroups.All(g => !g.DefaultEnabled));

Check(
    "windows_old y dism solo se ofrecen en la fase profunda",
    catalogo.GetById("windows_old")?.SoloProfundo == true &&
    catalogo.GetById("dism")?.SoloProfundo == true);
Check("Solo windows_old y dism son SoloProfundo", todos.Count(g => g.SoloProfundo) == 2);
Check("La papelera es informativa (solo se mide)", catalogo.GetById("papelera")?.IsInformational == true);
Check("Solo la papelera es informativa", todos.Count(g => g.IsInformational) == 1);
Check(
    "papelera usa RecycleBin, dism DeepComponent y windows_old borra contenido",
    catalogo.GetById("papelera")?.Kind == GroupKind.RecycleBin &&
    catalogo.GetById("dism")?.Kind == GroupKind.DeepComponent &&
    catalogo.GetById("windows_old")?.Kind == GroupKind.FolderContents);

Check(
    "13 grupos con estado On (Seguro)",
    todos.Count(g => g.DefaultState == GroupDefaultState.On) == 13);
Check(
    "18 grupos con estado Off (Medio)",
    todos.Count(g => g.DefaultState == GroupDefaultState.Off) == 18);
Check(
    "13 grupos con estado Blocked (Importante y Trabajo)",
    todos.Count(g => g.DefaultState == GroupDefaultState.Blocked) == 13);
Check(
    "El estado por defecto se deriva del riesgo",
    catalogo.ByRisk(RiskLevel.Safe).All(g => g.DefaultState == GroupDefaultState.On) &&
    catalogo.ByRisk(RiskLevel.Medium).All(g => g.DefaultState == GroupDefaultState.Off) &&
    catalogo.ProtectedGroups.All(g => g.DefaultState == GroupDefaultState.Blocked));

Check(
    "Los temporales de %TEMP% exigen 7 dias",
    EdadesDeEntrada(catalogo, "temp_usuario").SequenceEqual(new[] { 7 }));
Check(
    "Windows\\Temp exige 7 dias",
    EdadesDeEntrada(catalogo, "windows_temp").SequenceEqual(new[] { 7 }));
Check(
    "Los registros de Windows exigen 30 dias",
    EdadesDeEntrada(catalogo, "windows_logs").SequenceEqual(new[] { 30 }));
Check(
    "Los instaladores de NVIDIA exigen 2 dias (-DiasNvidia)",
    catalogo.GetById("nv_uf")!.Entries
        .Where(entrada => entrada.Kind == GroupKind.File)
        .All(entrada => entrada.MinAgeDays == 2));
Check(
    "Ningun otro grupo tiene antiguedad minima",
    todos
        .Where(g => g.Id is not ("temp_usuario" or "windows_temp" or "windows_logs" or "nv_uf"))
        .All(g => g.Entries.All(entrada => entrada.MinAgeDays == 0)));

// ---------------------------------------------------------------------
// Catalogo: entradas por grupo (modelo de T4)
// ---------------------------------------------------------------------
Check(
    "Todos los grupos ejecutables declaran al menos una entrada",
    catalogo.ExecutableGroups.All(g => g.Entries.Count > 0));
Check(
    "Solo papelera y dism no declaran entradas",
    todos.Where(g => g.Entries.Count == 0).Select(g => g.Id)
        .OrderBy(id => id, StringComparer.Ordinal)
        .SequenceEqual(new[] { "dism", "papelera" }));
Check(
    "Todas las entradas tienen ruta y edad no negativa",
    todos.SelectMany(g => g.Entries).All(entrada =>
        !string.IsNullOrWhiteSpace(entrada.Path) && entrada.MinAgeDays >= 0));
Check(
    "Todas las entradas usan un Kind valido de entrada",
    todos.SelectMany(g => g.Entries).All(entrada => EsKindDeEntrada(entrada.Kind)));

var gruposMigrados = new Dictionary<string, GroupKind[]>(StringComparer.Ordinal)
{
    ["opencode"] = new[] { GroupKind.Pattern, GroupKind.File },
    ["dumps"] = new[] { GroupKind.File, GroupKind.FolderContents, GroupKind.FolderContents },
    ["nv_uf"] = new[]
    {
        GroupKind.SearchDirectory,
        GroupKind.File,
        GroupKind.File,
        GroupKind.File,
        GroupKind.File,
    },
    ["trabajo_vscode"] = new[]
    {
        GroupKind.FolderContents,
        GroupKind.FolderPath,
        GroupKind.FolderPath,
        GroupKind.FolderPath,
    },
    ["trabajo_vs"] = new[] { GroupKind.Pattern, GroupKind.FolderPath, GroupKind.FolderPath },
    ["trabajo_docker"] = new[] { GroupKind.FolderPath, GroupKind.Pattern },
};

Check(
    "Los 6 grupos mixtos conservan sus Kinds por entrada",
    gruposMigrados.All(par => catalogo.GetById(par.Key)!.Entries
        .Select(entrada => entrada.Kind).SequenceEqual(par.Value)),
    string.Join(
        " | ",
        gruposMigrados
            .Where(par => !catalogo.GetById(par.Key)!.Entries
                .Select(entrada => entrada.Kind).SequenceEqual(par.Value))
            .Select(par => par.Key)));

var miniaturasGrupo = catalogo.GetById("miniaturas")!;
Check(
    "miniaturas filtra thumbcache_*.db e iconcache_*.db",
    miniaturasGrupo.Entries.Count == 2 &&
    miniaturasGrupo.Entries.All(entrada => entrada.Kind == GroupKind.File) &&
    miniaturasGrupo.Entries.Select(entrada => entrada.Filter)
        .OrderBy(filtro => filtro, StringComparer.Ordinal)
        .SequenceEqual(new[] { "iconcache_*.db", "thumbcache_*.db" }));

var opencodeGrupo = catalogo.GetById("opencode")!;
Check(
    "opencode separa el staging (Pattern) del instalador (File)",
    opencodeGrupo.Entries.Count == 2 &&
    opencodeGrupo.Entries[0].Kind == GroupKind.Pattern &&
    opencodeGrupo.Entries[0].Path.EndsWith(
        "ai.opencode.desktop.update-*",
        StringComparison.OrdinalIgnoreCase) &&
    opencodeGrupo.Entries[1].Kind == GroupKind.File &&
    opencodeGrupo.Entries[1].Filter == "installer.exe");

var nvUfGrupo = catalogo.GetById("nv_uf")!;
Check(
    "nv_uf busca post-processing y barre instaladores recursivamente",
    nvUfGrupo.Entries.Any(entrada =>
        entrada.Kind == GroupKind.SearchDirectory &&
        entrada.Filter == "post-processing" &&
        entrada.Recursive) &&
    nvUfGrupo.Entries.Where(entrada => entrada.Kind == GroupKind.File)
        .Select(entrada => entrada.Filter)
        .OrderBy(filtro => filtro, StringComparer.Ordinal)
        .SequenceEqual(new[] { "*.7z", "*.cab", "*.exe", "*.zip" }) &&
    nvUfGrupo.Entries.Where(entrada => entrada.Kind == GroupKind.File)
        .All(entrada => entrada.MinAgeDays == 2 && entrada.Recursive));

Check(
    "wu_download declara los servicios wuauserv, bits y dosvc",
    catalogo.GetById("wu_download")!.Services
        .SequenceEqual(new[] { "wuauserv", "bits", "dosvc" }));
Check(
    "Solo wu_download declara servicios",
    todos.Count(g => g.Services.Count > 0) == 1);

Check(
    "temp_usuario excluye opencode y cbs conserva CBS.log",
    catalogo.GetById("temp_usuario")!.Entries
        .Any(entrada => entrada.Excludes.Contains("opencode", StringComparer.OrdinalIgnoreCase)) &&
    catalogo.GetById("cbs")!.Entries
        .Any(entrada => entrada.Excludes.Contains("CBS.log", StringComparer.OrdinalIgnoreCase)));

// ---------------------------------------------------------------------
// Catalogo: PathGuard sobre los grupos ejecutables (Seguro y Medio)
// ---------------------------------------------------------------------
var windowsDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
var carpetasVetadas = new List<string>
{
    Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
    Path.Combine(profile, "Downloads"),
    Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
    oneDrive,
    Path.Combine(profile, ".nuget"),
    Path.Combine(profile, ".gradle"),
    Path.Combine(profile, ".m2"),
    Path.Combine(profile, ".conda"),
    Path.Combine(profile, ".ollama"),
    Path.Combine(localAppData, "Docker", "wsl"),
    Path.Combine(windowsDir, "System32"),
    Path.Combine(windowsDir, "SysWOW64"),
    Path.Combine(windowsDir, "WinSxS"),
    Path.Combine(windowsDir, "Installer"),
};

Check(
    "Los grupos ejecutables declaran rutas",
    catalogo.ExecutableGroups.All(g => g.Paths.Count > 0));

foreach (var grupo in catalogo.ExecutableGroups)
{
    var rutasBase = grupo.Paths.Select(RutaBase).ToArray();

    // Un grupo ejecutable solo puede apuntar a ruinas regenerables dentro de
    // una raiz permitida. La unica excepcion declarada es borrar el arbol
    // entero de una raiz permitida (winreagent): PathGuard lo rechaza y el
    // grupo queda marcado para que el motor no lo ejecute a ciegas.
    var noSeguras = rutasBase
        .Where(b => !RutaAceptadaPorGuarda(guard, b, grupo.DeletesWholeRoot))
        .ToArray();
    Check(
        $"{grupo.Id}: rutas base aceptadas por PathGuard",
        noSeguras.Length == 0,
        string.Join(" | ", noSeguras));

    var enCarpetaVetada = rutasBase
        .Where(b => carpetasVetadas.Any(v => EstaDentro(b, v)))
        .ToArray();
    Check(
        $"{grupo.Id}: ninguna ruta cae en carpeta personal, cache de trabajo ni arbol del sistema",
        enCarpetaVetada.Length == 0,
        string.Join(" | ", enCarpetaVetada));
}

foreach (var grupo in catalogo.ExecutableGroups)
{
    // Por entrada: una ruta de contenido o de archivo debe ser borrable; una
    // entrada de un grupo que apunta a una raiz permitida entera solo puede
    // declarar el contenido de esa raiz (PathGuard rechaza la raiz).
    var entradasNoSeguras = grupo.Entries
        .Where(entrada => !EntradaAceptadaPorGuarda(guard, entrada.Path, grupo.DeletesWholeRoot))
        .Select(entrada => entrada.Path)
        .ToArray();
    Check(
        $"{grupo.Id}: cada entrada pasa PathGuard",
        entradasNoSeguras.Length == 0,
        string.Join(" | ", entradasNoSeguras));
}

Check(
    "Solo papelera y dism no declaran rutas",
    todos.Where(g => g.Paths.Count == 0).Select(g => g.Id).OrderBy(id => id, StringComparer.Ordinal)
        .SequenceEqual(new[] { "dism", "papelera" }));

Check(
    "Solo winreagent y windows_old borran una raiz permitida entera",
    todos.Where(g => g.DeletesWholeRoot).Select(g => g.Id)
        .OrderBy(id => id, StringComparer.Ordinal)
        .SequenceEqual(new[] { "windows_old", "winreagent" }));

foreach (var id in new[] { "winreagent", "windows_old" })
{
    var grupo = catalogo.GetById(id)!;
    Check(
        $"{id}: PathGuard rechaza borrar la raiz entera",
        grupo.Paths.Count == 1 &&
        guard.IsAllowedRoot(grupo.Paths[0]) &&
        !guard.IsSafeToDelete(grupo.Paths[0]),
        string.Join(" | ", grupo.Paths));
    Check(
        $"{id}: la raiz se marca y solo se toca su contenido",
        grupo.DeletesWholeRoot &&
        grupo.Entries.Count == 1 &&
        grupo.Entries[0].Kind == GroupKind.FolderContents &&
        grupo.Entries[0].Path.Equals(grupo.Paths[0], StringComparison.OrdinalIgnoreCase));
}

// ---------------------------------------------------------------------
// Catalogo: trabajo protegido (nunca se ejecuta)
// ---------------------------------------------------------------------
foreach (var grupo in catalogo.ByRisk(RiskLevel.Work))
{
    Check(
        $"{grupo.Id}: es Trabajo, protegido y no ejecutable",
        grupo.Risk == RiskLevel.Work &&
        catalogo.ProtectedGroups.Contains(grupo) &&
        !catalogo.ExecutableGroups.Contains(grupo));
    Check(
        $"{grupo.Id}: ninguna ruta es una raiz permitida completa",
        grupo.Paths.Count > 0 &&
        grupo.Paths.All(p => !guard.IsAllowedRoot(RutaBase(p))));
}

Check(
    "trabajo_build: .gradle y .m2 estan vetados por PathGuard",
    RutasBloqueadas(catalogo, "trabajo_build", @".gradle\caches", @".m2\repository"));
Check(
    "trabajo_vs: .nuget\\packages esta vetado por PathGuard",
    RutasBloqueadas(catalogo, "trabajo_vs", @".nuget\packages"));
Check(
    "trabajo_vscode: .vscode\\extensions esta vetado por PathGuard",
    RutasBloqueadas(catalogo, "trabajo_vscode", @".vscode\extensions"));
Check(
    "trabajo_python: .conda\\envs esta vetado por PathGuard",
    RutasBloqueadas(catalogo, "trabajo_python", @".conda\envs"));
Check(
    "trabajo_ollama: .ollama\\models esta vetado por PathGuard",
    RutasBloqueadas(catalogo, "trabajo_ollama", @".ollama\models"));
Check(
    "trabajo_docker: Docker\\wsl esta vetado por PathGuard",
    RutasBloqueadas(catalogo, "trabajo_docker", @"Docker\wsl"));

// ---------------------------------------------------------------------
// Catalogo: deteccion de aplicaciones y condiciones de entorno
// ---------------------------------------------------------------------
var deteccionesEsperadas = new Dictionary<string, (RiskLevel Risk, string Detection)>(StringComparer.Ordinal)
{
    ["trabajo_vscode"] = (RiskLevel.Work, "vscode"),
    ["trabajo_vs"] = (RiskLevel.Work, "visualstudio"),
    ["trabajo_jetbrains"] = (RiskLevel.Work, "jetbrains"),
    ["trabajo_build"] = (RiskLevel.Work, "dev"),
    ["trabajo_python"] = (RiskLevel.Work, "python"),
    ["trabajo_ollama"] = (RiskLevel.Work, "ollama"),
    ["trabajo_docker"] = (RiskLevel.Work, "docker"),
    ["trabajo_adobe"] = (RiskLevel.Work, "adobe"),
    ["trabajo_resolve"] = (RiskLevel.Work, "resolve"),
    ["trabajo_ofimatica"] = (RiskLevel.Work, "office"),
    ["op_vscode"] = (RiskLevel.Medium, "vscode"),
    ["op_jetbrains"] = (RiskLevel.Medium, "jetbrains"),
    ["op_pip"] = (RiskLevel.Medium, "python"),
    ["op_npm"] = (RiskLevel.Medium, "node"),
    ["op_nuget"] = (RiskLevel.Medium, "visualstudio"),
    ["op_adobe_media"] = (RiskLevel.Medium, "adobe"),
    ["op_resolve"] = (RiskLevel.Medium, "resolve"),
    ["op_capcut"] = (RiskLevel.Medium, "capcut"),
};

Check(
    "18 grupos dependen de una deteccion",
    todos.Count(g => g.RequiresDetection is not null) == deteccionesEsperadas.Count);
Check(
    "Los grupos con deteccion son los del script",
    todos.Where(g => g.RequiresDetection is not null).Select(g => g.Id)
        .OrderBy(id => id, StringComparer.Ordinal)
        .SequenceEqual(deteccionesEsperadas.Keys.OrderBy(id => id, StringComparer.Ordinal)));
Check(
    "Cada grupo con deteccion conserva su riesgo y su id de deteccion",
    deteccionesEsperadas.All(par =>
        catalogo.GetById(par.Key) is { RequiresDetection: not null } grupo &&
        grupo.Risk == par.Value.Risk &&
        string.Equals(grupo.RequiresDetection, par.Value.Detection, StringComparison.Ordinal)));

Check(
    "Solo los 4 grupos de NVIDIA exigen la condicion nvidia",
    todos.Where(g => g.RequiresCondition is not null).Select(g => g.Id)
        .OrderBy(id => id, StringComparer.Ordinal)
        .SequenceEqual(new[] { "gpu_nvidia", "nv_logs_sys", "nv_logs_user", "nv_uf" }));
Check(
    "Ningun grupo con condicion deja de ser Seguro o Medio",
    todos.Where(g => g.RequiresCondition is not null)
        .All(g => g.Risk is RiskLevel.Safe or RiskLevel.Medium));

// ---------------------------------------------------------------------
// T5: escaner de inventario y sonda de entorno
// ---------------------------------------------------------------------
var raizTemp = Path.Combine(Path.GetTempPath(), "omega-selftest-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(raizTemp);
try
{
    // --- FolderContents: antiguedad y exclusiones ---
    var dirContenido = Path.Combine(raizTemp, "contenido");
    EscribirArchivo(Path.Combine(dirContenido, "viejo.bin"), 100, diasDeAntiguedad: 10);
    EscribirArchivo(Path.Combine(dirContenido, "nuevo.bin"), 200);
    EscribirArchivo(Path.Combine(dirContenido, "conservar.bin"), 300, diasDeAntiguedad: 10);

    var resultadoContenido = Escanear(Grupo(
        "contenido",
        new GroupEntry
        {
            Path = dirContenido,
            Kind = GroupKind.FolderContents,
            Excludes = new[] { "conservar.bin" },
            MinAgeDays = 7,
        }));
    var entradasContenido = resultadoContenido.Entries ?? Array.Empty<ScanEntry>();
    Check(
        "FolderContents: MinAgeDays solo cuenta los elementos viejos",
        resultadoContenido.SizeBytes == 100 && resultadoContenido.FileCount == 1,
        $"size={resultadoContenido.SizeBytes} files={resultadoContenido.FileCount}");
    Check(
        "FolderContents: Excludes respeta el nombre y no cuenta el archivo",
        entradasContenido.Count == 1 &&
        entradasContenido[0].Path.EndsWith("viejo.bin", StringComparison.OrdinalIgnoreCase),
        string.Join(" | ", entradasContenido.Select(entrada => entrada.Path)));
    Check(
        "FolderContents: un grupo medido no lleva motivo de omision",
        resultadoContenido.SkippedReason is null);

    // --- FolderPath: mide la carpeta entera ---
    var dirCompleto = Path.Combine(raizTemp, "completo");
    EscribirArchivo(Path.Combine(dirCompleto, "a.bin"), 60);
    EscribirArchivo(Path.Combine(dirCompleto, "sub", "b.bin"), 40);
    var resultadoCompleto = Escanear(Grupo(
        "completo",
        new GroupEntry { Path = dirCompleto, Kind = GroupKind.FolderPath }));
    var entradasCompleto = resultadoCompleto.Entries ?? Array.Empty<ScanEntry>();
    Check(
        "FolderPath: mide todo el subarbol y el ejemplo es la carpeta",
        resultadoCompleto.SizeBytes == 100 &&
        resultadoCompleto.FileCount == 2 &&
        entradasCompleto.Count == 1 &&
        entradasCompleto[0].Path.Equals(dirCompleto, StringComparison.OrdinalIgnoreCase),
        $"size={resultadoCompleto.SizeBytes} files={resultadoCompleto.FileCount}");

    // --- File: filtro glob, ';', recursion ---
    var dirFiltro = Path.Combine(raizTemp, "filtro");
    EscribirArchivo(Path.Combine(dirFiltro, "a.tmp"), 10);
    EscribirArchivo(Path.Combine(dirFiltro, "b.log"), 20);
    EscribirArchivo(Path.Combine(dirFiltro, "sub", "c.tmp"), 30);
    EscribirArchivo(Path.Combine(dirFiltro, "sub", "deep", "d.tmp"), 40);

    var filePlano = Escanear(Grupo(
        "file-plano",
        new GroupEntry { Path = dirFiltro, Kind = GroupKind.File, Filter = "*.tmp" }));
    Check(
        "File con filtro sin recursion mide solo el nivel directo",
        filePlano.SizeBytes == 10 && filePlano.FileCount == 1,
        $"size={filePlano.SizeBytes} files={filePlano.FileCount}");

    var fileRecursivo = Escanear(Grupo(
        "file-recursivo",
        new GroupEntry
        {
            Path = dirFiltro,
            Kind = GroupKind.File,
            Filter = "*.tmp",
            Recursive = true,
        }));
    Check(
        "File con filtro y Recursive mide todo el subarbol",
        fileRecursivo.SizeBytes == 80 && fileRecursivo.FileCount == 3,
        $"size={fileRecursivo.SizeBytes} files={fileRecursivo.FileCount}");

    var fileMulti = Escanear(Grupo(
        "file-multi",
        new GroupEntry
        {
            Path = dirFiltro,
            Kind = GroupKind.File,
            Filter = "*.tmp;*.log",
            Recursive = true,
        }));
    Check(
        "File admite varios patrones separados por ';'",
        fileMulti.SizeBytes == 100 && fileMulti.FileCount == 4,
        $"size={fileMulti.SizeBytes} files={fileMulti.FileCount}");

    // --- Pattern: un segmento frente a recursivo ---
    var dirPatron = Path.Combine(raizTemp, "patron");
    EscribirArchivo(Path.Combine(dirPatron, "User Data", "Perfil1", "Cache", "uno.bin"), 11);
    EscribirArchivo(Path.Combine(dirPatron, "User Data", "Perfil1", "Nested", "Cache", "dos.bin"), 33);
    var rutaPatron = Path.Combine(dirPatron, "User Data", "*", "Cache");

    var patronPlano = Escanear(Grupo(
        "patron-plano",
        new GroupEntry { Path = rutaPatron, Kind = GroupKind.Pattern }));
    Check(
        "Pattern sin recursion: '*' casa con un solo segmento",
        patronPlano.SizeBytes == 11 && patronPlano.FileCount == 1,
        $"size={patronPlano.SizeBytes} files={patronPlano.FileCount}");

    var patronRecursivo = Escanear(Grupo(
        "patron-recursivo",
        new GroupEntry { Path = rutaPatron, Kind = GroupKind.Pattern, Recursive = true }));
    Check(
        "Pattern con recursion: '*' atraviesa separadores",
        patronRecursivo.SizeBytes == 44 && patronRecursivo.FileCount == 2,
        $"size={patronRecursivo.SizeBytes} files={patronRecursivo.FileCount}");

    // --- SearchDirectory: nombre fijo, recursion ---
    var dirBusqueda = Path.Combine(raizTemp, "busqueda");
    EscribirArchivo(Path.Combine(dirBusqueda, "post-processing", "c.bin"), 5);
    EscribirArchivo(Path.Combine(dirBusqueda, "proj", "post-processing", "a.bin"), 50);
    EscribirArchivo(Path.Combine(dirBusqueda, "otro", "post-processing", "b.bin"), 70);

    var busquedaPlana = Escanear(Grupo(
        "busqueda-plana",
        new GroupEntry
        {
            Path = dirBusqueda,
            Kind = GroupKind.SearchDirectory,
            Filter = "post-processing",
        }));
    Check(
        "SearchDirectory sin recursion solo mira los hijos directos",
        busquedaPlana.SizeBytes == 5 && busquedaPlana.FileCount == 1,
        $"size={busquedaPlana.SizeBytes} files={busquedaPlana.FileCount}");

    var busquedaRecursiva = Escanear(Grupo(
        "busqueda-recursiva",
        new GroupEntry
        {
            Path = dirBusqueda,
            Kind = GroupKind.SearchDirectory,
            Filter = "post-processing",
            Recursive = true,
        }));
    Check(
        "SearchDirectory con recursion mide cada carpeta encontrada",
        busquedaRecursiva.SizeBytes == 125 && busquedaRecursiva.FileCount == 3,
        $"size={busquedaRecursiva.SizeBytes} files={busquedaRecursiva.FileCount}");

    // --- Top N: limite y orden por tamano ---
    var dirTop = Path.Combine(raizTemp, "top");
    foreach (var tamano in new[] { 10, 20, 30, 40, 50 })
    {
        EscribirArchivo(Path.Combine(dirTop, $"f{tamano:00}.bin"), tamano);
    }

    var grupoTop = Grupo("top", new GroupEntry { Path = dirTop, Kind = GroupKind.FolderContents });
    var resultadoTop = Escanear(grupoTop, new ScanOptions { TopEntries = 3 });
    var entradasTop = resultadoTop.Entries ?? Array.Empty<ScanEntry>();
    Check(
        "Top N limita los ejemplos y ordena de mayor a menor",
        entradasTop.Count == 3 &&
        entradasTop[0].SizeBytes == 50 &&
        entradasTop[1].SizeBytes == 40 &&
        entradasTop[2].SizeBytes == 30,
        string.Join(",", entradasTop.Select(entrada => entrada.SizeBytes)));
    Check(
        "Top N no altera los totales del grupo",
        resultadoTop.SizeBytes == 150 && resultadoTop.FileCount == 5);

    // --- Reloj inyectable ---
    var dirReloj = Path.Combine(raizTemp, "reloj");
    EscribirArchivo(Path.Combine(dirReloj, "viejo.bin"), 70, diasDeAntiguedad: 10);
    var grupoReloj = Grupo(
        "reloj",
        new GroupEntry { Path = dirReloj, MinAgeDays = 7 });
    var relojAhora = DateTime.UtcNow;
    var medidoAhora = Escanear(grupoReloj, new ScanOptions { NowUtc = relojAhora });
    var medidoAntes = Escanear(grupoReloj, new ScanOptions { NowUtc = relojAhora.AddDays(-20) });
    Check(
        "La hora inyectada decide si un elemento es viejo",
        medidoAhora.SizeBytes == 70 && medidoAntes.SizeBytes == 0,
        $"ahora={medidoAhora.SizeBytes} antes={medidoAntes.SizeBytes}");

    // --- Motivos de omision simples ---
    var inexistente = Escanear(Grupo(
        "inexistente",
        new GroupEntry { Path = Path.Combine(raizTemp, "no-existe"), MinAgeDays = 0 }));
    Check(
        "Una ruta que no existe se informa como 'no existe'",
        inexistente.SkippedReason == ScanSkipReasons.NotFound &&
        inexistente.SizeBytes == 0,
        inexistente.SkippedReason ?? "(null)");

    var sinRutas = Escanear(new GroupDefinition { Id = "vacio", Name = "Vacio" });
    Check(
        "Un grupo sin entradas se informa como 'sin rutas declaradas'",
        sinRutas.SkippedReason == ScanSkipReasons.NoEntries,
        sinRutas.SkippedReason ?? "(null)");

    // --- Requisitos: deteccion, condicion y proceso ---
    var dirDetectado = Path.Combine(raizTemp, "detectado");
    EscribirArchivo(Path.Combine(dirDetectado, "dato.bin"), 7);
    var detectorSintetico = new WorkSoftwareDetector(new[]
    {
        new WorkSoftwareProbe { Id = "vscode", Paths = new[] { dirDetectado } },
        new WorkSoftwareProbe
        {
            Id = "node",
            Paths = new[] { Path.Combine(raizTemp, "no-instalado") },
        },
    });
    var entornoFalso = new FakeEnvironmentProbe();

    var grupoDetectado = new GroupDefinition
    {
        Id = "detectado",
        Name = "Detectado",
        RequiresDetection = "vscode",
        Entries = new[] { new GroupEntry { Path = dirDetectado } },
    };
    var grupoNoDetectado = new GroupDefinition
    {
        Id = "no-detectado",
        Name = "No detectado",
        RequiresDetection = "node",
        Entries = new[] { new GroupEntry { Path = dirDetectado } },
    };
    var grupoNvidia = new GroupDefinition
    {
        Id = "nvidia",
        Name = "Nvidia",
        RequiresCondition = "nvidia",
        Entries = new[] { new GroupEntry { Path = dirDetectado } },
    };
    var grupoCondicionRara = new GroupDefinition
    {
        Id = "condicion-rara",
        Name = "Condicion rara",
        RequiresCondition = "otra",
        Entries = new[] { new GroupEntry { Path = dirDetectado } },
    };
    var grupoProceso = new GroupDefinition
    {
        Id = "proceso",
        Name = "Proceso",
        RequiresProcess = "opencode",
        Entries = new[] { new GroupEntry { Path = dirDetectado } },
    };

    var escanerRequisitos = new InventoryScanner(
        new CleaningCatalog(new[] { grupoDetectado, grupoNoDetectado, grupoNvidia }),
        detectorSintetico,
        entornoFalso);

    var medidoDetectado = escanerRequisitos.ScanGroup(grupoDetectado);
    var medidoNoDetectado = escanerRequisitos.ScanGroup(grupoNoDetectado);
    var medidoNvidiaSin = escanerRequisitos.ScanGroup(grupoNvidia);
    entornoFalso.HasNvidia = true;
    var medidoNvidiaCon = escanerRequisitos.ScanGroup(grupoNvidia);
    var medidoCondicionRara = escanerRequisitos.ScanGroup(grupoCondicionRara);

    Check(
        "RequiresDetection: con el software presente se mide",
        medidoDetectado.SizeBytes == 7 && medidoDetectado.SkippedReason is null,
        $"size={medidoDetectado.SizeBytes} reason={medidoDetectado.SkippedReason}");
    Check(
        "RequiresDetection: sin el software no se escanea",
        medidoNoDetectado.SizeBytes == 0 &&
        medidoNoDetectado.SkippedReason == ScanSkipReasons.NotDetected,
        medidoNoDetectado.SkippedReason ?? "(null)");
    Check(
        "RequiresCondition nvidia: sin NVIDIA no se escanea",
        medidoNvidiaSin.SizeBytes == 0 &&
        medidoNvidiaSin.SkippedReason == ScanSkipReasons.ConditionNotMet,
        medidoNvidiaSin.SkippedReason ?? "(null)");
    Check(
        "RequiresCondition nvidia: con NVIDIA se mide",
        medidoNvidiaCon.SizeBytes == 7 && medidoNvidiaCon.SkippedReason is null,
        $"size={medidoNvidiaCon.SizeBytes} reason={medidoNvidiaCon.SkippedReason}");
    Check(
        "Una condicion desconocida no se da por cumplida",
        medidoCondicionRara.SkippedReason == ScanSkipReasons.ConditionNotMet);

    entornoFalso.Running.Add("opencode");
    var escanerProceso = new InventoryScanner(
        new CleaningCatalog(new[] { grupoProceso }),
        detectorSintetico,
        entornoFalso);
    var medidoProceso = escanerProceso.ScanGroup(grupoProceso);
    Check(
        "RequiresProcess solo informa el flag y no bloquea la medida",
        medidoProceso.ProcessRunning &&
        medidoProceso.SizeBytes == 7 &&
        medidoProceso.SkippedReason is null,
        $"running={medidoProceso.ProcessRunning} size={medidoProceso.SizeBytes}");

    // --- ScanAll: incluir o no los grupos no detectados ---
    var catalogoSintetico = new CleaningCatalog(new[] { grupoDetectado, grupoNoDetectado });
    var escanerTodo = new InventoryScanner(catalogoSintetico, detectorSintetico, entornoFalso);
    var todoPorDefecto = escanerTodo.ScanAll();
    var todoConNoDetectados = escanerTodo.ScanAll(new ScanOptions { IncludeUndetectedGroups = true });
    Check(
        "ScanAll omite por defecto los grupos no detectados",
        todoPorDefecto.Groups.Count == 1 && todoPorDefecto.Groups[0].GroupId == "detectado",
        $"grupos={todoPorDefecto.Groups.Count}");
    Check(
        "ScanAll con IncludeUndetectedGroups los incluye con su motivo",
        todoConNoDetectados.Groups.Count == 2 &&
        todoConNoDetectados.Groups.Any(grupo =>
            grupo.GroupId == "no-detectado" &&
            grupo.SkippedReason == ScanSkipReasons.NotDetected));
    Check(
        "ScanResult suma los tamanos de los grupos incluidos",
        todoConNoDetectados.TotalSizeBytes == 7 &&
        todoConNoDetectados.TotalFileCount == 1,
        $"size={todoConNoDetectados.TotalSizeBytes} files={todoConNoDetectados.TotalFileCount}");

    // --- WorkSoftwareDetector con sondas sinteticas ---
    var sondaVscode = Path.Combine(raizTemp, "probes", "vscode");
    var sondaJetbrains = Path.Combine(raizTemp, "probes", "jetbrains");
    Directory.CreateDirectory(sondaVscode);
    Directory.CreateDirectory(sondaJetbrains);
    var detectorProbes = new WorkSoftwareDetector(new[]
    {
        new WorkSoftwareProbe { Id = "vscode", Paths = new[] { sondaVscode } },
        new WorkSoftwareProbe
        {
            Id = "node",
            Paths = new[] { Path.Combine(raizTemp, "probes", "node") },
        },
        new WorkSoftwareProbe { Id = "jetbrains", Paths = new[] { sondaJetbrains } },
    });
    var detectados = detectorProbes.Detect();
    Check(
        "Detector: devuelve solo los Ids con ruta existente, en orden de sonda",
        detectados.SequenceEqual(new[] { "vscode", "jetbrains" }),
        string.Join(",", detectados));
    Check(
        "Detector: IsDetected distingue presente de ausente y rechaza Ids vacios",
        detectorProbes.IsDetected("vscode") &&
        !detectorProbes.IsDetected("node") &&
        !detectorProbes.IsDetected(" "));

    var probesPorDefecto = WorkSoftwareDetector.CreateDefaultProbes();
    var idsPorDefecto = probesPorDefecto.Select(probe => probe.Id).ToArray();
    Check(
        "Detector: las sondas por defecto cubren todas las detecciones del catalogo",
        todos.Where(grupo => grupo.RequiresDetection is not null)
            .All(grupo => idsPorDefecto.Contains(
                grupo.RequiresDetection!,
                StringComparer.OrdinalIgnoreCase)),
        string.Join(",", todos
            .Where(grupo => grupo.RequiresDetection is not null)
            .Select(grupo => grupo.RequiresDetection!)
            .Where(id => !idsPorDefecto.Contains(id, StringComparer.OrdinalIgnoreCase))));
    Check(
        "Detector: sondas por defecto sin duplicados y sin Ids vacios",
        idsPorDefecto.Length == idsPorDefecto.Distinct(StringComparer.OrdinalIgnoreCase).Count() &&
        idsPorDefecto.All(id => !string.IsNullOrWhiteSpace(id)));
    var detectadosReales = new WorkSoftwareDetector().Detect();
    Check(
        "Detector: Detect real no lanza y solo devuelve Ids conocidos",
        detectadosReales.All(id => idsPorDefecto.Contains(id, StringComparer.OrdinalIgnoreCase)),
        string.Join(",", detectadosReales));

    // --- EnvironmentProbe ---
    var ventanaFalsa = Path.Combine(raizTemp, "windows-falsa");
    var sondaEntorno = new EnvironmentProbe(ventanaFalsa);
    Check(
        "EnvironmentProbe: sin pending.xml no hay reinicio pendiente",
        !sondaEntorno.IsPendingReboot() &&
        sondaEntorno.PendingRebootFile.Equals(
            Path.Combine(ventanaFalsa, "WinSxS", "pending.xml"),
            StringComparison.OrdinalIgnoreCase));
    Directory.CreateDirectory(Path.Combine(ventanaFalsa, "WinSxS"));
    File.WriteAllBytes(sondaEntorno.PendingRebootFile, new byte[] { 0 });
    Check(
        "EnvironmentProbe: pending.xml marca reinicio pendiente",
        sondaEntorno.IsPendingReboot());

    var sondaReal = new EnvironmentProbe();
    var equipo = sondaReal.CaptureDevice();
    Check(
        "EnvironmentProbe: DeviceInfo se puede capturar sin lanzar",
        !string.IsNullOrWhiteSpace(equipo.Manufacturer) &&
        !string.IsNullOrWhiteSpace(equipo.Model) &&
        !string.IsNullOrWhiteSpace(equipo.GpuName) &&
        !string.IsNullOrWhiteSpace(equipo.GpuVendor) &&
        Enum.IsDefined(equipo.Chassis),
        $"{equipo.Manufacturer} | {equipo.Model} | {equipo.GpuName}");
    Check(
        "EnvironmentProbe: el disco del sistema informa espacio libre",
        equipo.SystemDriveFreeBytes > 0 && equipo.SystemDriveTotalBytes > 0,
        $"drive={equipo.SystemDrive} free={equipo.SystemDriveFreeBytes}");
    var fotoEntorno = sondaEntorno.Probe();
    Check(
        "EnvironmentProbe: Probe devuelve una foto coherente",
        fotoEntorno.Device is not null &&
        fotoEntorno.OpenApps.All(app =>
            EnvironmentProbe.WatchedProcesses.Contains(app, StringComparer.OrdinalIgnoreCase)) &&
        fotoEntorno.PendingReboot);
    Check(
        "EnvironmentProbe: un proceso inventado no esta en ejecucion",
        !sondaReal.IsProcessRunning("proceso-omega-inexistente"));

    // --- Reparse: junction creado con mklink /J ---
    var dirReparse = Path.Combine(raizTemp, "reparse");
    var dirDestino = Path.Combine(raizTemp, "reparse-destino");
    Directory.CreateDirectory(dirReparse);
    EscribirArchivo(Path.Combine(dirReparse, "propio.bin"), 7);
    EscribirArchivo(Path.Combine(dirDestino, "ajeno.bin"), 500);
    var enlace = Path.Combine(dirReparse, "enlace");
    var enlaceCreado = CrearJunction(enlace, dirDestino);
    if (enlaceCreado)
    {
        var resultadoReparse = Escanear(Grupo(
            "reparse",
            new GroupEntry { Path = dirReparse, Kind = GroupKind.FolderContents }));
        Check(
            "Reparse: el junction no se sigue ni se cuenta",
            resultadoReparse.SizeBytes == 7 && resultadoReparse.FileCount == 1,
            $"size={resultadoReparse.SizeBytes} files={resultadoReparse.FileCount}");

        try
        {
            Directory.Delete(enlace);
        }
        catch (Exception)
        {
            // La limpieza final tambien sabe quitar el enlace.
        }

        Check(
            "Reparse: se puede retirar el enlace sin tocar el destino",
            !Directory.Exists(enlace) &&
            File.Exists(Path.Combine(dirDestino, "ajeno.bin")));
    }
    else
    {
        Console.WriteLine(
            "[SKIP] No se pudo crear un junction (mklink /J); se omite la prueba de reparse.");
    }
}
finally
{
    BorrarArbol(raizTemp);
}

Check("El arbol temporal del SelfTest queda limpio", !Directory.Exists(raizTemp));

// ---------------------------------------------------------------------
// T6a: motor de limpieza (re-enumeracion, DryRun y guardas)
// ---------------------------------------------------------------------
var lcGuid = Guid.NewGuid().ToString("N");
var lcRaiz = Path.Combine(Path.GetTempPath(), "omega-clean-" + lcGuid);
Directory.CreateDirectory(lcRaiz);

// Ruta declarada fuera de las raices: nunca se crea ni se toca.
var lcFueraDeRaices = Path.Combine(@"C:\", "ZZ_" + Guid.NewGuid().ToString("N"));
try
{
    // --- FolderContents: borra lo viejo; conserva lo nuevo y lo excluido ---
    var lcContenido = Path.Combine(lcRaiz, "contenido");
    var lcViejo = EscribirArchivo(Path.Combine(lcContenido, "viejo.bin"), 120, diasDeAntiguedad: 10);
    var lcNuevo = EscribirArchivo(Path.Combine(lcContenido, "nuevo.bin"), 200);
    var lcConservar = EscribirArchivo(
        Path.Combine(lcContenido, "conservar.bin"), 300, diasDeAntiguedad: 10);
    var lcSubViejo = Path.Combine(lcContenido, "sub-viejo");
    EscribirArchivo(Path.Combine(lcSubViejo, "dentro.bin"), 40, diasDeAntiguedad: 10);
    Directory.SetLastWriteTimeUtc(lcSubViejo, DateTime.UtcNow.AddDays(-10));

    var lcResContenido = LimpiarGrupo(Grupo(
        "limpieza-contenido",
        new GroupEntry
        {
            Path = lcContenido,
            Kind = GroupKind.FolderContents,
            Excludes = new[] { "conservar.bin" },
            MinAgeDays = 7,
        }));
    Check(
        "Limpieza FolderContents: estado Ok y bytes exactos",
        lcResContenido.Status == CleanStatus.Ok &&
        lcResContenido.FreedBytes == 160 &&
        lcResContenido.DeletedCount == 3,
        $"status={lcResContenido.Status} freed={lcResContenido.FreedBytes} " +
        $"deleted={lcResContenido.DeletedCount} msg={lcResContenido.Message}");
    Check(
        "Limpieza FolderContents: borra lo viejo y respeta nuevo, excluido y raiz",
        !File.Exists(lcViejo) &&
        !Directory.Exists(lcSubViejo) &&
        File.Exists(lcNuevo) &&
        File.Exists(lcConservar) &&
        Directory.Exists(lcContenido));

    // --- FolderPath: borra la carpeta entera ---
    var lcCompleto = Path.Combine(lcRaiz, "completo");
    EscribirArchivo(Path.Combine(lcCompleto, "a.bin"), 60);
    EscribirArchivo(Path.Combine(lcCompleto, "sub", "b.bin"), 40);
    var lcResCompleto = LimpiarGrupo(Grupo(
        "limpieza-completo",
        new GroupEntry { Path = lcCompleto, Kind = GroupKind.FolderPath }));
    Check(
        "Limpieza FolderPath: borra la carpeta completa",
        lcResCompleto.Status == CleanStatus.Ok &&
        lcResCompleto.FreedBytes == 100 &&
        !Directory.Exists(lcCompleto),
        $"status={lcResCompleto.Status} freed={lcResCompleto.FreedBytes}");

    // --- File: filtro glob, recursion y ';' ---
    var lcFiltro = Path.Combine(lcRaiz, "filtro");
    var lcTmpPlano = EscribirArchivo(Path.Combine(lcFiltro, "a.tmp"), 10);
    var lcLogPlano = EscribirArchivo(Path.Combine(lcFiltro, "b.log"), 20);
    var lcTmpSub = EscribirArchivo(Path.Combine(lcFiltro, "sub", "c.tmp"), 30);

    var lcResFilePlano = LimpiarGrupo(Grupo(
        "limpieza-file-plano",
        new GroupEntry { Path = lcFiltro, Kind = GroupKind.File, Filter = "*.tmp" }));
    Check(
        "Limpieza File sin recursion solo toca el nivel directo",
        lcResFilePlano.Status == CleanStatus.Ok &&
        lcResFilePlano.FreedBytes == 10 &&
        !File.Exists(lcTmpPlano) &&
        File.Exists(lcTmpSub) &&
        File.Exists(lcLogPlano),
        $"status={lcResFilePlano.Status} freed={lcResFilePlano.FreedBytes}");

    var lcResFileRecursivo = LimpiarGrupo(Grupo(
        "limpieza-file-recursivo",
        new GroupEntry
        {
            Path = lcFiltro,
            Kind = GroupKind.File,
            Filter = "*.tmp",
            Recursive = true,
        }));
    Check(
        "Limpieza File con Recursive borra el subarbol",
        lcResFileRecursivo.Status == CleanStatus.Ok &&
        lcResFileRecursivo.FreedBytes == 30 &&
        !File.Exists(lcTmpSub) &&
        File.Exists(lcLogPlano),
        $"status={lcResFileRecursivo.Status} freed={lcResFileRecursivo.FreedBytes}");

    var lcResFileMulti = LimpiarGrupo(Grupo(
        "limpieza-file-multi",
        new GroupEntry
        {
            Path = lcFiltro,
            Kind = GroupKind.File,
            Filter = "*.tmp;*.log",
            Recursive = true,
        }));
    Check(
        "Limpieza File admite patrones separados por ';'",
        lcResFileMulti.Status == CleanStatus.Ok &&
        lcResFileMulti.FreedBytes == 20 &&
        !File.Exists(lcLogPlano),
        $"status={lcResFileMulti.Status} freed={lcResFileMulti.FreedBytes}");

    // --- Pattern: un solo segmento ---
    var lcPatron = Path.Combine(lcRaiz, "patron");
    var lcCacheUno = Path.Combine(lcPatron, "User Data", "Perfil1", "Cache");
    var lcCacheDos = Path.Combine(lcPatron, "User Data", "Perfil1", "Nested", "Cache");
    EscribirArchivo(Path.Combine(lcCacheUno, "uno.bin"), 11);
    EscribirArchivo(Path.Combine(lcCacheDos, "dos.bin"), 33);
    var lcRutaPatron = Path.Combine(lcPatron, "User Data", "*", "Cache");

    var lcResPatron = LimpiarGrupo(Grupo(
        "limpieza-patron",
        new GroupEntry { Path = lcRutaPatron, Kind = GroupKind.Pattern }));
    Check(
        "Limpieza Pattern sin recursion casa un solo segmento",
        lcResPatron.Status == CleanStatus.Ok &&
        lcResPatron.FreedBytes == 11 &&
        !Directory.Exists(lcCacheUno) &&
        Directory.Exists(lcCacheDos),
        $"status={lcResPatron.Status} freed={lcResPatron.FreedBytes}");

    // --- SearchDirectory: nombre fijo, recursion ---
    var lcBusqueda = Path.Combine(lcRaiz, "busqueda");
    var lcBusquedaA = Path.Combine(lcBusqueda, "post-processing");
    var lcBusquedaB = Path.Combine(lcBusqueda, "proj", "post-processing");
    var lcBusquedaC = Path.Combine(lcBusqueda, "otro", "post-processing");
    EscribirArchivo(Path.Combine(lcBusquedaA, "c.bin"), 5);
    EscribirArchivo(Path.Combine(lcBusquedaB, "a.bin"), 50);
    EscribirArchivo(Path.Combine(lcBusquedaC, "b.bin"), 70);

    var lcResBusqueda = LimpiarGrupo(Grupo(
        "limpieza-busqueda",
        new GroupEntry
        {
            Path = lcBusqueda,
            Kind = GroupKind.SearchDirectory,
            Filter = "post-processing",
            Recursive = true,
        }));
    Check(
        "Limpieza SearchDirectory borra cada carpeta encontrada",
        lcResBusqueda.Status == CleanStatus.Ok &&
        lcResBusqueda.FreedBytes == 125 &&
        !Directory.Exists(lcBusquedaA) &&
        !Directory.Exists(lcBusquedaB) &&
        !Directory.Exists(lcBusquedaC),
        $"status={lcResBusqueda.Status} freed={lcResBusqueda.FreedBytes}");

    // --- DryRun: mide, informa y no borra nada ---
    var lcSimulado = Path.Combine(lcRaiz, "simulado");
    var lcSimuladoUno = EscribirArchivo(
        Path.Combine(lcSimulado, "uno.bin"), 90, diasDeAntiguedad: 10);
    var lcSimuladoDos = EscribirArchivo(
        Path.Combine(lcSimulado, "dos.bin"), 30, diasDeAntiguedad: 10);
    var lcGrupoSimulado = Grupo(
        "limpieza-simulada",
        new GroupEntry { Path = lcSimulado, Kind = GroupKind.FolderContents, MinAgeDays = 7 });
    var lcResSimulado = LimpiarGrupo(lcGrupoSimulado, new CleanOptions { DryRun = true });
    Check(
        "Limpieza DryRun: estado Simulated con tamanos positivos y nada borrado",
        lcResSimulado.Status == CleanStatus.Simulated &&
        lcResSimulado.FreedBytes == 120 &&
        lcResSimulado.DeletedCount == 2 &&
        File.Exists(lcSimuladoUno) &&
        File.Exists(lcSimuladoDos),
        $"status={lcResSimulado.Status} freed={lcResSimulado.FreedBytes}");

    var lcResSimuladoVacio = LimpiarGrupo(
        Grupo(
            "limpieza-simulada-vacia",
            new GroupEntry { Path = lcSimulado, Kind = GroupKind.FolderContents, MinAgeDays = 7 }),
        new CleanOptions { DryRun = true, NowUtc = DateTime.UtcNow.AddDays(-20) });
    Check(
        "Limpieza DryRun: sin candidatos no simula exito",
        lcResSimuladoVacio.Status == CleanStatus.Skipped &&
        lcResSimuladoVacio.FreedBytes == 0);

    // --- Work e Important: protegidos y sin tocar ---
    var lcTrabajo = Path.Combine(lcRaiz, "trabajo");
    var lcTrabajoArchivo = EscribirArchivo(
        Path.Combine(lcTrabajo, "proyecto.bin"), 50, diasDeAntiguedad: 10);
    var lcGrupoTrabajo = new GroupDefinition
    {
        Id = "limpieza-trabajo",
        Name = "Trabajo",
        Risk = RiskLevel.Work,
        Kind = GroupKind.FolderContents,
        Entries = new[] { new GroupEntry { Path = lcTrabajo, Kind = GroupKind.FolderContents } },
    };
    var lcResTrabajo = LimpiarGrupo(
        lcGrupoTrabajo,
        new CleanOptions { AllowProtected = true });
    Check(
        "Limpieza: un grupo Work sigue protegido con AllowProtected",
        lcResTrabajo.Status == CleanStatus.Protected &&
        lcResTrabajo.FreedBytes == 0 &&
        File.Exists(lcTrabajoArchivo),
        $"status={lcResTrabajo.Status} msg={lcResTrabajo.Message}");

    var lcImportante = Path.Combine(lcRaiz, "importante");
    var lcImportanteArchivo = EscribirArchivo(
        Path.Combine(lcImportante, "recuperacion.bin"), 70, diasDeAntiguedad: 10);
    var lcGrupoImportante = new GroupDefinition
    {
        Id = "limpieza-importante",
        Name = "Importante",
        Risk = RiskLevel.Important,
        Kind = GroupKind.FolderContents,
        Entries = new[] { new GroupEntry { Path = lcImportante, Kind = GroupKind.FolderContents } },
    };
    var lcResImportanteSin = LimpiarGrupo(lcGrupoImportante);
    var lcImportanteIntacto = File.Exists(lcImportanteArchivo);
    var lcResImportanteCon = LimpiarGrupo(
        lcGrupoImportante,
        new CleanOptions { AllowProtected = true });
    Check(
        "Limpieza: Important queda Protected por defecto y se ejecuta con permiso",
        lcResImportanteSin.Status == CleanStatus.Protected &&
        lcImportanteIntacto &&
        lcResImportanteCon.Status == CleanStatus.Ok &&
        lcResImportanteCon.FreedBytes == 70 &&
        !File.Exists(lcImportanteArchivo),
        $"sin={lcResImportanteSin.Status} con={lcResImportanteCon.Status} " +
        $"freed={lcResImportanteCon.FreedBytes}");

    // --- Fuera de raices: se omite sin tocar nada ---
    var lcResFuera = LimpiarGrupo(Grupo(
        "limpieza-fuera",
        new GroupEntry { Path = lcFueraDeRaices, Kind = GroupKind.FolderContents }));
    Check(
        "Limpieza: una ruta fuera de las raices se omite",
        lcResFuera.Status is CleanStatus.Protected or CleanStatus.Skipped &&
        lcResFuera.FreedBytes == 0 &&
        lcResFuera.DeletedCount == 0 &&
        !Directory.Exists(lcFueraDeRaices),
        $"status={lcResFuera.Status} msg={lcResFuera.Message}");

    var lcNucleo = Path.Combine(lcRaiz, "nucleo");
    var lcExterno = Path.Combine(lcRaiz, "externo");
    Directory.CreateDirectory(lcNucleo);
    Directory.CreateDirectory(lcExterno);
    var lcExternoArchivo = EscribirArchivo(
        Path.Combine(lcExterno, "importante.bin"), 90, diasDeAntiguedad: 10);
    var lcGuardaEstrecha = new PathGuard(new[] { lcNucleo }, Array.Empty<string>());
    var lcResExterno = LimpiarGrupo(
        Grupo(
            "limpieza-externo",
            new GroupEntry { Path = lcExterno, Kind = GroupKind.FolderContents }),
        null,
        lcGuardaEstrecha);
    Check(
        "Limpieza: una ruta bajo otra raiz queda Protected y no se toca",
        lcResExterno.Status == CleanStatus.Protected &&
        lcResExterno.FreedBytes == 0 &&
        lcResExterno.SkippedCount > 0 &&
        File.Exists(lcExternoArchivo),
        $"status={lcResExterno.Status} skipped={lcResExterno.SkippedCount} " +
        $"msg={lcResExterno.Message}");

    // --- Archivo en uso: se cuenta, no lanza y no finge exito ---
    var lcEnUso = Path.Combine(lcRaiz, "en-uso");
    var lcBloqueado = EscribirArchivo(
        Path.Combine(lcEnUso, "bloqueado.bin"), 50, diasDeAntiguedad: 10);
    using (new FileStream(lcBloqueado, FileMode.Open, FileAccess.Read, FileShare.None))
    {
        var lcResUso = LimpiarGrupo(Grupo(
            "limpieza-en-uso",
            new GroupEntry
            {
                Path = lcEnUso,
                Kind = GroupKind.FolderContents,
                MinAgeDays = 7,
            }));
        Check(
            "Limpieza: un archivo en uso deja el grupo en InUse sin lanzar",
            lcResUso.Status == CleanStatus.InUse &&
            lcResUso.FailedCount > 0 &&
            lcResUso.FreedBytes == 0 &&
            File.Exists(lcBloqueado),
            $"status={lcResUso.Status} failed={lcResUso.FailedCount} " +
            $"freed={lcResUso.FreedBytes}");

        var lcLibre = EscribirArchivo(
            Path.Combine(lcEnUso, "libre.bin"), 30, diasDeAntiguedad: 10);
        var lcResMixto = LimpiarGrupo(Grupo(
            "limpieza-mixta",
            new GroupEntry
            {
                Path = lcEnUso,
                Kind = GroupKind.FolderContents,
                MinAgeDays = 7,
            }));
        Check(
            "Limpieza: lo que no esta en uso se borra y lo bloqueado se cuenta",
            lcResMixto.Status == CleanStatus.Ok &&
            lcResMixto.FreedBytes == 30 &&
            lcResMixto.FailedCount > 0 &&
            !File.Exists(lcLibre) &&
            File.Exists(lcBloqueado),
            $"status={lcResMixto.Status} freed={lcResMixto.FreedBytes} " +
            $"failed={lcResMixto.FailedCount}");
    }

    // --- Reparse: un junction no se borra ni se sigue al limpiar ---
    var lcEnlaceRaiz = Path.Combine(lcRaiz, "enlace-raiz");
    var lcEnlaceDestino = Path.Combine(lcRaiz, "enlace-destino");
    Directory.CreateDirectory(lcEnlaceRaiz);
    var lcEnlacePropio = EscribirArchivo(
        Path.Combine(lcEnlaceRaiz, "propio.bin"), 7, diasDeAntiguedad: 10);
    var lcEnlaceAjeno = EscribirArchivo(
        Path.Combine(lcEnlaceDestino, "ajeno.bin"), 500, diasDeAntiguedad: 10);
    var lcJunction = Path.Combine(lcEnlaceRaiz, "enlace");
    if (CrearJunction(lcJunction, lcEnlaceDestino))
    {
        var lcResEnlace = LimpiarGrupo(Grupo(
            "limpieza-enlace",
            new GroupEntry { Path = lcEnlaceRaiz, Kind = GroupKind.FolderContents }));
        Check(
            "Limpieza: el junction se omite y su destino queda intacto",
            lcResEnlace.Status == CleanStatus.Ok &&
            !File.Exists(lcEnlacePropio) &&
            Directory.Exists(lcJunction) &&
            File.Exists(lcEnlaceAjeno) &&
            lcResEnlace.FreedBytes == 7,
            $"status={lcResEnlace.Status} freed={lcResEnlace.FreedBytes}");

        try
        {
            Directory.Delete(lcJunction);
        }
        catch (Exception)
        {
            // La limpieza final del arbol tambien sabe quitar el enlace.
        }
    }
    else
    {
        Console.WriteLine(
            "[SKIP] No se pudo crear un junction (mklink /J); se omite la limpieza con reparse.");
    }

    // --- CleanReport: un resultado por grupo, totales y duracion ---
    var lcTotales = Path.Combine(lcRaiz, "totales");
    EscribirArchivo(Path.Combine(lcTotales, "a.bin"), 25, diasDeAntiguedad: 10);
    EscribirArchivo(Path.Combine(lcTotales, "b.bin"), 35, diasDeAntiguedad: 10);
    var lcInforme = new Cleaner().Clean(
        new[]
        {
            Grupo(
                "limpieza-totales",
                new GroupEntry
                {
                    Path = lcTotales,
                    Kind = GroupKind.FolderContents,
                    MinAgeDays = 7,
                }),
            Grupo(
                "limpieza-sin-ruta",
                new GroupEntry
                {
                    Path = Path.Combine(lcRaiz, "no-existe"),
                    Kind = GroupKind.FolderContents,
                }),
        },
        new CleanOptions { DryRun = true });
    Check(
        "CleanReport: un resultado por grupo, totales y duracion",
        lcInforme.Results.Count == 2 &&
        lcInforme.DryRun &&
        lcInforme.TotalFreedBytes == 60 &&
        lcInforme.TotalDeletedCount == 2 &&
        lcInforme.Results[1].Status == CleanStatus.Skipped &&
        lcInforme.Duration >= TimeSpan.Zero,
        $"resultados={lcInforme.Results.Count} freed={lcInforme.TotalFreedBytes} " +
        $"segundo={lcInforme.Results[1].Status}");
}
finally
{
    BorrarArbol(lcRaiz);
}

Check("El arbol de limpieza queda limpio (0 residuos)", !Directory.Exists(lcRaiz));
Check(
    "El SelfTest no crea ni borra rutas fuera de %TEMP%\\omega-clean-*",
    !Directory.Exists(lcFueraDeRaices) &&
    Directory.GetDirectories(Path.GetTempPath(), "omega-clean-" + lcGuid + "*").Length == 0);

// ---------------------------------------------------------------------
// Plan: serializacion, validacion y ejecucion (T6b)
// ---------------------------------------------------------------------
var planGuid = Guid.NewGuid().ToString("N");
var planRaiz = Path.Combine(Path.GetTempPath(), "omega-plan-" + planGuid);

try
{
    // --- CleanPlan: JSON estricto, ida y vuelta y limites ---
    var planFijo = new CleanPlan
    {
        Version = CleanPlan.CurrentVersion,
        CreatedUtc = new DateTime(2026, 11, 29, 12, 0, 0, DateTimeKind.Utc),
        DryRun = true,
        AllowProtected = false,
        GroupIds = new[] { "temp_usuario", "d3d" },
    };

    var planJson = PlanSerializer.Serialize(planFijo);
    Check(
        "Plan: el JSON incluye Version y GroupIds con sangria",
        planJson.Contains("\"Version\": 1", StringComparison.Ordinal) &&
        planJson.Contains("\"GroupIds\"", StringComparison.Ordinal) &&
        planJson.Contains("temp_usuario", StringComparison.Ordinal) &&
        planJson.Contains('\n'),
        planJson);

    var planCargado = PlanSerializer.Deserialize(planJson);
    Check(
        "Plan: ida y vuelta JSON conserva todos los campos",
        planCargado.Version == 1 &&
        planCargado.CreatedUtc == planFijo.CreatedUtc &&
        planCargado.DryRun &&
        !planCargado.AllowProtected &&
        planCargado.GroupIds.SequenceEqual(planFijo.GroupIds));

    var planPath = Path.Combine(planRaiz, "plan.json");
    PlanSerializer.Save(planFijo, planPath);
    var planDesdeDisco = PlanSerializer.Load(planPath);
    Check(
        "Plan: Save/Load en disco devuelve el mismo plan",
        File.Exists(planPath) &&
        planDesdeDisco.Version == planFijo.Version &&
        planDesdeDisco.CreatedUtc == planFijo.CreatedUtc &&
        planDesdeDisco.DryRun == planFijo.DryRun &&
        planDesdeDisco.GroupIds.SequenceEqual(planFijo.GroupIds));

    Check(
        "Plan: un campo desconocido invalida el plan",
        LanzaPlanFormat(() => PlanSerializer.Deserialize(
            "{\"Version\":1,\"CreatedUtc\":\"2026-11-29T12:00:00Z\"," +
            "\"DryRun\":true,\"AllowProtected\":false,\"GroupIds\":[],\"Extra\":1}")));

    Check(
        "Plan: los nombres de campo distinguen mayusculas",
        LanzaPlanFormat(() => PlanSerializer.Deserialize(
            "{\"Version\":1,\"CreatedUtc\":\"2026-11-29T12:00:00Z\"," +
            "\"dryRun\":true,\"AllowProtected\":false,\"GroupIds\":[]}")));

    var planGrande = Path.Combine(planRaiz, "plan-grande.json");
    File.WriteAllText(planGrande, new string('x', PlanSerializer.MaxPlanBytes + 1));
    Check(
        "Plan: un archivo de mas de 64 KB se rechaza",
        LanzaPlanFormat(() => PlanSerializer.Load(planGrande)));

    // --- PlanValidator: reglas con reloj fijo ---
    var planAhora = new DateTime(2026, 11, 29, 12, 0, 0, DateTimeKind.Utc);
    var planValidador = new PlanValidator(CleaningCatalog.Default, () => planAhora);

    CleanPlan PlanNuevo(
        string[] ids,
        bool allowProtected = false,
        DateTime? createdUtc = null,
        int version = CleanPlan.CurrentVersion) => new()
        {
            Version = version,
            CreatedUtc = createdUtc ?? planAhora,
            DryRun = true,
            AllowProtected = allowProtected,
            GroupIds = ids,
        };

    var planValido = planValidador.Validate(PlanNuevo(new[] { "temp_usuario", "d3d" }));
    Check(
        "Validador: un plan de grupos seguros se resuelve",
        planValido.IsValid &&
        planValido.Issues.Count == 0 &&
        planValido.Groups.Count == 2 &&
        planValido.Groups[0].Id == "temp_usuario" &&
        planValido.Groups[1].Id == "d3d",
        string.Join(", ", planValido.Issues.Select(i => i.Code)));

    var planDesconocido = planValidador.Validate(PlanNuevo(new[] { "grupo_que_no_existe" }));
    Check(
        "Validador: un Id desconocido se rechaza",
        !planDesconocido.IsValid &&
        planDesconocido.Groups.Count == 0 &&
        TieneCodigo(planDesconocido, PlanValidationCode.UnknownGroupId));

    var planTrabajo = planValidador.Validate(PlanNuevo(new[] { "trabajo_vscode" }));
    Check(
        "Validador: un grupo de trabajo se rechaza siempre",
        TieneCodigo(planTrabajo, PlanValidationCode.WorkGroupNotAllowed) &&
        planTrabajo.Groups.Count == 0);

    var planImportanteSin = planValidador.Validate(PlanNuevo(new[] { "windows_old" }));
    Check(
        "Validador: un grupo importante sin permiso se rechaza",
        TieneCodigo(planImportanteSin, PlanValidationCode.ProtectedGroupNotAllowed) &&
        planImportanteSin.Groups.Count == 0);

    var planImportanteCon = planValidador.Validate(
        PlanNuevo(new[] { "windows_old" }, allowProtected: true));
    Check(
        "Validador: un grupo importante con permiso se resuelve",
        planImportanteCon.IsValid &&
        planImportanteCon.Groups.Count == 1 &&
        planImportanteCon.Groups[0].Id == "windows_old");

    var planDuplicado = planValidador.Validate(
        PlanNuevo(new[] { "d3d", "temp_usuario", "D3D" }));
    Check(
        "Validador: los duplicados se deduplican sin error",
        planDuplicado.IsValid &&
        planDuplicado.Groups.Count == 2 &&
        planDuplicado.Groups[0].Id == "d3d" &&
        planDuplicado.Groups[1].Id == "temp_usuario");

    var planViejo = planValidador.Validate(
        PlanNuevo(new[] { "d3d" }, createdUtc: planAhora.AddMinutes(-16)));
    Check(
        "Validador: un plan de hace mas de 15 minutos se rechaza",
        TieneCodigo(planViejo, PlanValidationCode.CreatedUtcTooOld));

    var planFuturo = planValidador.Validate(
        PlanNuevo(new[] { "d3d" }, createdUtc: planAhora.AddMinutes(1)));
    Check(
        "Validador: un plan fechado en el futuro se rechaza",
        TieneCodigo(planFuturo, PlanValidationCode.CreatedUtcInFuture));

    var planDemasiados = planValidador.Validate(PlanNuevo(
        Enumerable.Range(0, PlanValidator.MaxGroupIds + 1)
            .Select(indice => "grupo_" + indice)
            .ToArray()));
    Check(
        "Validador: mas de 200 Ids se rechaza",
        TieneCodigo(planDemasiados, PlanValidationCode.TooManyGroups) &&
        planDemasiados.Groups.Count == 0);

    var planVacio = planValidador.Validate(PlanNuevo(Array.Empty<string>()));
    Check(
        "Validador: un plan sin grupos se rechaza",
        TieneCodigo(planVacio, PlanValidationCode.EmptyGroupSelection));

    var planVersion = planValidador.Validate(PlanNuevo(new[] { "d3d" }, version: 2));
    Check(
        "Validador: una version de plan desconocida se rechaza",
        TieneCodigo(planVersion, PlanValidationCode.UnsupportedVersion));

    // --- HistoryStore: CSV con cabecera unica y cultura invariante ---
    var historiaPath = Path.Combine(planRaiz, "historial.csv");
    var historia = new HistoryStore(historiaPath);
    historia.Append(new HistoryEntry
    {
        Timestamp = new DateTime(2026, 11, 29, 12, 0, 0),
        DryRun = true,
        FreeBeforeGb = 10.5,
        FreeAfterGb = 12.25,
        FreedGb = 1.75,
        Groups = 3,
    });
    historia.Append(new HistoryEntry
    {
        Timestamp = new DateTime(2026, 11, 29, 12, 30, 0),
        DryRun = false,
        FreeBeforeGb = 20,
        FreeAfterGb = 21,
        FreedGb = 1,
        Groups = 2,
    });

    var historialLeido = historia.Load();
    Check(
        "Historial: Append y Load devuelven las dos entradas",
        historialLeido.Count == 2 &&
        historialLeido[0].DryRun &&
        !historialLeido[1].DryRun &&
        Math.Abs(historialLeido[0].FreeBeforeGb - 10.5) < 0.0001 &&
        Math.Abs(historialLeido[0].FreedGb - 1.75) < 0.0001 &&
        historialLeido[1].Groups == 2,
        $"entradas={historialLeido.Count}");

    var historialTexto = File.ReadAllText(historiaPath);
    var cabeceras = historialTexto
        .Split('\n')
        .Count(linea => linea.TrimEnd('\r') == HistoryStore.Header);
    Check(
        "Historial: la cabecera se escribe una sola vez",
        cabeceras == 1 && historialTexto.StartsWith(HistoryStore.Header, StringComparison.Ordinal),
        $"cabeceras={cabeceras}");

    Check(
        "Historial: los decimales usan cultura invariante",
        historialTexto.Contains("10.5;12.25;1.75;3", StringComparison.Ordinal) &&
        !historialTexto.Contains("10,5", StringComparison.Ordinal),
        historialTexto);

    // --- RunLog: archivo por pasada, UTF-8 y tolerante ---
    var registroDir = Path.Combine(planRaiz, "logs");
    var registroPathEsperado = Path.Combine(registroDir, "run_20261129_120000.log");
    using (var registro = new RunLog(registroDir, () => new DateTime(2026, 11, 29, 12, 0, 0)))
    {
        Check(
            "RunLog: se abre en la carpeta indicada",
            registro.IsEnabled &&
            registro.FilePath.Equals(registroPathEsperado, StringComparison.OrdinalIgnoreCase),
            registro.FilePath);
        registro.WriteLine("linea de prueba");
        registro.WriteLine("con detalle", "dato=1");
    }

    var registroTexto = File.Exists(registroPathEsperado)
        ? File.ReadAllText(registroPathEsperado)
        : string.Empty;
    Check(
        "RunLog: crea run_yyyyMMdd_HHmmss.log y escribe las lineas",
        File.Exists(registroPathEsperado) &&
        registroTexto.Contains("linea de prueba", StringComparison.Ordinal) &&
        registroTexto.Contains("con detalle | dato=1", StringComparison.Ordinal),
        registroTexto);

    // --- PlanExecutor: grupo sintetico bajo %TEMP%, DryRun y real ---
    var ejecutorGrupoDir = Path.Combine(planRaiz, "datos");
    var ejecutorArchivoA = EscribirArchivo(
        Path.Combine(ejecutorGrupoDir, "a.bin"), 100, diasDeAntiguedad: 10);
    var ejecutorArchivoB = EscribirArchivo(
        Path.Combine(ejecutorGrupoDir, "b.bin"), 50, diasDeAntiguedad: 10);
    var ejecutorGrupo = Grupo(
        "plan_sintetico",
        new GroupEntry
        {
            Path = ejecutorGrupoDir,
            Kind = GroupKind.FolderContents,
            MinAgeDays = 7,
        });

    var ejecutorCatalogo = new CleaningCatalog(new[] { ejecutorGrupo });
    var ejecutorValidador = new PlanValidator(ejecutorCatalogo, () => DateTime.UtcNow);
    var ejecutorPlan = new CleanPlan { GroupIds = new[] { "plan_sintetico" } };
    var ejecutorValidacion = ejecutorValidador.Validate(ejecutorPlan);
    Check(
        "Ejecutor: el grupo sintetico del plan se resuelve",
        ejecutorValidacion.IsValid && ejecutorValidacion.Groups.Count == 1,
        string.Join(", ", ejecutorValidacion.Issues.Select(i => i.Code)));

    var ejecutorResultDry = Path.Combine(planRaiz, "result-dry.json");
    var ejecutorResultReal = Path.Combine(planRaiz, "result-real.json");
    var ejecutorHistorial = Path.Combine(planRaiz, "historial-ejecutor.csv");
    var ejecutorLogs = Path.Combine(planRaiz, "logs-ejecutor");
    var ejecutor = new PlanExecutor();

    var informeDry = ejecutor.Execute(
        ejecutorPlan with { DryRun = true },
        ejecutorValidacion.Groups,
        resultPath: ejecutorResultDry,
        logDirectory: ejecutorLogs,
        historyPath: ejecutorHistorial,
        freeBeforeGb: 5.5,
        freeAfterGb: 5.5);
    Check(
        "Ejecutor: DryRun simula sin borrar y suma candidatos",
        informeDry.DryRun &&
        informeDry.Results.Count == 1 &&
        informeDry.Results[0].Status == CleanStatus.Simulated &&
        informeDry.TotalFreedBytes == 150 &&
        File.Exists(ejecutorArchivoA) &&
        File.Exists(ejecutorArchivoB),
        $"status={informeDry.Results[0].Status} freed={informeDry.TotalFreedBytes}");

    Check(
        "Ejecutor: el result JSON de DryRun es parseable",
        JsonBooleano(ejecutorResultDry, "DryRun") &&
        JsonEntero(ejecutorResultDry, "Results") == 1,
        File.Exists(ejecutorResultDry) ? File.ReadAllText(ejecutorResultDry) : "sin archivo");

    var informeReal = ejecutor.Execute(
        ejecutorPlan with { DryRun = false },
        ejecutorValidacion.Groups,
        resultPath: ejecutorResultReal,
        logDirectory: ejecutorLogs,
        historyPath: ejecutorHistorial,
        freeBeforeGb: 5.5,
        freeAfterGb: 5.6);
    Check(
        "Ejecutor: la pasada real borra y libera los bytes medidos",
        !informeReal.DryRun &&
        informeReal.Results.Count == 1 &&
        informeReal.Results[0].Status == CleanStatus.Ok &&
        informeReal.TotalFreedBytes == 150 &&
        !File.Exists(ejecutorArchivoA) &&
        !File.Exists(ejecutorArchivoB),
        $"status={informeReal.Results[0].Status} freed={informeReal.TotalFreedBytes}");

    Check(
        "Ejecutor: el result JSON real indica DryRun=false",
        !JsonBooleano(ejecutorResultReal, "DryRun") &&
        JsonEntero(ejecutorResultReal, "Results") == 1,
        File.Exists(ejecutorResultReal) ? File.ReadAllText(ejecutorResultReal) : "sin archivo");

    var historialEjecutor = new HistoryStore(ejecutorHistorial).Load();
    Check(
        "Ejecutor: anade una fila al historial por cada pasada",
        historialEjecutor.Count == 2 &&
        historialEjecutor[0].DryRun &&
        !historialEjecutor[1].DryRun &&
        historialEjecutor[0].Groups == 1,
        $"filas={historialEjecutor.Count}");

    var ejecutorLogsEscritos = Directory.Exists(ejecutorLogs)
        ? Directory.GetFiles(ejecutorLogs, "run_*.log")
        : Array.Empty<string>();
    var ejecutorLogTexto = ejecutorLogsEscritos.Length > 0
        ? File.ReadAllText(ejecutorLogsEscritos[0])
        : string.Empty;
    Check(
        "Ejecutor: escribe el registro de la pasada",
        ejecutorLogsEscritos.Length >= 1 &&
        ejecutorLogTexto.Contains("plan_sintetico", StringComparison.Ordinal) &&
        ejecutorLogTexto.Contains("Fin de la ejecucion", StringComparison.Ordinal),
        string.Join(", ", ejecutorLogsEscritos));
}
finally
{
    BorrarArbol(planRaiz);
}

Check("El arbol del plan queda limpio (0 residuos)", !Directory.Exists(planRaiz));
Check(
    "El SelfTest no deja rutas %TEMP%\\omega-plan-*",
    Directory.GetDirectories(Path.GetTempPath(), "omega-plan-" + planGuid + "*").Length == 0);

// ---------------------------------------------------------------------
// Elevacion y privilegios (T6b)
// ---------------------------------------------------------------------
var elevacionPlan = @"C:\Carpeta con espacios\mi plan.json";
var elevacionResultado = @"C:\Carpeta con espacios\mi resultado.json";
var elevacionArgs = ElevationLauncher.BuildArguments(elevacionPlan, elevacionResultado);
var elevacionEsperado =
    $"--execute-plan \"{elevacionPlan}\" --result \"{elevacionResultado}\"";
Check(
    "Elevacion: argumentos fijos con rutas entrecomilladas",
    elevacionArgs == elevacionEsperado &&
    elevacionArgs.Contains("--execute-plan", StringComparison.Ordinal) &&
    elevacionArgs.Contains("--result", StringComparison.Ordinal) &&
    elevacionArgs.Contains($"\"{elevacionPlan}\"", StringComparison.Ordinal) &&
    elevacionArgs.Contains($"\"{elevacionResultado}\"", StringComparison.Ordinal),
    elevacionArgs);

var elevacionExe = new ElevationLauncher().ExecutablePath;
Check(
    "Elevacion: sin ruta usa el ejecutable del proceso",
    !string.IsNullOrWhiteSpace(elevacionExe) &&
    elevacionExe.Equals(Environment.ProcessPath, StringComparison.OrdinalIgnoreCase),
    elevacionExe ?? "null");

var adminLanzo = false;
var adminValor = false;
try
{
    adminValor = AdminCheck.IsElevated();
}
catch (Exception ex)
{
    adminLanzo = true;
    Console.WriteLine($"       -> AdminCheck lanzo: {ex.GetType().Name}");
}

Check("AdminCheck.IsElevated responde sin lanzar", !adminLanzo, $"elevado={adminValor}");

// ---------------------------------------------------------------------
// Servicios, limpieza profunda e integracion en el ejecutor (T6c)
// ---------------------------------------------------------------------
var profGuid = Guid.NewGuid().ToString("N");
var profRaiz = Path.Combine(Path.GetTempPath(), "omega-deep-" + profGuid);

try
{
    // --- Construccion de comandos: puro, sin ejecutar nada ---
    var scStop = ServiceControl.BuildScArguments("stop", "wuauserv");
    Check("Profundo: sc stop se construye exacto", scStop == "stop \"wuauserv\"", scStop);

    var scStart = ServiceControl.BuildScArguments("start", "bits");
    Check("Profundo: sc start se construye exacto", scStart == "start \"bits\"", scStart);

    var scNormalizado = ServiceControl.BuildScArguments(" STOP ", " dosvc ");
    Check(
        "Profundo: la accion y el nombre del servicio se normalizan",
        scNormalizado == "stop \"dosvc\"",
        scNormalizado);

    var scInvalida = false;
    try
    {
        ServiceControl.BuildScArguments("restart", "wuauserv");
    }
    catch (ArgumentOutOfRangeException)
    {
        scInvalida = true;
    }

    Check("Profundo: una accion desconocida no se construye", scInvalida);

    var dismArgs = DeepCleanService.BuildDismArguments();
    Check(
        "Profundo: DISM usa StartComponentCleanup exacto",
        dismArgs == "/Online /Cleanup-Image /StartComponentCleanup",
        dismArgs);

    var rutaConEspacios = @"C:\Carpeta con espacios\Windows.old";
    var takeownArgs = DeepCleanService.BuildTakeOwnArguments(rutaConEspacios);
    Check(
        "Profundo: takeown entrecomilla la ruta y responde y",
        takeownArgs == "/f \"C:\\Carpeta con espacios\\Windows.old\" /r /d y",
        takeownArgs);

    var icaclsArgs = DeepCleanService.BuildIcaclsArguments(rutaConEspacios);
    Check(
        "Profundo: icacls entrecomilla ruta y SID de administradores",
        icaclsArgs ==
            "\"C:\\Carpeta con espacios\\Windows.old\" /grant \"*S-1-5-32-544:F\" /t /c /q",
        icaclsArgs);

    var controlPorDefecto = new ServiceControl();
    Check(
        "Profundo: el control de servicios espera 30 s por defecto",
        controlPorDefecto.Timeout == TimeSpan.FromSeconds(30),
        controlPorDefecto.Timeout.ToString());

    // --- Opciones: conservadoras por defecto ---
    var opcionesDefecto = new DeepCleanOptions();
    Check(
        "Profundo: DeepCleanOptions no ejecuta nada por defecto",
        !opcionesDefecto.RunDism &&
        !opcionesDefecto.TakeOwnershipForWindowsOld &&
        opcionesDefecto.Timeout == TimeSpan.FromMinutes(30),
        $"dism={opcionesDefecto.RunDism} " +
        $"propiedad={opcionesDefecto.TakeOwnershipForWindowsOld} " +
        $"timeout={opcionesDefecto.Timeout}");

    // --- DryRun: espios que deben quedar a cero ---
    var dryDir = Path.Combine(profRaiz, "dry");
    var dryArchivo = EscribirArchivo(Path.Combine(dryDir, "a.bin"), 120);
    var dryWu = Grupo("wu_download", new GroupEntry { Path = dryDir, Kind = GroupKind.FolderContents })
        with
        {
            Risk = RiskLevel.Medium,
            Services = new[] { "wuauserv", "bits", "dosvc" },
        };
    var dismGrupo = new GroupDefinition
    {
        Id = "dism",
        Name = "Componentes viejos de Windows (DISM)",
        Risk = RiskLevel.Important,
        Kind = GroupKind.DeepComponent,
        SoloProfundo = true,
    };

    var dryServicios = new FakeServiceControl();
    var dryProfundo = new FakeDeepClean();
    var dryInforme = new PlanExecutor(null, dryServicios, dryProfundo).Execute(
        new CleanPlan
        {
            DryRun = true,
            AllowProtected = true,
            GroupIds = new[] { "wu_download", "dism" },
        },
        new[] { dryWu, dismGrupo },
        resultPath: Path.Combine(profRaiz, "dry.json"),
        deepClean: new DeepCleanOptions
        {
            RunDism = true,
            TakeOwnershipForWindowsOld = true,
        });

    Check(
        "Profundo: DryRun no para servicios, no toma propiedad y no ejecuta DISM",
        dryServicios.Calls.Count == 0 &&
        dryProfundo.DismCalls == 0 &&
        dryProfundo.OwnershipCalls.Count == 0 &&
        dryInforme.DeepClean is null &&
        File.Exists(dryArchivo),
        $"llamadas={dryServicios.Calls.Count} dism={dryProfundo.DismCalls} " +
        $"propiedad={dryProfundo.OwnershipCalls.Count}");

    // --- Orden: stop -> limpieza -> start ---
    var ordenDir = Path.Combine(profRaiz, "orden");
    var ordenArchivo = EscribirArchivo(Path.Combine(ordenDir, "a.bin"), 80);
    var ordenWu = dryWu with
    {
        Entries = new[] { new GroupEntry { Path = ordenDir, Kind = GroupKind.FolderContents } },
    };

    var ordenEventos = new List<string>();
    var ordenServicios = new FakeServiceControl
    {
        OnStop = () => ordenEventos.Add("stop:" + File.Exists(ordenArchivo)),
        OnStart = () => ordenEventos.Add("start:" + File.Exists(ordenArchivo)),
    };

    var ordenInforme = new PlanExecutor(null, ordenServicios, new FakeDeepClean()).Execute(
        new CleanPlan { GroupIds = new[] { "wu_download" } },
        new[] { ordenWu },
        resultPath: Path.Combine(profRaiz, "orden.json"));

    Check(
        "Profundo: el orden es stop -> limpieza -> start",
        ordenEventos.Count == 2 &&
        ordenEventos[0] == "stop:True" &&
        ordenEventos[1] == "start:False" &&
        !File.Exists(ordenArchivo),
        string.Join(", ", ordenEventos) + $" existe={File.Exists(ordenArchivo)}");

    Check(
        "Profundo: los servicios se pasan una sola vez y en orden",
        ordenServicios.Stops.Count == 1 &&
        ordenServicios.Starts.Count == 1 &&
        ordenServicios.Stops[0].SequenceEqual(new[] { "wuauserv", "bits", "dosvc" }) &&
        ordenServicios.Starts[0].SequenceEqual(new[] { "wuauserv", "bits", "dosvc" }),
        string.Join("|", ordenServicios.Stops.SelectMany(nombres => nombres)));

    Check(
        "Profundo: el informe registra servicios parados y arrancados",
        ordenInforme.DeepClean is not null &&
        ordenInforme.DeepClean!.ServicesStopped.Count == 3 &&
        ordenInforme.DeepClean.ServicesStarted.Count == 3 &&
        ordenInforme.DeepClean.ServicesStopped.All(resultado => resultado.Succeeded) &&
        ordenInforme.DeepClean.Ownership.Count == 0 &&
        ordenInforme.DeepClean.Dism is null,
        $"parados={ordenInforme.DeepClean?.ServicesStopped.Count} " +
        $"iniciados={ordenInforme.DeepClean?.ServicesStarted.Count}");

    var ordenJson = File.ReadAllText(Path.Combine(profRaiz, "orden.json"));
    Check(
        "Profundo: el result JSON incluye la fase profunda",
        ordenJson.Contains("\"DeepClean\"", StringComparison.Ordinal) &&
        ordenJson.Contains("wuauserv", StringComparison.Ordinal),
        ordenJson.Length <= 300 ? ordenJson : ordenJson[..300]);

    // --- Si parar falla, arrancar se intenta igual ---
    var falloDir = Path.Combine(profRaiz, "fallo");
    EscribirArchivo(Path.Combine(falloDir, "b.bin"), 40);
    var falloServicios = new FakeServiceControl
    {
        StopStatus = ServiceOperationStatus.Failed,
    };
    var falloInforme = new PlanExecutor(null, falloServicios, new FakeDeepClean()).Execute(
        new CleanPlan { GroupIds = new[] { "wu_download" } },
        new[]
        {
            dryWu with
            {
                Entries = new[] { new GroupEntry { Path = falloDir, Kind = GroupKind.FolderContents } },
            },
        });

    Check(
        "Profundo: si parar falla, se arranca igual y se registra el fallo",
        falloServicios.Starts.Count == 1 &&
        falloInforme.DeepClean is not null &&
        falloInforme.DeepClean!.ServicesStopped.All(
            resultado => resultado.Status == ServiceOperationStatus.Failed) &&
        falloInforme.DeepClean.ServicesStarted.Count == 3,
        $"inicios={falloServicios.Starts.Count}");

    // --- DISM: solo si esta seleccionado y RunDism=true ---
    var dismDoble = new FakeDeepClean();
    var dismInforme = new PlanExecutor(null, new FakeServiceControl(), dismDoble).Execute(
        new CleanPlan { AllowProtected = true, GroupIds = new[] { "dism" } },
        new[] { dismGrupo },
        deepClean: new DeepCleanOptions { RunDism = true });

    Check(
        "Profundo: DISM se ejecuta si el grupo esta seleccionado y RunDism=true",
        dismDoble.DismCalls == 1 &&
        dismInforme.DeepClean?.Dism is not null &&
        dismInforme.DeepClean!.Dism!.Succeeded,
        $"dism={dismDoble.DismCalls}");

    var sinDismDoble = new FakeDeepClean();
    var sinDismInforme = new PlanExecutor(null, new FakeServiceControl(), sinDismDoble).Execute(
        new CleanPlan { AllowProtected = true, GroupIds = new[] { "dism" } },
        new[] { dismGrupo },
        deepClean: new DeepCleanOptions { RunDism = false });

    Check(
        "Profundo: DISM no se ejecuta si RunDism=false",
        sinDismDoble.DismCalls == 0 && sinDismInforme.DeepClean is null,
        $"dism={sinDismDoble.DismCalls}");

    var noSelDir = Path.Combine(profRaiz, "sin-dism");
    EscribirArchivo(Path.Combine(noSelDir, "c.bin"), 20);
    var noSelGrupo = Grupo(
        "temp_sin_dism",
        new GroupEntry { Path = noSelDir, Kind = GroupKind.FolderContents });
    var noSelDoble = new FakeDeepClean();
    var noSelInforme = new PlanExecutor(null, new FakeServiceControl(), noSelDoble).Execute(
        new CleanPlan { AllowProtected = true, GroupIds = new[] { "temp_sin_dism" } },
        new[] { noSelGrupo, dismGrupo },
        deepClean: new DeepCleanOptions { RunDism = true });

    Check(
        "Profundo: DISM no se ejecuta si el grupo no esta en el plan",
        noSelDoble.DismCalls == 0 && noSelInforme.DeepClean is null,
        $"dism={noSelDoble.DismCalls}");

    var postDir = Path.Combine(profRaiz, "post");
    var postArchivo = EscribirArchivo(Path.Combine(postDir, "d.bin"), 60);
    var postGrupo = Grupo(
        "temp_post",
        new GroupEntry { Path = postDir, Kind = GroupKind.FolderContents });
    var postEventos = new List<string>();
    var postDoble = new FakeDeepClean
    {
        OnDism = () => postEventos.Add("dism:" + File.Exists(postArchivo)),
    };
    var postInforme = new PlanExecutor(null, new FakeServiceControl(), postDoble).Execute(
        new CleanPlan { AllowProtected = true, GroupIds = new[] { "temp_post", "dism" } },
        new[] { postGrupo, dismGrupo },
        deepClean: new DeepCleanOptions { RunDism = true });

    Check(
        "Profundo: DISM va despues de la limpieza normal",
        postEventos.Count == 1 &&
        postEventos[0] == "dism:False" &&
        !File.Exists(postArchivo) &&
        postInforme.DeepClean?.Dism is not null,
        string.Join(", ", postEventos));

    // --- Windows.old: takeown antes de borrar contenido ---
    var oldDir = Path.Combine(profRaiz, "windows-old");
    var oldArchivo = EscribirArchivo(Path.Combine(oldDir, "e.bin"), 70);
    var oldGrupo = new GroupDefinition
    {
        Id = "windows_old",
        Name = "Windows.old",
        Risk = RiskLevel.Important,
        Kind = GroupKind.FolderContents,
        Entries = new[] { new GroupEntry { Path = oldDir, Kind = GroupKind.FolderContents } },
        SoloProfundo = true,
        DeletesWholeRoot = true,
    };

    var oldEventos = new List<string>();
    var oldDoble = new FakeDeepClean
    {
        OnOwnership = _ => oldEventos.Add("take:" + File.Exists(oldArchivo)),
    };
    var oldInforme = new PlanExecutor(null, new FakeServiceControl(), oldDoble).Execute(
        new CleanPlan { AllowProtected = true, GroupIds = new[] { "windows_old" } },
        new[] { oldGrupo },
        deepClean: new DeepCleanOptions { TakeOwnershipForWindowsOld = true });

    Check(
        "Profundo: takeown se ejecuta antes de borrar Windows.old",
        oldDoble.OwnershipCalls.Count == 1 &&
        oldDoble.OwnershipCalls[0] == oldDir &&
        oldEventos.Count == 1 &&
        oldEventos[0] == "take:True" &&
        !File.Exists(oldArchivo) &&
        oldInforme.DeepClean?.Ownership.Count == 1,
        string.Join(", ", oldEventos));

    var oldSinOpcionDoble = new FakeDeepClean();
    var oldSinOpcionInforme = new PlanExecutor(null, new FakeServiceControl(), oldSinOpcionDoble).Execute(
        new CleanPlan { AllowProtected = true, GroupIds = new[] { "windows_old" } },
        new[] { oldGrupo },
        deepClean: new DeepCleanOptions());

    Check(
        "Profundo: sin TakeOwnershipForWindowsOld no se toca la propiedad",
        oldSinOpcionDoble.OwnershipCalls.Count == 0 &&
        oldSinOpcionInforme.DeepClean is null,
        $"propiedad={oldSinOpcionDoble.OwnershipCalls.Count}");

    var oldSinPermisoDoble = new FakeDeepClean();
    var oldSinPermisoInforme = new PlanExecutor(null, new FakeServiceControl(), oldSinPermisoDoble).Execute(
        new CleanPlan { GroupIds = new[] { "windows_old" } },
        new[] { oldGrupo },
        deepClean: new DeepCleanOptions { TakeOwnershipForWindowsOld = true });

    Check(
        "Profundo: sin AllowProtected no se toma propiedad y el grupo queda protegido",
        oldSinPermisoDoble.OwnershipCalls.Count == 0 &&
        oldSinPermisoInforme.Results.Count == 1 &&
        oldSinPermisoInforme.Results[0].Status == CleanStatus.Protected,
        $"propiedad={oldSinPermisoDoble.OwnershipCalls.Count} " +
        $"estado={oldSinPermisoInforme.Results[0].Status}");

    var oldDryDir = Path.Combine(profRaiz, "windows-old-dry");
    var oldDryArchivo = EscribirArchivo(Path.Combine(oldDryDir, "f.bin"), 30);
    var oldDryDoble = new FakeDeepClean();
    var oldDryInforme = new PlanExecutor(null, new FakeServiceControl(), oldDryDoble).Execute(
        new CleanPlan
        {
            DryRun = true,
            AllowProtected = true,
            GroupIds = new[] { "windows_old" },
        },
        new[]
        {
            oldGrupo with
            {
                Entries = new[] { new GroupEntry { Path = oldDryDir, Kind = GroupKind.FolderContents } },
            },
        },
        deepClean: new DeepCleanOptions
        {
            TakeOwnershipForWindowsOld = true,
            RunDism = true,
        });

    Check(
        "Profundo: DryRun tampoco toma propiedad de Windows.old",
        oldDryDoble.OwnershipCalls.Count == 0 &&
        oldDryDoble.DismCalls == 0 &&
        oldDryInforme.DeepClean is null &&
        File.Exists(oldDryArchivo),
        $"propiedad={oldDryDoble.OwnershipCalls.Count} dism={oldDryDoble.DismCalls}");
}
finally
{
    BorrarArbol(profRaiz);
}

Check("El arbol de la fase profunda queda limpio (0 residuos)", !Directory.Exists(profRaiz));
Check(
    "El SelfTest no deja rutas %TEMP%\\omega-deep-*",
    Directory.GetDirectories(Path.GetTempPath(), "omega-deep-" + profGuid + "*").Length == 0);

// ---------------------------------------------------------------------
// Suites externas: cada archivo de Suites/ se descubre por [SelfTestSuite]
// y reporta a traves del Check de arriba, sin alterar el conteo existente.
// ---------------------------------------------------------------------
RongoBoost.SelfTest.SelfTestHarness.RunAll(typeof(Program).Assembly, Check);

// ---------------------------------------------------------------------
// Resumen
// ---------------------------------------------------------------------
Console.WriteLine($"{checks} comprobaciones: {checks - failures} PASS, {failures} FAIL");

if (failures == 0)
{
    Console.WriteLine("SELFTEST OK");
    return 0;
}

Console.WriteLine($"SELFTEST FAILED ({failures} comprobacion(es) fallida(s))");
return 1;

void Check(string name, bool condition, string? detail = null)
{
    checks++;
    if (!condition)
    {
        failures++;
    }

    Console.WriteLine($"[{(condition ? "PASS" : "FAIL")}] {name}");
    if (!condition && !string.IsNullOrWhiteSpace(detail))
    {
        Console.WriteLine($"       -> {detail}");
    }
}

// Ruta base de un patron: corta en el primer segmento con '*', '?' o
// corchetes, para poder validar con PathGuard la parte fija.
static string RutaBase(string ruta)
{
    var partes = ruta.Split('\\');
    var conservar = new List<string>();
    foreach (var parte in partes)
    {
        if (parte.Contains('*') || parte.Contains('?') || parte.Contains('['))
        {
            break;
        }

        conservar.Add(parte);
    }

    return string.Join("\\", conservar);
}

// Contencion por segmento, con normalizacion canonica.
static bool EstaDentro(string ruta, string prefijo)
{
    if (!PathGuard.TryNormalize(ruta, out var normalizada) ||
        !PathGuard.TryNormalize(prefijo, out var prefijoNormalizado))
    {
        return false;
    }

    if (normalizada.Equals(prefijoNormalizado, StringComparison.OrdinalIgnoreCase))
    {
        return true;
    }

    var separador = prefijoNormalizado.EndsWith('\\') ? prefijoNormalizado : prefijoNormalizado + "\\";
    return normalizada.StartsWith(separador, StringComparison.OrdinalIgnoreCase);
}

// Una ruta de grupo ejecutable es aceptable si esta dentro de una raiz
// permitida, no esta vetada y, salvo que el grupo declare borrar la raiz
// entera, PathGuard la considera segura de borrar.
static bool RutaAceptadaPorGuarda(PathGuard guard, string ruta, bool borraRaizEntera)
{
    if (!guard.IsUnderAllowedRoot(ruta) || guard.IsBlocked(ruta))
    {
        return false;
    }

    return borraRaizEntera ? guard.IsAllowedRoot(ruta) : guard.IsSafeToDelete(ruta);
}

// Comprueba que las rutas indicadas existen en el grupo y estan vetadas.
static bool RutasBloqueadas(CleaningCatalog catalogo, string id, params string[] sufijos)
{
    var grupo = catalogo.GetById(id);
    if (grupo is null)
    {
        return false;
    }

    var guard = PathGuard.CreateDefault();
    foreach (var sufijo in sufijos)
    {
        var coincide = grupo.Paths
            .Where(p => p.EndsWith(sufijo, StringComparison.OrdinalIgnoreCase))
            .ToArray();
        if (coincide.Length == 0 || coincide.Any(p => !guard.IsBlocked(p)))
        {
            return false;
        }
    }

    return true;
}

// Antiguedades distintas de las entradas de un grupo, ordenadas.
static int[] EdadesDeEntrada(CleaningCatalog catalogo, string id)
{
    return catalogo.GetById(id)!.Entries
        .Select(entrada => entrada.MinAgeDays)
        .Distinct()
        .OrderBy(dias => dias)
        .ToArray();
}

// Un Kind valido para una entrada: RecycleBin y DeepComponent son modos de
// grupo (papelera y DISM), no formas de actuar sobre una ruta.
static bool EsKindDeEntrada(GroupKind kind)
{
    return kind is GroupKind.FolderContents
        or GroupKind.FolderPath
        or GroupKind.File
        or GroupKind.Pattern
        or GroupKind.SearchDirectory;
}

// Veredicto de una entrada concreta. Si el grupo declara una raiz permitida
// entera, la entrada solo puede apuntar a esa raiz (se borra su contenido) y
// PathGuard debe rechazar borrarla; en el resto, la ruta base debe ser segura.
static bool EntradaAceptadaPorGuarda(PathGuard guard, string ruta, bool borraRaizEntera)
{
    if (!guard.IsUnderAllowedRoot(ruta) || guard.IsBlocked(ruta))
    {
        return false;
    }

    return borraRaizEntera
        ? guard.IsAllowedRoot(ruta) && !guard.IsSafeToDelete(ruta)
        : guard.IsSafeToDelete(RutaBase(ruta));
}

// Grupo sintetico minimo para el escaner.
static GroupDefinition Grupo(string id, params GroupEntry[] entradas)
{
    return new GroupDefinition
    {
        Id = id,
        Name = id,
        Kind = entradas.Length > 0 ? entradas[0].Kind : GroupKind.FolderContents,
        Entries = entradas,
    };
}

// Escaner aislado: catalogo sintetico, deteccion vacia y entorno falso.
static GroupScanResult Escanear(GroupDefinition grupo, ScanOptions? opciones = null)
{
    var escaner = new InventoryScanner(
        new CleaningCatalog(new[] { grupo }),
        new WorkSoftwareDetector(Array.Empty<WorkSoftwareProbe>()),
        new FakeEnvironmentProbe(),
        () => DateTime.UtcNow);
    return escaner.ScanGroup(grupo, opciones);
}

// Limpiador aislado: guarda del producto (o la inyectada) y reloj real.
static CleanResult LimpiarGrupo(
    GroupDefinition grupo,
    CleanOptions? opciones = null,
    PathGuard? guarda = null)
{
    var informe = new Cleaner(guarda).Clean(new[] { grupo }, opciones);
    return informe.Results[0];
}

// Crea un archivo con tamano fijo y le ajusta la fecha de escritura.
static string EscribirArchivo(string ruta, int bytes, int diasDeAntiguedad = 0)
{
    var carpeta = Path.GetDirectoryName(ruta);
    if (!string.IsNullOrEmpty(carpeta))
    {
        Directory.CreateDirectory(carpeta);
    }

    File.WriteAllBytes(ruta, new byte[bytes]);
    File.SetLastWriteTimeUtc(ruta, DateTime.UtcNow.AddDays(-diasDeAntiguedad));
    return ruta;
}

// Crea un junction con mklink /J. Devuelve false si el sistema no lo permite.
static bool CrearJunction(string enlace, string destino)
{
    try
    {
        var inicio = new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{enlace}\" \"{destino}\"")
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        using var proceso = Process.Start(inicio);
        if (proceso is null)
        {
            return false;
        }

        proceso.StandardOutput.ReadToEnd();
        proceso.StandardError.ReadToEnd();
        proceso.WaitForExit(10000);
        if (proceso.ExitCode != 0 || !Directory.Exists(enlace))
        {
            return false;
        }

        return (File.GetAttributes(enlace) & FileAttributes.ReparsePoint) != 0;
    }
    catch (Exception)
    {
        return false;
    }
}

// Limpia el arbol temporal del propio test: enlaces primero, luego el resto.
static void BorrarArbol(string raiz)
{
    try
    {
        if (!Directory.Exists(raiz))
        {
            return;
        }

        foreach (var entrada in Directory.EnumerateFileSystemEntries(raiz))
        {
            try
            {
                var atributos = File.GetAttributes(entrada);
                if ((atributos & FileAttributes.Directory) != 0 &&
                    (atributos & FileAttributes.ReparsePoint) != 0)
                {
                    Directory.Delete(entrada);
                }
            }
            catch (Exception)
            {
                // Si no se puede retirar el enlace, la limpieza recursiva lo trata como tal.
            }
        }

        Directory.Delete(raiz, recursive: true);
    }
    catch (Exception)
    {
        // Un residuo en %TEMP% no debe tumbar el SelfTest; la comprobacion final lo delata.
    }
}

// True si el plan se rechaza por formato (JSON invalido, campo desconocido,
// tipo incorrecto, plan vacio o demasiado grande).
static bool LanzaPlanFormat(Action accion)
{
    try
    {
        accion();
        return false;
    }
    catch (PlanFormatException)
    {
        return true;
    }
}

// True si el resultado de validacion contiene el motivo tipado indicado.
static bool TieneCodigo(PlanValidationResult resultado, PlanValidationCode codigo)
{
    return resultado.Issues.Any(issue => issue.Code == codigo);
}

// Lee una propiedad booleana de un JSON ya escrito en disco. Si el archivo no
// se puede parsear, devuelve false (la comprobacion lo delata).
static bool JsonBooleano(string ruta, string propiedad)
{
    try
    {
        using var documento = JsonDocument.Parse(File.ReadAllText(ruta));
        return documento.RootElement.TryGetProperty(propiedad, out var valor) &&
            valor.ValueKind == JsonValueKind.True;
    }
    catch (JsonException)
    {
        return false;
    }
    catch (IOException)
    {
        return false;
    }
}

// Cuenta los elementos de un array JSON (p. ej. Results). -1 si no se puede.
static int JsonEntero(string ruta, string propiedad)
{
    try
    {
        using var documento = JsonDocument.Parse(File.ReadAllText(ruta));
        return documento.RootElement.TryGetProperty(propiedad, out var valor) &&
            valor.ValueKind == JsonValueKind.Array
            ? valor.GetArrayLength()
            : -1;
    }
    catch (JsonException)
    {
        return -1;
    }
    catch (IOException)
    {
        return -1;
    }
}

// Entorno falso para los tests: apps abiertas y NVIDIA bajo control.
internal sealed class FakeEnvironmentProbe : IEnvironmentProbe
{
    public HashSet<string> Running { get; } = new(StringComparer.OrdinalIgnoreCase);

    public bool HasNvidia { get; set; }

    public EnvironmentSnapshot Probe()
    {
        return new EnvironmentSnapshot
        {
            Device = new DeviceInfo(),
            OpenApps = Array.Empty<string>(),
            PendingReboot = false,
            UpdateInProgress = false,
            HasNvidia = HasNvidia,
        };
    }

    public bool IsProcessRunning(string processName) => Running.Contains(processName);
}

// Doble de IServiceControl: cuenta llamadas, guarda los nombres y permite
// observar el estado del disco en el instante de parar o arrancar.
internal sealed class FakeServiceControl : IServiceControl
{
    public List<string> Calls { get; } = new();

    public List<string[]> Stops { get; } = new();

    public List<string[]> Starts { get; } = new();

    public ServiceOperationStatus StopStatus { get; set; } = ServiceOperationStatus.Ok;

    public ServiceOperationStatus StartStatus { get; set; } = ServiceOperationStatus.Ok;

    public Action? OnStop { get; set; }

    public Action? OnStart { get; set; }

    public IReadOnlyList<ServiceControlResult> Stop(string[] serviceNames)
    {
        Calls.Add("stop");
        Stops.Add(serviceNames);
        OnStop?.Invoke();
        return Result(serviceNames, StopStatus);
    }

    public IReadOnlyList<ServiceControlResult> Start(string[] serviceNames)
    {
        Calls.Add("start");
        Starts.Add(serviceNames);
        OnStart?.Invoke();
        return Result(serviceNames, StartStatus);
    }

    private static IReadOnlyList<ServiceControlResult> Result(
        string[] serviceNames,
        ServiceOperationStatus status)
    {
        return serviceNames
            .Select(name => new ServiceControlResult
            {
                ServiceName = name,
                Status = status,
                Message = "doble de prueba",
            })
            .ToArray();
    }
}

// Doble de IDeepCleanService: no ejecuta DISM, takeown ni icacls.
internal sealed class FakeDeepClean : IDeepCleanService
{
    public int DismCalls { get; private set; }

    public List<string> OwnershipCalls { get; } = new();

    public Action? OnDism { get; set; }

    public Action<string>? OnOwnership { get; set; }

    public DismResult RunDism(TimeSpan timeout)
    {
        DismCalls++;
        OnDism?.Invoke();
        return new DismResult { Started = true, ExitCode = 0 };
    }

    public TakeOwnershipResult TakeOwnership(string path, TimeSpan timeout)
    {
        OwnershipCalls.Add(path);
        OnOwnership?.Invoke(path);
        return new TakeOwnershipResult
        {
            Path = path,
            Started = true,
            TakeOwnExitCode = 0,
            IcaclsExitCode = 0,
        };
    }
}
