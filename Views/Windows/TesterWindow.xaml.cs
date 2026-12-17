using static InputOS.Services.LocalizationService;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Windows.Gaming.Input;
using InputOS.Models;
using InputOS.Services;

namespace InputOS;

public partial class TesterWindow : Window
{

    // ============================================================================
    // FONCTIONNALITÉ : CONFIGURATION DU TESTEUR
    // ============================================================================

    // ---------------------------------------------------------------------------
    // CONFIGURATION
    // ---------------------------------------------------------------------------

    private readonly RawGameController controller;
    private readonly ControllerLocalProfile? inputProfile;
    private readonly IControllerInputReader reader;
    private bool? microphonePressed;
    private readonly long readerStartedAt = Environment.TickCount64;

    private readonly DispatcherTimer inputTimer;

    private readonly bool[] buttonValues;

    private readonly GameControllerSwitchPosition[] switchValues;

    private readonly double[] axisValues;

    // Même ordre que les commandes du profil ; null : la commande est sur le dessin de la manette.
    private readonly List<Border?> buttonIndicators = [];

    private LayeredControllerDiagram? diagram;

    private bool invertLeftYAxisVisual;

    private bool invertRightYAxisVisual;


    // ---------------------------------------------------------------------------
    // LOGIQUE
    // ---------------------------------------------------------------------------

    public TesterWindow(
        RawGameController selectedController)
    {
        InitializeComponent();

        controller = selectedController;
        inputProfile = DualSenseProfileService.Load(controller) ?? XboxSeriesProfileService.Load(controller)
            ?? CompatibleProfileService.Load(controller)
            ?? ControllerLocalProfileService.Load(controller);
        // Lecteur choisi par modèle et connexion (profil connu), sinon lecture Windows brute.
        // Un échec du lecteur spécifique retombe sur la lecture brute (avertissement dans le titre).
        string? readerWarning = null;
        reader = inputProfile != null ? ControllerReaderFactory.Create(controller, out readerWarning)
            : ControllerReaderFactory.CreateRaw(controller);


        buttonValues =
            new bool[controller.ButtonCount];


        switchValues =
            new GameControllerSwitchPosition[controller.SwitchCount];


        axisValues =
            new double[controller.AxisCount];


        InitializeControllerInformation();
        if (readerWarning != null) Title += " - " + readerWarning;

        CreateButtonIndicators();

        CreateNamedAxes();


        inputTimer = new DispatcherTimer
        {
            Interval =
                PageMotion.LiveInterval
        };


        inputTimer.Tick +=
            InputTimer_Tick;


        inputTimer.Start();


        Closed +=
            TesterWindow_Closed;
    }

    // ============================================================================
    // FIN FONCTIONNALITÉ : CONFIGURATION DU TESTEUR
    // ============================================================================



    // ============================================================================
    // FONCTIONNALITÉ : INFORMATIONS MANETTE
    // ============================================================================

    // ---------------------------------------------------------------------------
    // CONFIGURATION
    // ---------------------------------------------------------------------------

    // Aucune configuration spécifique.


    // ---------------------------------------------------------------------------
    // LOGIQUE
    // ---------------------------------------------------------------------------

    private void InitializeControllerInformation()
    {
        if (inputProfile != null) Title = inputProfile.ValidatedByInputOS
            ? "InputOS - " + inputProfile.Model + " " + inputProfile.Connection : Tr("InputOS - Profil local provisoire");
        ControllerNameText.Text =
            ControllerCompatibilityService.GetControllerDisplayName(controller);


        ControllerHardwareText.Text =
            Tf("VID : {0} | PID : {1} | Boutons : {2} | Axes : {3} | Switches : {4}",
                controller.HardwareVendorId.ToString("X4"), controller.HardwareProductId.ToString("X4"),
                controller.ButtonCount, controller.AxisCount, controller.SwitchCount);
        if (inputProfile?.Buttons.UnavailableButtons.Length > 0)
            ControllerHardwareText.Text += Tr("\nCommandes non disponibles : ") + string.Join(", ", inputProfile.Buttons.UnavailableButtons.Select(Tr));
    }

    // ============================================================================
    // FIN FONCTIONNALITÉ : INFORMATIONS MANETTE
    // ============================================================================



    // ============================================================================
    // FONCTIONNALITÉ : OPTIONS D'AFFICHAGE
    // ============================================================================

    // ---------------------------------------------------------------------------
    // CONFIGURATION
    // ---------------------------------------------------------------------------

    // Chaque inversion concerne uniquement la représentation visuelle
    // du stick correspondant.


    // ---------------------------------------------------------------------------
    // LOGIQUE
    // ---------------------------------------------------------------------------

    private void LeftInvertYAxisCheckBox_Changed(
        object sender,
        RoutedEventArgs e)
    {
        invertLeftYAxisVisual =
            LeftInvertYAxisCheckBox.IsChecked == true;
    }


    private void RightInvertYAxisCheckBox_Changed(
        object sender,
        RoutedEventArgs e)
    {
        invertRightYAxisVisual =
            RightInvertYAxisCheckBox.IsChecked == true;
    }

    // ============================================================================
    // FIN FONCTIONNALITÉ : OPTIONS D'AFFICHAGE
    // ============================================================================



    // ============================================================================
    // FONCTIONNALITÉ : CRÉATION DES BOUTONS
    // ============================================================================

    // ---------------------------------------------------------------------------
    // CONFIGURATION
    // ---------------------------------------------------------------------------

    // Toutes les cases font une cellule (58 px + 4 px de marge = colonne de 66 px).
    private const double ButtonSize = 58;

    // Icône agrandie, puis réduite si besoin pour tenir dans la case (badges longs : Options, Create…).
    private const double IconScale = 1.7;

    private const int LayoutRows = 4;
    private const int LayoutColumns = 9;

    // Emplacement de chaque commande, comme sur une manette (ligne, colonne) :
    //  L2  .   .   Create Pavé Options .   .   R2
    //  L1  ↑   .   .      PS   .       .   △   R1
    //  ←   .   →   Fn     Share Fn     □   .   ○
    //  Pal ↓   .   L3     Mic  R3      .   ✕   Pal
    private static readonly Dictionary<string, (int Row, int Column)> ButtonSlots = new()
    {
        ["LeftTrigger"] = (0, 0), ["MenuLeft"] = (0, 3), ["Touchpad"] = (0, 4), ["MenuRight"] = (0, 5),
        ["RightTrigger"] = (0, 8),
        ["LeftShoulder"] = (1, 0), ["DpadUp"] = (1, 1), ["Home"] = (1, 4), ["FaceTop"] = (1, 7),
        ["RightShoulder"] = (1, 8),
        ["DpadLeft"] = (2, 0), ["DpadRight"] = (2, 2), ["FnLeft"] = (2, 3), ["Capture"] = (2, 4),
        ["FnRight"] = (2, 5), ["FaceLeft"] = (2, 6), ["FaceRight"] = (2, 8),
        ["BackLeft"] = (3, 0), ["DpadDown"] = (3, 1), ["LeftStick"] = (3, 3), ["Microphone"] = (3, 4),
        ["RightStick"] = (3, 5), ["FaceBottom"] = (3, 7), ["BackRight"] = (3, 8),
    };


    // ---------------------------------------------------------------------------
    // LOGIQUE
    // ---------------------------------------------------------------------------

    // Place une case : à son emplacement de manette, sinon à la suite sous la manette.
    // Manettes sans pavé tactile (Xbox) : View/Menu descendent au centre, à hauteur de LB/RB.
    private static readonly Dictionary<string, (int Row, int Column)> NoTouchpadSlots = new()
    {
        ["MenuLeft"] = (1, 3), ["MenuRight"] = (1, 5),
    };

    private void PlaceButton(Border button, string? id, bool hasTouchpad, ref int nextFreeSlot)
    {
        (int row, int column) =
            id != null && !hasTouchpad && NoTouchpadSlots.TryGetValue(id, out var xboxSlot) ? xboxSlot
            : id != null && ButtonSlots.TryGetValue(id, out var slot) ? slot
            : (LayoutRows + nextFreeSlot / LayoutColumns, nextFreeSlot++ % LayoutColumns);

        while (ButtonsPanel.RowDefinitions.Count <= row)
            ButtonsPanel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        Grid.SetRow(button, row);
        Grid.SetColumn(button, column);
    }

    private void CreateButtonIndicators()
    {
        // La croix (AxesDPadGrid) fait partie de la grille : ne retirer que les cases de boutons.
        foreach (Border? indicator in buttonIndicators)
            ButtonsPanel.Children.Remove(indicator);

        buttonIndicators.Clear();

        int nextFreeSlot = 0;
        bool hasTouchpad = inputProfile?.Buttons.Mappings.Any(m => m.Id == "Touchpad") == true;

        // Noms des gâchettes selon la marque (LT/RT sur Xbox, L2/R2 sinon).
        bool xbox = controller.HardwareVendorId == 0x045E;
        LeftTriggerLabel.Text = xbox ? "LT" : "L2";
        RightTriggerLabel.Text = xbox ? "RT" : "R2";

        // Avec un profil, la croix est montrée par ses 4 boutons ; l'encadré texte ne sert qu'aux manettes sans profil.
        AxesDPadGrid.Visibility = inputProfile?.Buttons.Mappings.Any(m => m.Id.StartsWith("Dpad", StringComparison.Ordinal)) == true
            ? Visibility.Collapsed
            : AxesDPadGrid.Visibility;

        diagram = inputProfile?.ControllerType == "Gamepad" ? LayeredControllerDiagram.TryCreate(inputProfile.Model) : null;
        ControllerDiagramHost.Child = diagram?.Root;
        ControllerDiagramHost.Visibility = diagram != null ? Visibility.Visible : Visibility.Collapsed;
        ButtonsTitle.Visibility = diagram != null ? Visibility.Collapsed : Visibility.Visible;
        if (diagram != null)
            System.Windows.Media.RenderOptions.SetBitmapScalingMode(diagram.Root, System.Windows.Media.BitmapScalingMode.HighQuality);


        for (int i = 0; i < (inputProfile?.Buttons.Mappings.Length ?? controller.ButtonCount); i++)
        {
            if (inputProfile != null && diagram?.Highlighters.ContainsKey(inputProfile.Buttons.Mappings[i].Id) == true)
            {
                buttonIndicators.Add(null);
                continue;
            }

            TextBlock buttonText = new()
            {
                Text = inputProfile != null ? Tr(inputProfile.Buttons.Mappings[i].Name) : $"B{i}",
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                FontSize = inputProfile == null ? 14 : 10.5
            };


            UIElement buttonContent = buttonText;

            if (inputProfile != null)
            {
                StackPanel content = new()
                {
                    VerticalAlignment = VerticalAlignment.Center
                };

                FrameworkElement icon =
                    ControllerButtonIconService.Create(
                        inputProfile.Buttons.Mappings[i].Id,
                        inputProfile.Model,
                        buttonText.Text);

                icon.HorizontalAlignment = HorizontalAlignment.Center;
                icon.LayoutTransform = new System.Windows.Media.ScaleTransform(IconScale, IconScale);

                // Icône seule (réduite si trop large pour la case) ; le nom reste disponible au survol.
                content.Children.Add(new Viewbox
                {
                    Child = icon,
                    StretchDirection = StretchDirection.DownOnly,
                    MaxWidth = ButtonSize - 10,
                    MaxHeight = ButtonSize - 10
                });
                content.ToolTip = buttonText.Text;

                buttonContent = content;

                string id = inputProfile.Buttons.Mappings[i].Id;
                if (id is "LeftTrigger" or "RightTrigger")
                {
                    // Jauge derrière l'icône, remplie selon l'enfoncement de la gâchette.
                    Border gauge = new()
                    {
                        Height = 0,
                        VerticalAlignment = VerticalAlignment.Bottom,
                        CornerRadius = new CornerRadius(0, 0, 13, 13),
                        Background = (System.Windows.Media.Brush)FindResource("AppAccentGaugeBrush")
                    };
                    if (id == "LeftTrigger") leftTriggerGauge = gauge; else rightTriggerGauge = gauge;

                    Grid layered = new();
                    layered.Children.Add(gauge);
                    layered.Children.Add(content);
                    buttonContent = layered;
                }
            }


            Border buttonBorder = new()
            {
                Width = ButtonSize,
                Height = ButtonSize,

                Margin =
                    new Thickness(4),

                BorderThickness =
                    new Thickness(1),

                BorderBrush =
                    (System.Windows.Media.Brush)FindResource("AppBorderBrush"),

                Background =
                    (System.Windows.Media.Brush)FindResource("AppCardHoverBrush"),

                CornerRadius =
                    new CornerRadius(14),

                Child =
                    buttonContent
            };


            System.Windows.Documents.TextElement.SetForeground(
                buttonBorder,
                (System.Windows.Media.Brush)FindResource("AppForegroundBrush"));


            buttonIndicators.Add(
                buttonBorder);

            if (buttonBorder.Visibility == Visibility.Visible)
                PlaceButton(buttonBorder, inputProfile?.Buttons.Mappings[i].Id, hasTouchpad, ref nextFreeSlot);

            ButtonsPanel.Children.Add(
                buttonBorder);
        }
    }

    // ============================================================================
    // FIN FONCTIONNALITÉ : CRÉATION DES BOUTONS
    // ============================================================================



    // ============================================================================
    // FONCTIONNALITÉ : LECTURE DES ENTRÉES
    // ============================================================================

    // ---------------------------------------------------------------------------
    // CONFIGURATION
    // ---------------------------------------------------------------------------

    // Lecture environ 60 fois par seconde.


    // ---------------------------------------------------------------------------
    // LOGIQUE
    // ---------------------------------------------------------------------------

    // Contenu intégré dans la page « Lectures de la manette » (la fenêtre n'est alors jamais affichée).
    private FrameworkElement? embeddedContent;

    // shortcut: en mode intégré, les messages d'erreur écrits dans Title ne sont pas visibles ; à afficher dans la page plus tard.
    internal FrameworkElement DetachContent()
    {
        embeddedContent = (FrameworkElement)Content;
        Content = null;
        HeaderPanel.Visibility = Visibility.Collapsed; // nom et VID/PID déjà dans la carte de la manette
        RootPanel.Margin = new Thickness(0);
        if (embeddedContent is ScrollViewer scroller)
            scroller.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled; // la page réduit le testeur au lieu de défiler
        // Les styles locaux de la fenêtre doivent suivre le contenu.
        embeddedContent.Resources.MergedDictionaries.Add(Resources);
        return embeddedContent;
    }

    // Arrêt explicite : Closed n'est pas garanti pour une fenêtre jamais affichée.
    internal void StopEmbedded()
    {
        Closed -= TesterWindow_Closed;
        TesterWindow_Closed(this, EventArgs.Empty);
        Close();
    }

    private void InputTimer_Tick(
        object? sender,
        EventArgs e)
    {
        bool active = embeddedContent == null
            ? IsActive
            : GetWindow(embeddedContent)?.IsActive == true;

        if (!active)
        {
            CenterStickPoints();

            return;
        }


        try
        {
            if (reader.Read() is not { } reading)
            {
                // Lecture périmée : jamais présentée comme actuelle. Le profil Nintendo HID ne vaut pas pour
                // les entrées Windows brutes, donc pas de repli ici : message et arrêt.
                Array.Clear(buttonValues);
                Array.Fill(switchValues, GameControllerSwitchPosition.Center);
                microphonePressed = null;
                UpdateButtons();
                CenterStickPoints();
                if (Environment.TickCount64 - readerStartedAt < 4500) return;
                inputTimer.Stop();
                Title = Tr("InputOS - Lecture Nintendo indisponible : rebranchez la manette en USB");
                return;
            }
            Array.Copy(reading.ButtonStates, buttonValues, Math.Min(reading.ButtonStates.Length, buttonValues.Length));
            Array.Copy(reading.AxisValues, axisValues, Math.Min(reading.AxisValues.Length, axisValues.Length));
            for (int i = 0; i < switchValues.Length && i < reading.SwitchPositions.Length; i++)
                switchValues[i] = Enum.Parse<GameControllerSwitchPosition>(reading.SwitchPositions[i]);
            microphonePressed = reading.MicrophonePressed;

            // En Bluetooth, le rapport HID complet fournit les commandes supplémentaires
            // et un ordre d'axes indépendant du mode de rapport Windows.
            if (inputProfile?.ValidatedByInputOS == true && controller.IsWireless &&
                (reader as DualSenseControllerReader)?.HidReading is { } hid)
            {
                Array.Copy(hid.ButtonStates, buttonValues, Math.Min(hid.ButtonStates.Length, buttonValues.Length));
                Array.Copy(hid.AxisValues, axisValues, axisValues.Length);
                switchValues[0] = Enum.Parse<GameControllerSwitchPosition>(hid.SwitchPositions[0]);
            }

            UpdateButtons();

            UpdateAxes();

            UpdateSticks();

            UpdateDPad();

            UpdateNamedAxes();
        }
        catch
        {
            inputTimer.Stop();

            Title =
                Tr("InputOS - Manette déconnectée");
        }
    }

    // ============================================================================
    // FIN FONCTIONNALITÉ : LECTURE DES ENTRÉES
    // ============================================================================



    // ============================================================================
    // FONCTIONNALITÉ : AFFICHAGE DES BOUTONS
    // ============================================================================

    // ---------------------------------------------------------------------------
    // CONFIGURATION
    // ---------------------------------------------------------------------------

    // Blanc = bouton relâché.
    // Gris = bouton appuyé.


    // ---------------------------------------------------------------------------
    // LOGIQUE
    // ---------------------------------------------------------------------------

    // Profils « Autre » : les axes nommés s'affichent en liste, et le schéma de manette est masqué hors type « Gamepad ».
    private readonly List<(JoystickAxisConfiguration Axis, System.Windows.Controls.ProgressBar Bar, TextBlock Value)> namedAxes = [];

    private void CreateNamedAxes()
    {
        if (inputProfile == null) return;
        if (inputProfile.ControllerType != "Gamepad")
        {
            ControllerTypeIllustrationService.UpdateImage(ProfileTypeImage, inputProfile.ControllerType);
            ProfileTypeImage.Visibility = Visibility.Visible;
            SticksCard.Visibility = Visibility.Collapsed;
            AxesDPadGrid.Visibility = Visibility.Collapsed;
        }
        foreach (var axis in inputProfile.Joysticks.AllAxes().Where(a => a.Name != null).OrderBy(a => a.AxisIndex))
        {
            var bar = new System.Windows.Controls.ProgressBar { Minimum = -1, Maximum = 1, Height = 10, Margin = new Thickness(0, 0, 12, 0) };
            var value = new TextBlock { Width = 60, TextAlignment = TextAlignment.Right };
            var line = new Grid { Margin = new Thickness(0, 4, 0, 4) };
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(180) });
            line.ColumnDefinitions.Add(new ColumnDefinition());
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var label = new TextBlock { Text = axis.Name };
            Grid.SetColumn(bar, 1);
            Grid.SetColumn(value, 2);
            line.Children.Add(label);
            line.Children.Add(bar);
            line.Children.Add(value);
            NamedAxesPanel.Children.Add(line);
            namedAxes.Add((axis, bar, value));
        }
        if (namedAxes.Count > 0) NamedAxesCard.Visibility = Visibility.Visible;
    }

    private void UpdateNamedAxes()
    {
        foreach (var (axis, bar, value) in namedAxes)
        {
            double v = axis.AxisIndex < axisValues.Length ? axis.Normalize(axisValues[axis.AxisIndex]) : 0;
            bar.Value = v;
            value.Text = v.ToString("0.000");
        }
    }

    private void UpdateButtons()
    {
        var reading = inputProfile == null ? null : new ControllerDetectionResult(inputProfile.Model,
            inputProfile.VendorId, inputProfile.ProductId, false, false, Array.Empty<string>(),
            buttonValues, axisValues, switchValues.Select(value => value.ToString()).ToArray())
            { MicrophonePressed = microphonePressed };
        for (int i = 0; i < buttonIndicators.Count; i++)
        {
            bool pressed = reading == null ? buttonValues[i] : ControllerButtonStateService.IsPressed(inputProfile!.Buttons.Mappings[i], reading);
            if (buttonIndicators[i] is not { } indicator)
            {
                diagram!.Highlighters[inputProfile!.Buttons.Mappings[i].Id](pressed);
                continue;
            }


            // Appuyé : fond d’accent, pour que les icônes colorées restent lisibles.
            indicator.Background =
                pressed
                    ? (System.Windows.Media.Brush)FindResource("AppAccentPressedBrush")
                    : (System.Windows.Media.Brush)FindResource("AppCardHoverBrush");


            indicator.BorderBrush =
                (System.Windows.Media.Brush)FindResource(
                    pressed
                        ? "AppAccentBrush"
                        : "AppBorderBrush");


            indicator.BorderThickness =
                pressed
                    ? new Thickness(2)
                    : new Thickness(1);
        }
    }

    // ============================================================================
    // FIN FONCTIONNALITÉ : AFFICHAGE DES BOUTONS
    // ============================================================================



    // ============================================================================
    // FONCTIONNALITÉ : MAPPING DES AXES
    // ============================================================================

    // ---------------------------------------------------------------------------
    // CONFIGURATION
    // ---------------------------------------------------------------------------

    private const ushort MicrosoftVendorId =
        0x045E;


    private const ushort XboxEliteSeries2ProductId =
        0x0B22;


    private readonly record struct ControllerAxisMapping(
        int LeftX,
        int LeftY,
        int RightX,
        int RightY,
        int LeftTrigger,
        int RightTrigger);


    // ---------------------------------------------------------------------------
    // LOGIQUE
    // ---------------------------------------------------------------------------

    private ControllerAxisMapping GetAxisMapping()
    {
        if (inputProfile != null)
            return new(inputProfile.Joysticks.LeftX?.AxisIndex ?? -1, inputProfile.Joysticks.LeftY?.AxisIndex ?? -1,
                inputProfile.Joysticks.RightX?.AxisIndex ?? -1, inputProfile.Joysticks.RightY?.AxisIndex ?? -1,
                inputProfile.Buttons.Mappings.FirstOrDefault(m => m.Id == "LeftTrigger" && m.InputType == "Axis")?.InputIndex ?? -1,
                inputProfile.Buttons.Mappings.FirstOrDefault(m => m.Id == "RightTrigger" && m.InputType == "Axis")?.InputIndex ?? -1);
        if (controller.HardwareVendorId ==
                MicrosoftVendorId &&
            controller.HardwareProductId is XboxEliteSeries2ProductId or 0x0B00) // Bluetooth ou câble
        {
            return new ControllerAxisMapping(
                LeftX: 1,
                LeftY: 0,
                RightX: 3,
                RightY: 2,
                LeftTrigger: 4,
                RightTrigger: 5);
        }


        // Mapping actuel PlayStation / DualShock 4.

        return new ControllerAxisMapping(
            LeftX: 0,
            LeftY: 1,
            RightX: 2,
            RightY: 5,
            LeftTrigger: 3,
            RightTrigger: 4);
    }

    // ============================================================================
    // FIN FONCTIONNALITÉ : MAPPING DES AXES
    // ============================================================================



    // ============================================================================
    // FONCTIONNALITÉ : AFFICHAGE DES AXES
    // ============================================================================

    // ---------------------------------------------------------------------------
    // CONFIGURATION
    // ---------------------------------------------------------------------------

    // RawGameController retourne généralement les axes entre 0 et 1.


    // ---------------------------------------------------------------------------
    // LOGIQUE
    // ---------------------------------------------------------------------------

    private void UpdateAxes()
    {
        ControllerAxisMapping mapping =
            GetAxisMapping();


        double leftX =
            GetNormalizedStickAxis(
                mapping.LeftX);


        double leftY =
            GetNormalizedStickAxis(
                mapping.LeftY);


        double rightX =
            GetNormalizedStickAxis(
                mapping.RightX);


        double rightY =
            GetNormalizedStickAxis(
                mapping.RightY);


        double leftTrigger =
            GetRawAxis(
                mapping.LeftTrigger);


        double rightTrigger =
            GetRawAxis(
                mapping.RightTrigger);


        RawSample = (leftX, leftY, rightX, rightY, leftTrigger, rightTrigger);

        AxisSettings s = AxisSettings;
        var left = AxisSettingsService.Stick(leftX, leftY, s.LeftDeadzone, s.LeftCurve, s.LeftPoints);
        var right = AxisSettingsService.Stick(rightX, rightY, s.RightDeadzone, s.RightCurve, s.RightPoints);
        double l2 = AxisSettingsService.Trigger(leftTrigger, s.TriggerStart);
        double r2 = AxisSettingsService.Trigger(rightTrigger, s.TriggerStart);

        // Avec un réglage actif : « brut → corrigé ».
        string Show(double raw, double corrected) => s.Corrects
            ? $"{raw:0.000} → {corrected:0.000}" : raw.ToString("0.000");

        LeftXText.Text = Show(leftX, left.X);
        LeftYText.Text = Show(leftY, left.Y);
        RightXText.Text = Show(rightX, right.X);
        RightYText.Text = Show(rightY, right.Y);
        LeftTriggerText.Text = Show(leftTrigger, l2).Replace(" → ", Environment.NewLine + "→ ");
        RightTriggerText.Text = Show(rightTrigger, r2).Replace(" → ", Environment.NewLine + "→ ");

        SetGauge(leftTriggerGauge, l2);
        SetGauge(rightTriggerGauge, r2);

        // Gâchettes analogiques : le dessin s'éclaire selon l'enfoncement (après UpdateButtons, qui ne connaît que appuyé / relâché).
        if (mapping.LeftTrigger >= 0) diagram?.SetGlow("LeftTrigger", l2);
        if (mapping.RightTrigger >= 0) diagram?.SetGlow("RightTrigger", r2);
    }

    // Réglages logiciels appliqués à l'affichage ; la page « Axes » les remplace en direct.
    internal AxisSettings AxisSettings { get; set; } = new();

    internal (double LeftX, double LeftY, double RightX, double RightY, double LeftTrigger, double RightTrigger) RawSample { get; private set; }

    // Jauges analogiques L2/R2 : remplissage depuis le bas de la case.
    private Border? leftTriggerGauge;
    private Border? rightTriggerGauge;

    private static void SetGauge(Border? gauge, double value)
    {
        if (gauge != null)
            gauge.Height = Math.Clamp(value, 0, 1) * (ButtonSize - 2);
    }


    private double GetNormalizedStickAxis(
        int axisIndex)
    {
        if (axisIndex < 0 ||
            axisIndex >= axisValues.Length)
        {
            return 0;
        }


        double rawValue =
            axisValues[axisIndex];
        if (inputProfile != null)
        {
            var axis = inputProfile.Joysticks.AllAxes().FirstOrDefault(a => a.AxisIndex == axisIndex);
            if (axis == null) return (rawValue * 2.0) - 1.0;
            double value = axis.Normalize(rawValue);
            return axis == inputProfile.Joysticks.LeftY || axis == inputProfile.Joysticks.RightY ? -value : value;
        }


        return (rawValue * 2.0) - 1.0;
    }


    private double GetRawAxis(
        int axisIndex)
    {
        if (axisIndex < 0 ||
            axisIndex >= axisValues.Length)
        {
            return 0;
        }


        if (inputProfile != null)
        {
            var mapping = inputProfile.Buttons.Mappings.FirstOrDefault(m => m.InputType == "Axis" && m.InputIndex == axisIndex);
            if (mapping?.RestValue is double rest && mapping.PressedValue is double pressed)
                return Math.Clamp((axisValues[axisIndex] - rest) / (pressed - rest), 0, 1);
        }
        return axisValues[axisIndex];
    }

    // ============================================================================
    // FIN FONCTIONNALITÉ : AFFICHAGE DES AXES
    // ============================================================================



    // ============================================================================
    // FONCTIONNALITÉ : VISUALISATION DES STICKS
    // ============================================================================

    // ---------------------------------------------------------------------------
    // CONFIGURATION
    // ---------------------------------------------------------------------------

    private const double StickCenter = 99;

    private const double StickRadius = 90;


    // ---------------------------------------------------------------------------
    // LOGIQUE
    // ---------------------------------------------------------------------------

    private void UpdateSticks()
    {
        ControllerAxisMapping mapping =
            GetAxisMapping();


        double leftX =
            GetNormalizedStickAxis(
                mapping.LeftX);


        double leftY =
            GetNormalizedStickAxis(
                mapping.LeftY);


        double rightX =
            GetNormalizedStickAxis(
                mapping.RightX);


        double rightY =
            GetNormalizedStickAxis(
                mapping.RightY);


        (leftX, leftY) = AxisSettingsService.Stick(leftX, leftY, AxisSettings.LeftDeadzone, AxisSettings.LeftCurve, AxisSettings.LeftPoints);
        (rightX, rightY) = AxisSettingsService.Stick(rightX, rightY, AxisSettings.RightDeadzone, AxisSettings.RightCurve, AxisSettings.RightPoints);


        if (invertLeftYAxisVisual)
        {
            leftY =
                -leftY;
        }


        if (invertRightYAxisVisual)
        {
            rightY =
                -rightY;
        }


        MoveStickPoint(
            LeftStickPoint,
            leftX,
            leftY);


        MoveStickPoint(
            RightStickPoint,
            rightX,
            rightY);


        MoveDiagramStick("LeftStick", leftX, leftY);
        MoveDiagramStick("RightStick", rightX, rightY);
    }

    // Course du stick sur le dessin, en pixels du schéma.
    private const double DiagramStickTravel = 16;

    private void MoveDiagramStick(string id, double x, double y)
    {
        if (diagram?.Offsets.GetValueOrDefault(id) is not { } offset) return;
        double magnitude = Math.Max(1, Math.Sqrt(x * x + y * y));
        offset.X = x / magnitude * DiagramStickTravel;
        offset.Y = y / magnitude * DiagramStickTravel;
    }


    private void CenterStickPoints()
    {
        CenterStickPoint(
            LeftStickPoint);


        CenterStickPoint(
            RightStickPoint);


        MoveDiagramStick("LeftStick", 0, 0);
        MoveDiagramStick("RightStick", 0, 0);
    }


    private static void CenterStickPoint(
        FrameworkElement point)
    {
        double pointX =
            StickCenter -
            (point.Width / 2);


        double pointY =
            StickCenter -
            (point.Height / 2);


        Canvas.SetLeft(
            point,
            pointX);


        Canvas.SetTop(
            point,
            pointY);
    }


    private static void MoveStickPoint(
        FrameworkElement point,
        double x,
        double y)
    {
        double magnitude =
            Math.Sqrt(
                (x * x) +
                (y * y));


        if (magnitude > 1.0)
        {
            x /=
                magnitude;


            y /=
                magnitude;
        }


        double pointX =
            StickCenter +
            (x * StickRadius) -
            (point.Width / 2);


        double pointY =
            StickCenter +
            (y * StickRadius) -
            (point.Height / 2);


        Canvas.SetLeft(
            point,
            pointX);


        Canvas.SetTop(
            point,
            pointY);
    }

    // ============================================================================
    // FIN FONCTIONNALITÉ : VISUALISATION DES STICKS
    // ============================================================================



    // ============================================================================
    // FONCTIONNALITÉ : AFFICHAGE DU D-PAD
    // ============================================================================

    // ---------------------------------------------------------------------------
    // CONFIGURATION
    // ---------------------------------------------------------------------------

    // Le D-Pad est généralement exposé comme un switch.


    // ---------------------------------------------------------------------------
    // LOGIQUE
    // ---------------------------------------------------------------------------

    private void UpdateDPad()
    {
        if (inputProfile != null)
        {
            var reading = new ControllerDetectionResult(inputProfile.Model, inputProfile.VendorId,
                inputProfile.ProductId, false, false, Array.Empty<string>(), buttonValues, axisValues,
                switchValues.Select(value => value.ToString()).ToArray());
            var directions = inputProfile.Buttons.Mappings.Where(m => m.Id.StartsWith("Dpad", StringComparison.Ordinal))
                .Where(m => ControllerButtonStateService.IsPressed(m, reading)).Select(m => Tr(m.Name)).ToArray();
            DPadText.Text = directions.Length == 0 ? Tr("Neutre") : string.Join(" + ", directions);
            return;
        }
        if (switchValues.Length == 0)
        {
            DPadText.Text =
                Tr("Non disponible");

            return;
        }


        DPadText.Text =
            switchValues[0] switch
            {
                GameControllerSwitchPosition.Center =>
                    Tr("Neutre"),

                GameControllerSwitchPosition.Up =>
                    Tr("Haut"),

                GameControllerSwitchPosition.UpRight =>
                    Tr("Haut + Droite"),

                GameControllerSwitchPosition.Right =>
                    Tr("Droite"),

                GameControllerSwitchPosition.DownRight =>
                    Tr("Bas + Droite"),

                GameControllerSwitchPosition.Down =>
                    Tr("Bas"),

                GameControllerSwitchPosition.DownLeft =>
                    Tr("Bas + Gauche"),

                GameControllerSwitchPosition.Left =>
                    Tr("Gauche"),

                GameControllerSwitchPosition.UpLeft =>
                    Tr("Haut + Gauche"),

                _ =>
                    switchValues[0].ToString()
            };
    }

    // ============================================================================
    // FIN FONCTIONNALITÉ : AFFICHAGE DU D-PAD
    // ============================================================================



    // ============================================================================
    // FONCTIONNALITÉ : FERMETURE DU TESTEUR
    // ============================================================================

    // ---------------------------------------------------------------------------
    // CONFIGURATION
    // ---------------------------------------------------------------------------

    // Aucune configuration.


    // ---------------------------------------------------------------------------
    // LOGIQUE
    // ---------------------------------------------------------------------------

    private void TesterWindow_Closed(
        object? sender,
        EventArgs e)
    {
        reader.Dispose();
        inputTimer.Stop();

        inputTimer.Tick -=
            InputTimer_Tick;
    }

    // ============================================================================
    // FIN FONCTIONNALITÉ : FERMETURE DU TESTEUR
    // ============================================================================

}
