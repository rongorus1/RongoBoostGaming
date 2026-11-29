using RongoBoost.Core.Models;

namespace RongoBoost.Core.Catalog;

/// <summary>
/// Catalogo de grupos de limpieza, portado del script Limpiar-PC.ps1.
///
/// Es solo datos: describe QUE se puede medir, con que riesgo y con que
/// condiciones, pero no sabe borrar ni decidir. Las rutas se resuelven una
/// vez, al construir el catalogo, con las carpetas especiales del equipo;
/// nunca se consulta el directorio actual.
///
/// Los 44 grupos conservan el Id, el nombre, la seccion, el riesgo y los
/// valores por defecto del script. Cualquier cambio de datos aqui es un
/// cambio de comportamiento del producto y debe revisarse con cuidado.
/// </summary>
public sealed class CleaningCatalog
{
    /// <summary>Catalogo con los 44 grupos del script, en su mismo orden.</summary>
    public static CleaningCatalog Default { get; } = new(CreateGroups());

    private readonly IReadOnlyList<GroupDefinition> _all;
    private readonly Dictionary<string, GroupDefinition> _byId;
    private readonly IReadOnlyList<GroupDefinition> _executable;
    private readonly IReadOnlyList<GroupDefinition> _protected;

    /// <summary>
    /// Construye un catalogo a partir de una lista de grupos. Valida que no
    /// haya Id vacios ni duplicados: un duplicado haria ambigua la seleccion.
    /// </summary>
    public CleaningCatalog(IReadOnlyList<GroupDefinition> groups)
    {
        ArgumentNullException.ThrowIfNull(groups);

        _all = groups;
        _byId = new Dictionary<string, GroupDefinition>(StringComparer.OrdinalIgnoreCase);

        foreach (var group in groups)
        {
            if (string.IsNullOrWhiteSpace(group.Id))
            {
                throw new ArgumentException("Hay un grupo sin Id en el catalogo.", nameof(groups));
            }

            if (!_byId.TryAdd(group.Id, group))
            {
                throw new ArgumentException(
                    $"Id duplicado en el catalogo: {group.Id}.",
                    nameof(groups));
            }
        }

        _executable = groups
            .Where(g => g.Risk is RiskLevel.Safe or RiskLevel.Medium)
            .ToArray();

        _protected = groups
            .Where(g => g.Risk is RiskLevel.Important or RiskLevel.Work)
            .ToArray();
    }

    /// <summary>Todos los grupos, en el orden del script.</summary>
    public IReadOnlyList<GroupDefinition> All => _all;

    /// <summary>
    /// Grupos que el motor puede ejecutar: solo Seguro y Medio. Importante
    /// exige la fase profunda y Trabajo no se ejecuta nunca.
    /// </summary>
    public IReadOnlyList<GroupDefinition> ExecutableGroups => _executable;

    /// <summary>Grupos protegidos: Importante y Trabajo. Nunca automaticos.</summary>
    public IReadOnlyList<GroupDefinition> ProtectedGroups => _protected;

    /// <summary>Busca un grupo por Id (sin distinguir mayusculas).</summary>
    /// <returns>El grupo, o null si no existe.</returns>
    public GroupDefinition? GetById(string id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        return _byId.TryGetValue(id, out var group) ? group : null;
    }

    /// <summary>Grupos de un nivel de riesgo concreto, en el orden del script.</summary>
    public IReadOnlyList<GroupDefinition> ByRisk(RiskLevel risk)
    {
        return _all.Where(g => g.Risk == risk).ToArray();
    }

    /// <summary>
    /// Datos del catalogo. Las variables de entorno del script
    /// ($env:TEMP, $env:LOCALAPPDATA, $env:APPDATA, $env:USERPROFILE,
    /// $env:SystemRoot, $env:ProgramData, $env:ProgramFiles...) se resuelven
    /// aqui con las carpetas especiales de Windows.
    /// </summary>
    private static IReadOnlyList<GroupDefinition> CreateGroups()
    {
        var systemDrive = ResolveSystemDrive();
        var windows = ResolveWindowsFolder(systemDrive);
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var temp = TrimTrailingSeparator(Path.GetTempPath());
        var steam = ResolveSteamFolder(programFiles, programFilesX86);

        // Valor por defecto del script (-DiasNvidia): instaladores de NVIDIA
        // que se conservan antes de poder borrarse.
        const int diasInstaladoresNvidia = 2;

        var groups = new List<GroupDefinition>(44);

        // --- USUARIO ---------------------------------------------------
        groups.Add(new GroupDefinition
        {
            Id = "temp_usuario",
            Name = "Temporales de usuario (%TEMP%)",
            Section = "USUARIO",
            Risk = RiskLevel.Safe,
            DefaultState = GroupDefaultState.On,
            Kind = GroupKind.FolderContents,
            Entries = new[]
            {
                new GroupEntry
                {
                    Path = temp,
                    Kind = GroupKind.FolderContents,
                    Excludes = new[] { "opencode" },
                    MinAgeDays = 7,
                },
            },
            Warning = "Solo se borran elementos con mas de 7 dias (nada en uso se toca)",
            Description = "Temporales del perfil de usuario. Se regeneran solos.",
        });

        groups.Add(new GroupDefinition
        {
            Id = "d3d",
            Name = "Cache de shaders DirectX (D3DSCache)",
            Section = "USUARIO",
            Risk = RiskLevel.Safe,
            DefaultState = GroupDefaultState.On,
            Kind = GroupKind.FolderContents,
            Entries = new[]
            {
                new GroupEntry
                {
                    Path = Path.Combine(localAppData, "D3DSCache"),
                    Kind = GroupKind.FolderContents,
                },
            },
            Warning = "Se regenera al abrir los juegos",
            Description = "Cache de shaders de DirectX del perfil del usuario.",
        });

        groups.Add(new GroupDefinition
        {
            Id = "gpu_nvidia",
            Name = "Caches de NVIDIA (DX, GL y NV_Cache)",
            Section = "USUARIO",
            Risk = RiskLevel.Safe,
            DefaultState = GroupDefaultState.On,
            Kind = GroupKind.FolderContents,
            Entries = new[]
            {
                new GroupEntry
                {
                    Path = Path.Combine(localAppData, "NVIDIA", "DXCache"),
                    Kind = GroupKind.FolderContents,
                },
                new GroupEntry
                {
                    Path = Path.Combine(localAppData, "NVIDIA", "GLCache"),
                    Kind = GroupKind.FolderContents,
                },
                new GroupEntry
                {
                    Path = Path.Combine(localAppData, "NVIDIA Corporation", "NV_Cache"),
                    Kind = GroupKind.FolderContents,
                },
            },
            RequiresCondition = "nvidia",
            Warning = "Se regeneran solas; el primer arranque de un juego va algo mas lento",
            Description = "Caches de shaders DirectX y OpenGL del driver NVIDIA.",
        });

        groups.Add(new GroupDefinition
        {
            Id = "nv_logs_user",
            Name = "Registros de la app de NVIDIA",
            Section = "USUARIO",
            Risk = RiskLevel.Safe,
            DefaultState = GroupDefaultState.On,
            Kind = GroupKind.FolderContents,
            Entries = new[]
            {
                new GroupEntry
                {
                    Path = Path.Combine(localAppData, "NVIDIA Corporation", "NVIDIA App", "Logs"),
                    Kind = GroupKind.FolderContents,
                },
            },
            RequiresCondition = "nvidia",
            Description = "Registros de diagnostico de la app NVIDIA del usuario.",
        });

        groups.Add(new GroupDefinition
        {
            Id = "fortnite_logs",
            Name = "Fortnite (registros)",
            Section = "USUARIO",
            Risk = RiskLevel.Safe,
            DefaultState = GroupDefaultState.On,
            Kind = GroupKind.FolderPath,
            Entries = new[]
            {
                new GroupEntry
                {
                    Path = Path.Combine(localAppData, "FortniteGame", "Saved", "Logs"),
                    Kind = GroupKind.FolderPath,
                },
            },
            Description = "Registros del juego Fortnite.",
        });

        groups.Add(new GroupDefinition
        {
            Id = "ea_fc27",
            Name = "EA SPORTS FC 27 (temporales)",
            Section = "USUARIO",
            Risk = RiskLevel.Medium,
            DefaultState = GroupDefaultState.Off,
            Kind = GroupKind.FolderPath,
            Entries = new[]
            {
                new GroupEntry
                {
                    Path = Path.Combine(temp, "EA SPORTS FC 27"),
                    Kind = GroupKind.FolderPath,
                },
            },
            Warning = "Caches temporales del juego; se regeneran pero el proximo arranque tarda mas",
            Description = "Carpeta temporal del juego EA SPORTS FC 27.",
        });

        groups.Add(new GroupDefinition
        {
            Id = "fortnite_crashes",
            Name = "Fortnite (informes de fallo)",
            Section = "USUARIO",
            Risk = RiskLevel.Medium,
            DefaultState = GroupDefaultState.Off,
            Kind = GroupKind.FolderPath,
            Entries = new[]
            {
                new GroupEntry
                {
                    Path = Path.Combine(localAppData, "FortniteGame", "Saved", "Crashes"),
                    Kind = GroupKind.FolderPath,
                },
            },
            Warning = "Si el juego te ha fallado, aqui esta el motivo: guardalo antes de borrar",
            Description = "Informes de fallo del juego Fortnite.",
        });

        groups.Add(new GroupDefinition
        {
            Id = "opencode",
            Name = "OpenCode (restos de actualizacion)",
            Section = "USUARIO",
            Risk = RiskLevel.Medium,
            DefaultState = GroupDefaultState.Off,
            Kind = GroupKind.Pattern,
            Entries = new[]
            {
                new GroupEntry
                {
                    Path = Path.Combine(localAppData, "Programs", "ai.opencode.desktop.update-*"),
                    Kind = GroupKind.Pattern,
                    Note = "Se borra la carpeta entera que casa con el patron (I-DirPat -Entero)",
                },
                new GroupEntry
                {
                    Path = Path.Combine(localAppData, "@opencodedesktop-updater"),
                    Kind = GroupKind.File,
                    Filter = "installer.exe",
                    Note = "Solo el instalador descargado del actualizador",
                },
            },
            RequiresProcess = "opencode",
            Warning = "Cierra OpenCode antes: son restos de instaladores y staging",
            Description = "Restos de actualizaciones e instaladores de OpenCode.",
        });

        // --- SISTEMA ---------------------------------------------------
        groups.Add(new GroupDefinition
        {
            Id = "cbs",
            Name = "Registros de CBS (se conserva CBS.log)",
            Section = "SISTEMA",
            Risk = RiskLevel.Medium,
            DefaultState = GroupDefaultState.Off,
            Kind = GroupKind.FolderContents,
            Entries = new[]
            {
                new GroupEntry
                {
                    Path = Path.Combine(windows, "Logs", "CBS"),
                    Kind = GroupKind.FolderContents,
                    Excludes = new[] { "CBS.log" },
                },
            },
            Warning = "Conserva CBS.log, que es el que sirve para diagnosticar Windows",
            Description = "Registros del componente CBS, salvo el log principal.",
        });

        groups.Add(new GroupDefinition
        {
            Id = "wu_download",
            Name = "Descargas de Windows Update",
            Section = "SISTEMA",
            Risk = RiskLevel.Medium,
            DefaultState = GroupDefaultState.Off,
            Kind = GroupKind.FolderContents,
            Entries = new[]
            {
                new GroupEntry
                {
                    Path = Path.Combine(windows, "SoftwareDistribution", "Download"),
                    Kind = GroupKind.FolderContents,
                },
            },
            Services = new[] { "wuauserv", "bits", "dosvc" },
            Warning = "No lo actives con actualizaciones pendientes o a medio instalar",
            Description = "Paquetes descargados por Windows Update. Requiere parar servicios.",
        });

        groups.Add(new GroupDefinition
        {
            Id = "winreagent",
            Name = "Restos de instalacion (WinREAgent)",
            Section = "SISTEMA",
            Risk = RiskLevel.Medium,
            DefaultState = GroupDefaultState.Off,
            Kind = GroupKind.FolderContents,
            Entries = new[]
            {
                new GroupEntry
                {
                    Path = Path.Combine(systemDrive, "$WinREAgent"),
                    Kind = GroupKind.FolderContents,
                    Note = "Se borra el contenido; la carpeta raiz se conserva",
                },
            },
            Warning = "Solo si no hay un reinicio pendiente de Windows",
            DeletesWholeRoot = true,
            Description = "Restos de la preparacion del entorno de recuperacion.",
        });

        groups.Add(new GroupDefinition
        {
            Id = "windows_temp",
            Name = "Temporales del sistema (Windows\\Temp)",
            Section = "SISTEMA",
            Risk = RiskLevel.Safe,
            DefaultState = GroupDefaultState.On,
            Kind = GroupKind.FolderContents,
            Entries = new[]
            {
                new GroupEntry
                {
                    Path = Path.Combine(windows, "Temp"),
                    Kind = GroupKind.FolderContents,
                    MinAgeDays = 7,
                },
            },
            Warning = "Solo se borran elementos con mas de 7 dias",
            Description = "Temporales del sistema. Requiere elevacion.",
        });

        groups.Add(new GroupDefinition
        {
            Id = "delivery_opt",
            Name = "Optimizacion de entrega",
            Section = "SISTEMA",
            Risk = RiskLevel.Safe,
            DefaultState = GroupDefaultState.On,
            Kind = GroupKind.FolderContents,
            Entries = new[]
            {
                new GroupEntry
                {
                    Path = Path.Combine(
                        windows,
                        "ServiceProfiles",
                        "NetworkService",
                        "AppData",
                        "Local",
                        "Microsoft",
                        "Windows",
                        "DeliveryOptimization",
                        "Cache"),
                    Kind = GroupKind.FolderContents,
                },
            },
            Description = "Cache de la optimizacion de entrega de Windows.",
        });

        groups.Add(new GroupDefinition
        {
            Id = "wer",
            Name = "Informes de errores (WER)",
            Section = "SISTEMA",
            Risk = RiskLevel.Safe,
            DefaultState = GroupDefaultState.On,
            Kind = GroupKind.FolderContents,
            Entries = new[]
            {
                new GroupEntry
                {
                    Path = Path.Combine(programData, "Microsoft", "Windows", "WER", "ReportQueue"),
                    Kind = GroupKind.FolderContents,
                },
                new GroupEntry
                {
                    Path = Path.Combine(programData, "Microsoft", "Windows", "WER", "ReportArchive"),
                    Kind = GroupKind.FolderContents,
                },
                new GroupEntry
                {
                    Path = Path.Combine(programData, "Microsoft", "Windows", "WER", "Temp"),
                    Kind = GroupKind.FolderContents,
                },
            },
            Description = "Informes de errores de Windows en cola, archivados y temporales.",
        });

        groups.Add(new GroupDefinition
        {
            Id = "windows_logs",
            Name = "Registros viejos de Windows",
            Section = "SISTEMA",
            Risk = RiskLevel.Safe,
            DefaultState = GroupDefaultState.On,
            Kind = GroupKind.FolderContents,
            Entries = new[]
            {
                new GroupEntry
                {
                    Path = Path.Combine(windows, "Logs", "DISM"),
                    Kind = GroupKind.FolderContents,
                    MinAgeDays = 30,
                },
                new GroupEntry
                {
                    Path = Path.Combine(windows, "Logs", "MoSetup"),
                    Kind = GroupKind.FolderContents,
                    MinAgeDays = 30,
                },
                new GroupEntry
                {
                    Path = Path.Combine(windows, "Logs", "WindowsUpdate"),
                    Kind = GroupKind.FolderContents,
                    MinAgeDays = 30,
                },
                new GroupEntry
                {
                    Path = Path.Combine(windows, "Logs", "SIH"),
                    Kind = GroupKind.FolderContents,
                    MinAgeDays = 30,
                },
                new GroupEntry
                {
                    Path = Path.Combine(windows, "Panther"),
                    Kind = GroupKind.FolderContents,
                    MinAgeDays = 30,
                },
            },
            Warning = "Solo registros con mas de 30 dias (DISM, MoSetup, WindowsUpdate, SIH, Panther)",
            Description = "Registros antiguos de instalacion y actualizacion de Windows.",
        });

        groups.Add(new GroupDefinition
        {
            Id = "dumps",
            Name = "Volcados de memoria (DMP)",
            Section = "SISTEMA",
            Risk = RiskLevel.Medium,
            DefaultState = GroupDefaultState.Off,
            Kind = GroupKind.File,
            Entries = new[]
            {
                new GroupEntry
                {
                    Path = Path.Combine(windows, "MEMORY.DMP"),
                    Kind = GroupKind.File,
                },
                new GroupEntry
                {
                    Path = Path.Combine(windows, "Minidump"),
                    Kind = GroupKind.FolderContents,
                },
                new GroupEntry
                {
                    Path = Path.Combine(windows, "LiveKernelReports"),
                    Kind = GroupKind.FolderContents,
                },
            },
            Warning = "Si has tenido un pantallazo azul, el volcado es la prueba: no lo borres",
            Description = "Volcados de memoria del sistema tras un fallo.",
        });

        groups.Add(new GroupDefinition
        {
            Id = "nv_uf",
            Name = "NVIDIA UpdateFramework (instaladores y cache)",
            Section = "SISTEMA",
            Risk = RiskLevel.Medium,
            DefaultState = GroupDefaultState.Off,
            Kind = GroupKind.SearchDirectory,
            Entries = new[]
            {
                new GroupEntry
                {
                    Path = Path.Combine(
                        programData,
                        "NVIDIA Corporation",
                        "NVIDIA App",
                        "UpdateFramework"),
                    Kind = GroupKind.SearchDirectory,
                    Filter = "post-processing",
                    Recursive = true,
                    Note = "Busca la carpeta por nombre debajo de la ruta (I-BuscaDir)",
                },
                new GroupEntry
                {
                    Path = Path.Combine(
                        programData,
                        "NVIDIA Corporation",
                        "NVIDIA App",
                        "UpdateFramework"),
                    Kind = GroupKind.File,
                    Filter = "*.exe",
                    MinAgeDays = diasInstaladoresNvidia,
                    Recursive = true,
                    Note = "Conserva los instaladores recientes (-DiasNvidia)",
                },
                new GroupEntry
                {
                    Path = Path.Combine(
                        programData,
                        "NVIDIA Corporation",
                        "NVIDIA App",
                        "UpdateFramework"),
                    Kind = GroupKind.File,
                    Filter = "*.7z",
                    MinAgeDays = diasInstaladoresNvidia,
                    Recursive = true,
                    Note = "Conserva los instaladores recientes (-DiasNvidia)",
                },
                new GroupEntry
                {
                    Path = Path.Combine(
                        programData,
                        "NVIDIA Corporation",
                        "NVIDIA App",
                        "UpdateFramework"),
                    Kind = GroupKind.File,
                    Filter = "*.zip",
                    MinAgeDays = diasInstaladoresNvidia,
                    Recursive = true,
                    Note = "Conserva los instaladores recientes (-DiasNvidia)",
                },
                new GroupEntry
                {
                    Path = Path.Combine(
                        programData,
                        "NVIDIA Corporation",
                        "NVIDIA App",
                        "UpdateFramework"),
                    Kind = GroupKind.File,
                    Filter = "*.cab",
                    MinAgeDays = diasInstaladoresNvidia,
                    Recursive = true,
                    Note = "Conserva los instaladores recientes (-DiasNvidia)",
                },
            },
            RequiresCondition = "nvidia",
            Warning = "Sin esos instaladores no puedes volver a la version anterior del driver",
            Description = "Instaladores y cache del actualizador de NVIDIA.",
        });

        groups.Add(new GroupDefinition
        {
            Id = "nv_logs_sys",
            Name = "Registros de NVIDIA (sistema)",
            Section = "SISTEMA",
            Risk = RiskLevel.Safe,
            DefaultState = GroupDefaultState.On,
            Kind = GroupKind.FolderContents,
            Entries = new[]
            {
                new GroupEntry
                {
                    Path = Path.Combine(programData, "NVIDIA Corporation", "NVIDIA App", "Logs"),
                    Kind = GroupKind.FolderContents,
                },
            },
            RequiresCondition = "nvidia",
            Description = "Registros de la app NVIDIA en ProgramData.",
        });

        // --- APLICACIONES ----------------------------------------------
        groups.Add(new GroupDefinition
        {
            Id = "discord",
            Name = "Cache de Discord",
            Section = "APLICACIONES",
            Risk = RiskLevel.Safe,
            DefaultState = GroupDefaultState.On,
            Kind = GroupKind.FolderContents,
            Entries = new[]
            {
                new GroupEntry
                {
                    Path = Path.Combine(appData, "discord", "Cache"),
                    Kind = GroupKind.FolderContents,
                },
                new GroupEntry
                {
                    Path = Path.Combine(appData, "discord", "Code Cache"),
                    Kind = GroupKind.FolderContents,
                },
                new GroupEntry
                {
                    Path = Path.Combine(appData, "discord", "GPUCache"),
                    Kind = GroupKind.FolderContents,
                },
            },
            RequiresProcess = "discord",
            Warning = "Con Discord abierto parte de la cache esta en uso",
            Description = "Caches web y de GPU del cliente de Discord.",
        });

        groups.Add(new GroupDefinition
        {
            Id = "steam",
            Name = "Cache de Steam",
            Section = "APLICACIONES",
            Risk = RiskLevel.Safe,
            DefaultState = GroupDefaultState.On,
            Kind = GroupKind.FolderContents,
            Entries = new[]
            {
                new GroupEntry
                {
                    Path = Path.Combine(localAppData, "Steam", "htmlcache"),
                    Kind = GroupKind.FolderContents,
                },
                new GroupEntry
                {
                    Path = Path.Combine(steam, "htmlcache"),
                    Kind = GroupKind.FolderContents,
                },
                new GroupEntry
                {
                    Path = Path.Combine(steam, "appcache", "httpcache"),
                    Kind = GroupKind.FolderContents,
                },
            },
            RequiresProcess = "steam",
            Warning = "Cierra Steam antes; la cache web se regenera sola",
            Description = "Cache web del cliente de Steam.",
        });

        groups.Add(new GroupDefinition
        {
            Id = "epic",
            Name = "Cache web de Epic Games",
            Section = "APLICACIONES",
            Risk = RiskLevel.Medium,
            DefaultState = GroupDefaultState.Off,
            Kind = GroupKind.Pattern,
            Entries = new[]
            {
                new GroupEntry
                {
                    Path = Path.Combine(localAppData, "EpicGamesLauncher", "Saved", "webcache*"),
                    Kind = GroupKind.Pattern,
                },
            },
            Warning = "Solo las carpetas webcache: no toca juegos ni partidas",
            Description = "Cache web del launcher de Epic Games.",
        });

        groups.Add(new GroupDefinition
        {
            Id = "navegadores",
            Name = "Cache de navegadores",
            Section = "APLICACIONES",
            Risk = RiskLevel.Safe,
            DefaultState = GroupDefaultState.On,
            Kind = GroupKind.Pattern,
            Entries = new[]
            {
                new GroupEntry
                {
                    Path = Path.Combine(localAppData, "BraveSoftware", "Brave-Browser", "User Data", "*", "Cache"),
                    Kind = GroupKind.Pattern,
                },
                new GroupEntry
                {
                    Path = Path.Combine(localAppData, "BraveSoftware", "Brave-Browser", "User Data", "*", "Code Cache"),
                    Kind = GroupKind.Pattern,
                },
                new GroupEntry
                {
                    Path = Path.Combine(localAppData, "Google", "Chrome", "User Data", "*", "Cache"),
                    Kind = GroupKind.Pattern,
                },
                new GroupEntry
                {
                    Path = Path.Combine(localAppData, "Google", "Chrome", "User Data", "*", "Code Cache"),
                    Kind = GroupKind.Pattern,
                },
                new GroupEntry
                {
                    Path = Path.Combine(localAppData, "Microsoft", "Edge", "User Data", "*", "Cache"),
                    Kind = GroupKind.Pattern,
                },
                new GroupEntry
                {
                    Path = Path.Combine(localAppData, "Microsoft", "Edge", "User Data", "*", "Code Cache"),
                    Kind = GroupKind.Pattern,
                },
            },
            RequiresProcess = "navegador",
            Warning = "Cierra el navegador. No toca cookies, contrasenas ni sesiones",
            Description = "Caches de Brave, Chrome y Edge, perfil por perfil.",
        });

        groups.Add(new GroupDefinition
        {
            Id = "miniaturas",
            Name = "Cache de miniaturas e iconos",
            Section = "APLICACIONES",
            Risk = RiskLevel.Medium,
            DefaultState = GroupDefaultState.Off,
            Kind = GroupKind.File,
            Entries = new[]
            {
                new GroupEntry
                {
                    Path = Path.Combine(localAppData, "Microsoft", "Windows", "Explorer"),
                    Kind = GroupKind.File,
                    Filter = "thumbcache_*.db",
                },
                new GroupEntry
                {
                    Path = Path.Combine(localAppData, "Microsoft", "Windows", "Explorer"),
                    Kind = GroupKind.File,
                    Filter = "iconcache_*.db",
                },
            },
            RequiresProcess = "explorer",
            Warning = "Reinicia el Explorador: la barra de tareas parpadea un segundo",
            Description = "Bases de miniaturas e iconos del Explorador.",
        });

        groups.Add(new GroupDefinition
        {
            Id = "papelera",
            Name = "Papelera de reciclaje",
            Section = "APLICACIONES",
            Risk = RiskLevel.Important,
            DefaultState = GroupDefaultState.Blocked,
            Kind = GroupKind.RecycleBin,
            IsInformational = true,
            Warning = "Vaciarla es irreversible: revisa antes lo que hay dentro",
            Description = "Papelera de reciclaje. Solo se mide, nunca se vacia por ruta.",
        });

        // --- TRABAJO: nunca se borra -----------------------------------
        groups.Add(new GroupDefinition
        {
            Id = "trabajo_vscode",
            Name = "VS Code: ajustes, extensiones y estado",
            Section = "TRABAJO (PROTEGIDO)",
            Risk = RiskLevel.Work,
            DefaultState = GroupDefaultState.Blocked,
            Kind = GroupKind.FolderContents,
            Entries = new[]
            {
                new GroupEntry
                {
                    Path = Path.Combine(appData, "Code", "User"),
                    Kind = GroupKind.FolderContents,
                },
                new GroupEntry
                {
                    Path = Path.Combine(userProfile, ".vscode", "extensions"),
                    Kind = GroupKind.FolderPath,
                },
                new GroupEntry
                {
                    Path = Path.Combine(appData, "Code", "workspaceStorage"),
                    Kind = GroupKind.FolderPath,
                },
                new GroupEntry
                {
                    Path = Path.Combine(appData, "Code", "Backups"),
                    Kind = GroupKind.FolderPath,
                },
            },
            RequiresDetection = "vscode",
            Warning = "Settings, atajos, extensiones y Backups: nunca se borran",
            Description = "Datos de trabajo de VS Code.",
        });

        groups.Add(new GroupDefinition
        {
            Id = "trabajo_vs",
            Name = "Visual Studio: ajustes, NuGet y MSBuild",
            Section = "TRABAJO (PROTEGIDO)",
            Risk = RiskLevel.Work,
            DefaultState = GroupDefaultState.Blocked,
            Kind = GroupKind.Pattern,
            Entries = new[]
            {
                new GroupEntry
                {
                    Path = Path.Combine(localAppData, "Microsoft", "VisualStudio", "*"),
                    Kind = GroupKind.Pattern,
                },
                new GroupEntry
                {
                    Path = Path.Combine(userProfile, ".nuget", "packages"),
                    Kind = GroupKind.FolderPath,
                },
                new GroupEntry
                {
                    Path = Path.Combine(localAppData, "Microsoft", "MSBuild"),
                    Kind = GroupKind.FolderPath,
                },
            },
            RequiresDetection = "visualstudio",
            Warning = "Incluye las carpetas .vs de tus proyectos: no se tocan",
            Description = "Configuracion y dependencias de Visual Studio.",
        });

        groups.Add(new GroupDefinition
        {
            Id = "trabajo_jetbrains",
            Name = "JetBrains: ajustes y opciones",
            Section = "TRABAJO (PROTEGIDO)",
            Risk = RiskLevel.Work,
            DefaultState = GroupDefaultState.Blocked,
            Kind = GroupKind.Pattern,
            Entries = new[]
            {
                new GroupEntry
                {
                    Path = Path.Combine(appData, "JetBrains", "*"),
                    Kind = GroupKind.Pattern,
                },
                new GroupEntry
                {
                    Path = Path.Combine(localAppData, "JetBrains", "*", "options"),
                    Kind = GroupKind.Pattern,
                },
            },
            RequiresDetection = "jetbrains",
            Warning = "Configuracion de IDE y opciones de proyecto: nunca se borran",
            Description = "Ajustes de los IDE de JetBrains.",
        });

        groups.Add(new GroupDefinition
        {
            Id = "trabajo_build",
            Name = "Dependencias de desarrollo (.gradle, .m2, pnpm, .cargo)",
            Section = "TRABAJO (PROTEGIDO)",
            Risk = RiskLevel.Work,
            DefaultState = GroupDefaultState.Blocked,
            Kind = GroupKind.FolderPath,
            Entries = new[]
            {
                new GroupEntry
                {
                    Path = Path.Combine(userProfile, ".gradle", "caches"),
                    Kind = GroupKind.FolderPath,
                },
                new GroupEntry
                {
                    Path = Path.Combine(userProfile, ".m2", "repository"),
                    Kind = GroupKind.FolderPath,
                },
                new GroupEntry
                {
                    Path = Path.Combine(localAppData, "pnpm", "store"),
                    Kind = GroupKind.FolderPath,
                },
                new GroupEntry
                {
                    Path = Path.Combine(userProfile, ".cargo", "registry"),
                    Kind = GroupKind.FolderPath,
                },
            },
            RequiresDetection = "dev",
            Warning = "Re-descargarlas cuesta tiempo y datos: nunca se borran",
            Description = "Caches de dependencias de compilacion y paquetes.",
        });

        groups.Add(new GroupDefinition
        {
            Id = "trabajo_python",
            Name = "Python: entornos conda y paquetes",
            Section = "TRABAJO (PROTEGIDO)",
            Risk = RiskLevel.Work,
            DefaultState = GroupDefaultState.Blocked,
            Kind = GroupKind.FolderPath,
            Entries = new[]
            {
                new GroupEntry
                {
                    Path = Path.Combine(userProfile, "miniconda3", "pkgs"),
                    Kind = GroupKind.FolderPath,
                },
                new GroupEntry
                {
                    Path = Path.Combine(userProfile, "anaconda3", "pkgs"),
                    Kind = GroupKind.FolderPath,
                },
                new GroupEntry
                {
                    Path = Path.Combine(userProfile, ".conda", "envs"),
                    Kind = GroupKind.FolderPath,
                },
            },
            RequiresDetection = "python",
            Warning = "Tus entornos y paquetes: nunca se borran",
            Description = "Entornos y paquetes de Python/conda.",
        });

        groups.Add(new GroupDefinition
        {
            Id = "trabajo_ollama",
            Name = "Modelos de Ollama",
            Section = "TRABAJO (PROTEGIDO)",
            Risk = RiskLevel.Work,
            DefaultState = GroupDefaultState.Blocked,
            Kind = GroupKind.FolderPath,
            Entries = new[]
            {
                new GroupEntry
                {
                    Path = Path.Combine(userProfile, ".ollama", "models"),
                    Kind = GroupKind.FolderPath,
                },
            },
            RequiresDetection = "ollama",
            Warning = "Los modelos descargados no se tocan nunca",
            Description = "Modelos descargados de Ollama.",
        });

        groups.Add(new GroupDefinition
        {
            Id = "trabajo_docker",
            Name = "Docker y WSL (datos y distros)",
            Section = "TRABAJO (PROTEGIDO)",
            Risk = RiskLevel.Work,
            DefaultState = GroupDefaultState.Blocked,
            Kind = GroupKind.FolderPath,
            Entries = new[]
            {
                new GroupEntry
                {
                    Path = Path.Combine(localAppData, "Docker", "wsl"),
                    Kind = GroupKind.FolderPath,
                },
                new GroupEntry
                {
                    Path = Path.Combine(localAppData, "Packages", "*WSL*"),
                    Kind = GroupKind.Pattern,
                },
            },
            RequiresDetection = "docker",
            Warning = @"Discos de Docker y distros de WSL: nunca se tocan (tampoco \\wsl$)",
            Description = "Discos virtuales de Docker y paquetes de WSL.",
        });

        groups.Add(new GroupDefinition
        {
            Id = "trabajo_adobe",
            Name = "Adobe: ajustes, proyectos y autoguardados",
            Section = "TRABAJO (PROTEGIDO)",
            Risk = RiskLevel.Work,
            DefaultState = GroupDefaultState.Blocked,
            Kind = GroupKind.FolderContents,
            Entries = new[]
            {
                new GroupEntry
                {
                    Path = Path.Combine(appData, "Adobe", "Premiere Pro"),
                    Kind = GroupKind.FolderContents,
                },
                new GroupEntry
                {
                    Path = Path.Combine(appData, "Adobe", "After Effects"),
                    Kind = GroupKind.FolderContents,
                },
            },
            RequiresDetection = "adobe",
            Warning = "Preferencias y autorecuperacion de Premiere/After Effects: nunca se borran",
            Description = "Preferencias y autoguardados de Premiere y After Effects.",
        });

        groups.Add(new GroupDefinition
        {
            Id = "trabajo_resolve",
            Name = "DaVinci Resolve: bases de datos de proyecto",
            Section = "TRABAJO (PROTEGIDO)",
            Risk = RiskLevel.Work,
            DefaultState = GroupDefaultState.Blocked,
            Kind = GroupKind.Pattern,
            Entries = new[]
            {
                new GroupEntry
                {
                    Path = Path.Combine(
                        programData,
                        "Blackmagic Design",
                        "DaVinci Resolve",
                        "Support",
                        "*Project*"),
                    Kind = GroupKind.Pattern,
                },
            },
            RequiresDetection = "resolve",
            Warning = "Project Manager y librerias: nunca se borran",
            Description = "Bases de datos y librerias de proyectos de DaVinci Resolve.",
        });

        groups.Add(new GroupDefinition
        {
            Id = "trabajo_ofimatica",
            Name = "Office: autorecuperacion y plantillas",
            Section = "TRABAJO (PROTEGIDO)",
            Risk = RiskLevel.Work,
            DefaultState = GroupDefaultState.Blocked,
            Kind = GroupKind.FolderContents,
            Entries = new[]
            {
                new GroupEntry
                {
                    Path = Path.Combine(localAppData, "Microsoft", "Office", "UnsavedFiles"),
                    Kind = GroupKind.FolderContents,
                },
                new GroupEntry
                {
                    Path = Path.Combine(appData, "Microsoft", "Word"),
                    Kind = GroupKind.FolderContents,
                },
                new GroupEntry
                {
                    Path = Path.Combine(appData, "Microsoft", "Excel"),
                    Kind = GroupKind.FolderContents,
                },
            },
            RequiresDetection = "office",
            Warning = "UnsavedFiles y plantillas: son documentos tuyos, no cache",
            Description = "Documentos sin guardar y plantillas de Office.",
        });

        // --- TRABAJO: caches opcionales (Medio, OFF) -------------------
        groups.Add(new GroupDefinition
        {
            Id = "op_vscode",
            Name = "VS Code: cache y registros",
            Section = "TRABAJO (OPCIONAL, MEDIO)",
            Risk = RiskLevel.Medium,
            DefaultState = GroupDefaultState.Off,
            Kind = GroupKind.FolderContents,
            Entries = new[]
            {
                new GroupEntry
                {
                    Path = Path.Combine(appData, "Code", "Cache"),
                    Kind = GroupKind.FolderContents,
                },
                new GroupEntry
                {
                    Path = Path.Combine(appData, "Code", "Code Cache"),
                    Kind = GroupKind.FolderContents,
                },
                new GroupEntry
                {
                    Path = Path.Combine(appData, "Code", "GPUCache"),
                    Kind = GroupKind.FolderContents,
                },
                new GroupEntry
                {
                    Path = Path.Combine(appData, "Code", "logs"),
                    Kind = GroupKind.FolderContents,
                },
            },
            RequiresDetection = "vscode",
            RequiresProcess = "vscode",
            Warning = "No toca User, workspaceStorage ni Backups; el editor se abre un poco mas lento",
            Description = "Caches y registros de VS Code, sin tocar los ajustes.",
        });

        groups.Add(new GroupDefinition
        {
            Id = "op_jetbrains",
            Name = "JetBrains: caches de indices",
            Section = "TRABAJO (OPCIONAL, MEDIO)",
            Risk = RiskLevel.Medium,
            DefaultState = GroupDefaultState.Off,
            Kind = GroupKind.Pattern,
            Entries = new[]
            {
                new GroupEntry
                {
                    Path = Path.Combine(localAppData, "JetBrains", "*", "caches"),
                    Kind = GroupKind.Pattern,
                },
            },
            RequiresDetection = "jetbrains",
            RequiresProcess = "jetbrains",
            Warning = "Al reabrir el IDE reindexa: puede tardar varios minutos",
            Description = "Caches de indices de los IDE de JetBrains.",
        });

        groups.Add(new GroupDefinition
        {
            Id = "op_pip",
            Name = "pip: cache de paquetes",
            Section = "TRABAJO (OPCIONAL, MEDIO)",
            Risk = RiskLevel.Medium,
            DefaultState = GroupDefaultState.Off,
            Kind = GroupKind.FolderContents,
            Entries = new[]
            {
                new GroupEntry
                {
                    Path = Path.Combine(localAppData, "pip", "Cache"),
                    Kind = GroupKind.FolderContents,
                },
            },
            RequiresDetection = "python",
            Warning = "Se re-descarga en la proxima instalacion",
            Description = "Cache de paquetes descargados por pip.",
        });

        groups.Add(new GroupDefinition
        {
            Id = "op_npm",
            Name = "npm: cache de paquetes",
            Section = "TRABAJO (OPCIONAL, MEDIO)",
            Risk = RiskLevel.Medium,
            DefaultState = GroupDefaultState.Off,
            Kind = GroupKind.FolderContents,
            Entries = new[]
            {
                new GroupEntry
                {
                    Path = Path.Combine(localAppData, "npm-cache"),
                    Kind = GroupKind.FolderContents,
                },
            },
            RequiresDetection = "node",
            Warning = "Se re-descarga en la proxima instalacion (npm install)",
            Description = "Cache de paquetes descargados por npm.",
        });

        groups.Add(new GroupDefinition
        {
            Id = "op_nuget",
            Name = "NuGet: cache http",
            Section = "TRABAJO (OPCIONAL, MEDIO)",
            Risk = RiskLevel.Medium,
            DefaultState = GroupDefaultState.Off,
            Kind = GroupKind.FolderContents,
            Entries = new[]
            {
                new GroupEntry
                {
                    Path = Path.Combine(localAppData, "NuGet", "v3-cache"),
                    Kind = GroupKind.FolderContents,
                },
            },
            RequiresDetection = "visualstudio",
            Warning = "Solo la cache http; la carpeta .nuget\\packages NO se toca",
            Description = "Cache http de NuGet, sin tocar los paquetes instalados.",
        });

        groups.Add(new GroupDefinition
        {
            Id = "op_adobe_media",
            Name = "Adobe: Media Cache",
            Section = "TRABAJO (OPCIONAL, MEDIO)",
            Risk = RiskLevel.Medium,
            DefaultState = GroupDefaultState.Off,
            Kind = GroupKind.Pattern,
            Entries = new[]
            {
                new GroupEntry
                {
                    Path = Path.Combine(appData, "Adobe", "Common", "Media Cache*"),
                    Kind = GroupKind.Pattern,
                },
            },
            RequiresDetection = "adobe",
            RequiresProcess = "adobe",
            Warning = "Si lo borras hay que re-conformar: en proyectos largos son horas",
            Description = "Media cache compartida de las aplicaciones de Adobe.",
        });

        groups.Add(new GroupDefinition
        {
            Id = "op_resolve",
            Name = "DaVinci Resolve: CacheClip",
            Section = "TRABAJO (OPCIONAL, MEDIO)",
            Risk = RiskLevel.Medium,
            DefaultState = GroupDefaultState.Off,
            Kind = GroupKind.FolderPath,
            Entries = new[]
            {
                new GroupEntry
                {
                    Path = Path.Combine(
                        localAppData,
                        "Blackmagic Design",
                        "DaVinci Resolve",
                        "CacheClip"),
                    Kind = GroupKind.FolderPath,
                },
            },
            RequiresDetection = "resolve",
            RequiresProcess = "resolve",
            Warning = "Se regenera al reproducir, pero el primer pase va lento",
            Description = "Cache de clips generada por DaVinci Resolve.",
        });

        groups.Add(new GroupDefinition
        {
            Id = "op_capcut",
            Name = "CapCut: cache",
            Section = "TRABAJO (OPCIONAL, MEDIO)",
            Risk = RiskLevel.Medium,
            DefaultState = GroupDefaultState.Off,
            Kind = GroupKind.FolderContents,
            Entries = new[]
            {
                new GroupEntry
                {
                    Path = Path.Combine(localAppData, "CapCut", "User Data", "Cache"),
                    Kind = GroupKind.FolderContents,
                },
            },
            RequiresDetection = "capcut",
            RequiresProcess = "capcut",
            Warning = "Solo la cache; tus proyectos no se tocan",
            Description = "Cache de CapCut, sin tocar los proyectos.",
        });

        // --- SOLO CON -PROFUNDO ---------------------------------------
        groups.Add(new GroupDefinition
        {
            Id = "windows_old",
            Name = "Windows.old",
            Section = "SOLO CON -PROFUNDO",
            Risk = RiskLevel.Important,
            DefaultState = GroupDefaultState.Blocked,
            Kind = GroupKind.FolderContents,
            Entries = new[]
            {
                new GroupEntry
                {
                    Path = Path.Combine(systemDrive, "Windows.old"),
                    Kind = GroupKind.FolderContents,
                    Note = "Se borra el contenido; Windows.old se conserva",
                },
            },
            SoloProfundo = true,
            DeletesWholeRoot = true,
            Warning = "Adios a volver a la version anterior de Windows. Necesita -Profundo",
            Description = "Copia de la instalacion anterior de Windows.",
        });

        groups.Add(new GroupDefinition
        {
            Id = "dism",
            Name = "Componentes viejos de Windows (DISM)",
            Section = "SOLO CON -PROFUNDO",
            Risk = RiskLevel.Important,
            DefaultState = GroupDefaultState.Blocked,
            Kind = GroupKind.DeepComponent,
            SoloProfundo = true,
            Warning = "Tarda 10-30 minutos y no se puede cancelar. Necesita -Profundo",
            Description = "Limpieza del almacen de componentes con DISM.",
        });

        return groups;
    }

    /// <summary>Raiz del sistema normalizada ('C:\'), nunca 'C:'.</summary>
    private static string ResolveSystemDrive()
    {
        var raw = Environment.GetEnvironmentVariable("SystemDrive");
        if (string.IsNullOrWhiteSpace(raw))
        {
            return @"C:\";
        }

        raw = raw.Trim();
        if (raw.Length == 2 && raw[1] == ':')
        {
            return raw + "\\";
        }

        return raw.EndsWith('\\') ? raw : raw + "\\";
    }

    /// <summary>Carpeta de Windows; si la carpeta especial viene vacia, C:\Windows.</summary>
    private static string ResolveWindowsFolder(string systemDrive)
    {
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        return string.IsNullOrWhiteSpace(windows)
            ? Path.Combine(systemDrive, "Windows")
            : windows;
    }

    /// <summary>
    /// Carpeta de Steam como la resuelve el script: primero Program Files
    /// (x86) y, si no existe, Program Files.
    /// </summary>
    private static string ResolveSteamFolder(string programFiles, string programFilesX86)
    {
        var x86 = string.IsNullOrWhiteSpace(programFilesX86)
            ? null
            : Path.Combine(programFilesX86, "Steam");

        if (x86 is not null && Directory.Exists(x86))
        {
            return x86;
        }

        return Path.Combine(programFiles, "Steam");
    }

    /// <summary>Quita la barra final (Path.GetTempPath la incluye).</summary>
    private static string TrimTrailingSeparator(string path)
    {
        return path.Length > 3 ? path.TrimEnd('\\') : path;
    }
}
