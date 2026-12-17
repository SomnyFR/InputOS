using static InputOS.Services.LocalizationService;
using System.IO;
using System.Windows;
using InputOS.Models;
using InputOS.Services;

namespace InputOS;

// Page affichée dans la fenêtre principale, à la place de l'accueil.
public partial class SettingsView : System.Windows.Controls.UserControl
{

    // ============================================================================
    // FONCTIONNALITÉ : PARAMÈTRES DE L'APPLICATION
    // ============================================================================

    // ---------------------------------------------------------------------------
    // CONFIGURATION
    // ---------------------------------------------------------------------------

    private readonly AppSettings settings;

    public event Action? BackRequested;

    // Propriétaire des messages : reste valable même si la page est quittée pendant une opération.
    private static Window Host => System.Windows.Application.Current.MainWindow;


    // ---------------------------------------------------------------------------
    // LOGIQUE
    // ---------------------------------------------------------------------------

    public SettingsView()
    {
        InitializeComponent();


        settings =
            SettingsService.Load();


        LoadSettingsIntoInterface();
        if (((App)System.Windows.Application.Current).Updates is { } updates)
        {
            updates.Changed += Updates_Changed;
            Unloaded += (_, _) => updates.Changed -= Updates_Changed;
        }
        RefreshUpdateStatus();


        LanguageComboBox.SelectionChanged +=
            LanguageComboBox_SelectionChanged;


        StartWithWindowsCheckBox.IsChecked = StartupService.IsEnabled();
        StartWithWindowsCheckBox.Click += (_, _) =>
        {
            try
            {
                StartupService.Set(StartWithWindowsCheckBox.IsChecked == true);
                EventJournal.Add("Démarrer avec Windows : {0}", Tr(StartWithWindowsCheckBox.IsChecked == true ? "oui" : "non"));
            }
            catch (Exception ex) { MessageBox.Show(Host, ex.Message, "InputOS", MessageBoxButton.OK, MessageBoxImage.Warning); }
            StartWithWindowsCheckBox.IsChecked = StartupService.IsEnabled();
        };


        DebugModeCheckBox.IsChecked = settings.DebugMode;
        DiagnosticReportButton.Visibility = settings.DebugMode ? Visibility.Visible : Visibility.Collapsed;
        DebugModeCheckBox.Click += (_, _) =>
        {
            settings.DebugMode = DebugModeCheckBox.IsChecked == true;
            SettingsService.Save(settings);
            DiagnosticReportButton.Visibility = settings.DebugMode ? Visibility.Visible : Visibility.Collapsed;
            DiagnosticReport.LogDevicesIfDebug();
        };


        CloseToTrayCheckBox.Checked +=
            CloseToTrayCheckBox_Changed;


        CloseToTrayCheckBox.Unchecked +=
            CloseToTrayCheckBox_Changed;
    }

    private void BackButton_Click(object sender, RoutedEventArgs e) => BackRequested?.Invoke();

    private async void DiagnosticReportButton_Click(object sender, RoutedEventArgs e)
    {
        DiagnosticReportButton.IsEnabled = false;
        try
        {
            string report = await Task.Run(DiagnosticReport.Create);
            var preview = new DiagnosticPreviewWindow(report, Tr("Rapport de diagnostic manette"),
                Tr("Voici exactement le texte qui sera copié. Rien n’est envoyé : collez-le vous-même dans votre message. Relisez-le avant de le partager."),
                Tr("Copier")) { Owner = Host };
            if (preview.ShowDialog() == true) System.Windows.Clipboard.SetText(report);
        }
        catch (Exception ex) { MessageBox.Show(Host, ex.Message, "InputOS", MessageBoxButton.OK, MessageBoxImage.Warning); }
        DiagnosticReportButton.IsEnabled = true;
    }

    private void Updates_Changed(object? sender, EventArgs e) => RefreshUpdateStatus();
    private void RefreshUpdateStatus()
    {
        var updates = ((App)System.Windows.Application.Current).Updates;
        UpdateStatusText.Text = updates?.Status ?? Tr("Vérification disponible après le démarrage.");
        CheckUpdatesButton.IsEnabled = updates != null && !updates.IsBusy;
        DownloadUpdateButton.Visibility = updates?.CanDownload == true ? Visibility.Visible : Visibility.Collapsed;
        RestartForUpdateButton.Visibility = updates?.CanRestart == true ? Visibility.Visible : Visibility.Collapsed;
    }
    private async void CheckUpdatesButton_Click(object sender, RoutedEventArgs e)
    {
        if (((App)System.Windows.Application.Current).Updates is { } updates) await updates.CheckAsync();
    }
    private async void DownloadUpdateButton_Click(object sender, RoutedEventArgs e)
    {
        if (((App)System.Windows.Application.Current).Updates is { } updates) await updates.DownloadAsync();
    }
    private void RestartForUpdateButton_Click(object sender, RoutedEventArgs e)
    {
        try { ((App)System.Windows.Application.Current).Updates?.Restart(); }
        catch (Exception) { UpdateStatusText.Text = Tr("Impossible de redémarrer pour le moment. Fermez puis relancez InputOS pour appliquer la mise à jour."); }
    }


    private static string FormatSize(long bytes) =>
        bytes < 1024 ? Tf(bytes > 1 ? "{0} octets" : "{0} octet", bytes)
        : bytes < 1024 * 1024 ? Tf("{0:0.#} Ko", bytes / 1024.0)
        : Tf("{0:0.#} Mo", bytes / (1024.0 * 1024.0));

    private void RefreshCacheSizes()
    {
        long profiles = 0;
        try
        {
            string directory = ControllerProfileExportService.GetProfilesDirectory();
            if (Directory.Exists(directory))
                foreach (string file in Directory.GetFiles(directory, "*", SearchOption.AllDirectories))
                    profiles += new FileInfo(file).Length;
        }
        catch (Exception) { }

        ProfilesSizeText.Text = FormatSize(profiles);
        LogsSizeText.Text = FormatSize(DiagnosticLogService.GetSize() + EventJournal.GetSize());
        SettingsSizeText.Text = FormatSize(SettingsService.GetSize());
        ResetRatesButton.Visibility = PollingRateService.HasBackups() ? Visibility.Visible : Visibility.Collapsed;
        try { CustomSizeText.Text = FormatSize(LightSettingsService.GetSize()); }
        catch (Exception) { CustomSizeText.Text = FormatSize(0); }
    }

    private void LoadSettingsIntoInterface()
    {
        LanguageComboBox.ItemsSource = LocalizationService.Available;
        LanguageComboBox.SelectedValue = settings.Language;
        RefreshCacheSizes();
        CloseToTrayCheckBox.IsChecked =
            settings.CloseToTray;
    }


    // La langue est enregistrée mais appliquée seulement au prochain démarrage.
    private void LanguageComboBox_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (LanguageComboBox.SelectedValue is not string code || code == settings.Language)
            return;

        settings.Language = code;
        SettingsService.Save(settings);

        if (MessageBox.Show(Host,
                LocalizationService.Get("Settings.Language.RestartMessage"),
                LocalizationService.Get("Settings.Language.RestartTitle"),
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        try
        {
            System.Diagnostics.Process.Start(Environment.ProcessPath!, App.RestartArgument);
            System.Windows.Application.Current.Shutdown();
        }
        catch (Exception ex) { MessageBox.Show(Host, ex.Message, "InputOS", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    private void CloseToTrayCheckBox_Changed(
        object sender,
        RoutedEventArgs e)
    {
        settings.CloseToTray =
            CloseToTrayCheckBox.IsChecked == true;


        SettingsService.Save(
            settings);
    }

    // ---------------------------------------------------------------------------
    // CACHE : SUPPRESSIONS (toujours précédées de l'avertissement, sauf case cochée)
    // ---------------------------------------------------------------------------

    private void DeleteProfilesButton_Click(object sender, RoutedEventArgs e)
    {
        if (!Confirm(settings.SkipDeleteProfilesWarning, Tr(Tr("tous les profils enregistrés (y compris archive)")), v => settings.SkipDeleteProfilesWarning = v))
            return;

        string directory = ControllerProfileExportService.GetProfilesDirectory();
        try
        {
            if (Directory.Exists(directory))
                foreach (string file in Directory.GetFiles(directory, "*", SearchOption.AllDirectories))
                    File.Delete(file);
        }
        catch (Exception ex) { MessageBox.Show(Host, ex.Message, "InputOS", MessageBoxButton.OK, MessageBoxImage.Warning); }

        RefreshCacheSizes();
    }

    private void DeleteLogsButton_Click(object sender, RoutedEventArgs e)
    {
        if (!Confirm(settings.SkipDeleteLogsWarning, Tr("le journal des envois de diagnostics"), v => settings.SkipDeleteLogsWarning = v))
            return;

        try { DiagnosticLogService.Delete(); EventJournal.DeleteAll(); }
        catch (Exception ex) { MessageBox.Show(Host, ex.Message, "InputOS", MessageBoxButton.OK, MessageBoxImage.Warning); }

        RefreshCacheSizes();
    }

    private async void ResetRatesButton_Click(object sender, RoutedEventArgs e)
    {
        ResetRatesButton.IsEnabled = false;
        int result = await Task.Run(() => PollingRateService.RunElevated(PollingRateService.ResetArgument));
        MessageBox.Show(Host, Tr(result == 0 ? "Terminé. La manette a redémarré ; vérifiez la fréquence mesurée."
            : "Rien n’a été fait : accord administrateur refusé ou opération impossible."), "InputOS",
            MessageBoxButton.OK, MessageBoxImage.Information);
        ResetRatesButton.IsEnabled = true;
        RefreshCacheSizes();
    }

    private void DeleteCustomButton_Click(object sender, RoutedEventArgs e)
    {
        if (!Confirm(settings.SkipDeleteCustomWarning, Tr("les personnalisations des manettes"), v => settings.SkipDeleteCustomWarning = v))
            return;

        try { ControllerEffects.StopAll(); MotionDevice.StopAll(); LightSettingsService.Delete(); }
        catch (Exception ex) { MessageBox.Show(Host, ex.Message, "InputOS", MessageBoxButton.OK, MessageBoxImage.Warning); }

        RefreshCacheSizes();
    }

    private void DeleteSettingsButton_Click(object sender, RoutedEventArgs e)
    {
        if (!Confirm(settings.SkipDeleteSettingsWarning, Tr(Tr("les paramètres (settings.json)")), v => settings.SkipDeleteSettingsWarning = v))
            return;

        // Les réglages reviennent aux valeurs par défaut, y compris les cases « Ne plus afficher ».
        try { SettingsService.Delete(); }
        catch (Exception ex) { MessageBox.Show(Host, ex.Message, "InputOS", MessageBoxButton.OK, MessageBoxImage.Warning); return; }

        settings.CloseToTray = new AppSettings().CloseToTray;
        settings.Language = new AppSettings().Language;
        settings.RecentLightColors = [];
        settings.SkipDeleteProfilesWarning = false;
        settings.SkipDeleteSettingsWarning = false;
        settings.SkipDeleteLogsWarning = false;
        settings.SkipDeleteCustomWarning = false;
        LoadSettingsIntoInterface();
    }

    // Retourne true si la suppression doit avoir lieu ; mémorise la case dans les paramètres.
    private bool Confirm(bool skip, string what, Action<bool> remember)
    {
        if (skip) return true;

        DeleteWarningWindow dialog = new(what) { Owner = Host };
        if (dialog.ShowDialog() != true) return false;

        if (dialog.DoNotShowAgain)
        {
            remember(true);
            SettingsService.Save(settings);
            RefreshCacheSizes();
        }
        return true;
    }

    // ============================================================================
    // FIN FONCTIONNALITÉ : PARAMÈTRES DE L'APPLICATION
    // ============================================================================

}
