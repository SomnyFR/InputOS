using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Windows.Gaming.Input;
using InputOS.Services;
using static InputOS.Services.LocalizationService;
using Button = System.Windows.Controls.Button;
using UserControl = System.Windows.Controls.UserControl;
using Brush = System.Windows.Media.Brush;

namespace InputOS;

// Interface de personnalisation (1.2.2) : aucun réglage n'est encore appliqué ni enregistré.
public partial class PersonalizationView : UserControl
{
    // Demande de retour à l'accueil (la vue est affichée dans MainWindow).
    public event Action? BackRequested;

    private static readonly string[] PresetColors =
        ["#2F6BFF", "#E5342F", "#2FBF5A", "#F2C230", "#B04DE0", "#FFFFFF"];

    private readonly RawGameController controller;

    public PersonalizationView(RawGameController controller)
    {
        InitializeComponent();
        this.controller = controller;

        foreach (Button nav in NavPanel.Children.OfType<Button>())
        {
            nav.HorizontalContentAlignment = HorizontalAlignment.Left;
            nav.Padding = new Thickness(12, 8, 12, 8);
            nav.Margin = new Thickness(0, 0, 0, 6);
        }
        ShowPage("TestPage");

        string name = ControllerCompatibilityService.GetControllerDisplayName(controller);
        ControllerNameText.Text = name;
        CustomNameBox.Text = name;

        foreach (string hex in PresetColors)
        {
            Button swatch = new()
            {
                Width = 32,
                Height = 32,
                Margin = new Thickness(0, 0, 8, 8),
                Background = (Brush)new BrushConverter().ConvertFromString(hex)!,
                ToolTip = hex
            };
            swatch.Click += NotAvailable_Click;
            ColorPresetsPanel.Children.Add(swatch);
        }
    }

    private void ShowPage(string pageName)
    {
        foreach (string page in new[] { "TestPage", "LightPage", "VibrationPage", "SticksPage", "RatePage" })
            ((FrameworkElement)FindName(page)).Visibility = page == pageName ? Visibility.Visible : Visibility.Collapsed;

        foreach (Button nav in NavPanel.Children.OfType<Button>())
            nav.FontWeight = (string)nav.Tag == pageName ? FontWeights.Bold : FontWeights.Normal;
    }

    private void NavButton_Click(object sender, RoutedEventArgs e) =>
        ShowPage((string)((Button)sender).Tag);

    // shortcut: le testeur reste une fenêtre séparée, l'intégrer comme page demande de refondre TesterWindow.
    private void OpenTester_Click(object sender, RoutedEventArgs e) =>
        new TesterWindow(controller) { Owner = Window.GetWindow(this) }.Show();

    private void NotAvailable_Click(object sender, RoutedEventArgs e) =>
        MessageBox.Show(Window.GetWindow(this)!, Tr("Cette fonction n’est pas encore disponible."), "InputOS",
            MessageBoxButton.OK, MessageBoxImage.Information);

    private void CloseButton_Click(object sender, RoutedEventArgs e) => BackRequested?.Invoke();
}
