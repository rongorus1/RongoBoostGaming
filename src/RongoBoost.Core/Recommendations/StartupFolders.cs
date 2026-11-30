namespace RongoBoost.Core.Recommendations;

/// <summary>
/// Archivos de las dos carpetas de inicio de Windows (usuario y sistema). Es
/// una costura para que las pruebas usen carpetas de ejemplo en lugar de las
/// del equipo.
/// </summary>
public interface IStartupFolderReader
{
    /// <summary>Ruta completa de cada archivo de las carpetas de inicio.</summary>
    IReadOnlyList<string> ReadStartupEntries();
}

/// <summary>
/// Lee los accesos directos de <c>%APPDATA%\Microsoft\Windows\Start Menu\Programs\Startup</c>
/// y <c>%ProgramData%\Microsoft\Windows\Start Menu\Programs\Startup</c>.
///
/// <c>desktop.ini</c> se excluye porque es un archivo de configuracion de la
/// carpeta, no una aplicacion. Una carpeta que no existe o no se puede leer
/// aporta cero entradas: en ese caso no hay nada que se inicie desde ahi.
/// </summary>
public sealed class StartupFolderReader : IStartupFolderReader
{
    private static readonly string[] IgnoredFileNames = { "desktop.ini" };

    public StartupFolderReader()
        : this(null, null)
    {
    }

    /// <summary>
    /// Crea el lector con carpetas explicitas (pruebas o equipos con el perfil
    /// redirigido). Un argumento vacio usa la carpeta real de Windows.
    /// </summary>
    public StartupFolderReader(string? userFolder, string? commonFolder)
    {
        UserFolder = string.IsNullOrWhiteSpace(userFolder) ? ResolveUserStartup() : userFolder;
        CommonFolder = string.IsNullOrWhiteSpace(commonFolder) ? ResolveCommonStartup() : commonFolder;
    }

    /// <summary>Carpeta de inicio del usuario actual.</summary>
    public string UserFolder { get; }

    /// <summary>Carpeta de inicio comun a todos los usuarios.</summary>
    public string CommonFolder { get; }

    /// <inheritdoc />
    public IReadOnlyList<string> ReadStartupEntries()
    {
        var entries = new List<string>();
        AddFolder(entries, UserFolder);
        AddFolder(entries, CommonFolder);
        return entries;
    }

    private static void AddFolder(List<string> entries, string folder)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
            {
                return;
            }

            foreach (var file in Directory.GetFiles(folder))
            {
                var name = Path.GetFileName(file);
                if (IgnoredFileNames.Contains(name, StringComparer.OrdinalIgnoreCase))
                {
                    continue;
                }

                entries.Add(file);
            }
        }
        catch (Exception)
        {
            // Carpeta ilegible (permisos, perfil de red caido): cero entradas.
        }
    }

    private static string ResolveUserStartup()
    {
        var folder = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
        if (!string.IsNullOrWhiteSpace(folder))
        {
            return folder;
        }

        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return Path.Combine(
            string.IsNullOrWhiteSpace(appData) ? @"C:\Users\Default\AppData\Roaming" : appData,
            "Microsoft",
            "Windows",
            "Start Menu",
            "Programs",
            "Startup");
    }

    private static string ResolveCommonStartup()
    {
        var folder = Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup);
        if (!string.IsNullOrWhiteSpace(folder))
        {
            return folder;
        }

        var programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        return Path.Combine(
            string.IsNullOrWhiteSpace(programData) ? @"C:\ProgramData" : programData,
            "Microsoft",
            "Windows",
            "Start Menu",
            "Programs",
            "Startup");
    }
}
