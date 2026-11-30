using System.Diagnostics;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using RongoBoost.App.Mvvm;
using RongoBoost.App.Services;
using RongoBoost.Core;
using RongoBoost.Core.Platform;
using RongoBoost.Core.Settings;

namespace RongoBoost.App.ViewModels;

/// <summary>
/// Página "Ajustes": datos locales, fondo de escritorio de la marca y el
/// recordatorio de privacidad/actualizaciones.
///
/// Todo lo que toca el disco se hace fuera del hilo de interfaz. Las acciones
/// se serializan con <see cref="IsBusy"/>: mientras una corre, la página
/// deshabilita sus botones en lugar de encadenar dos borrados o dos cambios de
/// fondo.
///
/// La confirmación del borrado no vive aquí: es un diálogo modal y lo abre la
/// vista, que después llama a <see cref="DeleteLocalDataAsync"/>. Así el
/// ViewModel sigue siendo comprobable sin ventanas.
/// </summary>
public sealed class SettingsViewModel : PageViewModel
{
    /// <summary>Documento de privacidad del repositorio.</summary>
    public const string PrivacyUrl =
        "https://github.com/rongorus1/RongoBoostGaming/blob/main/PRIVACY.md";

    private const string WallpaperPrivacyNote =
        "Solo cambia el fondo del escritorio. No toca el tema, los colores de " +
        "Windows, la barra de tareas ni ningún otro ajuste del sistema.";

    private readonly ISettingsStore? _settingsStore;
    private readonly WallpaperService _wallpaper;
    private readonly WallpaperPreferenceStore _preferences;
    private readonly ThemeService _theme;

    private WallpaperPreference _preference;
    private int _sizeRequest;
    private bool _isBusy;
    private string _themeMode;
    private string _localDataSizeText = "Calculando…";
    private string _noticeText = string.Empty;
    private bool _noticeIsError;
    private string _appliedWallpaperText = "Ninguno";
    private bool _canRestoreWallpaper;
    private string _updateCheckReminder = string.Empty;

    /// <summary>Crea la página con los servicios de la aplicación.</summary>
    public SettingsViewModel(AppServices services)
        : this(
            (services ?? throw new ArgumentNullException(nameof(services))).Settings,
            new WallpaperService(),
            new WallpaperPreferenceStore())
    {
    }

    /// <summary>
    /// Crea la página con los servicios del producto, sin argumentos: usa el
    /// almacén real de <c>%LOCALAPPDATA%</c> para que el tema elegido persista.
    /// </summary>
    public SettingsViewModel()
        : this(new SettingsStore(), new WallpaperService(), new WallpaperPreferenceStore())
    {
    }

    /// <summary>
    /// Crea la página con dependencias explícitas. Las pruebas de la interfaz
    /// pueden pasar un almacén en memoria y un servicio de fondo aislado.
    /// </summary>
    public SettingsViewModel(
        ISettingsStore? settingsStore,
        WallpaperService wallpaper,
        WallpaperPreferenceStore preferences)
        : base(
            "Ajustes",
            "Datos locales y apariencia",
            "Lo que el producto guarda en este equipo y el fondo de escritorio de la marca. " +
            "Nada de esto se envía a ningún sitio.")
    {
        ArgumentNullException.ThrowIfNull(wallpaper);
        ArgumentNullException.ThrowIfNull(preferences);

        _settingsStore = settingsStore;
        _wallpaper = wallpaper;
        _preferences = preferences;

        // El tema vivo coincide con el que App.OnStartup aplicó antes de crear
        // la ventana; el selector arranca marcando esa opción.
        _theme = ThemeService.FromSettings(settingsStore);
        _themeMode = _theme.Current;

        _preference = _preferences.Load();
        _canRestoreWallpaper = !string.IsNullOrWhiteSpace(_preference.PreviousPath);
        _appliedWallpaperText = DescribeApplied(_preference.AppliedPath);

        var dark = new WallpaperOption(
            "Rongo oscuro",
            "Marco verde-cian sobre panel #0F1B2D. La R queda a la derecha, lejos de los iconos.",
            Path.Combine(WallpaperService.ProductDirectory, "rongo-oscuro.png"));
        var light = new WallpaperOption(
            "Rongo claro",
            "El mismo marco sobre un fondo suave. La R oscura mantiene el contraste del escritorio.",
            Path.Combine(WallpaperService.ProductDirectory, "rongo-claro.png"));

        foreach (var option in new[] { dark, light })
        {
            var captured = option;
            captured.ApplyCommand = new AsyncRelayCommand(() => ApplyWallpaperAsync(captured));
        }

        Wallpapers = new[] { dark, light };
        WallpaperNote = WallpaperPrivacyNote;

        OpenDataFolderCommand = new RelayCommand(OpenDataFolder);
        RestoreWallpaperCommand = new AsyncRelayCommand(RestoreWallpaperAsync, () => CanRestoreWallpaper);
        OpenPrivacyCommand = new RelayCommand(OpenPrivacy);
        RefreshCommand = new AsyncRelayCommand(RefreshAsync);

        UpdateCheckReminder = BuildUpdateCheckReminder();

        // El tamaño no bloquea la construcción de la página: llega después.
        _ = RefreshDataSizeAsync();
    }

    // -----------------------------------------------------------------
    // Datos locales
    // -----------------------------------------------------------------

    /// <summary>Carpeta del producto en el perfil del usuario.</summary>
    public string LocalDataPath => SettingsStore.DefaultDirectory;

    /// <summary>Texto del tamaño aproximado: "12,4 MB en 42 archivos".</summary>
    public string LocalDataSizeText
    {
        get => _localDataSizeText;
        private set => SetProperty(ref _localDataSizeText, value);
    }

    /// <summary>Abre la carpeta de datos en el Explorador de Windows.</summary>
    public RelayCommand OpenDataFolderCommand { get; }

    /// <summary>Vuelve a medir la carpeta (F5 y botón de la tarjeta).</summary>
    public AsyncRelayCommand RefreshCommand { get; }

    // -----------------------------------------------------------------
    // Apariencia
    // -----------------------------------------------------------------

    /// <summary>Los dos fondos de la marca, con su miniatura y su acción.</summary>
    public IReadOnlyList<WallpaperOption> Wallpapers { get; }

    /// <summary>Nota fija: cambiar el fondo no toca nada más del sistema.</summary>
    public string WallpaperNote { get; }

    // -----------------------------------------------------------------
    // Tema (oscuro / claro)
    // -----------------------------------------------------------------

    /// <summary>
    /// True si el tema activo es el oscuro. La vista enlaza esta propiedad al
    /// primer botón del selector; cambiar a false no hace nada (el otro botón
    /// ya se encarga de activar el claro).
    /// </summary>
    public bool IsDarkTheme
    {
        get => string.Equals(_themeMode, ThemeService.Dark, StringComparison.Ordinal);
        set
        {
            if (value)
            {
                SelectTheme(ThemeService.Dark);
            }
        }
    }

    /// <summary>True si el tema activo es el claro.</summary>
    public bool IsLightTheme
    {
        get => string.Equals(_themeMode, ThemeService.Light, StringComparison.Ordinal);
        set
        {
            if (value)
            {
                SelectTheme(ThemeService.Light);
            }
        }
    }

    /// <summary>Fondo aplicado por el producto, o "Ninguno".</summary>
    public string AppliedWallpaperText
    {
        get => _appliedWallpaperText;
        private set => SetProperty(ref _appliedWallpaperText, value);
    }

    /// <summary>True si hay un fondo anterior guardado que se pueda restaurar.</summary>
    public bool CanRestoreWallpaper
    {
        get => _canRestoreWallpaper;
        private set
        {
            if (SetProperty(ref _canRestoreWallpaper, value))
            {
                RelayCommand.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>Devuelve el fondo que había antes de que el producto cambiara nada.</summary>
    public AsyncRelayCommand RestoreWallpaperCommand { get; }

    // -----------------------------------------------------------------
    // Privacidad y actualizaciones
    // -----------------------------------------------------------------

    /// <summary>Enlace al PRIVACY.md del repositorio.</summary>
    public RelayCommand OpenPrivacyCommand { get; }

    /// <summary>Recuerda dónde se controla la comprobación de versión.</summary>
    public string UpdateCheckReminder
    {
        get => _updateCheckReminder;
        private set => SetProperty(ref _updateCheckReminder, value);
    }

    // -----------------------------------------------------------------
    // Estado común
    // -----------------------------------------------------------------

    /// <summary>True mientras hay una operación de disco o de fondo en curso.</summary>
    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
            {
                OnPropertyChanged(nameof(IsNotBusy));
            }
        }
    }

    /// <summary>Comodidad para el XAML: IsEnabled="{Binding IsNotBusy}".</summary>
    public bool IsNotBusy => !IsBusy;

    /// <summary>Resultado de la última acción; vacío si no hay nada que contar.</summary>
    public string NoticeText
    {
        get => _noticeText;
        private set
        {
            if (SetProperty(ref _noticeText, value))
            {
                OnPropertyChanged(nameof(HasNotice));
            }
        }
    }

    /// <summary>True si el aviso describe un fallo o una advertencia.</summary>
    public bool NoticeIsError
    {
        get => _noticeIsError;
        private set => SetProperty(ref _noticeIsError, value);
    }

    /// <summary>True si hay un aviso que mostrar.</summary>
    public bool HasNotice => !string.IsNullOrWhiteSpace(NoticeText);

    /// <summary>F5: vuelve a medir la carpeta y a leer los ajustes guardados.</summary>
    public override async Task RefreshAsync()
    {
        _preference = _preferences.Load();
        AppliedWallpaperText = DescribeApplied(_preference.AppliedPath);
        CanRestoreWallpaper = !string.IsNullOrWhiteSpace(_preference.PreviousPath);
        UpdateCheckReminder = BuildUpdateCheckReminder();
        await RefreshDataSizeAsync();
    }

    /// <summary>
    /// Borra el contenido de <c>%LOCALAPPDATA%\RongoBoostApp</c>. La vista pide
    /// la confirmación modal antes de llamar aquí; este método no pregunta nada.
    /// Es de mejor esfuerzo: cuenta lo borrado y lo que siguió en uso.
    /// </summary>
    public async Task DeleteLocalDataAsync()
    {
        if (IsBusy)
        {
            return;
        }

        var root = LocalDataPath;
        if (!IsSafeDataRoot(root))
        {
            SetNotice("No se borró nada: la carpeta de datos no tiene el aspecto esperado.", isError: true);
            return;
        }

        IsBusy = true;
        SetNotice("Borrando datos locales…", isError: false);

        try
        {
            var outcome = await Task.Run(() => DeleteContents(root));

            // wallpaper.json vivía dentro de la carpeta: ya no hay preferencia.
            _preference = WallpaperPreference.Empty;
            AppliedWallpaperText = DescribeApplied(null);
            CanRestoreWallpaper = false;

            if (outcome.Deleted == 0 && outcome.Failed == 0)
            {
                SetNotice("No había datos locales que borrar.", isError: false);
            }
            else if (outcome.Failed == 0)
            {
                SetNotice(
                    $"Datos locales borrados: {outcome.Deleted} elemento(s).",
                    isError: false);
            }
            else
            {
                SetNotice(
                    $"Se borraron {outcome.Deleted} elemento(s); {outcome.Failed} siguen en uso. " +
                    "Cierra la aplicación y vuelve a intentarlo.",
                    isError: true);
            }
        }
        catch (Exception)
        {
            SetNotice("No se pudieron borrar los datos locales.", isError: true);
        }
        finally
        {
            IsBusy = false;
        }

        await RefreshDataSizeAsync();
    }

    // -----------------------------------------------------------------
    // Implementación
    // -----------------------------------------------------------------

    /// <summary>
    /// Cambia el tema en caliente y lo persiste. El orden importa: primero se
    /// pinta (si el diccionario del tema no aparece, no se guarda nada) y
    /// después se escribe. Si el disco falla, se deshace el cambio visual y el
    /// selector vuelve a la opción anterior; el usuario ve el aviso.
    /// </summary>
    private void SelectTheme(string mode)
    {
        if (string.Equals(_themeMode, mode, StringComparison.Ordinal))
        {
            return;
        }

        var previous = _themeMode;

        if (!_theme.Apply(mode))
        {
            SetNotice("No se pudo aplicar el tema en esta ventana.", isError: true);
            RaiseThemeChanged();
            return;
        }

        if (!TrySaveTheme(mode))
        {
            // El cambio visual se revierte para que la interfaz no mienta:
            // lo que se ve es lo que está guardado.
            _theme.Apply(previous);
            SetNotice("No se pudo guardar el tema; se mantiene el anterior.", isError: true);
            RaiseThemeChanged();
            return;
        }

        _themeMode = mode;
        SetNotice(
            string.Equals(mode, ThemeService.Light, StringComparison.Ordinal)
                ? "Tema claro aplicado y guardado."
                : "Tema oscuro aplicado y guardado.",
            isError: false);
        RaiseThemeChanged();
    }

    // Se guarda sobre una lectura fresca para no pisar el ajuste de
    // actualizaciones que administra "Acerca de".
    private bool TrySaveTheme(string mode)
    {
        if (_settingsStore is null)
        {
            return false;
        }

        try
        {
            var current = _settingsStore.Load();
            return _settingsStore.Save(current with { ThemeMode = mode });
        }
        catch (Exception)
        {
            return false;
        }
    }

    private void RaiseThemeChanged()
    {
        OnPropertyChanged(nameof(IsDarkTheme));
        OnPropertyChanged(nameof(IsLightTheme));
    }

    private async Task ApplyWallpaperAsync(WallpaperOption option)
    {
        if (IsBusy)
        {
            return;
        }

        if (!option.IsAvailable)
        {
            SetNotice($"No se encontró el archivo {option.FileName}.", isError: true);
            return;
        }

        IsBusy = true;
        SetNotice("Aplicando el fondo…", isError: false);

        try
        {
            // El original solo se captura la primera vez: si el usuario cambia
            // entre oscuro y claro, "restaurar" debe volver al de antes del
            // producto, no al otro fondo de la marca.
            var previous = _preference.PreviousPath;
            if (string.IsNullOrWhiteSpace(previous))
            {
                previous = await Task.Run(() => _wallpaper.Capture());
            }

            var result = await Task.Run(() => _wallpaper.Apply(option.Path));
            if (!result.Succeeded)
            {
                SetNotice(result.Message ?? "No se pudo aplicar el fondo.", isError: true);
                return;
            }

            _preference = new WallpaperPreference
            {
                AppliedPath = result.Path ?? option.Path,
                PreviousPath = previous,
                SavedUtc = DateTimeOffset.Now,
            };

            var saved = _preferences.Save(_preference);
            AppliedWallpaperText = option.Title;
            CanRestoreWallpaper = !string.IsNullOrWhiteSpace(_preference.PreviousPath);

            SetNotice(
                saved
                    ? "Fondo aplicado. Puedes restaurar el anterior cuando quieras."
                    : "Fondo aplicado, pero no se pudo guardar la preferencia. " +
                      "Restaurar funcionará solo en esta sesión.",
                isError: !saved);
        }
        catch (Exception)
        {
            SetNotice("No se pudo aplicar el fondo.", isError: true);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task RestoreWallpaperAsync()
    {
        if (IsBusy)
        {
            return;
        }

        var previous = _preference.PreviousPath;
        if (string.IsNullOrWhiteSpace(previous))
        {
            SetNotice("No hay un fondo anterior guardado que restaurar.", isError: true);
            return;
        }

        IsBusy = true;
        SetNotice("Restaurando el fondo anterior…", isError: false);

        try
        {
            var result = await Task.Run(() => _wallpaper.Restore(previous));
            if (!result.Succeeded)
            {
                SetNotice(result.Message ?? "No se pudo restaurar el fondo anterior.", isError: true);
                return;
            }

            _preference = WallpaperPreference.Empty;
            AppliedWallpaperText = DescribeApplied(null);
            CanRestoreWallpaper = false;

            var cleared = _preferences.Clear();
            SetNotice(
                cleared
                    ? "Fondo anterior restaurado."
                    : "Fondo anterior restaurado; no se pudo borrar wallpaper.json.",
                isError: !cleared);
        }
        catch (Exception)
        {
            SetNotice("No se pudo restaurar el fondo anterior.", isError: true);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task RefreshDataSizeAsync()
    {
        var request = Interlocked.Increment(ref _sizeRequest);
        var root = LocalDataPath;

        var size = await Task.Run(() => Measure(root));

        // Si mientras se medía ya se pidió otra medida (por ejemplo, tras
        // borrar), el resultado viejo se descarta.
        if (request != _sizeRequest)
        {
            return;
        }

        LocalDataSizeText = size.Files == 0
            ? "0 B · 0 archivos"
            : $"{SizeFormatter.Format(size.Bytes)} en " +
              (size.Files == 1 ? "1 archivo" : size.Files + " archivos");
    }

    private void OpenDataFolder()
    {
        try
        {
            Directory.CreateDirectory(LocalDataPath);
            Process.Start(new ProcessStartInfo
            {
                FileName = LocalDataPath,
                UseShellExecute = true,
            });
        }
        catch (Exception)
        {
            SetNotice("No se pudo abrir la carpeta de datos.", isError: true);
        }
    }

    private void OpenPrivacy()
    {
        try
        {
            Process.Start(new ProcessStartInfo(PrivacyUrl) { UseShellExecute = true });
        }
        catch (Exception)
        {
            SetNotice("No se pudo abrir el documento de privacidad.", isError: true);
        }
    }

    private string BuildUpdateCheckReminder()
    {
        const string intro =
            "La comprobación de versión se controla en Acerca de, con el interruptor " +
            "«Comprobar actualizaciones al iniciar».";

        if (_settingsStore is null)
        {
            return intro;
        }

        try
        {
            var settings = _settingsStore.Load();
            return intro + (settings.CheckUpdatesOnStartup
                ? " Ahora mismo: activada."
                : " Ahora mismo: desactivada.");
        }
        catch (Exception)
        {
            return intro;
        }
    }

    private static string DescribeApplied(string? appliedPath)
    {
        if (string.IsNullOrWhiteSpace(appliedPath))
        {
            return "Ninguno";
        }

        var name = Path.GetFileName(appliedPath);
        return string.IsNullOrWhiteSpace(name) ? "Ninguno" : name;
    }

    private void SetNotice(string text, bool isError)
    {
        NoticeText = text;
        NoticeIsError = isError;
    }

    // Borrado acotado: solo se acepta exactamente la carpeta del producto bajo
    // %LOCALAPPDATA%. Si alguien manipulara la ruta, no se borra nada.
    private static bool IsSafeDataRoot(string root)
    {
        try
        {
            var expected = Path.GetFullPath(SettingsStore.DefaultDirectory)
                .TrimEnd(Path.DirectorySeparatorChar);
            var actual = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar);

            var localAppData = Path.GetFullPath(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData))
                .TrimEnd(Path.DirectorySeparatorChar);

            if (string.Equals(actual, localAppData, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            return string.Equals(
                Path.GetFileName(actual),
                ProductInfo.ShortName + "App",
                StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static (int Deleted, int Failed) DeleteContents(string root)
    {
        var deleted = 0;
        var failed = 0;

        try
        {
            if (!Directory.Exists(root))
            {
                return (0, 0);
            }

            foreach (var entry in Directory.EnumerateFileSystemEntries(root))
            {
                try
                {
                    var attributes = File.GetAttributes(entry);
                    if ((attributes & FileAttributes.ReadOnly) != 0)
                    {
                        File.SetAttributes(entry, attributes & ~FileAttributes.ReadOnly);
                    }

                    if ((attributes & FileAttributes.Directory) != 0)
                    {
                        Directory.Delete(entry, recursive: true);
                    }
                    else
                    {
                        File.Delete(entry);
                    }

                    deleted++;
                }
                catch (Exception)
                {
                    // Un registro abierto o un archivo bloqueado se cuenta y se
                    // informa; el resto del borrado sigue.
                    failed++;
                }
            }
        }
        catch (Exception)
        {
            // La carpeta dejó de ser accesible a mitad: lo contado es lo cierto.
        }

        return (deleted, failed);
    }

    private static (long Bytes, int Files) Measure(string root)
    {
        long bytes = 0;
        var files = 0;

        try
        {
            if (!Directory.Exists(root))
            {
                return (0, 0);
            }

            var pending = new Stack<string>();
            pending.Push(root);

            while (pending.Count > 0)
            {
                var directory = pending.Pop();
                try
                {
                    foreach (var file in Directory.EnumerateFiles(directory))
                    {
                        try
                        {
                            bytes += new FileInfo(file).Length;
                            files++;
                        }
                        catch (Exception)
                        {
                            // Un archivo que desaparece durante la medida no invalida el total.
                        }
                    }

                    foreach (var child in Directory.EnumerateDirectories(directory))
                    {
                        pending.Push(child);
                    }
                }
                catch (Exception)
                {
                    // Una subcarpeta sin permiso se omite; el tamaño es aproximado.
                }
            }
        }
        catch (Exception)
        {
            // Igual que arriba: nunca se lanza desde una medida informativa.
        }

        return (bytes, files);
    }
}

/// <summary>
/// Un fondo de la marca tal como lo pinta la página: título, descripción,
/// miniatura ya congelada y el comando que lo aplica.
/// </summary>
public sealed class WallpaperOption
{
    /// <summary>Crea la opción; el comando lo asigna el ViewModel tras crearla.</summary>
    public WallpaperOption(string title, string description, string path)
    {
        Title = title;
        Description = description;
        Path = path;
        Thumbnail = LoadThumbnail(path);
    }

    /// <summary>Nombre visible del fondo.</summary>
    public string Title { get; }

    /// <summary>Qué se ve en el fondo, en una línea.</summary>
    public string Description { get; }

    /// <summary>Ruta completa del PNG en la carpeta de fondos del producto.</summary>
    public string Path { get; }

    /// <summary>Nombre del archivo, útil en los avisos.</summary>
    public string FileName => System.IO.Path.GetFileName(Path);

    /// <summary>Miniatura cargada y congelada; null si el archivo no está.</summary>
    public ImageSource? Thumbnail { get; }

    /// <summary>True si la miniatura se pudo cargar.</summary>
    public bool HasThumbnail => Thumbnail is not null;

    /// <summary>True si falta la miniatura (para el texto de reserva).</summary>
    public bool IsUnavailable => Thumbnail is null;

    /// <summary>True si el archivo del fondo existe en el disco.</summary>
    public bool IsAvailable => File.Exists(Path);

    /// <summary>Aplica este fondo; lo enlaza el ViewModel.</summary>
    public AsyncRelayCommand ApplyCommand { get; internal set; } = null!;

    private static ImageSource? LoadThumbnail(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            image.DecodePixelWidth = 480;
            image.UriSource = new Uri(path, UriKind.Absolute);
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception)
        {
            // Miniatura ausente o ilegible: la tarjeta muestra el texto de reserva.
            return null;
        }
    }
}
