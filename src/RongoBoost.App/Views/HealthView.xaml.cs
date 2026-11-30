using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using RongoBoost.App.ViewModels;

namespace RongoBoost.App.Views;

/// <summary>
/// Vista de la pagina Salud. El DataContext lo aporta el ContentControl del
/// shell; la vista solo conecta la confirmacion modal que exigen los comandos
/// de reparacion. No ejecuta nada por si misma.
/// </summary>
public partial class HealthView : UserControl
{
    /// <summary>Crea la vista y prepara el enganche de confirmacion.</summary>
    public HealthView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        AttachConfirmation();
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        AttachConfirmation();
    }

    private void AttachConfirmation()
    {
        if (DataContext is HealthViewModel viewModel)
        {
            // La vista es la unica que puede mostrar una ventana; el ViewModel
            // solo pide permiso y decide si ejecuta.
            viewModel.ConfirmRepair = ConfirmRepair;
        }
    }

    private bool ConfirmRepair(HealthCommandItem item)
    {
        try
        {
            var dialog = new HealthConfirmationWindow(item)
            {
                Owner = Window.GetWindow(this),
            };

            return dialog.ShowDialog() == true;
        }
        catch (Exception)
        {
            // Si el dialogo no se puede mostrar, no se repara nada.
            return false;
        }
    }
}

/// <summary>
/// Dialogo modal de confirmacion de una reparacion. Se construye en codigo
/// porque solo esta pagina lo usa; no ejecuta el comando, solo devuelve true o
/// false.
/// </summary>
internal sealed class HealthConfirmationWindow : Window
{
    /// <summary>Crea el aviso para el comando indicado.</summary>
    public HealthConfirmationWindow(HealthCommandItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        Title = "Confirmar reparacion";
        Width = 560;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Background = FindBrush("Brush.Surface", Color.FromRgb(0x16, 0x23, 0x3A));
        Foreground = FindBrush("Brush.Text", Colors.White);
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        FontSize = 13;

        Content = BuildContent(item);
    }

    private UIElement BuildContent(HealthCommandItem item)
    {
        var panel = new StackPanel
        {
            Margin = new Thickness(24),
        };

        panel.Children.Add(new TextBlock
        {
            Text = "Esta operacion repara el sistema",
            FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI"),
            FontSize = 18,
            FontWeight = FontWeights.SemiBold,
            Foreground = FindBrush("Brush.TextHeading", Colors.White),
            TextWrapping = TextWrapping.Wrap,
        });

        panel.Children.Add(new TextBlock
        {
            Text = item.Title,
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            Foreground = FindBrush("Brush.Text", Colors.White),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 10, 0, 0),
        });

        panel.Children.Add(new TextBlock
        {
            Text = item.Description,
            Foreground = FindBrush("Brush.TextSecondary", Colors.LightGray),
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 20,
            Margin = new Thickness(0, 8, 0, 0),
        });

        var warning = new Border
        {
            Background = FindBrush(
                "Brush.WarningSoft",
                Color.FromArgb(0x1F, 0xE3, 0xB3, 0x41)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x66, 0xE3, 0xB3, 0x41)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12, 10, 12, 10),
            Margin = new Thickness(0, 16, 0, 0),
        };

        warning.Child = new TextBlock
        {
            Text =
                "Se modificaran archivos del sistema. El comando no se puede " +
                "cancelar una vez iniciado: si se interrumpe, puede quedar a " +
                "medias. Asegurate de tener tiempo suficiente antes de continuar.",
            Foreground = FindBrush("Brush.Warning", Colors.Goldenrod),
            TextWrapping = TextWrapping.Wrap,
            FontSize = 12,
        };

        panel.Children.Add(warning);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 20, 0, 0),
        };

        var cancel = new Button
        {
            Content = "Cancelar",
            IsCancel = true,
            MinWidth = 100,
            Margin = new Thickness(0, 0, 8, 0),
        };
        ApplyStyle(cancel, "Button.Secondary");

        var proceed = new Button
        {
            Content = "Continuar",
            MinWidth = 100,
        };
        ApplyStyle(proceed, "Button.Danger");
        proceed.Click += (_, _) => DialogResult = true;

        buttons.Children.Add(cancel);
        buttons.Children.Add(proceed);
        panel.Children.Add(buttons);

        return panel;
    }

    private static void ApplyStyle(FrameworkElement element, string key)
    {
        if (Application.Current?.TryFindResource(key) is Style style)
        {
            element.Style = style;
        }
    }

    private static Brush FindBrush(string key, Color fallback)
    {
        return Application.Current?.TryFindResource(key) as Brush
            ?? new SolidColorBrush(fallback);
    }
}
