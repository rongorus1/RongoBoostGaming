using System.Windows;
using RongoBoost.App.Cli;
using RongoBoost.App.Services;
using RongoBoost.App.ViewModels;

namespace RongoBoost.App;

/// <summary>
/// Punto de entrada de la aplicación.
///
/// Dos modos, decididos por los argumentos:
/// - Sin argumentos: interfaz normal, sin privilegios (manifest <c>asInvoker</c>).
/// - Con <c>--execute-plan</c>: ejecutor elevado sin ventana; aplica el plan y
///   deja el informe JSON. El código de salida lo fija <see cref="CliRunner"/>.
/// </summary>
public partial class App : Application
{
    /// <inheritdoc />
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var request = CliParser.Parse(e.Args);
        if (request.Status != CliParseStatus.None)
        {
            // Modo ejecutor: nunca se crea una ventana. Shutdown fija el
            // código de salida del proceso.
            Shutdown(CliRunner.Run(request));
            return;
        }

        var services = new AppServices();

        // El tema se aplica antes de crear la ventana: si el usuario guardó el
        // modo claro, la ventana nace ya clara (sin parpadeo de tema oscuro).
        var theme = ThemeService.FromSettings(services.Settings);
        theme.Apply(theme.Current);

        var viewModel = new MainViewModel(services);

        var window = new MainWindow
        {
            DataContext = viewModel,
        };

        MainWindow = window;
        window.Show();
    }
}
