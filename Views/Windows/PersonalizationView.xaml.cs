using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Windows.Gaming.Input;
using InputOS.Services;
using static InputOS.Services.LocalizationService;
using Button = System.Windows.Controls.Button;
using UserControl = System.Windows.Controls.UserControl;
using Brush = System.Windows.Media.Brush;
using FontFamily = System.Windows.Media.FontFamily;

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
        Unloaded += (_, _) => StopTester();
        StartRateMeter();

        foreach (NavEntry entry in NavEntries)
            NavPanel.Children.Add(CreateNavButton(entry));
        ShowPage(NavEntries[0]);

        string name = ControllerCompatibilityService.GetControllerDisplayName(controller);
        ControllerNameText.Text = name;
        CustomNameBox.Text = name;
        FillControllerCard(name);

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

    // Page = élément XAML existant, ou PlannedPage avec Note (fonction pas encore développée).
    private sealed record NavEntry(string Glyph, string Title, string Subtitle, string Page, string? Note = null);

    private const string NoDriverNote = "Prévu sans pilote : fonctionne dans InputOS et peut piloter le clavier et la souris de Windows.";
    private const string DriverNote = "Pour que les jeux voient ces réglages comme une manette, il faudrait un pilote de manette virtuelle, exclu pour l’instant. Prévu d’abord dans InputOS et vers le clavier et la souris.";

    private static readonly NavEntry[] NavEntries =
    [
        new("", "Lectures de la manette", "Entrées en direct et calibration", "TestPage"),
        new("", "Association des boutons", "Boutons, sticks, gestes tactiles et raccourcis", "PlannedPage", DriverNote),
        new("", "Actions spéciales", "Macros, lancements, modes et actions multiples", "PlannedPage", NoDriverNote),
        new("", "Axes", "Sticks, gâchettes, zones mortes et courbes", "SticksPage"),
        new("", "Barre lumineuse", "Couleur, batterie, clignotement et charge", "LightPage"),
        new("", "Pavé tactile", "Souris, gestes, transmission et position", "PlannedPage", NoDriverNote),
        new("", "Gyroscope", "Visée par mouvement, direction et balayages", "PlannedPage", DriverNote),
        new("", "Haptique audio", "Transformer le son du système ou d’une application en vibrations", "PlannedPage",
            "DualSense en USB uniquement : les vibrations haptiques passent par la sortie audio de la manette. À étudier."),
        new("", "Labo des gâchettes", "Effets de gâchettes adaptatives persistants", "VibrationPage"),
        new("", "Options Nintendo", "Vibrations HD, mouvement, souris optique et calibration", "PlannedPage",
            "La manette Nintendo Switch Pro n’est pas encore prise en charge par InputOS."),
        new("", "Avancé", "Fréquence, vibrations, latence et compatibilité", "RatePage"),
        new("", "Journal", "Événements du service sans quitter l’éditeur", "PlannedPage", NoDriverNote),
    ];

    private readonly List<(NavEntry Entry, Button Button)> navButtons = [];

    private Button CreateNavButton(NavEntry entry)
    {
        Grid content = new();
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
        content.ColumnDefinitions.Add(new ColumnDefinition());

        TextBlock glyph = new()
        {
            Text = entry.Glyph,
            FontFamily = new FontFamily("Segoe MDL2 Assets"),
            FontSize = 18,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 2, 0, 0)
        };
        StackPanel texts = new();
        texts.Children.Add(new TextBlock { Text = Tr(entry.Title), FontSize = 15, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        texts.Children.Add(new TextBlock
        {
            Text = Tr(entry.Subtitle),
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            Foreground = (Brush)FindResource("AppSecondaryTextBrush")
        });
        Grid.SetColumn(texts, 1);
        content.Children.Add(glyph);
        content.Children.Add(texts);

        Button button = new() { Content = content, Style = (Style)FindResource("NavItemStyle") };
        button.Click += (_, _) => ShowPage(entry);
        navButtons.Add((entry, button));
        return button;
    }

    private async void FillControllerCard(string name)
    {
        CardNameText.Text = name;
        CardNameText.ToolTip = name;

        ImageSource? image = MainWindow.GetControllerImage(controller);
        ControllerImage.Source = image;
        ControllerGlyph.Visibility = image == null ? Visibility.Visible : Visibility.Collapsed;

        // Windows ne distingue pas Bluetooth et récepteur sans fil : « sans fil » couvre les deux.
        CardConnectionText.Text = controller.IsWireless ? Tr("Bluetooth / sans fil") : Tr("USB");

        CardBatteryText.Text = Tf("Batterie : {0}", Tr("Lecture..."));
        string? battery = await ControllerBatteryService.GetBatteryDisplayAsync(controller);
        CardBatteryText.Text = Tf("Batterie : {0}", battery ?? Tr("Non disponible"));
    }

    private void ShowPage(NavEntry selected)
    {
        foreach (string page in new[] { "PlannedPage", "TestPage", "LightPage", "VibrationPage", "SticksPage", "RatePage" })
            ((FrameworkElement)FindName(page)).Visibility = page == selected.Page ? Visibility.Visible : Visibility.Collapsed;

        PageScroller.Visibility = selected.Page == "TestPage" ? Visibility.Collapsed : Visibility.Visible;
        if (selected.Page == "TestPage")
            ShowTester();

        if (selected.Note != null)
        {
            PlannedTitleText.Text = Tr(selected.Title);
            PlannedDescriptionText.Text = Tr(selected.Subtitle);
            PlannedNoteText.Text = Tr("Bientôt disponible.") + " " + Tr(selected.Note);
        }

        foreach ((NavEntry entry, Button button) in navButtons)
            button.Background = entry == selected
                ? (Brush)FindResource("AppBackgroundBrush")
                : Brushes.Transparent;
    }

    // Testeur existant affiché dans la page ; arrêté (lecteur et minuterie) quand on quitte la personnalisation.
    private TesterWindow? tester;

    private void ShowTester()
    {
        if (tester != null) return;
        tester = new TesterWindow(controller);
        TesterHost.Content = tester.DetachContent();
    }

    private void StopTester()
    {
        TesterHost.Content = null;
        tester?.StopEmbedded();
        tester = null;
    }

    // Fréquence réelle (lecture seule), affichée sur les pages « Lectures de la manette » et « Avancé ».
    private void StartRateMeter()
    {
        HidPollingRateMeter meter = new(controller.HardwareVendorId, controller.HardwareProductId, controller.NonRoamableId);
        System.Windows.Threading.DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(100) };
        timer.Tick += (_, _) =>
        {
            HidPollingRateMeter.Sample? sample = meter.Latest;
            string rate = sample == null
                ? meter.Unavailable ? Tr("Non disponible") : "— Hz"
                : $"{sample.Hz:0} Hz";
            TestRateText.Text = rate;
            MeasuredRateText.Text = rate;
            // Intervalle moyen entre deux rapports (1000 / Hz), et non la latence totale jusqu'au jeu.
            double latency = sample is { Hz: > 0 } ? 1000 / sample.Hz : 0;
            TestLatencyText.Text = MeasuredLatencyText.Text = Tf("Latence : {0} ms", latency.ToString("0.000000"));
            RateDetailText.Text = sample is { Hz: > 0 }
                ? Tf("Plus long intervalle sur les 100 dernières ms : {0} ms", sample.WorstGapMs.ToString("0.0"))
                : "";
        };
        timer.Start();
        Unloaded += (_, _) => { timer.Stop(); meter.Dispose(); };
    }

    private void NotAvailable_Click(object sender, RoutedEventArgs e) =>
        MessageBox.Show(Window.GetWindow(this)!, Tr("Cette fonction n’est pas encore disponible."), "InputOS",
            MessageBoxButton.OK, MessageBoxImage.Information);

    private void CloseButton_Click(object sender, RoutedEventArgs e) => BackRequested?.Invoke();
}
