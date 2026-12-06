namespace RongoBoost.Core.Health;

/// <summary>
/// Un comando oficial de salud de Windows. Es un dato inmutable: el catalogo
/// decide que se puede ejecutar y con que argumentos; ni la linea de comandos
/// ni la interfaz pueden cambiarlos.
///
/// <see cref="Arguments"/> es la parte fija e interna de la orden. No se
/// concatena con datos externos y se lanza sin shell (<c>UseShellExecute=false</c>),
/// asi que un valor de fuera jamas se interpreta como instruccion.
/// </summary>
public sealed record HealthCommand
{
    /// <summary>Identificador estable y unico (p. ej. <c>sfc-scannow</c>).</summary>
    public required string Id { get; init; }

    /// <summary>Titulo corto para mostrar.</summary>
    public required string Title { get; init; }

    /// <summary>Explicacion para el usuario de que hace y cuanto puede tardar.</summary>
    public required string Description { get; init; }

    /// <summary>
    /// True si el comando repara o modifica el sistema; false si solo lee.
    /// No se deduce del texto de salida: viene fijado por el catalogo.
    /// </summary>
    public bool IsRepair { get; init; }

    /// <summary>True si sin privilegios de administrador no se puede ejecutar.</summary>
    public bool RequiresAdmin { get; init; } = true;

    /// <summary>Duracion orientativa para avisar al usuario.</summary>
    public TimeSpan Estimated { get; init; }

    /// <summary>Argumentos exactos, tal y como se pasan al ejecutable.</summary>
    public required string Arguments { get; init; }

    /// <summary>Pista de donde queda el detalle real de la ejecucion.</summary>
    public required string LogHint { get; init; }
}

/// <summary>
/// Lista blanca de comandos de salud. Es la unica fuente de ids y argumentos:
/// cualquier id que no este aqui se rechaza y no se ejecuta nada.
///
/// Sobre los codigos de salida: SFC y DISM no publican una tabla oficial de
/// exit codes. Como regla general, 0 significa que no se encontro problema y
/// un valor distinto de 0 que hubo algo que revisar, pero la interpretacion
/// real esta en <c>CBS.log</c> y <c>dism.log</c>. Por eso la aplicacion no
/// deduce nada del texto: solo conserva el codigo de salida y la salida.
/// </summary>
public static class HealthCommandCatalog
{
    /// <summary>Id del analisis y reparacion de archivos protegidos.</summary>
    public const string SfcScanNow = "sfc-scannow";

    /// <summary>Id de la comprobacion rapida del almacen de componentes.</summary>
    public const string DismCheckHealth = "dism-checkhealth";

    /// <summary>Id del examen completo del almacen de componentes.</summary>
    public const string DismScanHealth = "dism-scanhealth";

    /// <summary>Id de la reparacion del almacen de componentes.</summary>
    public const string DismRestoreHealth = "dism-restorehealth";

    /// <summary>Id del analisis del almacen de componentes (solo lectura).</summary>
    public const string DismAnalyze = "dism-analyze";

    /// <summary>Id del examen en linea del disco del sistema.</summary>
    public const string ChkdskScan = "chkdsk-scan";

    /// <summary>Id del informe de eficiencia energetica de powercfg (solo lectura).</summary>
    public const string PowerCfgEnergy = "powercfg-energy";

    /// <summary>Id de la limpieza del almacen de componentes sin /ResetBase.</summary>
    public const string DismStartCleanup = "dism-startcleanup";

    /// <summary>Informe HTML que deja powercfg /energy.</summary>
    public const string EnergyReportHint = @"%TEMP%\RongoBoost-energy.html";

    /// <summary>Registro de DISM.</summary>
    public const string DismLogHint = @"%WINDIR%\Logs\DISM\dism.log";

    /// <summary>Registro de CBS, donde SFC y el examen en linea dejan el detalle.</summary>
    public const string CbsLogHint = @"%WINDIR%\Logs\CBS\CBS.log";

    /// <summary>
    /// Aviso textual sobre los codigos de salida, para que la interfaz lo
    /// muestre junto al resultado. La logica nunca lo interpreta.
    /// </summary>
    public const string ExitCodeNotice =
        "SFC y DISM no tienen una tabla oficial de codigos de salida: 0 suele " +
        "significar sin problemas y otro valor que hay algo que revisar. El " +
        "detalle real esta en %WINDIR%\\Logs\\CBS\\CBS.log y " +
        "%WINDIR%\\Logs\\DISM\\dism.log.";

    private static readonly HealthCommand[] Commands =
    {
        new()
        {
            Id = SfcScanNow,
            Title = "SFC: analizar y reparar archivos del sistema",
            Description =
                "Comprueba los archivos protegidos de Windows y repara los que " +
                "esten danados con la copia en cache de WinSxS. Puede tardar " +
                "entre 10 y 20 minutos y conviene no interrumpirlo.",
            IsRepair = true,
            Estimated = TimeSpan.FromMinutes(15),
            Arguments = "/SCANNOW",
            LogHint = CbsLogHint,
        },
        new()
        {
            Id = DismCheckHealth,
            Title = "DISM: comprobar el almacen de componentes",
            Description =
                "Comprueba si el almacen de componentes esta danado, sin " +
                "repararlo. Es la comprobacion mas rapida de DISM.",
            Estimated = TimeSpan.FromMinutes(2),
            Arguments = "/Online /Cleanup-Image /CheckHealth",
            LogHint = DismLogHint,
        },
        new()
        {
            Id = DismScanHealth,
            Title = "DISM: examinar el almacen de componentes",
            Description =
                "Examina el almacen de componentes en busca de dano sin " +
                "repararlo. Mas lento que CheckHealth, pero mas exhaustivo.",
            Estimated = TimeSpan.FromMinutes(15),
            Arguments = "/Online /Cleanup-Image /ScanHealth",
            LogHint = DismLogHint,
        },
        new()
        {
            Id = DismRestoreHealth,
            Title = "DISM: reparar el almacen de componentes",
            Description =
                "Repara el almacen de componentes usando Windows Update o una " +
                "fuente local configurada. Puede tardar entre 20 y 60 minutos " +
                "y modifica archivos del sistema.",
            IsRepair = true,
            Estimated = TimeSpan.FromMinutes(30),
            Arguments = "/Online /Cleanup-Image /RestoreHealth",
            LogHint = DismLogHint,
        },
        new()
        {
            Id = DismAnalyze,
            Title = "DISM: analizar el almacen de componentes",
            Description =
                "Mide el almacen de componentes, el numero de paquetes y si hay " +
                "recomendaciones de limpieza. No modifica nada.",
            Estimated = TimeSpan.FromMinutes(3),
            Arguments = "/Online /Cleanup-Image /AnalyzeComponentStore",
            LogHint = DismLogHint,
        },
        new()
        {
            Id = ChkdskScan,
            Title = "CHKDSK: examinar el disco del sistema",
            Description =
                "Examen en linea del disco del sistema (/SCAN): no reinicia, no " +
                "bloquea el volumen y no repara. El resumen queda en el registro " +
                "de eventos y en CBS.log.",
            Estimated = TimeSpan.FromMinutes(20),
            Arguments = "%SystemDrive% /SCAN",
            LogHint = CbsLogHint,
        },
        new()
        {
            Id = PowerCfgEnergy,
            Title = "powercfg: informe de eficiencia energética",
            Description =
                "Analiza 60 segundos el consumo y los avisos de energía, y deja un " +
                "informe HTML. Es de solo lectura y útil sobre todo en portátiles; " +
                "en un sobremesa suele encontrar poco. Requiere administrador.",
            Estimated = TimeSpan.FromMinutes(2),
            Arguments = @"/energy /output ""%TEMP%\RongoBoost-energy.html""",
            LogHint = EnergyReportHint,
        },
        new()
        {
            Id = DismStartCleanup,
            Title = "DISM: limpiar el almacén de componentes",
            Description =
                "Elimina las versiones sustituidas del almacén de componentes y libera " +
                "espacio. Sin /ResetBase, las actualizaciones instaladas siguen siendo " +
                "desinstalables. Puede tardar entre 10 y 40 minutos.",
            IsRepair = true,
            Estimated = TimeSpan.FromMinutes(25),
            Arguments = "/Online /Cleanup-Image /StartComponentCleanup",
            LogHint = DismLogHint,
        },
    };

    /// <summary>Todos los comandos, en el orden del catalogo.</summary>
    public static IReadOnlyList<HealthCommand> All => Commands;

    /// <summary>
    /// Busca un comando por id (sin distinguir mayusculas). Un id vacio,
    /// desconocido o con espacios no resuelve: no hay comando por defecto.
    /// </summary>
    /// <param name="id">Identificador pedido.</param>
    /// <param name="command">Comando encontrado; nunca null si devuelve true.</param>
    public static bool TryGet(string? id, out HealthCommand command)
    {
        command = null!;
        if (string.IsNullOrWhiteSpace(id))
        {
            return false;
        }

        foreach (var candidate in Commands)
        {
            if (candidate.Id.Equals(id, StringComparison.OrdinalIgnoreCase))
            {
                command = candidate;
                return true;
            }
        }

        return false;
    }
}
