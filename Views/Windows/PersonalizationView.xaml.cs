using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Windows.Gaming.Input;
using InputOS.Services;
using InputOS.Models;
using static InputOS.Services.LocalizationService;
using Button = System.Windows.Controls.Button;
using ComboBox = System.Windows.Controls.ComboBox;
using UserControl = System.Windows.Controls.UserControl;
using Brush = System.Windows.Media.Brush;
using FontFamily = System.Windows.Media.FontFamily;

namespace InputOS;

// Interface de personnalisation (1.2.2). Les LED sont envoyées à la manette ; rien n'est encore enregistré.
public partial class PersonalizationView : UserControl
{
    // Demande de retour à l'accueil (la vue est affichée dans MainWindow).
    public event Action? BackRequested;

    private const int RecentColorCount = 5;

    private static readonly string[] BaseColors = ["#2F6BFF", "#E5342F", "#2FBF5A", "#F2C230", "#B04DE0"];

    private readonly RawGameController controller;

    public PersonalizationView(RawGameController controller)
    {
        InitializeComponent();
        this.controller = controller;
        axisSettings = AxisSettingsService.Load(controller);
        Unloaded += (_, _) => StopTester();
        SizeChanged += (_, _) => ArrangeNavigation();
        StartRateMeter();

        // Pages de réglage : masquées pour les manettes et connexions non essayées.
        if (UpdateGate.Blocked) ResetNavButton.IsEnabled = false;
        foreach (NavEntry entry in NavEntries)
            if (Customizable || entry.Page is "TestPage" or "RatePage" or "JournalPage" || Xbox && entry.Page is "MappingPage" or "RumblePage")
                NavPanel.Children.Add(CreateNavButton(entry));
        if (!Customizable)
            NavPanel.Children.Add(new TextBlock
            {
                Text = Tr(Xbox ? "Manette Xbox : boutons, vibrations et nom. La lumière, le pavé et le gyroscope n’existent pas sur ce modèle."
                    : "Les réglages de personnalisation ne sont proposés que pour la DualSense en USB."),
                TextWrapping = TextWrapping.Wrap,
                FontSize = 12,
                Margin = new Thickness(12, 10, 12, 4),
                Foreground = (Brush)FindResource("AppSecondaryTextBrush")
            });
        ShowPage(NavEntries[0]);

        string name = AxisSettingsService.DisplayName(controller);
        ControllerNameText.Text = name;
        CustomNameBox.Text = name;
        FillControllerCard(name);

        // 5 cases d'historique, puis la case « crayon ».
        for (int i = 0; i < RecentColorCount; i++)
        {
            Button swatch = new() { Width = 34, Height = 34, Padding = new Thickness(0), Margin = new Thickness(0, 0, 8, 8) };
            swatch.Click += (_, _) =>
            {
                if (swatch.Tag is not System.Windows.Media.Color color) return;
                selectedColor = color;
                SendColor();
                RememberColor(color);
            };
            recentSwatches.Add(swatch);
            ColorPresetsPanel.Children.Add(swatch);
        }
        ShowRecentColors(SettingsService.Load().RecentLightColors);

        AddCustomColorButton();
        AddResetColorsButton();

        SetUpLedPage();
        SetUpVibrationPage();
        SetUpRatePage();
        SetUpAxisPage();
        SetUpMotionPages();
        SetUpMappingPage();
        SetUpJournalPage();
    }

    // ---- Barre lumineuse et LED : envoyées à la manette au moment où l'utilisateur les change. ----

    private System.Windows.Media.Color? selectedColor;

    private readonly List<Button> recentSwatches = [];

    private void ShowRecentColors(List<string>? colors)
    {
        for (int i = 0; i < recentSwatches.Count; i++)
        {
            Button swatch = recentSwatches[i];
            System.Windows.Media.Color? color = null;
            if (colors != null && i < colors.Count)
            {
                try { color = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(colors[i]); }
                catch (Exception e) when (e is FormatException or NullReferenceException) { }
            }
            swatch.Tag = color;
            swatch.IsEnabled = color != null;
            if (color is { } value)
            {
                swatch.Background = new System.Windows.Media.SolidColorBrush(value);
                swatch.ToolTip = $"#{value.R:X2}{value.G:X2}{value.B:X2}";
            }
            else
            {
                swatch.ClearValue(BackgroundProperty);
                swatch.ToolTip = null;
            }
        }
    }

    // La couleur passe en tête de l'historique, sans doublon.
    private void RememberColor(System.Windows.Media.Color color)
    {
        string hex = $"#{color.R:X2}{color.G:X2}{color.B:X2}";
        AppSettings settings = SettingsService.Load();
        settings.RecentLightColors = (settings.RecentLightColors ?? [])
            .Where(other => !string.Equals(other, hex, StringComparison.OrdinalIgnoreCase))
            .Prepend(hex).Take(RecentColorCount).ToList();
        try { SettingsService.Save(settings); }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException) { }
        ShowRecentColors(settings.RecentLightColors);
    }

    // Flèche « reset » : remet les couleurs de base à la place de l'historique.
    private void AddResetColorsButton()
    {
        Button reset = new()
        {
            Width = 34,
            Height = 34,
            Padding = new Thickness(0),
            Margin = new Thickness(0, 0, 8, 8),
            Content = new TextBlock { Text = "\uE7A7", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 14 },
            ToolTip = Tr("Remettre les couleurs de base")
        };
        reset.Click += (_, _) =>
        {
            AppSettings settings = SettingsService.Load();
            settings.RecentLightColors = [.. BaseColors];
            try { SettingsService.Save(settings); }
            catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException) { }
            ShowRecentColors(settings.RecentLightColors);
        };
        ColorPresetsPanel.Children.Add(reset);
    }

    // Case « crayon » : ouvre la palette ; la case prend ensuite la couleur choisie.
    private void AddCustomColorButton()
    {
        TextBlock pencil = new() { Text = "\uE70F", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 14 };
        Button edit = new()
        {
            Width = 34,
            Height = 34,
            Padding = new Thickness(0),
            Margin = new Thickness(0, 0, 8, 8),
            Content = pencil,
            ToolTip = Tr("Couleur personnalisée")
        };
        edit.Click += (_, _) => CustomPalette.Visibility =
            CustomPalette.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        ColorPresetsPanel.Children.Add(edit);

        void Pick(System.Windows.Point point)
        {
            double width = PaletteCanvas.ActualWidth, height = PaletteCanvas.ActualHeight;
            if (width <= 0 || height <= 0) return;
            double x = Math.Clamp(point.X, 0, width), y = Math.Clamp(point.Y, 0, height);
            System.Windows.Media.Color color = PaletteColor(x / width, 1 - y / height);
            selectedColor = color;
            edit.Background = new System.Windows.Media.SolidColorBrush(color);
            pencil.Foreground = Brushes.Black;
            Canvas.SetLeft(PaletteMarker, x - PaletteMarker.Width / 2);
            Canvas.SetTop(PaletteMarker, y - PaletteMarker.Height / 2);
            PaletteMarker.Visibility = Visibility.Visible;
            SendColor();
        }

        // La manette suit la souris pendant le glissement.
        PaletteCanvas.MouseLeftButtonDown += (_, e) => { PaletteCanvas.CaptureMouse(); Pick(e.GetPosition(PaletteCanvas)); };
        PaletteCanvas.MouseMove += (_, e) => { if (PaletteCanvas.IsMouseCaptured) Pick(e.GetPosition(PaletteCanvas)); };
        PaletteCanvas.MouseLeftButtonUp += (_, _) => PaletteCanvas.ReleaseMouseCapture();
        // Historique : seule la couleur sur laquelle on relâche est retenue.
        PaletteCanvas.LostMouseCapture += (_, _) => { if (selectedColor is { } color) RememberColor(color); };
    }

    // Couleur sous le curseur de la palette.
    private static System.Windows.Media.Color PaletteColor(double hue, double saturation)
    {
        var (r, g, b) = ControllerEffects.PaletteColor(hue, saturation);
        return System.Windows.Media.Color.FromRgb(r, g, b);
    }

    private bool Customizable => PersonalizationSupport.IsAvailable(
        controller.HardwareVendorId, controller.HardwareProductId, controller.IsWireless);

    private bool LedSupported => Customizable;

    private bool Xbox => PersonalizationSupport.IsXbox(controller.HardwareVendorId);

    private void SetUpLedPage()
    {
        if (!LedSupported)
        {
            LedControls.IsEnabled = false;
            ShowLedStatus(Tr("La lumière de cette manette ne peut pas être réglée (DualShock 4 et DualSense uniquement)."));
            return;
        }
        if (!ControllerLedService.IsDualSense(controller.HardwareVendorId, controller.HardwareProductId))
            DualSenseLedControls.Visibility = Visibility.Collapsed;

        ushort vendor = controller.HardwareVendorId, product = controller.HardwareProductId;
        bool wireless = controller.IsWireless;

        // Réglages enregistrés, affichés avant de brancher les gestionnaires.
        if (LightSettingsService.Load(vendor, product, wireless) is { } saved)
        {
            if (LightSettingsService.TryParseColor(saved.Color, out byte r, out byte g, out byte b))
                selectedColor = System.Windows.Media.Color.FromRgb(r, g, b);
            BrightnessSlider.Value = Math.Clamp(saved.Brightness, 0, 100);
            BarModeBox.SelectedIndex = Math.Clamp(saved.BarMode, 0, BarModeBox.Items.Count - 1);
            PlayerLedBox.SelectedIndex = Math.Clamp(saved.PlayerLed, 0, PlayerLedBox.Items.Count - 1);
            MicModeBox.SelectedIndex = Math.Clamp(saved.MicMode, 0, MicModeBox.Items.Count - 1);
        }

        LightSettings Current() => new(
            Color: selectedColor is { } color ? $"#{color.R:X2}{color.G:X2}{color.B:X2}" : null,
            Brightness: BrightnessSlider.Value, BarMode: BarModeBox.SelectedIndex,
            PlayerLed: PlayerLedBox.SelectedIndex, MicMode: MicModeBox.SelectedIndex);

        // Écriture différée : un curseur ou la palette changent des dizaines de fois par seconde.
        System.Windows.Threading.DispatcherTimer delay = new() { Interval = TimeSpan.FromMilliseconds(400) };
        bool dirty = false;
        void Save() { delay.Stop(); dirty = false; LightSettingsService.Save(vendor, product, wireless, Current()); }
        delay.Tick += (_, _) => Save();

        // Le moteur d'arrière-plan applique et entretient les effets, même une fois la page fermée.
        lightChanged = () =>
        {
            ControllerEffects.Get(controller)?.ApplyLight(Current());
            dirty = true;
            delay.Stop();
            delay.Start();
        };
        BrightnessSlider.ValueChanged += (_, _) => lightChanged();
        BarModeBox.SelectionChanged += (_, _) => lightChanged();
        PlayerLedBox.SelectionChanged += (_, _) => lightChanged();
        MicModeBox.SelectionChanged += (_, _) => lightChanged();

        ControllerEffects effects = ControllerEffects.Get(controller)!;
        Action<string> failed = reason => ShowLedStatus(Tr(reason));
        Action succeeded = () => LedStatusText.Visibility = Visibility.Collapsed;
        effects.Failed += failed;
        effects.Succeeded += succeeded;
        Unloaded += (_, _) =>
        {
            effects.Failed -= failed;
            effects.Succeeded -= succeeded;
            if (dirty) Save();
        };
    }

    private Action? lightChanged;

    // Appelé quand l'utilisateur choisit une couleur.
    private void SendColor() => lightChanged?.Invoke();

    private void ShowLedStatus(string text)
    {
        LedStatusText.Text = text;
        LedStatusText.Visibility = Visibility.Visible;
    }

    // Page = élément XAML existant, ou PlannedPage avec Note (fonction pas encore développée).
    private sealed record NavEntry(string Glyph, string Title, string Subtitle, string Page, string? Note = null, bool Available = true);

    private const string NoDriverNote = "Prévu sans pilote : fonctionne dans InputOS et peut piloter le clavier et la souris de Windows.";
    private const string DriverNote = "Pour que les jeux voient ces réglages comme une manette, il faudrait un pilote de manette virtuelle, exclu pour l’instant. Prévu d’abord dans InputOS et vers le clavier et la souris.";

    private static readonly NavEntry[] NavEntries =
    [
        new("", "Lectures de la manette", "Entrées en direct et calibration", "TestPage"),
        new("", "Boutons", "Touches, clics, macros et programmes", "MappingPage"),
        new("", "Axes", "Sticks, gâchettes, zones mortes et courbes", "SticksPage", Available: false),
        new("", "Barre lumineuse", "Couleur, batterie, clignotement et charge", "LightPage"),
        new("", "Pavé tactile", "Souris, gestes, transmission et position", "TouchPage"),
        new("", "Gyroscope", "Visée par mouvement, direction et balayages", "GyroPage"),
        new("", "Gâchettes", "Effets de gâchettes adaptatives persistants", "TriggerPage"),
        new("\uE877", "Vibrations", "Moteurs de la manette et essai", "RumblePage"),
        new("", "Avancé", "Fréquence, latence et compatibilité", "RatePage"),
        new("", "Journal", "Événements du service sans quitter l’éditeur", "JournalPage"),
    ];

    private readonly List<(NavEntry Entry, Button Button)> navButtons = [];

    // Mise à jour refusée : seul « Lectures de la manette » (le testeur) reste ouvert.
    private static bool Locked(NavEntry entry) => UpdateGate.Blocked && entry.Page != "TestPage";

    // Fenêtre étroite : le menu ne garde que ses icônes (nom en info-bulle). Fenêtre étroite ou basse : pas de carte.
    private void ArrangeNavigation()
    {
        bool narrow = ActualWidth < 900;
        static Visibility Shown(bool shown) => shown ? Visibility.Visible : Visibility.Collapsed;

        ControllerCard.Visibility = Shown(!narrow && ActualHeight >= 480);
        NavColumn.Width = new GridLength(narrow ? 108 : 282);
        foreach (UIElement child in NavPanel.Children)
        {
            if (child is not Button { Content: Grid content } button) { child.Visibility = Shown(!narrow); continue; }
            content.Children[1].Visibility = Shown(!narrow);
            string title = Tr(navButtons.First(n => n.Button == button).Entry.Title);
            button.ToolTip = narrow ? title : null;
            System.Windows.Automation.AutomationProperties.SetName(button, title);
        }
        foreach ((Button button, TextBlock glyph, string title) in new[]
                 { (BackNavButton, BackNavGlyph, "Revenir en arrière"), (ResetNavButton, ResetNavGlyph, "Réinitialiser") })
        {
            glyph.Visibility = Shown(narrow);
            ((Grid)button.Content).Children[0].Visibility = Shown(!narrow);
            button.ToolTip = narrow ? Tr(title) : null;
            System.Windows.Automation.AutomationProperties.SetName(button, Tr(title));
        }
    }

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
            Text = Tr(Locked(entry) ? "Mise à jour requise" : entry.Available ? entry.Subtitle : "Pas encore disponible"),
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            Foreground = (Brush)FindResource("AppSecondaryTextBrush")
        });
        Grid.SetColumn(texts, 1);
        content.Children.Add(glyph);
        content.Children.Add(texts);

        Button button = new() { Content = content, Style = (Style)FindResource("NavItemStyle") };
        ToolTipService.SetShowOnDisabled(button, true);
        button.Click += (_, _) => ShowPage(entry);
        // Fonction gardée mais grisée : elle attend une manette virtuelle pour agir dans les jeux.
        if (!entry.Available || Locked(entry))
        {
            button.IsEnabled = false;
            button.Opacity = 0.4;
        }
        navButtons.Add((entry, button));
        return button;
    }

    // ---- Axes : réglages logiciels, seulement dans InputOS. ----

    private AxisSettings axisSettings = new();

    // Tant que la page « Axes » est grisée, ses corrections enregistrées ne sont pas appliquées
    // (elles restent sur le disque). L'inversion Y, réglable dans le testeur, reste active.
    private static AxisSettings Applied(AxisSettings settings) => NavEntries.Any(e => e.Page == "SticksPage" && e.Available)
        ? settings : new AxisSettings(Name: settings.Name, InvertLeftY: settings.InvertLeftY, InvertRightY: settings.InvertRightY);

    private void SetUpAxisPage()
    {
        AxisSettings saved = axisSettings;
        LeftDeadzoneSlider.Value = Math.Clamp(saved.LeftDeadzone, 0, 30);
        RightDeadzoneSlider.Value = Math.Clamp(saved.RightDeadzone, 0, 30);
        CurveEditor leftCurve = new("Stick gauche", saved.LeftCurve, saved.LeftPoints);
        CurveEditor rightCurve = new("Stick droit", saved.RightCurve, saved.RightPoints);
        CurveColumns.Children.Add(leftCurve);
        CurveColumns.Children.Add(rightCurve);
        TriggerDeadSlider.Value = Math.Clamp(saved.TriggerStart, 0, 50);
        InvertLeftBox.IsChecked = saved.InvertLeftY;
        InvertRightBox.IsChecked = saved.InvertRightY;

        ushort vendor = controller.HardwareVendorId, product = controller.HardwareProductId;
        bool wireless = controller.IsWireless;
        System.Windows.Threading.DispatcherTimer save = new() { Interval = TimeSpan.FromMilliseconds(400) };
        bool dirty = false;
        void Write() { save.Stop(); dirty = false; AxisSettingsService.Save(vendor, product, wireless, axisSettings); }
        save.Tick += (_, _) => Write();

        void Changed()
        {
            string typed = CustomNameBox.Text.Trim();
            string usual = ControllerCompatibilityService.GetControllerDisplayName(controller);
            axisSettings = new AxisSettings(
                Name: typed.Length == 0 || typed == usual ? null : typed,
                LeftDeadzone: LeftDeadzoneSlider.Value, RightDeadzone: RightDeadzoneSlider.Value,
                LeftCurve: leftCurve.Curve, RightCurve: rightCurve.Curve, TriggerStart: TriggerDeadSlider.Value,
                InvertLeftY: InvertLeftBox.IsChecked == true, InvertRightY: InvertRightBox.IsChecked == true,
                LeftPoints: leftCurve.Points, RightPoints: rightCurve.Points);
            CardNameText.Text = ControllerNameText.Text = axisSettings.Name ?? usual;
            if (tester != null)
            {
                tester.AxisSettings = Applied(axisSettings);
                tester.LeftInvertYAxisCheckBox.IsChecked = axisSettings.InvertLeftY;
                tester.RightInvertYAxisCheckBox.IsChecked = axisSettings.InvertRightY;
            }
            dirty = true;
            save.Stop();
            save.Start();
        }

        CustomNameBox.TextChanged += (_, _) => Changed();
        LeftDeadzoneSlider.ValueChanged += (_, _) => Changed();
        RightDeadzoneSlider.ValueChanged += (_, _) => Changed();
        leftCurve.Changed += Changed;
        rightCurve.Changed += Changed;
        TriggerDeadSlider.ValueChanged += (_, _) => Changed();
        InvertLeftBox.Checked += (_, _) => Changed();
        InvertLeftBox.Unchecked += (_, _) => Changed();
        InvertRightBox.Checked += (_, _) => Changed();
        InvertRightBox.Unchecked += (_, _) => Changed();

        var leftPreview = BuildStickPreview("Stick gauche");
        var rightPreview = BuildStickPreview("Stick droit");
        System.Windows.Threading.DispatcherTimer preview = new() { Interval = PageMotion.LiveInterval };
        preview.Tick += (_, _) =>
        {
            if (!SticksPage.IsVisible || tester == null) return;
            var raw = tester.RawSample;
            leftPreview(raw.LeftX, raw.LeftY, axisSettings.LeftDeadzone, axisSettings.InvertLeftY, leftCurve);
            rightPreview(raw.RightX, raw.RightY, axisSettings.RightDeadzone, axisSettings.InvertRightY, rightCurve);
            TriggerPreviewText.Text = string.Format("L2 : {0:0.000} → {1:0.000}     R2 : {2:0.000} → {3:0.000}",
                raw.LeftTrigger, AxisSettingsService.Trigger(raw.LeftTrigger, axisSettings.TriggerStart),
                raw.RightTrigger, AxisSettingsService.Trigger(raw.RightTrigger, axisSettings.TriggerStart));
        };
        preview.Start();
        Unloaded += (_, _) => { preview.Stop(); if (dirty) Write(); };
    }

    // Cercle avec la zone morte ; renvoie la fonction qui replace les deux points.
    private Action<double, double, double, bool, CurveEditor> BuildStickPreview(string title)
    {
        const double size = 130, radius = size / 2;
        System.Windows.Shapes.Ellipse Circle(double diameter, Brush stroke, Brush? fill = null)
        {
            var circle = new System.Windows.Shapes.Ellipse { Width = diameter, Height = diameter, Stroke = stroke, Fill = fill };
            Canvas.SetLeft(circle, radius - diameter / 2);
            Canvas.SetTop(circle, radius - diameter / 2);
            return circle;
        }
        var border = (Brush)FindResource("AppBorderBrush");
        var zone = Circle(0, border, new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(0x30, 0xD6, 0x5C, 0xFF)));
        var rawDot = Circle(10, Brushes.Transparent, (Brush)FindResource("AppSecondaryTextBrush"));
        var dot = Circle(10, Brushes.Transparent, (Brush)FindResource("AppAccentBrush"));
        Canvas canvas = new() { Width = size, Height = size };
        canvas.Children.Add(Circle(size, border));
        canvas.Children.Add(zone);
        canvas.Children.Add(rawDot);
        canvas.Children.Add(dot);
        TextBlock values = new() { HorizontalAlignment = HorizontalAlignment.Center, TextAlignment = TextAlignment.Center, FontSize = 12 };
        StackPanel panel = new() { Margin = new Thickness(0, 0, 0, 4) };
        panel.Children.Add(new TextBlock { Text = Tr(title), FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 6) });
        panel.Children.Add(canvas);
        panel.Children.Add(values);
        AxisPreview.Children.Add(panel);

        void Place(System.Windows.Shapes.Ellipse point, double x, double y)
        {
            Canvas.SetLeft(point, radius + Math.Clamp(x, -1, 1) * (radius - 5) - 5);
            Canvas.SetTop(point, radius + Math.Clamp(y, -1, 1) * (radius - 5) - 5);
        }
        return (x, y, deadzone, invert, curve) =>
        {
            var corrected = AxisSettingsService.Stick(x, y, deadzone, curve.Curve, curve.Points);
            double travel = (Math.Min(Math.Sqrt(x * x + y * y), 1) - deadzone / 100) / (1 - deadzone / 100);
            curve.ShowTravel(travel);
            double sign = invert ? -1 : 1;
            zone.Width = zone.Height = size * deadzone / 100;
            Canvas.SetLeft(zone, radius - zone.Width / 2);
            Canvas.SetTop(zone, radius - zone.Height / 2);
            Place(rawDot, x, y * sign);
            Place(dot, corrected.X, corrected.Y * sign);
            values.Text = $"X {x:0.000} → {corrected.X:0.000}\nY {y:0.000} → {corrected.Y:0.000}";
        };
    }

    // ---- Journal : événements des services, en mémoire. ----

    private void SetUpJournalPage()
    {
        string? Selected() => (JournalFileBox.SelectedItem as ComboBoxItem)?.Tag as string;

        void ShowText()
        {
            string text = Selected() is { } file ? EventJournal.Read(file) : "";
            JournalText.Text = text.Length > 0 ? text : Tr("Aucun événement pour l’instant.");
        }

        // Le journal en cours en premier, puis ceux des lancements précédents.
        void ShowFiles()
        {
            JournalFileBox.Items.Clear();
            string current = EventJournal.CurrentFile;
            foreach (string file in new[] { current }.Concat(EventJournal.Files().Where(file => file != current)))
            {
                string[] parts = System.IO.Path.GetFileNameWithoutExtension(file).Split('_');
                string label = parts.Length >= 3 ? $"{parts[1]}  {parts[2].Replace('-', ':')}" : System.IO.Path.GetFileName(file);
                JournalFileBox.Items.Add(new ComboBoxItem { Content = file == current ? Tf("Ce lancement ({0})", label) : label, Tag = file });
            }
            JournalFileBox.SelectedIndex = 0;
        }

        JournalFileBox.SelectionChanged += (_, _) => ShowText();
        Action changed = () => Dispatcher.BeginInvoke(() => { if (Selected() == EventJournal.CurrentFile) ShowText(); });
        EventJournal.Changed += changed;
        Unloaded += (_, _) => EventJournal.Changed -= changed;
        JournalPage.IsVisibleChanged += (_, _) => { if (JournalPage.IsVisible) ShowFiles(); };
        CopyJournalButton.Click += (_, _) =>
        {
            // Le presse-papiers peut être verrouillé un instant par un autre programme.
            try { System.Windows.Clipboard.SetText(JournalText.Text); }
            catch (System.Runtime.InteropServices.ExternalException) { }
        };
        OpenJournalButton.Click += (_, _) =>
        {
            System.IO.Directory.CreateDirectory(EventJournal.Directory);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(EventJournal.Directory) { UseShellExecute = true });
        };
        ShowFiles();
    }

    // ---- Association des boutons : clavier, souris, macros et lancements. ----

    private void SetUpMappingPage()
    {
        ushort vendor = controller.HardwareVendorId, product = controller.HardwareProductId;
        bool wireless = controller.IsWireless;
        if (!Customizable && !Xbox)
        {
            MappingStatusText.Text = Tr("Disponible uniquement sur DualShock 4 et DualSense.");
            return;
        }
        bool dualSense = ControllerLedService.IsDualSense(vendor, product);
        Dictionary<string, ButtonAction> actions = ButtonMappingService.Load(vendor, product, wireless);

        MappingContent.Visibility = Visibility.Visible;

        // La manette elle-même, comme dans « Lectures de la manette ».
        LayeredControllerDiagram diagram = LayeredControllerDiagram.TryCreate(Xbox ? "Xbox Series S/X" : dualSense ? "DualSense" : "DualShock 4")!;
        System.Windows.Media.RenderOptions.SetBitmapScalingMode(diagram.Root, System.Windows.Media.BitmapScalingMode.HighQuality);
        if (dualSense) diagram.Root.Margin = new Thickness(-190, -30, -195, -25); // bords vides de l'image
        MappingDiagramHost.Child = diagram.Root;

        string[] buttons = ButtonMappingService.Buttons
            .Where(button => Xbox ? button is not ("PS" or "Touchpad" or "Mic") : button != "Mic" || dualSense).ToArray();
        string Label(string button) => Xbox ? XboxLabel(button) : ButtonLabel(button, dualSense);

        string? selected = null, hovered = null;
        uint pressed = 0;
        // Action affichée dans l'éditeur : enregistrée seulement une fois complète (touche tapée, programme choisi).
        ButtonAction editing = new(ButtonActionType.None);
        var choices = new Dictionary<ButtonActionType, Button>();

        // Appuyé : pleine lumière ; puis bouton choisi, survolé, déjà associé.
        void Paint()
        {
            foreach (string button in buttons)
                diagram.SetGlow(CatalogId(button),
                    (pressed & (1u << Array.IndexOf(ButtonMappingService.Buttons, button))) != 0 ? 1
                    : button == selected ? 0.85
                    : button == hovered ? 0.6
                    : actions.ContainsKey(button) ? 0.4 : 0);
        }

        void ShowEditor()
        {
            if (selected == null) return;
            MappingHint.Visibility = Visibility.Collapsed;
            MappingEditor.Visibility = Visibility.Visible;
            MappingButtonText.Text = Label(selected);
            ButtonAction? saved = actions.GetValueOrDefault(selected);
            MappingActionText.Text = saved == null ? Tr("Aucune action") : ActionName(saved);
            MappingActionText.ToolTip = saved?.Type == ButtonActionType.Launch ? saved.Value : null;
            RemoveActionButton.Visibility = saved != null ? Visibility.Visible : Visibility.Hidden;
            foreach ((ButtonActionType type, Button choice) in choices)
                choice.SetResourceReference(StyleProperty, type == editing.Type ? "AppPrimaryButtonStyle" : typeof(Button));
            bool keys = editing.Type is ButtonActionType.Keys or ButtonActionType.Macro;
            MappingKeysRow.Visibility = keys ? Visibility.Visible : Visibility.Collapsed;
            ClearKeysButton.Visibility = editing is { Type: ButtonActionType.Macro, Value.Length: > 0 } ? Visibility.Visible : Visibility.Collapsed;
            MappingKeysBox.Text = editing.Value.Length > 0 && keys ? KeysName(editing.Value)
                : Tr(editing.Type == ButtonActionType.Macro ? "Tapez les touches dans l’ordre…" : "Tapez la touche ou le raccourci…");
        }

        void ShowMapped()
        {
            MappedButtonsPanel.Children.Clear();
            foreach (string button in buttons.Where(actions.ContainsKey))
            {
                string text = $"{Label(button)} : {ActionName(actions[button])}";
                Button chip = new()
                {
                    Content = new TextBlock { Text = text, MaxWidth = 130, TextTrimming = TextTrimming.CharacterEllipsis },
                    ToolTip = text,
                    Padding = new Thickness(11, 4, 11, 4),
                    Margin = new Thickness(0, 0, 6, 6)
                };
                chip.Click += (_, _) => Select(button);
                MappedButtonsPanel.Children.Add(chip);
            }
            NoMappingText.Visibility = MappedButtonsPanel.Children.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        void Select(string button)
        {
            selected = button;
            editing = actions.GetValueOrDefault(button) ?? new(ButtonActionType.None);
            ShowEditor();
            Paint();
        }

        // Enregistre l'action affichée (« Aucune » ou vide : association retirée).
        void Store()
        {
            bool complete = editing.Value.Length > 0 || editing.Type is not (ButtonActionType.None or ButtonActionType.Keys or ButtonActionType.Macro or ButtonActionType.Launch);
            if (complete) actions[selected!] = editing; else actions.Remove(selected!);
            ButtonMappingService.Save(vendor, product, wireless, actions);
            MotionDevice.ReloadMappings(controller);
            ShowEditor();
            ShowMapped();
            Paint();
        }

        void Choose(ButtonActionType type)
        {
            ButtonAction? saved = actions.GetValueOrDefault(selected!);
            if (type is ButtonActionType.Keys or ButtonActionType.Macro)
            {
                // Prêt à taper tout de suite ; l'ancienne action reste tant que rien n'est tapé.
                editing = saved?.Type == type ? saved : new(type);
                ShowEditor();
                MappingKeysBox.Focus();
                return;
            }
            string value = "";
            if (type == ButtonActionType.Launch)
            {
                Microsoft.Win32.OpenFileDialog dialog = new() { Filter = "Programmes (*.exe;*.lnk)|*.exe;*.lnk" };
                if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
                value = dialog.FileName;
            }
            editing = new(type, value);
            Store();
        }

        foreach ((ButtonActionType type, string name, System.Windows.Controls.Panel panel) in new[]
                 {
                     (ButtonActionType.Keys, "Touche ou raccourci", (System.Windows.Controls.Panel)KeyboardActions),
                     (ButtonActionType.Macro, "Macro (suite de touches)", KeyboardActions),
                     (ButtonActionType.MouseLeft, "Clic gauche", MouseActions),
                     (ButtonActionType.MouseRight, "Clic droit", MouseActions),
                     (ButtonActionType.MouseMiddle, "Clic molette", MouseActions),
                     (ButtonActionType.WheelUp, "Molette vers le haut", MouseActions),
                     (ButtonActionType.WheelDown, "Molette vers le bas", MouseActions),
                     (ButtonActionType.Launch, "Lancer un programme", ProgramActions)
                 })
        {
            Button choice = choices[type] = new() { Content = Tr(name), Padding = new Thickness(13, 6, 13, 6), Margin = new Thickness(0, 0, 8, 8) };
            choice.Click += (_, _) => Choose(type);
            panel.Children.Add(choice);
        }
        RemoveActionButton.Click += (_, _) => { editing = new(ButtonActionType.None); Store(); };
        ClearKeysButton.Click += (_, _) => { editing = editing with { Value = "" }; Store(); MappingKeysBox.Focus(); };
        MappingKeysBox.PreviewKeyDown += (_, e) =>
        {
            e.Handled = true;
            if (TypedChord(e) is not { } typed) return;
            editing = editing with { Value = editing.Type == ButtonActionType.Macro && editing.Value.Length > 0 ? editing.Value + "," + typed : typed };
            Store();
        };

        foreach (string button in buttons)
        {
            // Zone de clic transparente, élargie pour les petits boutons (Create, Options, micro).
            Rect bounds = diagram.Bounds(CatalogId(button));
            bounds.Inflate(Math.Max(0, (48 - bounds.Width) / 2), Math.Max(0, (48 - bounds.Height) / 2));
            System.Windows.Shapes.Rectangle zone = new()
            {
                Width = bounds.Width,
                Height = bounds.Height,
                Fill = Brushes.Transparent,
                Cursor = System.Windows.Input.Cursors.Hand,
                ToolTip = Label(button)
            };
            Canvas.SetLeft(zone, bounds.X);
            Canvas.SetTop(zone, bounds.Y);
            diagram.Root.Children.Add(zone);
            zone.MouseEnter += (_, _) => { hovered = button; Paint(); };
            zone.MouseLeave += (_, _) => { if (hovered == button) hovered = null; Paint(); };
            zone.MouseLeftButtonUp += (_, _) => Select(button);
        }

        ShowMapped();
        Paint();

        // Les boutons enfoncés sur la manette s'allument ; fenêtre active, le premier enfoncé est choisi.
        System.Windows.Threading.DispatcherTimer live = new() { Interval = TimeSpan.FromMilliseconds(33) };
        live.Tick += (_, _) =>
        {
            if (!MappingPage.IsVisible) return;
            bool active = Window.GetWindow(this)?.IsActive == true;
            if (active) ButtonMappingService.Pause();
            uint now = MotionDevice.Current(controller)?.Latest?.Buttons ?? 0;
            if (now == pressed) return;
            uint added = now & ~pressed;
            pressed = now;
            string? first = buttons.FirstOrDefault(button => (added & (1u << Array.IndexOf(ButtonMappingService.Buttons, button))) != 0);
            if (active && first != null) Select(first);
            else Paint();
        };
        live.Start();
        Unloaded += (_, _) => live.Stop();
    }

    private static string ActionName(ButtonAction action) => action.Type switch
    {
        ButtonActionType.Keys => KeysName(action.Value),
        ButtonActionType.Macro => Tf("Macro : {0}", KeysName(action.Value)),
        ButtonActionType.Launch => System.IO.Path.GetFileNameWithoutExtension(action.Value),
        ButtonActionType.MouseLeft => Tr("Clic gauche"),
        ButtonActionType.MouseRight => Tr("Clic droit"),
        ButtonActionType.MouseMiddle => Tr("Clic molette"),
        ButtonActionType.WheelUp => Tr("Molette vers le haut"),
        ButtonActionType.WheelDown => Tr("Molette vers le bas"),
        _ => Tr("Aucune action")
    };

    private static string CatalogId(string button) => button switch
    {
        "Cross" => "FaceBottom", "Circle" => "FaceRight", "Square" => "FaceLeft", "Triangle" => "FaceTop",
        "Up" => "DpadUp", "Down" => "DpadDown", "Left" => "DpadLeft", "Right" => "DpadRight",
        "L1" => "LeftShoulder", "R1" => "RightShoulder", "L2" => "LeftTrigger", "R2" => "RightTrigger",
        "L3" => "LeftStick", "R3" => "RightStick", "Create" => "MenuLeft", "Options" => "MenuRight",
        "PS" => "Home", "Mic" => "Microphone",
        _ => button
    };

    private static string XboxLabel(string button) => button switch
    {
        "Cross" => "A", "Circle" => "B", "Square" => "X", "Triangle" => "Y",
        "Up" => "↑", "Down" => "↓", "Left" => "←", "Right" => "→",
        "L1" => "LB", "R1" => "RB", "L2" => "LT", "R2" => "RT", "L3" => "LS", "R3" => "RS",
        "Create" => "View", "Options" => "Menu",
        _ => button
    };

    private static string ButtonLabel(string button, bool dualSense) => button switch
    {
        "Cross" => "✕", "Circle" => "○", "Square" => "□", "Triangle" => "△",
        "Up" => "↑", "Down" => "↓", "Left" => "←", "Right" => "→",
        "Create" => dualSense ? "Create" : "Share",
        "Touchpad" => Tr("Appui sur le pavé"),
        "Mic" => Tr("Micro"),
        _ => button
    };

    // Touche tapée avec ses modificateurs, « 17+67 » ; un modificateur seul attend la touche suivante.
    private static string? TypedChord(System.Windows.Input.KeyEventArgs e)
    {
        System.Windows.Input.Key key = e.Key == System.Windows.Input.Key.System ? e.SystemKey : e.Key;
        if (key is System.Windows.Input.Key.LeftCtrl or System.Windows.Input.Key.RightCtrl or System.Windows.Input.Key.LeftShift
            or System.Windows.Input.Key.RightShift or System.Windows.Input.Key.LeftAlt or System.Windows.Input.Key.RightAlt
            or System.Windows.Input.Key.LWin or System.Windows.Input.Key.RWin) return null;
        List<int> chord = [];
        System.Windows.Input.ModifierKeys modifiers = System.Windows.Input.Keyboard.Modifiers;
        if (modifiers.HasFlag(System.Windows.Input.ModifierKeys.Control)) chord.Add(0x11);
        if (modifiers.HasFlag(System.Windows.Input.ModifierKeys.Shift)) chord.Add(0x10);
        if (modifiers.HasFlag(System.Windows.Input.ModifierKeys.Alt)) chord.Add(0x12);
        chord.Add(System.Windows.Input.KeyInterop.VirtualKeyFromKey(key));
        return string.Join("+", chord);
    }

    private static string KeysName(string value) => string.Join($"  {Tr("puis")}  ", ButtonMappingService.Chords(value).Select(ChordName));

    private static string ChordName(ushort[] chord) => string.Join(" + ", chord.Select(code => code switch
    {
        0x11 => "Ctrl", 0x10 => Tr("Maj"), 0x12 => "Alt",
        0x08 => Tr("Retour arrière"), 0x09 => "Tab", 0x0D => Tr("Entrée"), 0x1B => Tr("Échap"), 0x20 => Tr("Espace"),
        0x21 => Tr("Page préc."), 0x22 => Tr("Page suiv."), 0x23 => Tr("Fin"), 0x24 => Tr("Début"),
        0x25 => Tr("Gauche"), 0x26 => Tr("Haut"), 0x27 => Tr("Droite"), 0x28 => Tr("Bas"),
        0x2D => Tr("Inser"), 0x2E => Tr("Suppr"),
        _ => KeyName(code)
    }));

    // Autres touches : nom donné par Windows selon le clavier (« A », « ; ») ; à défaut, le nom technique.
    private static string KeyName(ushort code)
    {
        System.Text.StringBuilder name = new(64);
        int length = GetKeyNameText((int)(MapVirtualKey(code, 0) << 16), name, name.Capacity);
        if (length <= 0) return System.Windows.Input.KeyInterop.KeyFromVirtualKey(code).ToString();
        string text = name.ToString();
        return char.ToUpper(text[0]) + text[1..].ToLower();
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int GetKeyNameText(int scan, System.Text.StringBuilder name, int size);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint MapVirtualKey(uint code, uint type);

    // ---- Pavé tactile et gyroscope : vers la souris de Windows. ----

    private void SetUpMotionPages()
    {
        ushort vendor = controller.HardwareVendorId, product = controller.HardwareProductId;
        bool wireless = controller.IsWireless;
        if (!Customizable)
        {
            TouchControls.IsEnabled = GyroControls.IsEnabled = false;
            TouchStatusText.Text = GyroStatusText.Text = Tr("Disponible uniquement sur DualShock 4 et DualSense.");
            return;
        }

        MotionSettings motion = MotionSettingsService.Load(vendor, product, wireless);
        TouchMouseBox.IsChecked = motion.TouchMouse;
        TouchSpeedSlider.Value = Math.Clamp(motion.TouchSpeed, 10, 150);
        TapBox.IsChecked = motion.Tap;
        ScrollBox.IsChecked = motion.Scroll;
        GyroModeBox.SelectedIndex = Math.Clamp(motion.GyroMode, 0, 4);
        GyroSpeedSlider.Value = Math.Clamp(motion.GyroSpeed, 10, 150);
        GyroInvertBox.IsChecked = motion.GyroInvertY;

        MotionDevice? device = MotionDevice.Update(controller, motion, preview: true);
        System.Windows.Threading.DispatcherTimer save = new() { Interval = TimeSpan.FromMilliseconds(400) };
        bool dirty = false;
        void Write() { save.Stop(); dirty = false; MotionSettingsService.Save(vendor, product, wireless, motion); }
        save.Tick += (_, _) => Write();
        void Changed()
        {
            motion = new MotionSettings(
                TouchMouse: TouchMouseBox.IsChecked == true, TouchSpeed: TouchSpeedSlider.Value,
                Tap: TapBox.IsChecked == true, Scroll: ScrollBox.IsChecked == true,
                GyroMode: GyroModeBox.SelectedIndex, GyroSpeed: GyroSpeedSlider.Value,
                GyroInvertY: GyroInvertBox.IsChecked == true);
            device = MotionDevice.Update(controller, motion, preview: true);
            dirty = true;
            save.Stop();
            save.Start();
        }

        foreach (System.Windows.Controls.CheckBox box in new[] { TouchMouseBox, TapBox, ScrollBox, GyroInvertBox })
        {
            box.Checked += (_, _) => Changed();
            box.Unchecked += (_, _) => Changed();
        }
        TouchSpeedSlider.ValueChanged += (_, _) => Changed();
        GyroSpeedSlider.ValueChanged += (_, _) => Changed();
        GyroModeBox.SelectionChanged += (_, _) => Changed();

        System.Windows.Threading.DispatcherTimer show = new() { Interval = PageMotion.LiveInterval };
        show.Tick += (_, _) =>
        {
            if (!TouchPage.IsVisible && !GyroPage.IsVisible) return;
            MotionSample? sample = device?.Latest;
            string waiting = sample == null ? Tr("Aucune donnée reçue de la manette.") : "";
            TouchStatusText.Text = GyroStatusText.Text = waiting;
            ShowFinger(FingerOne, sample?.First);
            ShowFinger(FingerTwo, sample?.Second);
            GyroValuesText.Text = sample is { } s
                ? Tf("Rotation : horizontale {0}°/s, verticale {1}°/s", s.Yaw.ToString("0"), s.Pitch.ToString("0")) : "—";
        };
        show.Start();
        Unloaded += (_, _) =>
        {
            show.Stop();
            if (dirty) Write();
            // La page fermée, la lecture ne continue que si une fonction souris est activée.
            MotionDevice.Update(controller, motion, preview: false);
        };
    }

    private void ShowFinger(System.Windows.Shapes.Ellipse dot, Finger? finger)
    {
        dot.Visibility = finger is { Down: true } ? Visibility.Visible : Visibility.Collapsed;
        if (finger is not { Down: true } f) return;
        // Pavé : 1920 × 1080 (DualSense), 1920 × 943 (DualShock 4).
        double height = ControllerLedService.IsDualSense(controller.HardwareVendorId, controller.HardwareProductId) ? 1080 : 943;
        Canvas.SetLeft(dot, Math.Clamp(f.X / 1920.0, 0, 1) * TouchCanvas.Width - dot.Width / 2);
        Canvas.SetTop(dot, Math.Clamp(f.Y / height, 0, 1) * TouchCanvas.Height - dot.Height / 2);
    }

    // ---- Fréquence : uniquement avec HIDUSBF déjà installé par l'utilisateur, en USB. ----

    private void SetUpRatePage()
    {
        ushort vendor = controller.HardwareVendorId, product = controller.HardwareProductId;
        bool? highSpeed = PollingRateService.IsHighSpeed(vendor, product);
        bool rateAllowed = PersonalizationSupport.CanSetRate(vendor, product, controller.IsWireless);
        string? instance = highSpeed == null || !rateAllowed
            ? null : PollingRateService.FindFilteredInstance(vendor, product);

        foreach ((int hz, int interval) in PollingRateService.Choices(highSpeed ?? false))
            RateBox.Items.Add(new ComboBoxItem { Content = $"{hz} Hz", Tag = interval });

        int? current = instance == null ? null : PollingRateService.CurrentInterval(instance);
        RateBox.SelectedItem = RateBox.Items.OfType<ComboBoxItem>().FirstOrDefault(item => Equals(item.Tag, current));

        DriverStatusText.Text =
            controller.IsWireless ? Tr("La fréquence ne se règle qu’en USB.")
            : highSpeed == null ? Tr("La fréquence de cette manette ne peut pas être réglée (DualShock 4 et DualSense uniquement).")
            : instance == null ? Tr("HIDUSBF n’est pas actif pour cette manette. Installez-le depuis sa page officielle, cochez la manette, puis revenez ici.")
            : Tr("HIDUSBF est actif pour cette manette.");
        RateControls.IsEnabled = ApplyRateButton.IsEnabled = instance != null;
        ResetRateButton.IsEnabled = instance != null && PollingRateService.HasBackups();
        ResetAllRateButton.IsEnabled = PollingRateService.HasBackups();

        DriverPageButton.Visibility = instance == null ? Visibility.Visible : Visibility.Collapsed;
        if (rateAllowed && Xbox)
            DriverStatusText.Text += Environment.NewLine + Tr("Manette Xbox : réglage à l’essai. Windows transmet environ 125 mises à jour par seconde sans HIDUSBF ; bougez un stick pour mesurer.");
        if (!rateAllowed)
        {
            // Réglage de fréquence masqué ; la réinitialisation reste possible s'il y a une sauvegarde.
            DriverStatusText.Visibility = DriverPageButton.Visibility = RateControls.Visibility =
                ApplyRateButton.Visibility = ResetRateButton.Visibility = Visibility.Collapsed;
            if (!PollingRateService.HasBackups()) ResetAllRateButton.Visibility = Visibility.Collapsed;
            DriverStatusText.Visibility = Visibility.Visible;
            DriverStatusText.Text = Xbox
                ? Tr("Mesure Xbox : bougez un stick sans arrêt. Windows transmet environ 125 mises à jour par seconde sur ce pilote. Le changement de fréquence n’est pas encore disponible sur cette manette.")
                : Tr("Le changement de fréquence n’est proposé que pour la DualSense en USB.");
        }
        DriverPageButton.Click += (_, _) => System.Diagnostics.Process.Start(
            new System.Diagnostics.ProcessStartInfo(PollingRateService.DriverPage) { UseShellExecute = true });

        ApplyRateButton.Click += (_, _) =>
        {
            if (instance == null || RateBox.SelectedItem is not ComboBoxItem { Tag: int interval }) return;
            DeleteWarningWindow warning = DeleteWarningWindow.ForDriver(Tr(
                "InputOS va changer un réglage du pilote HIDUSBF (pilote noyau) avec les droits administrateur, puis redémarrer la manette. En cas de problème, elle peut rester inutilisable jusqu’à la réinitialisation. Conseil : créez d’abord un point de restauration Windows."));
            warning.Owner = Window.GetWindow(this);
            if (warning.ShowDialog() == true)
                RunRateCommand(PollingRateService.SetArgument, instance, interval.ToString());
        };
        ResetRateButton.Click += (_, _) => { if (instance != null) RunRateCommand(PollingRateService.ResetArgument, instance); };
        ResetAllRateButton.Click += (_, _) => RunRateCommand(PollingRateService.ResetArgument);
    }

    private async void RunRateCommand(params string[] arguments)
    {
        Window owner = Window.GetWindow(this)!;
        RatePage.IsEnabled = false;
        DriverStatusText.Text = Tr("Application en cours, la manette redémarre…");
        int result = await Task.Run(() => PollingRateService.RunElevated(arguments));
        EventJournal.Add(result switch
        {
            0 => "Fréquence : changement ou réinitialisation effectué.",
            2 => "Fréquence : réglage d’origine remis automatiquement.",
            _ => "Fréquence : aucune modification (refus ou échec)."
        });
        MessageBox.Show(owner, Tr(result switch
        {
            0 => "Terminé. La manette a redémarré ; vérifiez la fréquence mesurée.",
            2 => "La manette ne répondait plus : le réglage d’origine a été remis.",
            _ => "Rien n’a été fait : accord administrateur refusé ou opération impossible."
        }), "InputOS", MessageBoxButton.OK, result == 0 ? MessageBoxImage.Information : MessageBoxImage.Warning);
        // La manette a pu redémarrer : revenir à l'accueil pour la détecter à nouveau.
        BackRequested?.Invoke();
    }

    // ---- Labo des gâchettes : vibrations et gâchettes adaptatives, toujours remises au repos en partant. ----

    private bool rumbling;

    private void SetUpVibrationPage()
    {
        if (Xbox)
        {
            SetUpXboxVibration();
            return;
        }
        if (!LedSupported)
        {
            VibrationControls.IsEnabled = TriggerControls.IsEnabled = false;
            ShowVibrationStatus(Tr("Les vibrations de cette manette ne peuvent pas être réglées (DualShock 4 et DualSense uniquement)."));
            return;
        }
        if (ControllerLedService.IsDualSense(controller.HardwareVendorId, controller.HardwareProductId))
            SetUpTriggerCards();
        else
        {
            TriggerControls.Visibility = Visibility.Collapsed;
            TriggerStatusText.Text = Tr("Les gâchettes adaptatives n’existent que sur la DualSense.");
            TriggerStatusText.Visibility = Visibility.Visible;
        }

        RestoreAndSaveVibration();

        RumbleButton.Click += async (_, _) =>
        {
            RumbleButton.IsEnabled = false;
            rumbling = true;
            // Essai court : 1,5 s puis arrêt systématique.
            if (await SendVibration(new LedCommand(Motors: (Percent(LeftMotorSlider), Percent(RightMotorSlider)))))
                await Task.Delay(1500);
            await SendVibration(new LedCommand(Motors: (0, 0)));
            rumbling = false;
            RumbleButton.IsEnabled = true;
        };

        // L'essai de vibration s'arrête si la fenêtre est masquée ou la page fermée.
        IsVisibleChanged += (_, _) => { if (!IsVisible) ReleaseVibration(); };
        System.Windows.ExitEventHandler onExit = (_, _) => ReleaseVibration(wait: true);
        System.Windows.Application.Current.Exit += onExit;
        Unloaded += (_, _) =>
        {
            System.Windows.Application.Current.Exit -= onExit;
            ReleaseVibration();
        };
    }

    // Manette Xbox : les deux moteurs et les deux moteurs de gâchettes, par l'API Windows.
    private Slider? leftTriggerMotor, rightTriggerMotor;

    private void SetUpXboxVibration()
    {
        Slider AddMotor(string label)
        {
            int at = VibrationControls.Children.IndexOf(RumbleButton);
            VibrationControls.Children.Insert(at, new TextBlock { Text = Tr(label), Margin = new Thickness(0, 8, 0, 4) });
            Slider slider = new() { Minimum = 0, Maximum = 100, Value = 50 };
            VibrationControls.Children.Insert(at + 1, slider);
            return slider;
        }
        leftTriggerMotor = AddMotor("Moteur de la gâchette gauche");
        rightTriggerMotor = AddMotor("Moteur de la gâchette droite");
        RestoreAndSaveVibration();

        Windows.Gaming.Input.Gamepad? gamepad = null;
        void Rest()
        {
            if (gamepad != null) gamepad.Vibration = default;
        }

        RumbleButton.Click += async (_, _) =>
        {
            gamepad = Windows.Gaming.Input.Gamepad.FromGameController(controller);
            if (gamepad == null)
            {
                ShowVibrationStatus(Tr("Windows ne permet pas de faire vibrer cette manette."));
                return;
            }
            RumbleButton.IsEnabled = false;
            gamepad.Vibration = new Windows.Gaming.Input.GamepadVibration
            {
                LeftMotor = LeftMotorSlider.Value / 100, RightMotor = RightMotorSlider.Value / 100,
                LeftTrigger = leftTriggerMotor.Value / 100, RightTrigger = rightTriggerMotor.Value / 100
            };
            // Essai court : 1,5 s puis arrêt systématique.
            await Task.Delay(1500);
            Rest();
            RumbleButton.IsEnabled = true;
        };

        IsVisibleChanged += (_, _) => { if (!IsVisible) Rest(); };
        System.Windows.ExitEventHandler onExit = (_, _) => Rest();
        System.Windows.Application.Current.Exit += onExit;
        Unloaded += (_, _) => { System.Windows.Application.Current.Exit -= onExit; Rest(); };
    }

    // Moteurs et gâchettes : valeurs rechargées à l'ouverture, enregistrées à chaque changement.
    private void RestoreAndSaveVibration()
    {
        ushort vendor = controller.HardwareVendorId, product = controller.HardwareProductId;
        bool wireless = controller.IsWireless;
        VibrationSettings saved = VibrationSettingsService.Load(vendor, product, wireless);

        static void Restore(TriggerCard? card, TriggerChoice? choice)
        {
            if (card == null || choice == null) return;
            card.Start.Value = Math.Clamp(choice.Start, 0, 100);
            card.Force.Value = Math.Clamp(choice.Force, 0, 100);
            card.Speed.Value = Math.Clamp(choice.Speed, 5, 100);
            card.Effect.SelectedIndex = Math.Clamp(choice.Effect, 0, 3);
        }

        LeftMotorSlider.Value = Math.Clamp(saved.LeftMotor, 0, 100);
        if (leftTriggerMotor != null) leftTriggerMotor.Value = Math.Clamp(saved.LeftTriggerMotor, 0, 100);
        if (rightTriggerMotor != null) rightTriggerMotor.Value = Math.Clamp(saved.RightTriggerMotor, 0, 100);
        RightMotorSlider.Value = Math.Clamp(saved.RightMotor, 0, 100);
        Restore(leftCard, saved.Left);
        Restore(rightCard, saved.Right);

        static TriggerChoice? Read(TriggerCard? card) => card == null
            ? null : new TriggerChoice(card.Effect.SelectedIndex, card.Start.Value, card.Force.Value, card.Speed.Value);

        System.Windows.Threading.DispatcherTimer delay = new() { Interval = TimeSpan.FromMilliseconds(400) };
        bool dirty = false;
        void Write()
        {
            delay.Stop();
            dirty = false;
            VibrationSettingsService.Save(vendor, product, wireless, new VibrationSettings(
                LeftMotor: LeftMotorSlider.Value, RightMotor: RightMotorSlider.Value,
                Left: Read(leftCard) ?? saved.Left, Right: Read(rightCard) ?? saved.Right,
                LeftTriggerMotor: leftTriggerMotor?.Value ?? saved.LeftTriggerMotor,
                RightTriggerMotor: rightTriggerMotor?.Value ?? saved.RightTriggerMotor));
        }
        void Changed() { dirty = true; delay.Stop(); delay.Start(); }

        delay.Tick += (_, _) => Write();
        LeftMotorSlider.ValueChanged += (_, _) => Changed();
        if (leftTriggerMotor != null) leftTriggerMotor.ValueChanged += (_, _) => Changed();
        if (rightTriggerMotor != null) rightTriggerMotor.ValueChanged += (_, _) => Changed();
        RightMotorSlider.ValueChanged += (_, _) => Changed();
        foreach (TriggerCard? card in new[] { leftCard, rightCard })
        {
            if (card == null) continue;
            card.Effect.SelectionChanged += (_, _) => Changed();
            card.Start.ValueChanged += (_, _) => Changed();
            card.Force.ValueChanged += (_, _) => Changed();
            card.Speed.ValueChanged += (_, _) => Changed();
        }
        Unloaded += (_, _) => { if (dirty) Write(); };
    }

    private static byte Percent(Slider slider) => (byte)Math.Round(slider.Value / 100 * 255);

    // Une case par gâchette : jauge analogique en direct et réglages indépendants.
    private sealed record TriggerCard(ComboBox Effect, Slider Start, Slider Force, Slider Speed, Border Gauge, TextBlock Value);

    private TriggerCard? leftCard, rightCard;

    private bool AnyTriggerEffect => leftCard?.Effect.SelectedIndex > 0 || rightCard?.Effect.SelectedIndex > 0;

    private void SetUpTriggerCards()
    {
        leftCard = BuildTriggerCard("LeftTrigger", "L2", new Thickness(0, 0, 5, 0));
        rightCard = BuildTriggerCard("RightTrigger", "R2", new Thickness(5, 0, 0, 0));

        // Axes des gâchettes Sony (voir DualSenseProfileService) : L2 = 3, R2 = 4.
        double[] axes = new double[controller.AxisCount];
        bool[] buttons = new bool[controller.ButtonCount];
        var switches = new GameControllerSwitchPosition[controller.SwitchCount];
        System.Windows.Threading.DispatcherTimer timer = new() { Interval = PageMotion.LiveInterval };
        timer.Tick += (_, _) =>
        {
            if (!TriggerPage.IsVisible || axes.Length < 5) return;
            controller.GetCurrentReading(buttons, switches, axes);
            ShowTrigger(leftCard, axes[3]);
            ShowTrigger(rightCard, axes[4]);
        };
        timer.Start();
        Unloaded += (_, _) => timer.Stop();
    }

    private static void ShowTrigger(TriggerCard card, double value)
    {
        value = Math.Clamp(value, 0, 1);
        card.Gauge.Height = value * 56;
        card.Value.Text = value.ToString("0.000");
    }

    private TriggerCard BuildTriggerCard(string id, string name, Thickness margin)
    {
        // Case comme dans « Lectures de la manette » : icône, jauge qui monte depuis le bas.
        Border gauge = new()
        {
            Height = 0,
            VerticalAlignment = VerticalAlignment.Bottom,
            CornerRadius = new CornerRadius(0, 0, 13, 13),
            Background = (System.Windows.Media.Brush)FindResource("AppAccentGaugeBrush")
        };
        FrameworkElement icon = ControllerButtonIconService.Create(id, "DualSense", name);
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        icon.VerticalAlignment = VerticalAlignment.Center;
        icon.LayoutTransform = new System.Windows.Media.ScaleTransform(1.4, 1.4);
        Grid layers = new();
        layers.Children.Add(gauge);
        layers.Children.Add(icon);
        Border tile = new()
        {
            Width = 58,
            Height = 58,
            CornerRadius = new CornerRadius(14),
            BorderThickness = new Thickness(1),
            BorderBrush = (Brush)FindResource("AppBorderBrush"),
            Background = (Brush)FindResource("AppCardBrush"),
            Child = layers
        };
        System.Windows.Documents.TextElement.SetForeground(tile, (Brush)FindResource("AppForegroundBrush"));
        TextBlock value = new() { Text = 0.0.ToString("0.000"), FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 8) };

        ComboBox effect = new();
        foreach (string label in new[] { "Désactivées", "Résistance", "Cran (arme)", "Vibration" })
            effect.Items.Add(new ComboBoxItem { Content = Tr(label) });
        effect.SelectedIndex = 0;

        StackPanel content = new();
        content.Children.Add(tile);
        content.Children.Add(value);
        content.Children.Add(effect);

        Slider AddSlider(string label, double minimum, double initial, StackPanel into)
        {
            into.Children.Add(new TextBlock { Text = Tr(label), Margin = new Thickness(0, 8, 0, 2) });
            Slider slider = new() { Minimum = minimum, Maximum = 100, Value = initial };
            slider.ValueChanged += (_, _) => PushTriggers();
            into.Children.Add(slider);
            return slider;
        }

        Slider start = AddSlider("Début de l’effet", 0, 30, content);
        Slider force = AddSlider("Force", 0, 50, content);
        StackPanel speedPanel = new() { Visibility = Visibility.Collapsed };
        Slider speed = AddSlider("Vitesse de la vibration", 5, 30, speedPanel);
        content.Children.Add(speedPanel);

        effect.SelectionChanged += (_, _) =>
        {
            speedPanel.Visibility = effect.SelectedIndex == 3 ? Visibility.Visible : Visibility.Collapsed;
            PushTriggers();
        };

        TriggerCards.Children.Add(new Border
        {
            Margin = margin,
            Padding = new Thickness(18, 16, 18, 14),
            CornerRadius = new CornerRadius(18),
            BorderThickness = new Thickness(1),
            BorderBrush = (Brush)FindResource("AppBorderBrush"),
            Background = (Brush)FindResource("AppWellBrush"),
            VerticalAlignment = VerticalAlignment.Top,
            Child = content
        });
        return new TriggerCard(effect, start, force, speed, gauge, value);
    }

    // Effet appliqué par le moteur d'arrière-plan : il reste actif tant qu'InputOS tourne.
    private void PushTriggers()
    {
        if (ControllerEffects.Get(controller) is { } effects)
            effects.ApplyTriggers(VibrationSettingsService.Effect(Choice(leftCard)), VibrationSettingsService.Effect(Choice(rightCard)));
    }

    private static TriggerChoice? Choice(TriggerCard? card) => card == null
        ? null : new TriggerChoice(card.Effect.SelectedIndex, card.Start.Value, card.Force.Value, card.Speed.Value);

    // Arrête les moteurs si un essai est en cours.
    private void ReleaseVibration(bool wait = false)
    {
        if (!rumbling) return;
        LedCommand rest = new(Motors: ((byte)0, (byte)0));
        if (wait)
            ControllerLedService.TrySend(controller.HardwareVendorId, controller.HardwareProductId,
                controller.NonRoamableId, controller.IsWireless, rest);
        else
            _ = SendVibration(rest);
    }

    private async Task<bool> SendVibration(LedCommand command)
    {
        ushort vendor = controller.HardwareVendorId, product = controller.HardwareProductId;
        string identity = controller.NonRoamableId;
        bool wireless = controller.IsWireless;
        bool sent = await Task.Run(() => ControllerLedService.TrySend(vendor, product, identity, wireless, command));
        if (sent) VibrationStatusText.Visibility = TriggerStatusText.Visibility = Visibility.Collapsed;
        else ShowVibrationStatus(Tr("Envoi impossible : vérifiez que la manette est connectée, ou fermez le logiciel qui la contrôle."));
        return sent;
    }

    private void ShowVibrationStatus(string text)
    {
        VibrationStatusText.Text = TriggerStatusText.Text = text;
        VibrationStatusText.Visibility = TriggerStatusText.Visibility = Visibility.Visible;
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
        foreach (string page in new[] { "PlannedPage", "TestPage", "LightPage", "TriggerPage", "RumblePage", "SticksPage", "RatePage", "TouchPage", "GyroPage", "MappingPage", "JournalPage" })
            ((FrameworkElement)FindName(page)).Visibility = page == selected.Page ? Visibility.Visible : Visibility.Collapsed;

        PreviewBanner.Visibility = selected.Page is "RatePage" or "SticksPage" or "TouchPage" or "GyroPage" or "MappingPage" or "JournalPage" || Xbox && selected.Page == "RumblePage" || selected.Page is "LightPage" or "TriggerPage" or "RumblePage" && LedSupported
            ? Visibility.Collapsed : Visibility.Visible;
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
        {
            button.Tag = entry == selected ? "Ouverte" : null;
            if (entry == selected) button.BringIntoView();
        }

        PageMotion.Enter(selected.Page == "TestPage" ? TestPage : PageScroller);
    }

    // Testeur existant affiché dans la page ; arrêté (lecteur et minuterie) quand on quitte la personnalisation.
    private TesterWindow? tester;

    private void ShowTester()
    {
        if (tester != null) return;
        tester = new TesterWindow(controller);
        tester.AxisSettings = Applied(axisSettings);
        tester.LeftInvertYAxisCheckBox.IsChecked = axisSettings.InvertLeftY;
        tester.RightInvertYAxisCheckBox.IsChecked = axisSettings.InvertRightY;
        // Les cases du testeur et celles de la page « Axes » sont le même réglage.
        tester.LeftInvertYAxisCheckBox.Click += (s, _) => InvertLeftBox.IsChecked = ((System.Windows.Controls.CheckBox)s).IsChecked;
        tester.RightInvertYAxisCheckBox.Click += (s, _) => InvertRightBox.IsChecked = ((System.Windows.Controls.CheckBox)s).IsChecked;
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
        HidPollingRateMeter meter = Xbox ? HidPollingRateMeter.ForXbox()
            : new(controller.HardwareVendorId, controller.HardwareProductId, controller.NonRoamableId);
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

    // Réinitialisation confirmée : MainWindow ferme la page puis efface les réglages.
    public event Action? ResetRequested;

    private void ResetButton_Click(object sender, RoutedEventArgs e)
    {
        DeleteWarningWindow warning = DeleteWarningWindow.ForReset(Tr(
            "Tous les réglages de personnalisation de cette manette (sur cette connexion) vont être effacés : nom, boutons, axes, lumière, pavé tactile, gyroscope, gâchettes et vibrations. La fréquence n’est pas modifiée."));
        warning.Owner = Window.GetWindow(this);
        if (warning.ShowDialog() == true) ResetRequested?.Invoke();
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => BackRequested?.Invoke();
}
