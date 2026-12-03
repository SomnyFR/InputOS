using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using static InputOS.Services.LocalizationService;
using Button = System.Windows.Controls.Button;
using Brush = System.Windows.Media.Brush;

namespace InputOS;

// Annonce de la mise à jour imposée : décompte puis installation, sans possibilité de la repousser.
public sealed class UpdateNoticeWindow : Window
{
    private bool done;

    public UpdateNoticeWindow(string version, Action install, int seconds = 15)
    {
        Title = "InputOS";
        Width = 420;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ShowActivated = false; // ne pas prendre la main à un jeu en cours
        Background = (Brush)System.Windows.Application.Current.FindResource("AppBackgroundBrush");
        Foreground = (Brush)System.Windows.Application.Current.FindResource("AppForegroundBrush");

        TextBlock text = new() { TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) };
        text.Text = Tf("La version {0} d’InputOS doit être installée.", version);
        TextBlock countdown = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 16) };
        Button now = new() { Content = Tr("Installer maintenant"), Padding = new Thickness(16, 6, 16, 6), HorizontalAlignment = System.Windows.HorizontalAlignment.Right };
        StackPanel panel = new() { Margin = new Thickness(24) };
        panel.Children.Add(text);
        panel.Children.Add(countdown);
        panel.Children.Add(now);
        Content = panel;

        DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(1) };
        void Show() => countdown.Text = Tf("InputOS redémarre automatiquement dans {0} s.", seconds);
        void Install()
        {
            if (done) return;
            done = true;
            timer.Stop();
            install();
            Close();
        }
        timer.Tick += (_, _) => { if (--seconds <= 0) Install(); else Show(); };
        now.Click += (_, _) => Install();
        // Fermer la fenêtre ne repousse pas la mise à jour.
        Closing += (_, e) => { if (!done) e.Cancel = true; };
        Show();
        timer.Start();
    }
}
