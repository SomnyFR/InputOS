using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Button = System.Windows.Controls.Button;
using Orientation = System.Windows.Controls.Orientation;

namespace InputOS;

// Mise à jour : demander l'accord (télécharger, puis installer). Refuser ne laisse que le testeur.
public sealed class UpdateNoticeWindow : Window
{
    private bool chosen;

    public UpdateNoticeWindow(string question, string details, string noText, string yesText, Action yes, Action no)
    {
        Title = "InputOS";
        Width = 460;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ShowActivated = false; // ne pas prendre la main à un jeu en cours
        Style = (Style)FindResource("AppWindowStyle");

        StackPanel panel = new() { Margin = new Thickness(26, 20, 26, 24) };
        panel.Children.Add(new TextBlock
        {
            Text = question,
            TextWrapping = TextWrapping.Wrap, FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8)
        });
        panel.Children.Add(new TextBlock
        {
            Text = details,
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 22)
        });

        Button later = new() { Content = noText, Margin = new Thickness(0, 0, 10, 0) };
        Button now = new() { Content = yesText, MinWidth = 120, Style = (Style)FindResource("AppPrimaryButtonStyle") };
        StackPanel buttons = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = System.Windows.HorizontalAlignment.Right };
        buttons.Children.Add(later);
        buttons.Children.Add(now);
        panel.Children.Add(buttons);
        Content = panel;

        now.Click += (_, _) => { chosen = true; Close(); yes(); };
        later.Click += (_, _) => Close();
        // Fermer la fenêtre revient à refuser. Différé : si c'est InputOS qui se ferme, ce n'est pas un refus
        // (la file d'attente est abandonnée avant d'être exécutée).
        Closed += (_, _) => { if (!chosen) Dispatcher.BeginInvoke(DispatcherPriority.Background, no); };
    }
}
