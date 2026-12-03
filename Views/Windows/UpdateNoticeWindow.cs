using System.Windows;
using System.Windows.Controls;
using static InputOS.Services.LocalizationService;
using Button = System.Windows.Controls.Button;
using Brush = System.Windows.Media.Brush;
using Orientation = System.Windows.Controls.Orientation;

namespace InputOS;

// Mise à jour disponible : l'installer, ou la refuser et ne garder que le testeur.
public sealed class UpdateNoticeWindow : Window
{
    private bool chosen;

    public UpdateNoticeWindow(string version, Action install, Action refuse)
    {
        Title = "InputOS";
        Width = 460;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ShowActivated = false; // ne pas prendre la main à un jeu en cours
        Background = (Brush)System.Windows.Application.Current.FindResource("AppBackgroundBrush");
        Foreground = (Brush)System.Windows.Application.Current.FindResource("AppForegroundBrush");

        StackPanel panel = new() { Margin = new Thickness(24) };
        panel.Children.Add(new TextBlock
        {
            Text = Tf("La version {0} d’InputOS est disponible.", version),
            TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8)
        });
        panel.Children.Add(new TextBlock
        {
            Text = Tr("Sans cette mise à jour, seul le testeur reste disponible : la personnalisation et les autres fonctions sont désactivées."),
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 16)
        });

        Button later = new() { Content = Tr("Ne pas mettre à jour"), Padding = new Thickness(16, 6, 16, 6), Margin = new Thickness(0, 0, 10, 0) };
        Button now = new() { Content = Tr("Mettre à jour"), Padding = new Thickness(16, 6, 16, 6) };
        StackPanel buttons = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = System.Windows.HorizontalAlignment.Right };
        buttons.Children.Add(later);
        buttons.Children.Add(now);
        panel.Children.Add(buttons);
        Content = panel;

        now.Click += (_, _) => { chosen = true; Close(); install(); };
        later.Click += (_, _) => Close();
        // Fermer la fenêtre revient à ne pas mettre à jour.
        Closed += (_, _) => { if (!chosen) refuse(); };
    }
}
