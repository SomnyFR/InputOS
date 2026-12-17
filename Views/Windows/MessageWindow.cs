using System.Windows;
using System.Windows.Controls;
using static InputOS.Services.LocalizationService;
using Button = System.Windows.Controls.Button;
using Orientation = System.Windows.Controls.Orientation;

namespace InputOS;

// ============================================================================
// FONCTIONNALITÉ : MESSAGES DE L'APPLICATION
// ============================================================================

// Remplace la boîte de message de Windows, mêmes paramètres (voir l'alias MessageBox de GlobalUsing.cs).
// Seule l'erreur de démarrage garde la boîte de Windows : les styles peuvent alors manquer.
public sealed class MessageWindow : Window
{
    private MessageBoxResult result;

    private MessageWindow(string message, string title, MessageBoxButton buttons, MessageBoxImage image)
    {
        Title = title;
        Width = 420;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Style = (Style)FindResource("AppWindowStyle");

        bool question = buttons == MessageBoxButton.YesNo;
        result = question ? MessageBoxResult.No : MessageBoxResult.OK;

        TextBlock glyph = new()
        {
            Text = image switch
            {
                MessageBoxImage.Warning or MessageBoxImage.Error => "\uE7BA",
                MessageBoxImage.Question => "\uE9CE",
                _ => "\uE946"
            },
            FontFamily = new System.Windows.Media.FontFamily("Segoe MDL2 Assets"),
            FontSize = 26,
            Margin = new Thickness(0, 2, 18, 0)
        };
        glyph.SetResourceReference(TextBlock.ForegroundProperty, "AppHighlightBrush");
        TextBlock text = new() { Text = message, TextWrapping = TextWrapping.Wrap, LineHeight = 19, VerticalAlignment = VerticalAlignment.Center };

        DockPanel body = new();
        DockPanel.SetDock(glyph, Dock.Left);
        body.Children.Add(glyph);
        body.Children.Add(text);

        StackPanel choices = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 24, 0, 0) };
        if (question)
        {
            choices.Children.Add(Choice("Non", MessageBoxResult.No));
            choices.Children.Add(Choice("Oui", MessageBoxResult.Yes, main: true));
        }
        else
            choices.Children.Add(Choice("OK", MessageBoxResult.OK, main: true));

        StackPanel panel = new() { Margin = new Thickness(26, 20, 26, 24) };
        panel.Children.Add(body);
        panel.Children.Add(choices);
        Content = panel;
    }

    private Button Choice(string label, MessageBoxResult value, bool main = false)
    {
        // Échap ferme la fenêtre : le résultat reste « Non » ou « OK ».
        Button button = new() { Content = Tr(label), MinWidth = 110, Margin = new Thickness(10, 0, 0, 0), IsDefault = main, IsCancel = value != MessageBoxResult.Yes };
        if (main) button.Style = (Style)FindResource("AppPrimaryButtonStyle");
        button.Click += (_, _) => { result = value; Close(); };
        return button;
    }

    public static MessageBoxResult Show(Window owner, string message, string title, MessageBoxButton buttons, MessageBoxImage image)
    {
        MessageWindow window = new(message, title, buttons, image) { Owner = owner };
        window.ShowDialog();
        return window.result;
    }
}

// ============================================================================
// FIN FONCTIONNALITÉ : MESSAGES DE L'APPLICATION
// ============================================================================
