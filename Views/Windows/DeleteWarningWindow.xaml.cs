using static InputOS.Services.LocalizationService;
using System.Windows;

namespace InputOS;

public partial class DeleteWarningWindow : Window
{

    // ============================================================================
    // FONCTIONNALITÉ : AVERTISSEMENT AVANT SUPPRESSION
    // ============================================================================

    // ---------------------------------------------------------------------------
    // LOGIQUE
    // ---------------------------------------------------------------------------

    public bool DoNotShowAgain => DoNotShowCheckBox.IsChecked == true;

    public DeleteWarningWindow(string what)
    {
        InitializeComponent();

        MessageText.Text = Tf("Vous allez supprimer : {0}.", what);
    }

    // Avertissement avant un changement de pilote : mêmes boutons, affiché à chaque fois.
    public static DeleteWarningWindow ForDriver(string message)
    {
        DeleteWarningWindow window = new("");
        window.MessageText.Text = message;
        window.DetailText.Visibility = Visibility.Collapsed;
        window.DoNotShowCheckBox.Visibility = Visibility.Collapsed;
        return window;
    }

    // Réinitialisation : « Cette action est définitive » reste affiché, affiché à chaque fois.
    public static DeleteWarningWindow ForReset(string message)
    {
        DeleteWarningWindow window = new("");
        window.MessageText.Text = message;
        window.DoNotShowCheckBox.Visibility = Visibility.Collapsed;
        return window;
    }

    private void ContinueButton_Click(object sender, RoutedEventArgs e) => DialogResult = true;

    // ============================================================================
    // FIN FONCTIONNALITÉ : AVERTISSEMENT AVANT SUPPRESSION
    // ============================================================================

}
