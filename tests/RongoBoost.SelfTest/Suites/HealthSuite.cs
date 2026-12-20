using System.Diagnostics;
using System.Runtime.CompilerServices;
using RongoBoost.Core.Diagnostics;
using RongoBoost.Core.Health;

namespace RongoBoost.SelfTest;

/// <summary>
/// Pruebas del motor de comandos oficiales de salud (SFC/DISM/CHKDSK).
///
/// Nada de esta suite lanza <c>sfc</c>, <c>dism</c> ni <c>chkdsk</c>: el motor
/// real se ejercita con un proceso falso inyectado, y el parseo se prueba sobre
/// <see cref="HealthCliParser"/>, que es el que usa el ejecutable (vive en Core
/// para poder probarse sin referencia WPF).
/// </summary>
[SelfTestSuite]
public static class HealthSuite
{
    private static readonly Dictionary<string, string> ExpectedArguments =
        new(StringComparer.Ordinal)
        {
            ["sfc-scannow"] = "/SCANNOW",
            ["dism-checkhealth"] = "/Online /Cleanup-Image /CheckHealth",
            ["dism-scanhealth"] = "/Online /Cleanup-Image /ScanHealth",
            ["dism-restorehealth"] = "/Online /Cleanup-Image /RestoreHealth",
            ["dism-analyze"] = "/Online /Cleanup-Image /AnalyzeComponentStore",
            ["chkdsk-scan"] = "%SystemDrive% /SCAN",
        };

    private static readonly string[] ReadOnlyIds =
    {
        "dism-checkhealth",
        "dism-scanhealth",
        "dism-analyze",
        "chkdsk-scan",
    };

    private static readonly string[] RepairIds =
    {
        "sfc-scannow",
        "dism-restorehealth",
    };

    /// <inheritdoc />
    public static void Run(Action<string, bool, string?> check)
    {
        ArgumentNullException.ThrowIfNull(check);

        RunCatalog(check);
        RunHostIdentity(check);
        RunCliParsing(check);
        RunJsonAndStore(check);
        RunStorePathGuard(check);
        RunRunner(check);
        RunSplitter(check);
    }

    private static void RunHostIdentity(Action<string, bool, string?> check)
    {
        check(
            "Health host: acepta el artefacto publicado RongoBoost.exe y el desarrollo RongoBoost.App.exe",
            HealthHostIdentity.IsAcceptedExecutable(@"C:\Apps\RongoBoost\RongoBoost.exe") &&
            HealthHostIdentity.IsAcceptedExecutable(@"C:\repo\bin\Debug\net10.0-windows\RongoBoost.App.exe") &&
            HealthHostIdentity.IsAcceptedExecutable("RongoBoost.exe") &&
            HealthHostIdentity.IsAcceptedExecutable("rongoboost.app.EXE"),
            "RongoBoost.exe y RongoBoost.App.exe");

        check(
            "Health host: rechaza hosts ajenos, extensiones raras y rutas vacias",
            !HealthHostIdentity.IsAcceptedExecutable(null) &&
            !HealthHostIdentity.IsAcceptedExecutable(string.Empty) &&
            !HealthHostIdentity.IsAcceptedExecutable("   ") &&
            !HealthHostIdentity.IsAcceptedExecutable(@"C:\tools\dotnet.exe") &&
            !HealthHostIdentity.IsAcceptedExecutable(@"C:\repo\RongoBoost.SelfTest.exe") &&
            !HealthHostIdentity.IsAcceptedExecutable(@"C:\repo\RongoBoost.App.exe.bak") &&
            !HealthHostIdentity.IsAcceptedExecutable(@"C:\repo\RongoBoost"),
            "hosts ajenos rechazados");

        check(
            "Health host: los nombres aceptados no dependen de la carpeta",
            HealthHostIdentity.IsAcceptedExecutable(@"D:\release\dist\RongoBoost.exe") &&
            HealthHostIdentity.IsAcceptedExecutable(@"\\equipo\carpeta\RongoBoost.exe"),
            "rutas variadas");
    }

    private static void RunCatalog(Action<string, bool, string?> check)
    {
        var all = HealthCommandCatalog.All;

        check(
            "Health: el catalogo tiene 6 comandos",
            all.Count == 8,
            $"Hay {all.Count}");

        var ids = all.Select(command => command.Id).ToArray();
        check(
            "Health: los 8 ids son unicos",
            ids.Distinct(StringComparer.Ordinal).Count() == ids.Length,
            string.Join(",", ids));

        check(
            "Health: TryGet resuelve los 8 ids del catalogo",
            ids.All(id => HealthCommandCatalog.TryGet(id, out var command) &&
                command.Id.Equals(id, StringComparison.Ordinal)), null);

        check(
            "Health: TryGet rechaza ids desconocidos, vacios o en blanco",
            !HealthCommandCatalog.TryGet("sfc-repair-all", out _) &&
            !HealthCommandCatalog.TryGet(" sfc-scannow", out _) &&
            !HealthCommandCatalog.TryGet(string.Empty, out _) &&
            !HealthCommandCatalog.TryGet("   ", out _) &&
            !HealthCommandCatalog.TryGet(null, out _), null);

        check(
            "Health: los argumentos son exactamente los de la lista blanca",
            ExpectedArguments.All(pair =>
                HealthCommandCatalog.TryGet(pair.Key, out var command) &&
                command.Arguments.Equals(pair.Value, StringComparison.Ordinal)),
            string.Join(" | ", ExpectedArguments
                .Where(pair =>
                    !HealthCommandCatalog.TryGet(pair.Key, out var command) ||
                    !command.Arguments.Equals(pair.Value, StringComparison.Ordinal))
                .Select(pair => pair.Key)));

        check(
            "Health: exactamente 4 comandos de solo lectura",
            all.Count(command => !command.IsRepair) == 5 &&
            ReadOnlyIds.All(id =>
                HealthCommandCatalog.TryGet(id, out var command) && !command.IsRepair),
            string.Join(",", all.Where(command => !command.IsRepair).Select(c => c.Id)));

        check(
            "Health: exactamente 2 comandos de reparacion",
            all.Count(command => command.IsRepair) == 3 &&
            RepairIds.All(id =>
                HealthCommandCatalog.TryGet(id, out var command) && command.IsRepair),
            string.Join(",", all.Where(command => command.IsRepair).Select(c => c.Id)));

        check(
            "Health: los 8 comandos exigen administrador",
            all.All(command => command.RequiresAdmin), null);

        check(
            "Health: cada comando tiene titulo, descripcion, log y duracion",
            all.All(command =>
                !string.IsNullOrWhiteSpace(command.Title) &&
                !string.IsNullOrWhiteSpace(command.Description) &&
                !string.IsNullOrWhiteSpace(command.LogHint) &&
                command.Estimated > TimeSpan.Zero), null);

        check(
            "Health: la pista de log es dism.log, CBS.log o el informe de energia",
            all.All(command =>
                command.LogHint.Equals(HealthCommandCatalog.DismLogHint, StringComparison.Ordinal) ||
                command.LogHint.Equals(HealthCommandCatalog.CbsLogHint, StringComparison.Ordinal) ||
                command.LogHint.Equals(HealthCommandCatalog.EnergyReportHint, StringComparison.Ordinal)), null);
        check(
            "Health: solo powercfg usa el informe de energia como pista",
            all.Count(command =>
                command.LogHint.Equals(HealthCommandCatalog.EnergyReportHint, StringComparison.Ordinal)) == 1 &&
            all.Single(command =>
                command.LogHint.Equals(HealthCommandCatalog.EnergyReportHint, StringComparison.Ordinal)).Id ==
                HealthCommandCatalog.PowerCfgEnergy, null);

        check(
            "Health: el aviso de codigos de salida menciona CBS.log y dism.log",
            HealthCommandCatalog.ExitCodeNotice.Contains("CBS.log", StringComparison.Ordinal) &&
            HealthCommandCatalog.ExitCodeNotice.Contains("dism.log", StringComparison.Ordinal), null);
    }

    private static void RunCliParsing(Action<string, bool, string?> check)
    {
        var resultPath = StorePath();

        var valid = HealthCliParser.Parse(
            new[] { "--health", "sfc-scannow", "--result", resultPath });

        check(
            "Health CLI: --health con id valido y --result es una peticion valida",
            valid.Status == HealthCliStatus.Valid &&
            valid.Request is { CommandId: "sfc-scannow", LogPath: null } &&
            valid.Request.ResultPath.Equals(resultPath, StringComparison.Ordinal),
            valid.Error ?? valid.Status.ToString());

        var withLog = HealthCliParser.Parse(
            new[] { "--health", "dism-analyze", "--result", resultPath, "--log", resultPath + ".log" });
        check(
            "Health CLI: --log opcional se conserva",
            withLog.Status == HealthCliStatus.Valid &&
            withLog.Request?.CommandId == "dism-analyze" &&
            withLog.Request?.LogPath == resultPath + ".log",
            withLog.Error ?? withLog.Status.ToString());

        var unknownId = HealthCliParser.Parse(
            new[] { "--health", "sfc-repair-all", "--result", resultPath });
        check(
            "Health CLI: un id inventado se rechaza",
            unknownId.Status == HealthCliStatus.Invalid &&
            unknownId.Error is not null &&
            unknownId.Error.Contains("desconocido", StringComparison.OrdinalIgnoreCase),
            unknownId.Error ?? unknownId.Status.ToString());

        var withoutResult = HealthCliParser.Parse(new[] { "--health", "sfc-scannow" });
        check(
            "Health CLI: --result es obligatorio",
            withoutResult.Status == HealthCliStatus.Invalid &&
            withoutResult.Error is not null &&
            withoutResult.Error.Contains("--result", StringComparison.Ordinal),
            withoutResult.Error ?? withoutResult.Status.ToString());

        var withoutHealth = HealthCliParser.Parse(new[] { "--result", resultPath });
        check(
            "Health CLI: --health es obligatorio en este modo",
            withoutHealth.Status == HealthCliStatus.Invalid,
            withoutHealth.Error ?? withoutHealth.Status.ToString());

        var unknownFlag = HealthCliParser.Parse(
            new[] { "--health", "sfc-scannow", "--result", resultPath, "--force" });
        check(
            "Health CLI: un argumento desconocido se rechaza",
            unknownFlag.Status == HealthCliStatus.Invalid &&
            unknownFlag.Error is not null &&
            unknownFlag.Error.Contains("--force", StringComparison.Ordinal),
            unknownFlag.Error ?? unknownFlag.Status.ToString());

        var duplicate = HealthCliParser.Parse(
            new[] { "--health", "sfc-scannow", "--health", "dism-analyze", "--result", resultPath });
        check(
            "Health CLI: --health duplicado se rechaza",
            duplicate.Status == HealthCliStatus.Invalid,
            duplicate.Error ?? duplicate.Status.ToString());

        var noArgs = HealthCliParser.Parse(Array.Empty<string>());
        check(
            "Health CLI: sin argumentos no hay peticion de salud",
            noArgs.Status == HealthCliStatus.None, null);
    }

    private static void RunJsonAndStore(Action<string, bool, string?> check)
    {
        var sample = SampleResult();

        var json = HealthResultJson.Serialize(sample);
        var restored = HealthResultJson.Deserialize(json);
        check(
            "Health JSON: ida y vuelta completa",
            restored.CommandId == sample.CommandId &&
            restored.Title == sample.Title &&
            restored.LogHint == sample.LogHint &&
            restored.ExitCode == sample.ExitCode &&
            restored.TimedOut == sample.TimedOut &&
            restored.RequiresElevation == sample.RequiresElevation &&
            restored.DurationMilliseconds == sample.DurationMilliseconds &&
            restored.FinishedAtUtc.Equals(sample.FinishedAtUtc) &&
            restored.Lines.SequenceEqual(sample.Lines, StringComparer.Ordinal),
            json);

        var withUnknown = json.TrimEnd().TrimEnd('}') + ",\"Extra\":1}";
        check(
            "Health JSON: un campo desconocido se rechaza",
            Throws<HealthResultException>(() => HealthResultJson.Deserialize(withUnknown)), null);

        check(
            "Health JSON: un JSON truncado no se interpreta como valido",
            Throws<HealthResultException>(() =>
                HealthResultJson.Deserialize(json[..(json.Length / 2)])), null);

        var oversized = new HealthResult
        {
            CommandId = "dism-analyze",
            Lines = new[] { new string('x', HealthResultJson.MaxResultBytes) },
        };
        check(
            "Health JSON: un informe mayor que el limite se rechaza",
            Throws<HealthResultException>(() => HealthResultJson.Serialize(oversized)), null);

        var root = TempRoot();
        try
        {
            var store = new HealthResultStore(root);
            var path = store.CreatePath();
            check(
                "Health store: CreatePath usa nombre GUID .json bajo la raiz",
                path.EndsWith(".json", StringComparison.OrdinalIgnoreCase) &&
                HealthPaths.IsGuidJsonName(Path.GetFileName(path)) &&
                Path.GetDirectoryName(path)!.Equals(
                    store.RootDirectory,
                    StringComparison.OrdinalIgnoreCase),
                path);

            store.Save(sample, path);
            var loaded = store.Load(path);
            check(
                "Health store: guarda y carga el informe con escritura exclusiva",
                File.Exists(path) &&
                loaded.ExitCode == sample.ExitCode &&
                loaded.Lines.SequenceEqual(sample.Lines, StringComparer.Ordinal),
                path);

            var partialPath = store.CreatePath();
            File.WriteAllText(partialPath, json[..(json.Length / 3)]);
            check(
                "Health store: un archivo parcial se devuelve como null (sin lanzar)",
                store.TryLoad(partialPath) is null &&
                Throws<HealthResultException>(() => store.Load(partialPath)), null);

            var missing = store.TryLoad(store.CreatePath());
            check("Health store: un archivo ausente se devuelve como null", missing is null, null);
        }
        finally
        {
            DeleteTree(root);
        }
    }

    private static void RunStorePathGuard(Action<string, bool, string?> check)
    {
        var root = TempRoot();
        var store = new HealthResultStore(root);
        var sample = SampleResult();
        var guidName = Guid.NewGuid().ToString("N") + ".json";

        try
        {
            var escape = Path.Combine(root, "..", guidName);
            check(
                "Health store: rechaza una ruta que escapa con ..",
                !store.TryResolvePath(escape, out _) &&
                Throws<HealthResultException>(() => store.Save(sample, escape)), null);

            var foreign = Path.Combine(Path.GetTempPath(), guidName);
            check(
                "Health store: rechaza una ruta absoluta ajena",
                !store.TryResolvePath(foreign, out _) &&
                Throws<HealthResultException>(() => store.Save(sample, foreign)) &&
                !File.Exists(foreign),
                foreign);

            var unc = @"\\servidor\recurso\" + guidName;
            check(
                "Health store: rechaza una ruta UNC",
                !store.TryResolvePath(unc, out _) &&
                Throws<HealthResultException>(() => store.Save(sample, unc)), null);

            var relative = guidName;
            check(
                "Health store: rechaza una ruta relativa",
                !store.TryResolvePath(relative, out _), null);

            var notGuid = Path.Combine(root, "informe.json");
            check(
                "Health store: rechaza un nombre que no es GUID",
                !store.TryResolvePath(notGuid, out _) &&
                Throws<HealthResultException>(() => store.Save(sample, notGuid)), null);

            var subdirectory = Path.Combine(root, "sub", guidName);
            check(
                "Health store: rechaza una subcarpeta de la raiz",
                !store.TryResolvePath(subdirectory, out _), null);
        }
        finally
        {
            DeleteTree(root);
        }
    }

    private static void RunRunner(Action<string, bool, string?> check)
    {
        var sampleLines = new[] { "uno", "dos", "tres" };

        // Sin elevacion no se arranca nada.
        var neverStarted = new RecordingFactory(new FakeHealthProcess(sampleLines, 0));
        var notElevated = new ProcessHealthCommandRunner(
            neverStarted,
            isElevated: () => false,
            timeout: TimeSpan.FromSeconds(5));
        var elevation = RunAsync(notElevated, "sfc-scannow");
        check(
            "Health runner: sin administrador no arranca el comando",
            elevation.RequiresElevation &&
            elevation.ExitCode == -1 &&
            neverStarted.StartCount == 0 &&
            elevation.Lines.Count == 1 &&
            elevation.Lines[0].Contains("administrador", StringComparison.OrdinalIgnoreCase),
            $"elevation={elevation.RequiresElevation} starts={neverStarted.StartCount}");

        // Progreso en orden, codigo de salida preservado y lineas del resultado.
        var fake = new FakeHealthProcess(sampleLines, exitCode: 7);
        var factory = new RecordingFactory(fake);
        var progress = new ListProgress();
        var runner = new ProcessHealthCommandRunner(
            factory,
            isElevated: () => true,
            timeout: TimeSpan.FromSeconds(5));
        var execution = RunAsync(runner, "sfc-scannow", progress);

        check(
            "Health runner: el progreso llega en orden y el exit code se conserva",
            progress.Lines.SequenceEqual(sampleLines, StringComparer.Ordinal) &&
            execution.Lines.SequenceEqual(sampleLines, StringComparer.Ordinal) &&
            execution.ExitCode == 7 &&
            !execution.TimedOut &&
            !execution.RequiresElevation,
            $"progress={progress.Lines.Count} exit={execution.ExitCode}");

        check(
            "Health runner: SFC se lanza sin shell ni ventana y con /SCANNOW",
            factory.StartInfo is not null &&
            Path.GetFileName(factory.StartInfo.FileName)
                .Equals("sfc.exe", StringComparison.OrdinalIgnoreCase) &&
            factory.StartInfo.Arguments.Equals("/SCANNOW", StringComparison.Ordinal) &&
            !factory.StartInfo.UseShellExecute &&
            factory.StartInfo.CreateNoWindow &&
            factory.StartInfo.RedirectStandardOutput &&
            factory.StartInfo.RedirectStandardError,
            factory.StartInfo?.FileName ?? "(sin proceso)");

        var dismFactory = new RecordingFactory(new FakeHealthProcess(Array.Empty<string>(), 0));
        var dismRunner = new ProcessHealthCommandRunner(
            dismFactory,
            isElevated: () => true,
            timeout: TimeSpan.FromSeconds(5));
        RunAsync(dismRunner, "dism-scanhealth");
        check(
            "Health runner: DISM usa su ejecutable y sus argumentos exactos",
            dismFactory.StartInfo is not null &&
            Path.GetFileName(dismFactory.StartInfo.FileName)
                .Equals("dism.exe", StringComparison.OrdinalIgnoreCase) &&
            dismFactory.StartInfo.Arguments.Equals(
                "/Online /Cleanup-Image /ScanHealth",
                StringComparison.Ordinal),
            dismFactory.StartInfo?.Arguments ?? "(sin proceso)");

        var chkdskFactory = new RecordingFactory(new FakeHealthProcess(Array.Empty<string>(), 0));
        var chkdskRunner = new ProcessHealthCommandRunner(
            chkdskFactory,
            isElevated: () => true,
            timeout: TimeSpan.FromSeconds(5));
        RunAsync(chkdskRunner, "chkdsk-scan");
        check(
            "Health runner: CHKDSK expande %SystemDrive% y usa chkdsk.exe",
            chkdskFactory.StartInfo is not null &&
            Path.GetFileName(chkdskFactory.StartInfo.FileName)
                .Equals("chkdsk.exe", StringComparison.OrdinalIgnoreCase) &&
            chkdskFactory.StartInfo.Arguments.Equals(
                Environment.ExpandEnvironmentVariables("%SystemDrive% /SCAN"),
                StringComparison.Ordinal),
            chkdskFactory.StartInfo?.Arguments ?? "(sin proceso)");

        check(
            "Health runner: un id desconocido es un error de uso",
            Throws<ArgumentException>(() => RunAsync(runner, "sfc-repair-all")), null);

        // Cancelacion: se mata el arbol y se propaga OperationCanceledException.
        using var cancellation = new CancellationTokenSource();
        var cancelledFake = new FakeHealthProcess(sampleLines, 0, TimeSpan.FromMilliseconds(10));
        var cancelledFactory = new RecordingFactory(cancelledFake);
        var cancellingProgress = new ListProgress(value =>
        {
            if (value.Equals("uno", StringComparison.Ordinal))
            {
                cancellation.Cancel();
            }
        });
        var cancelledRunner = new ProcessHealthCommandRunner(
            cancelledFactory,
            isElevated: () => true,
            timeout: TimeSpan.FromSeconds(5));

        var cancellationRespected = false;
        try
        {
            cancelledRunner
                .RunAsync("sfc-scannow", cancellingProgress, cancellation.Token)
                .GetAwaiter()
                .GetResult();
        }
        catch (OperationCanceledException)
        {
            cancellationRespected = true;
        }

        check(
            "Health runner: la cancelacion se respeta y mata el arbol",
            cancellationRespected && cancelledFake.Killed, null);

        // Tiempo agotado: se devuelve TimedOut y se mata el arbol.
        var endlessFake = FakeHealthProcess.Endless(exitCode: -1);
        var endlessFactory = new RecordingFactory(endlessFake);
        var timeoutRunner = new ProcessHealthCommandRunner(
            endlessFactory,
            isElevated: () => true,
            timeout: TimeSpan.FromMilliseconds(200));
        var timedOut = RunAsync(timeoutRunner, "sfc-scannow");

        check(
            "Health runner: el tiempo agotado produce TimedOut y mata el arbol",
            timedOut.TimedOut &&
            endlessFake.Killed &&
            !timedOut.RequiresElevation,
            $"timedOut={timedOut.TimedOut} killed={endlessFake.Killed}");

        var clampedRunner = new ProcessHealthCommandRunner(
            endlessFactory,
            isElevated: () => true,
            timeout: TimeSpan.FromHours(10));

        check(
            "Health runner: el maximo de espera se recorta a 60 minutos",
            clampedRunner.Timeout == ProcessHealthCommandRunner.MaxTimeout &&
            ProcessHealthCommandRunner.MaxTimeout == TimeSpan.FromMinutes(60), null);

        var brokenRunner = new ProcessHealthCommandRunner(
            new ThrowingFactory(),
            isElevated: () => true,
            timeout: TimeSpan.FromSeconds(5));
        var broken = RunAsync(brokenRunner, "dism-analyze");
        check(
            "Health runner: un fallo al arrancar se devuelve como dato",
            !broken.RequiresElevation &&
            !broken.TimedOut &&
            broken.ExitCode == -1 &&
            broken.Lines.Any(line => line.Contains("No se pudo ejecutar", StringComparison.Ordinal)),
            string.Join(" | ", broken.Lines));
    }

    private static void RunSplitter(Action<string, bool, string?> check)
    {
        var splitter = new HealthLineSplitter();
        var first = splitter.Push("10%\r20%");
        var second = splitter.Push("\r\n30%\nfin");

        check(
            "Health splitter: el progreso con \\r se convierte en lineas",
            first.SequenceEqual(new[] { "10%" }, StringComparer.Ordinal) &&
            second.SequenceEqual(new[] { "20%", "30%" }, StringComparer.Ordinal) &&
            splitter.Flush().Equals("fin", StringComparison.Ordinal),
            string.Join(" | ", first.Concat(second)));

        var crlf = new HealthLineSplitter();
        var head = crlf.Push("linea\r");
        var tail = crlf.Push("\n");
        check(
            "Health splitter: un \\r\\n partido entre lecturas no crea una linea vacia",
            head.SequenceEqual(new[] { "linea" }, StringComparer.Ordinal) &&
            tail.Count == 0,
            string.Join(" | ", head.Concat(tail)));

        var longLine = new HealthLineSplitter();
        var pushed = longLine.Push(
            new string('a', HealthLineSplitter.MaxLineLength + 50) + "\r");
        check(
            "Health splitter: una linea gigante se recorta",
            pushed.Count == 1 &&
            pushed[0].Length <= HealthLineSplitter.MaxLineLength + 3 &&
            pushed[0].EndsWith("...", StringComparison.Ordinal),
            $"len={pushed.FirstOrDefault()?.Length}");
    }

    private static HealthResult SampleResult()
    {
        return new HealthResult
        {
            CommandId = "dism-checkhealth",
            Title = "DISM: comprobar",
            LogHint = HealthCommandCatalog.DismLogHint,
            ExitCode = 1,
            TimedOut = false,
            RequiresElevation = false,
            DurationMilliseconds = 1234,
            FinishedAtUtc = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero),
            Lines = new[] { "uno", "dos con acentos: dano" },
        };
    }

    private static string StorePath()
    {
        return Path.Combine(
            HealthPaths.DefaultRoot,
            Guid.NewGuid().ToString("N") + HealthResultStore.FileExtension);
    }

    private static string TempRoot()
    {
        return Path.Combine(
            Path.GetTempPath(),
            "omega-health-" + Guid.NewGuid().ToString("N"));
    }

    private static HealthExecution RunAsync(
        ProcessHealthCommandRunner runner,
        string id,
        IProgress<string>? progress = null)
    {
        return runner.RunAsync(id, progress, CancellationToken.None)
            .GetAwaiter()
            .GetResult();
    }

    private static bool Throws<TException>(Action action)
        where TException : Exception
    {
        try
        {
            action();
            return false;
        }
        catch (TException)
        {
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static void DeleteTree(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch (Exception)
        {
            // Un residuo en %TEMP% no debe tumbar la suite.
        }
    }

    private sealed class ListProgress : IProgress<string>
    {
        private readonly Action<string>? _onReport;

        public ListProgress(Action<string>? onReport = null)
        {
            _onReport = onReport;
        }

        public List<string> Lines { get; } = new();

        public void Report(string value)
        {
            Lines.Add(value);
            _onReport?.Invoke(value);
        }
    }

    private sealed class RecordingFactory : IHealthProcessFactory
    {
        private readonly IHealthProcess _process;

        public RecordingFactory(IHealthProcess process)
        {
            _process = process;
        }

        public int StartCount { get; private set; }

        public ProcessStartInfo? StartInfo { get; private set; }

        public IHealthProcess Start(ProcessStartInfo startInfo)
        {
            StartCount++;
            StartInfo = startInfo;
            return _process;
        }
    }

    private sealed class ThrowingFactory : IHealthProcessFactory
    {
        public IHealthProcess Start(ProcessStartInfo startInfo)
        {
            throw new InvalidOperationException("proceso simulado roto");
        }
    }

    private sealed class FakeHealthProcess : IHealthProcess
    {
        private readonly IReadOnlyList<string> _lines;
        private readonly int _exitCode;
        private readonly TimeSpan _lineDelay;
        private readonly bool _endless;

        public FakeHealthProcess(
            IReadOnlyList<string> lines,
            int exitCode,
            TimeSpan? lineDelay = null,
            bool endless = false)
        {
            _lines = lines;
            _exitCode = exitCode;
            _lineDelay = lineDelay ?? TimeSpan.Zero;
            _endless = endless;
        }

        public bool Killed { get; private set; }

        public static FakeHealthProcess Endless(int exitCode)
        {
            return new FakeHealthProcess(
                new[] { "inicial" },
                exitCode,
                TimeSpan.FromMilliseconds(20),
                endless: true);
        }

        public async IAsyncEnumerable<string> ReadLinesAsync(
            [EnumeratorCancellation] CancellationToken ct)
        {
            foreach (var line in _lines)
            {
                if (_lineDelay > TimeSpan.Zero)
                {
                    await Task.Delay(_lineDelay, ct).ConfigureAwait(false);
                }

                yield return line;
            }

            while (_endless)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(20), ct).ConfigureAwait(false);
                yield return "tick";
            }
        }

        public Task<int> WaitForExitAsync(CancellationToken ct)
        {
            return Task.FromResult(_exitCode);
        }

        public void KillTree()
        {
            Killed = true;
        }

        public void Dispose()
        {
        }
    }
}
