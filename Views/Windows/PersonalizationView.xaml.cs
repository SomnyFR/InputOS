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
        StartRateMeter();

        foreach (NavEntry entry in NavEntries)
            NavPanel.Children.Add(CreateNavButton(entry));
        ShowPage(NavEntries[0]);

        string name = AxisSettingsService.DisplayName(controller);
        ControllerNameText.Text = name;
        CustomNameBox.Text = name;
        FillControllerCard(name);

        // 5 cases d'historique, puis la case « crayon ».
        for (int i = 0; i < RecentColorCount; i++)
        {
            Button swatch = new() { Width = 32, Height = 32, Margin = new Thickness(0, 0, 8, 8) };
            swatch.Click += (_, _) =>
            {
                if (swatch.Tag is not System.Windows.Media.Color color) return;
                selectedColor = color;
                SendColor();
                RememberColor(color);
                colorChosen?.Invoke();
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
    }

    // ---- Barre lumineuse et LED : envoyées à la manette au moment où l'utilisateur les change. ----

    private System.Windows.Media.Color? selectedColor;
    private event Action? colorChosen;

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
            Width = 32,
            Height = 32,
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
            Width = 32,
            Height = 32,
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
            colorChosen?.Invoke();
        }

        // La manette suit la souris pendant le glissement.
        PaletteCanvas.MouseLeftButtonDown += (_, e) => { PaletteCanvas.CaptureMouse(); Pick(e.GetPosition(PaletteCanvas)); };
        PaletteCanvas.MouseMove += (_, e) => { if (PaletteCanvas.IsMouseCaptured) Pick(e.GetPosition(PaletteCanvas)); };
        PaletteCanvas.MouseLeftButtonUp += (_, _) => PaletteCanvas.ReleaseMouseCapture();
        // Historique : seule la couleur sur laquelle on relâche est retenue.
        PaletteCanvas.LostMouseCapture += (_, _) => { if (selectedColor is { } color) RememberColor(color); };
    }

    // Couleur sous le curseur : teinte 0..1 (rouge → rouge), saturation 0 (blanc) .. 1.
    private static System.Windows.Media.Color PaletteColor(double hue, double saturation)
    {
        double h = hue * 6;
        byte Channel(double pure) => (byte)Math.Round(255 * (1 - saturation * (1 - Math.Clamp(pure, 0, 1))));
        return System.Windows.Media.Color.FromRgb(
            Channel(Math.Abs(h - 3) - 1), Channel(2 - Math.Abs(h - 2)), Channel(2 - Math.Abs(h - 4)));
    }

    private bool LedSupported =>
        ControllerLedService.IsSupported(controller.HardwareVendorId, controller.HardwareProductId);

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

        BrightnessSlider.ValueChanged += (_, _) => SendColor();
        SetUpBarModes();

        PlayerLedBox.SelectionChanged += (_, _) =>
        {
            if (LightSettingsService.PlayerPatterns[Math.Max(0, PlayerLedBox.SelectedIndex)] is byte pattern)
                _ = SendLed(new LedCommand(PlayerLeds: pattern));
        };
        SetUpMicModes();
        RestoreAndSaveLights();
    }

    // Recharge les réglages enregistrés de cette manette, puis enregistre chaque changement.
    private void RestoreAndSaveLights()
    {
        ushort vendor = controller.HardwareVendorId, product = controller.HardwareProductId;
        bool wireless = controller.IsWireless;

        if (LightSettingsService.Load(vendor, product, wireless) is { } saved)
        {
            if (LightSettingsService.TryParseColor(saved.Color, out byte r, out byte g, out byte b))
                selectedColor = System.Windows.Media.Color.FromRgb(r, g, b);
            // Les gestionnaires déjà branchés renvoient chaque réglage à la manette.
            BrightnessSlider.Value = Math.Clamp(saved.Brightness, 0, 100);
            BarModeBox.SelectedIndex = Math.Clamp(saved.BarMode, 0, BarModeBox.Items.Count - 1);
            PlayerLedBox.SelectedIndex = Math.Clamp(saved.PlayerLed, 0, PlayerLedBox.Items.Count - 1);
            MicModeBox.SelectedIndex = Math.Clamp(saved.MicMode, 0, MicModeBox.Items.Count - 1);
            if (selectedColor != null) SendColor();
        }

        void Save() => LightSettingsService.Save(vendor, product, wireless, new LightSettings(
            Color: selectedColor is { } color ? $"#{color.R:X2}{color.G:X2}{color.B:X2}" : null,
            Brightness: BrightnessSlider.Value, BarMode: BarModeBox.SelectedIndex,
            PlayerLed: PlayerLedBox.SelectedIndex, MicMode: MicModeBox.SelectedIndex));

        // Écriture différée : un curseur ou la palette changent des dizaines de fois par seconde.
        System.Windows.Threading.DispatcherTimer delay = new() { Interval = TimeSpan.FromMilliseconds(400) };
        bool dirty = false;
        void Changed() { dirty = true; delay.Stop(); delay.Start(); }
        delay.Tick += (_, _) => { delay.Stop(); dirty = false; Save(); };
        colorChosen += Changed;
        BrightnessSlider.ValueChanged += (_, _) => Changed();
        BarModeBox.SelectionChanged += (_, _) => Changed();
        PlayerLedBox.SelectionChanged += (_, _) => Changed();
        MicModeBox.SelectionChanged += (_, _) => Changed();
        Unloaded += (_, _) => { delay.Stop(); if (dirty) Save(); };
    }

    // Modes de la LED du micro : index de MicModeBox. 1 à 3 sont gérés par la manette, 4 à 7 par InputOS.
    private const int MicPulse = 3, MicSlowBlink = 4, MicFastBlink = 5, MicFollowSound = 6, MicFollowMute = 7;

    private void SetUpMicModes()
    {
        System.Windows.Threading.DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(50) };
        bool? lit = null;
        bool sending = false;
        float loudest = 0; // maximum récent, pour que le suivi du son marche à tout volume

        timer.Tick += async (_, _) =>
        {
            if (sending) return;
            long now = Environment.TickCount64;
            bool? wanted = MicModeBox.SelectedIndex switch
            {
                MicSlowBlink => now / 700 % 2 == 0,
                MicFastBlink => now / 200 % 2 == 0,
                // La LED est tout ou rien : allumée sur les passages forts.
                MicFollowSound => SystemAudioService.OutputPeak() is float peak
                    ? peak > 0.01f && peak > 0.6f * (loudest = Math.Max(peak, loudest * 0.98f)) : null,
                MicFollowMute => SystemAudioService.MicrophoneMuted(),
                _ => null
            };
            if (wanted == null)
            {
                timer.Stop();
                ShowLedStatus(Tr("Aucun périphérique audio disponible pour ce mode."));
                return;
            }
            if (wanted == lit) return; // n'écrire que les changements
            sending = true;
            lit = wanted;
            if (!await SendLed(new LedCommand(MicLed: (byte)(wanted.Value ? 1 : 0)))) timer.Stop();
            sending = false;
        };

        MicModeBox.SelectionChanged += (_, _) =>
        {
            timer.Stop();
            lit = null;
            int mode = MicModeBox.SelectedIndex;
            if (mode >= MicSlowBlink) timer.Start();
            else if (mode > 0) _ = SendLed(new LedCommand(MicLed: (byte)(mode == MicPulse ? 2 : mode - 1)));
        };

        // En quittant la personnalisation, ne pas laisser la LED figée au milieu d'un mode animé.
        Unloaded += (_, _) =>
        {
            timer.Stop();
            if (MicModeBox.SelectedIndex >= MicSlowBlink) _ = SendLed(new LedCommand(MicLed: 0));
        };
    }

    // Modes de la barre lumineuse : index de BarModeBox. Tout sauf « fixe » est animé par InputOS.
    private const int BarFixed = 0, BarPulse = 1, BarSlowBlink = 2, BarFastBlink = 3, BarRainbow = 4,
        BarFollowSound = 5, BarFollowMute = 6;

    private static readonly System.Windows.Media.Color DefaultBarColor = System.Windows.Media.Color.FromRgb(0, 0xC2, 0xFF);

    private bool colorSending;
    private (byte, byte, byte)? colorPending;
    private (byte, byte, byte)? colorRequested;
    private float barLoudest; // maximum sonore récent
    private double barSoundLevel;

    private void SetUpBarModes()
    {
        System.Windows.Threading.DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(40) };
        timer.Tick += (_, _) =>
        {
            if (colorSending) return;
            if (BarColor() is not { } color)
            {
                timer.Stop();
                ShowLedStatus(Tr("Aucun périphérique audio disponible pour ce mode."));
                return;
            }
            if (color != colorRequested) PushColor(color); // n'écrire que les changements
        };

        BarModeBox.SelectionChanged += (_, _) =>
        {
            timer.Stop();
            colorRequested = null;
            if (BarModeBox.SelectedIndex != BarFixed) timer.Start();
            else PushColor(Dimmed(selectedColor ?? DefaultBarColor, 1));
        };

        // En quittant la personnalisation, revenir à la couleur fixe.
        Unloaded += (_, _) =>
        {
            timer.Stop();
            if (BarModeBox.SelectedIndex != BarFixed) PushColor(Dimmed(selectedColor ?? DefaultBarColor, 1));
        };
    }

    // Couleur choisie, atténuée par le curseur de luminosité et le facteur du mode.
    private (byte, byte, byte) Dimmed(System.Windows.Media.Color color, double factor)
    {
        double level = BrightnessSlider.Value / 100 * factor;
        return ((byte)(color.R * level), (byte)(color.G * level), (byte)(color.B * level));
    }

    // Couleur à afficher maintenant selon le mode ; null : périphérique audio indisponible.
    private (byte, byte, byte)? BarColor()
    {
        System.Windows.Media.Color color = selectedColor ?? DefaultBarColor;
        long now = Environment.TickCount64;
        switch (BarModeBox.SelectedIndex)
        {
            case BarPulse:
                return Dimmed(color, 0.1 + 0.9 * (0.5 - 0.5 * Math.Cos(2 * Math.PI * (now % 3000) / 3000)));
            case BarSlowBlink:
                return Dimmed(color, now / 700 % 2 == 0 ? 1 : 0);
            case BarFastBlink:
                return Dimmed(color, now / 200 % 2 == 0 ? 1 : 0);
            case BarRainbow:
                return Dimmed(PaletteColor(now % 6000 / 6000.0, 1), 1);
            case BarFollowSound:
                if (SystemAudioService.OutputPeak() is not float peak) return null;
                barLoudest = Math.Max(peak, barLoudest * 0.99f);
                double target = peak > 0.01f ? Math.Pow(peak / barLoudest, 2) : 0;
                barSoundLevel = Math.Max(target, barSoundLevel * 0.75); // montée immédiate, descente douce
                return Dimmed(color, 0.05 + 0.95 * barSoundLevel);
            case BarFollowMute:
                if (SystemAudioService.MicrophoneMuted() is not bool muted) return null;
                return Dimmed(muted ? System.Windows.Media.Color.FromRgb(255, 0, 0) : color, 1);
            default:
                return Dimmed(color, 1);
        }
    }

    // Appelé quand l'utilisateur change la couleur ou la luminosité.
    private void SendColor()
    {
        if (!LedSupported) return;
        if (selectedColor == null && BarModeBox.SelectedIndex == BarFixed)
        {
            ShowLedStatus(Tr("Choisissez d’abord une couleur."));
            return;
        }
        if (BarColor() is { } color) PushColor(color);
    }

    // Envoi en direct : un seul à la fois, environ 30 par seconde au plus, toujours avec la dernière valeur.
    private async void PushColor((byte, byte, byte) color)
    {
        colorPending = colorRequested = color;
        if (colorSending) return;
        colorSending = true;
        while (colorPending is { } next)
        {
            colorPending = null;
            // Échec : ne pas insister, l'utilisateur relancera en changeant un réglage.
            if (!await SendLed(new LedCommand(Color: next)))
            {
                colorPending = null;
                break;
            }
            await Task.Delay(30);
        }
        colorSending = false;
    }

    private async Task<bool> SendLed(LedCommand command)
    {
        ushort vendor = controller.HardwareVendorId, product = controller.HardwareProductId;
        string identity = controller.NonRoamableId;
        bool wireless = controller.IsWireless;
        bool sent = await Task.Run(() => ControllerLedService.TrySend(vendor, product, identity, wireless, command));
        if (sent) LedStatusText.Visibility = Visibility.Collapsed;
        else ShowLedStatus(Tr("Envoi impossible : vérifiez que la manette est connectée, ou fermez le logiciel qui la contrôle."));
        return sent;
    }

    private void ShowLedStatus(string text)
    {
        LedStatusText.Text = text;
        LedStatusText.Visibility = Visibility.Visible;
    }

    // Page = élément XAML existant, ou PlannedPage avec Note (fonction pas encore développée).
    private sealed record NavEntry(string Glyph, string Title, string Subtitle, string Page, string? Note = null);

    private const string NoDriverNote = "Prévu sans pilote : fonctionne dans InputOS et peut piloter le clavier et la souris de Windows.";
    private const string DriverNote = "Pour que les jeux voient ces réglages comme une manette, il faudrait un pilote de manette virtuelle, exclu pour l’instant. Prévu d’abord dans InputOS et vers le clavier et la souris.";

    private static readonly NavEntry[] NavEntries =
    [
        new("", "Lectures de la manette", "Entrées en direct et calibration", "TestPage"),
        new("", "Boutons", "Touches, clics, macros et programmes", "MappingPage"),
        new("", "Axes", "Sticks, gâchettes, zones mortes et courbes", "SticksPage"),
        new("", "Barre lumineuse", "Couleur, batterie, clignotement et charge", "LightPage"),
        new("", "Pavé tactile", "Souris, gestes, transmission et position", "TouchPage"),
        new("", "Gyroscope", "Visée par mouvement, direction et balayages", "GyroPage"),
        new("", "Haptique audio", "Transformer le son du système ou d’une application en vibrations", "PlannedPage",
            "DualSense en USB uniquement : les vibrations haptiques passent par la sortie audio de la manette. À étudier."),
        new("", "Gâchettes", "Effets de gâchettes adaptatives persistants", "TriggerPage"),
        new("\uE877", "Vibrations", "Moteurs de la manette et essai", "RumblePage"),
        new("", "Avancé", "Fréquence, latence et compatibilité", "RatePage"),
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

    // ---- Axes : réglages logiciels, seulement dans InputOS. ----

    private AxisSettings axisSettings = new();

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
                tester.AxisSettings = axisSettings;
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
        System.Windows.Threading.DispatcherTimer preview = new() { Interval = TimeSpan.FromMilliseconds(33) };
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
        var zone = Circle(0, border, new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(0x30, 0, 0xC2, 0xFF)));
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

    // ---- Association des boutons : clavier, souris, macros et lancements. ----

    private void SetUpMappingPage()
    {
        ushort vendor = controller.HardwareVendorId, product = controller.HardwareProductId;
        bool wireless = controller.IsWireless;
        if (!MotionDevice.IsSupported(vendor, product))
        {
            MappingStatusText.Text = Tr("Disponible uniquement sur DualShock 4 et DualSense.");
            return;
        }
        bool dualSense = ControllerLedService.IsDualSense(vendor, product);
        Dictionary<string, ButtonAction> actions = ButtonMappingService.Load(vendor, product, wireless);

        // Même disposition que dans « Lectures de la manette » : un clic sur un bouton ouvre ses réglages.
        Grid pad = new() { HorizontalAlignment = HorizontalAlignment.Center };
        for (int column = 0; column < 9; column++) pad.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(66) });
        for (int line = 0; line < 4; line++) pad.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        TextBlock hint = new() { Text = Tr("Cliquez sur un bouton pour choisir son action."), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 12, 0, 4) };
        StackPanel editor = new();
        var tiles = new Dictionary<string, (Border Tile, FrameworkElement Row)>();
        string? selected = null;

        void Paint(uint pressed)
        {
            foreach ((string button, (Border tile, _)) in tiles)
            {
                bool down = (pressed & (1u << Array.IndexOf(ButtonMappingService.Buttons, button))) != 0;
                tile.Background = down ? new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x0E, 0x4A, 0x5C))
                    : (Brush)FindResource(button == selected ? "AppBackgroundBrush" : "AppCardHoverBrush");
                // Contour d'accent : bouton sélectionné ; contour plus fin : bouton déjà associé.
                bool mapped = actions.ContainsKey(button);
                tile.BorderBrush = (Brush)FindResource(button == selected || mapped ? "AppAccentBrush" : "AppBorderBrush");
                tile.BorderThickness = new Thickness(button == selected ? 3 : 1);
            }
        }

        void Apply()
        {
            ButtonMappingService.Save(vendor, product, wireless, actions);
            MotionDevice.ReloadMappings(controller);
            Paint(0);
        }

        foreach (string button in ButtonMappingService.Buttons)
        {
            if (button == "Mic" && !dualSense) continue;
            string id = CatalogId(button), label = ButtonLabel(button, dualSense);
            FrameworkElement icon = ControllerButtonIconService.Create(id, dualSense ? "DualSense" : "DualShock 4", label);
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            icon.LayoutTransform = new System.Windows.Media.ScaleTransform(1.7, 1.7);
            Border tile = new()
            {
                Width = 58,
                Height = 58,
                Margin = new Thickness(4),
                CornerRadius = new CornerRadius(10),
                Cursor = System.Windows.Input.Cursors.Hand,
                ToolTip = label,
                Child = new Viewbox { Child = icon, StretchDirection = StretchDirection.DownOnly, MaxWidth = 48, MaxHeight = 48 }
            };
            System.Windows.Documents.TextElement.SetForeground(tile, (Brush)FindResource("AppForegroundBrush"));
            (int line, int column) = TesterWindow.ButtonSlots[id];
            Grid.SetRow(tile, line);
            Grid.SetColumn(tile, column);
            pad.Children.Add(tile);

            FrameworkElement row = BuildMappingRow(button, label, actions, Apply);
            row.Visibility = Visibility.Collapsed;
            editor.Children.Add(row);
            tiles[button] = (tile, row);

            tile.MouseLeftButtonUp += (_, _) =>
            {
                selected = button;
                hint.Visibility = Visibility.Collapsed;
                foreach ((string other, (_, FrameworkElement otherRow)) in tiles)
                    otherRow.Visibility = other == button ? Visibility.Visible : Visibility.Collapsed;
                Paint(0);
            };
        }

        MappingList.Children.Add(new Viewbox { Child = pad, StretchDirection = StretchDirection.DownOnly, Margin = new Thickness(0, 10, 0, 0) });
        MappingList.Children.Add(hint);
        MappingList.Children.Add(editor);
        Paint(0);

        // Les boutons enfoncés sur la manette s'allument, comme dans le testeur.
        uint shown = 0;
        System.Windows.Threading.DispatcherTimer live = new() { Interval = TimeSpan.FromMilliseconds(33) };
        live.Tick += (_, _) =>
        {
            if (!MappingPage.IsVisible) return;
            uint now = MotionDevice.Current(controller)?.Latest?.Buttons ?? 0;
            if (now != shown) Paint(shown = now);
        };
        live.Start();
        Unloaded += (_, _) => live.Stop();
    }

    private static string CatalogId(string button) => button switch
    {
        "Cross" => "FaceBottom", "Circle" => "FaceRight", "Square" => "FaceLeft", "Triangle" => "FaceTop",
        "Up" => "DpadUp", "Down" => "DpadDown", "Left" => "DpadLeft", "Right" => "DpadRight",
        "L1" => "LeftShoulder", "R1" => "RightShoulder", "L2" => "LeftTrigger", "R2" => "RightTrigger",
        "L3" => "LeftStick", "R3" => "RightStick", "Create" => "MenuLeft", "Options" => "MenuRight",
        "PS" => "Home", "Mic" => "Microphone",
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

    private FrameworkElement BuildMappingRow(string button, string label, Dictionary<string, ButtonAction> actions, Action apply)
    {
        ButtonAction current = actions.GetValueOrDefault(button) ?? new ButtonAction(ButtonActionType.None);

        ComboBox type = new() { Width = 170 };
        foreach (string name in new[] { "Aucune", "Touche ou raccourci", "Clic gauche", "Clic droit", "Clic molette",
                     "Molette vers le haut", "Molette vers le bas", "Macro (suite de touches)", "Lancer un programme" })
            type.Items.Add(new ComboBoxItem { Content = Tr(name) });
        type.SelectedIndex = (int)current.Type;

        System.Windows.Controls.TextBox value = new() { IsReadOnly = true, Margin = new Thickness(8, 0, 0, 0) };
        Button clear = new() { Content = "✕", Padding = new Thickness(10, 2, 10, 2), Margin = new Thickness(8, 0, 0, 0), ToolTip = Tr("Effacer") };
        Button browse = new() { Content = "…", Padding = new Thickness(10, 2, 10, 2), Margin = new Thickness(8, 0, 0, 0), ToolTip = Tr("Choisir un programme") };

        string stored = current.Value;
        ButtonActionType Selected() => (ButtonActionType)Math.Max(0, type.SelectedIndex);

        void Show()
        {
            ButtonActionType kind = Selected();
            bool keys = kind is ButtonActionType.Keys or ButtonActionType.Macro;
            bool launch = kind == ButtonActionType.Launch;
            value.Visibility = clear.Visibility = keys || launch ? Visibility.Visible : Visibility.Hidden;
            browse.Visibility = launch ? Visibility.Visible : Visibility.Collapsed;
            value.Text = launch ? System.IO.Path.GetFileName(stored) : string.Join("  puis  ", ButtonMappingService.Chords(stored).Select(ChordName));
            value.ToolTip = launch ? stored : null;
        }

        void Store()
        {
            ButtonActionType kind = Selected();
            if (kind == ButtonActionType.None) actions.Remove(button);
            else actions[button] = new ButtonAction(kind, kind is ButtonActionType.Keys or ButtonActionType.Macro or ButtonActionType.Launch ? stored : "");
            apply();
        }

        type.SelectionChanged += (_, _) => { stored = ""; Show(); Store(); };
        clear.Click += (_, _) => { stored = ""; Show(); Store(); };
        browse.Click += (_, _) =>
        {
            Microsoft.Win32.OpenFileDialog dialog = new() { Filter = "Programmes (*.exe;*.lnk)|*.exe;*.lnk" };
            if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
            stored = dialog.FileName;
            Show();
            Store();
        };
        value.PreviewKeyDown += (_, e) =>
        {
            ButtonActionType kind = Selected();
            if (kind is not (ButtonActionType.Keys or ButtonActionType.Macro)) return;
            e.Handled = true;
            System.Windows.Input.Key key = e.Key == System.Windows.Input.Key.System ? e.SystemKey : e.Key;
            // Un modificateur seul attend la touche suivante.
            if (key is System.Windows.Input.Key.LeftCtrl or System.Windows.Input.Key.RightCtrl or System.Windows.Input.Key.LeftShift
                or System.Windows.Input.Key.RightShift or System.Windows.Input.Key.LeftAlt or System.Windows.Input.Key.RightAlt
                or System.Windows.Input.Key.LWin or System.Windows.Input.Key.RWin) return;
            List<int> chord = [];
            System.Windows.Input.ModifierKeys modifiers = System.Windows.Input.Keyboard.Modifiers;
            if (modifiers.HasFlag(System.Windows.Input.ModifierKeys.Control)) chord.Add(0x11);
            if (modifiers.HasFlag(System.Windows.Input.ModifierKeys.Shift)) chord.Add(0x10);
            if (modifiers.HasFlag(System.Windows.Input.ModifierKeys.Alt)) chord.Add(0x12);
            chord.Add(System.Windows.Input.KeyInterop.VirtualKeyFromKey(key));
            string typed = string.Join("+", chord);
            stored = kind == ButtonActionType.Macro && stored.Length > 0 ? stored + "," + typed : typed;
            Show();
            Store();
        };

        Grid row = new() { Margin = new Thickness(0, 6, 0, 0) };
        foreach (GridLength width in new[] { new GridLength(110), GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto })
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        UIElement[] cells = [new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeights.SemiBold }, type, value, browse, clear];
        for (int i = 0; i < cells.Length; i++) { Grid.SetColumn(cells[i], i); row.Children.Add(cells[i]); }
        Show();
        return row;
    }

    private static string ChordName(ushort[] chord) => string.Join(" + ", chord.Select(code => code switch
    {
        0x11 => "Ctrl", 0x10 => "Maj", 0x12 => "Alt",
        _ => System.Windows.Input.KeyInterop.KeyFromVirtualKey(code).ToString()
    }));

    // ---- Pavé tactile et gyroscope : vers la souris de Windows. ----

    private void SetUpMotionPages()
    {
        ushort vendor = controller.HardwareVendorId, product = controller.HardwareProductId;
        bool wireless = controller.IsWireless;
        if (!MotionDevice.IsSupported(vendor, product))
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

        System.Windows.Threading.DispatcherTimer show = new() { Interval = TimeSpan.FromMilliseconds(33) };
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
        string? instance = highSpeed == null || controller.IsWireless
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

    private bool rumbling, triggersActive, triggerSending, triggerPending;

    private void SetUpVibrationPage()
    {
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

        // Fenêtre masquée (zone de notification) : repos ; réaffichée : les gâchettes reprennent leur effet.
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible) ReleaseVibration();
            else if (AnyTriggerEffect) PushTriggers();
        };
        System.Windows.ExitEventHandler onExit = (_, _) => ReleaseVibration(wait: true);
        System.Windows.Application.Current.Exit += onExit;
        Unloaded += (_, _) =>
        {
            System.Windows.Application.Current.Exit -= onExit;
            ReleaseVibration();
        };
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
                Left: Read(leftCard) ?? saved.Left, Right: Read(rightCard) ?? saved.Right));
        }
        void Changed() { dirty = true; delay.Stop(); delay.Start(); }

        delay.Tick += (_, _) => Write();
        LeftMotorSlider.ValueChanged += (_, _) => Changed();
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
        System.Windows.Threading.DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(33) };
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
            CornerRadius = new CornerRadius(0, 0, 9, 9),
            Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(0x90, 0x00, 0xC2, 0xFF))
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
            CornerRadius = new CornerRadius(10),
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
            Padding = new Thickness(12),
            CornerRadius = new CornerRadius(10),
            Background = (Brush)FindResource("AppCardHoverBrush"),
            VerticalAlignment = VerticalAlignment.Top,
            Child = content
        });
        return new TriggerCard(effect, start, force, speed, gauge, value);
    }

    private static byte[] TriggerEffect(TriggerCard? card)
    {
        if (card == null) return TriggerEffects.Off();
        int position = (int)Math.Round(card.Start.Value / 100 * 9);
        int force = (int)Math.Ceiling(card.Force.Value / 100 * 8);
        return force == 0 ? TriggerEffects.Off() : card.Effect.SelectedIndex switch
        {
            1 => TriggerEffects.Feedback(position, force),
            2 => TriggerEffects.Weapon(position, force),
            3 => TriggerEffects.Vibration(position, force, (int)card.Speed.Value),
            _ => TriggerEffects.Off()
        };
    }

    private LedCommand TriggerCommand() => new(LeftTrigger: TriggerEffect(leftCard), RightTrigger: TriggerEffect(rightCard));

    // Réglage en direct : un envoi à la fois, toujours avec la dernière valeur.
    private async void PushTriggers()
    {
        triggerPending = true;
        if (triggerSending) return;
        triggerSending = true;
        while (triggerPending && IsVisible)
        {
            triggerPending = false;
            triggersActive = AnyTriggerEffect;
            if (!await SendVibration(TriggerCommand())) break;
            await Task.Delay(40);
        }
        triggerPending = false;
        triggerSending = false;
    }

    // Arrête les moteurs et relâche les gâchettes si InputOS les avait activés.
    private void ReleaseVibration(bool wait = false)
    {
        if (!rumbling && !triggersActive) return;
        LedCommand rest = new(
            Motors: rumbling ? ((byte)0, (byte)0) : null,
            LeftTrigger: triggersActive ? TriggerEffects.Off() : null,
            RightTrigger: triggersActive ? TriggerEffects.Off() : null);
        triggersActive = false;
        triggerPending = false;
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
        foreach (string page in new[] { "PlannedPage", "TestPage", "LightPage", "TriggerPage", "RumblePage", "SticksPage", "RatePage", "TouchPage", "GyroPage", "MappingPage" })
            ((FrameworkElement)FindName(page)).Visibility = page == selected.Page ? Visibility.Visible : Visibility.Collapsed;

        PreviewBanner.Visibility = selected.Page is "RatePage" or "SticksPage" or "TouchPage" or "GyroPage" or "MappingPage" || selected.Page is "LightPage" or "TriggerPage" or "RumblePage" && LedSupported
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
        tester.AxisSettings = axisSettings;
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
