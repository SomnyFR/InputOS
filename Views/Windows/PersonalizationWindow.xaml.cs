using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Windows.Gaming.Input;
using InputOS.Services;
using static InputOS.Services.LocalizationService;
using Button = System.Windows.Controls.Button;
using Brush = System.Windows.Media.Brush;

namespace InputOS;

// Interface de personnalisation (1.2.2) : aucun réglage n'est encore appliqué ni enregistré.
public partial class PersonalizationWindow : Window
{
    private static readonly string[] PresetColors =
        ["#2F6BFF", "#E5342F", "#2FBF5A", "#F2C230", "#B04DE0", "#FFFFFF"];

    public PersonalizationWindow(RawGameController controller)
    {
        InitializeComponent();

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

    private void NotAvailable_Click(object sender, RoutedEventArgs e) =>
        MessageBox.Show(this, Tr("Cette fonction n’est pas encore disponible."), "InputOS",
            MessageBoxButton.OK, MessageBoxImage.Information);

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();
}
