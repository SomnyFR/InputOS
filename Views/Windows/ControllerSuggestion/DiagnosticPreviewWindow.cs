using static InputOS.Services.LocalizationService;
using System.Windows;
using System.Windows.Controls;

namespace InputOS;

// ============================================================================
// FONCTIONNALITÉ : APERÇU DU DIAGNOSTIC AVANT ENVOI
// ============================================================================

// Fenêtre sans XAML : affiche le texte en lecture seule ; DialogResult vrai = l'utilisateur a accepté (envoyer ou copier).
public sealed class DiagnosticPreviewWindow : Window
{
    public DiagnosticPreviewWindow(string content, string title, string explanation, string accept)
    {
        Title = title;
        Width = 640; Height = 560; MinWidth = 420; MinHeight = 360;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Style = (Style)FindResource("AppWindowStyle");

        var intro = new TextBlock
        {
            Text = explanation,
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12)
        };
        var box = new System.Windows.Controls.TextBox
        {
            Text = content, IsReadOnly = true, FontFamily = new System.Windows.Media.FontFamily("Consolas"),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto
        };

        var send = new System.Windows.Controls.Button { Content = accept, MinWidth = 110, Margin = new Thickness(10, 0, 0, 0), IsDefault = true, Style = (Style)FindResource("AppPrimaryButtonStyle") };
        var cancel = new System.Windows.Controls.Button { Content = Tr("Annuler"), MinWidth = 110, IsCancel = true };
        send.Click += (_, _) => DialogResult = true;
        var buttons = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, HorizontalAlignment = System.Windows.HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        buttons.Children.Add(cancel);
        buttons.Children.Add(send);

        var grid = new Grid { Margin = new Thickness(26, 20, 26, 24) };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition());
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(box, 1); Grid.SetRow(buttons, 2);
        grid.Children.Add(intro); grid.Children.Add(box); grid.Children.Add(buttons);
        Content = grid;
    }
}

// ============================================================================
// FIN FONCTIONNALITÉ : APERÇU DU DIAGNOSTIC AVANT ENVOI
// ============================================================================
