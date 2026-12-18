using static InputOS.Services.LocalizationService;
using System;
using System.ComponentModel;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using InputOS.Models;
using InputOS.Services;
using Windows.Gaming.Input;

namespace InputOS;

public partial class MainWindow : Window
{

    // Illustration de la carte d'une manette ; null = icône générique.
    public static readonly DependencyProperty CardImageProperty =
        DependencyProperty.RegisterAttached(
            "CardImage",
            typeof(System.Windows.Media.ImageSource),
            typeof(MainWindow),
            new PropertyMetadata(null));

    public static void SetCardImage(DependencyObject element, System.Windows.Media.ImageSource? value) =>
        element.SetValue(CardImageProperty, value);

    public static System.Windows.Media.ImageSource? GetCardImage(DependencyObject element) =>
        (System.Windows.Media.ImageSource?)element.GetValue(CardImageProperty);

    private static readonly Dictionary<string, System.Windows.Media.ImageSource> controllerImages = new();

    // Association unique modèle -> illustration, partagée par la liste et le panneau d'informations.
    internal static System.Windows.Media.ImageSource? GetControllerImage(
        RawGameController controller)
    {
        string? file =
            controller.HardwareVendorId switch
            {
                0x054C when controller.HardwareProductId is 0x05C4 or 0x09CC => "ps4-controller.png",
                0x054C when controller.HardwareProductId == 0x0CE6 => "dualsense.png",
                0x045E => "xbox-controller.png",
                _ => null
            };

        if (file != null)
        {
            if (!controllerImages.TryGetValue(file, out var image))
                controllerImages[file] = image = ControllerTypeIllustrationService.LoadPng(file);
            return image;
        }

        // Matériel inconnu : illustration du type d'un profil local, sauf manette de jeu (icône générique).
        string? type = ControllerLocalProfileService.Load(controller)?.ControllerType;
        return type is null or "Gamepad" ? null : ControllerTypeIllustrationService.GetImage(type);
    }


    // ============================================================================
    // FONCTIONNALITÉ : INITIALISATION DE L'APPLICATION
    // ============================================================================

    // ---------------------------------------------------------------------------
    // CONFIGURATION
    // ---------------------------------------------------------------------------

    private bool isExiting;


    // ---------------------------------------------------------------------------
    // LOGIQUE
    // ---------------------------------------------------------------------------

    public MainWindow()
    {
        InitializeComponent();
        FitToScreen(this);

        // Mise à jour refusée : revenir à l'accueil et griser ce qui n'est pas le testeur.
        UpdateGate.Changed += () =>
        {
            SuggestButton.IsEnabled = false;
            SuggestButton.ToolTip = Tr("Mise à jour requise");
            if (PageHost.Content is PersonalizationView) ShowHome(); // les paramètres restent ouverts
        };

        // Version lue dans l’assembly (<Version> du .csproj), pour ne plus la recopier à la main.
        Version? appVersion = typeof(MainWindow).Assembly.GetName().Version;
        VersionText.Text = appVersion == null ? "InputOS" : $"InputOS v{appVersion.Major}.{appVersion.Minor}.{appVersion.Build}";


        InitializeTrayIcon();


        RawGameController.RawGameControllerAdded +=
            RawGameController_Added;


        RawGameController.RawGameControllerRemoved +=
            RawGameController_Removed;


        Closing +=
            MainWindow_Closing;


        Closed +=
            MainWindow_Closed;


        IsVisibleChanged += async (_, _) => await UpdateDiscordMembersAsync();
        Activated += async (_, _) => await UpdateDiscordMembersAsync();


        RefreshControllerList();
    }

    // ============================================================================
    // FIN FONCTIONNALITÉ : INITIALISATION DE L'APPLICATION
    // ============================================================================



    // ============================================================================
    // FONCTIONNALITÉ : TAILLE DE LA FENÊTRE
    // ============================================================================

    // Petit écran ou forte mise à l'échelle de Windows : la fenêtre s'ouvre entière à l'écran.
    internal static void FitToScreen(Window window)
    {
        window.Width = Math.Min(window.Width, SystemParameters.WorkArea.Width);
        window.Height = Math.Min(window.Height, SystemParameters.WorkArea.Height);
    }

    // Grande fenêtre : tout grandit, dans les proportions de la taille d'origine (1200 × 800).
    // Petite fenêtre : tout rétrécit un peu, sans devenir illisible ; ensuite la disposition se resserre.
    private void WindowArea_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        double width = e.NewSize.Width, height = e.NewSize.Height;
        double large = Math.Min(width / 1200, height / 800);
        double small = Math.Min(width / 940, height / 520);
        WindowZoom.ScaleX = WindowZoom.ScaleY = large > 1 ? large : Math.Clamp(small, 0.85, 1);
    }

    private void HomeContent_SizeChanged(object sender, SizeChangedEventArgs e) => ArrangeHome();

    private void ArrangeHome()
    {
        const double closedCard = 218, openCard = 470, buttons = 44, cardWidth = 220, discord = 180;
        double width = HomeContent.ActualWidth, height = HomeContent.ActualHeight;

        // Carte un peu au-dessus du milieu, remontée si elle ne tient pas ouverte, sans toucher les boutons du haut.
        HomeTopRow.Height = new GridLength(Math.Max(buttons, Math.Min((height - closedCard) * 4 / 9, height - openCard)));

        // Des cartes jusqu'au bord gauche : la liste s'arrête au-dessus du bouton Discord.
        bool reachesDiscord = detectedControllerCount * cardWidth > width - 2 * discord;
        DeviceTreeView.Margin = new Thickness(0, -22, 0, reachesDiscord ? 42 : 0);
    }

    // ============================================================================
    // FIN FONCTIONNALITÉ : TAILLE DE LA FENÊTRE
    // ============================================================================



    // ============================================================================
    // FONCTIONNALITÉ : ZONE DE NOTIFICATION
    // ============================================================================

    // ---------------------------------------------------------------------------
    // CONFIGURATION
    // ---------------------------------------------------------------------------

    private System.Windows.Forms.NotifyIcon? trayIcon;

    private System.Windows.Forms.ContextMenuStrip? trayMenu;

    private string? selectedControllerName;

    private int detectedControllerCount;


    // ---------------------------------------------------------------------------
    // LOGIQUE
    // ---------------------------------------------------------------------------

    private void InitializeTrayIcon()
    {
        trayMenu =
            new System.Windows.Forms.ContextMenuStrip
            {
                Renderer = new TrayMenuRenderer(),
                ForeColor = System.Drawing.Color.FromArgb(0xF8, 0xF5, 0xFF),
                Font = new System.Drawing.Font("Segoe UI", 9.5f),
                ShowImageMargin = false
            };
        trayMenu.HandleCreated += (_, _) => App.RoundCorners(trayMenu.Handle);


        System.Windows.Forms.ToolStripMenuItem openItem =
            new(Tr("Ouvrir InputOS"));


        System.Windows.Forms.ToolStripMenuItem quitItem =
            new(Tr("Quitter InputOS"));


        openItem.Click +=
            (_, _) =>
            {
                RestoreFromTray();
            };


        quitItem.Click +=
            (_, _) =>
            {
                ExitApplication();
            };


        trayMenu.Items.Add(
            openItem);


        trayMenu.Items.Add(
            quitItem);

        foreach (System.Windows.Forms.ToolStripItem entry in trayMenu.Items)
            entry.Padding = new System.Windows.Forms.Padding(8, 5, 8, 5);


        trayIcon =
            new System.Windows.Forms.NotifyIcon
            {
                Visible = false,

                ContextMenuStrip =
                    trayMenu,

                Text =
                    "InputOS"
            };


        LoadTrayIcon();


        trayIcon.DoubleClick +=
            NotifyIcon_DoubleClick;


        UpdateTrayTooltip();
    }


    private void LoadTrayIcon()
    {
        if (trayIcon == null)
        {
            return;
        }


        try
        {
            Uri iconUri =
                new(
                    "pack://application:,,,/Assets/Icons/iOSBlack.ico",
                    UriKind.Absolute);


            System.Windows.Resources.StreamResourceInfo? resource =
                System.Windows.Application.GetResourceStream(
                    iconUri);


            if (resource == null)
            {
                return;
            }


            using System.IO.Stream stream =
                resource.Stream;


            using Icon sourceIcon =
                new(stream);


            trayIcon.Icon =
                (Icon)sourceIcon.Clone();
        }
        catch
        {
            // L'absence de l'icône ne doit pas empêcher
            // InputOS de fonctionner.
        }
    }


    private void NotifyIcon_DoubleClick(
        object? sender,
        EventArgs e)
    {
        RestoreFromTray();
    }


    internal void RestoreFromTray()
    {
        Show();


        if (WindowState == WindowState.Minimized)
        {
            WindowState =
                WindowState.Normal;
        }


        ShowInTaskbar =
            true;


        Activate();


        if (trayIcon != null)
        {
            trayIcon.Visible =
                false;
        }
    }


    internal void SendToTray()
    {
        Hide();


        ShowInTaskbar =
            false;


        UpdateTrayTooltip();


        if (trayIcon != null)
        {
            trayIcon.Visible =
                true;
        }
    }


    private void ExitApplication()
    {
        isExiting =
            true;


        if (trayIcon != null)
        {
            trayIcon.Visible =
                false;
        }


        Close();


        System.Windows.Application.Current.Shutdown();
    }


    private void UpdateTrayTooltip()
    {
        if (trayIcon == null)
        {
            return;
        }


        string controllerText =
            detectedControllerCount switch
            {
                0 =>
                    Tr("0 manette"),

                1 =>
                    Tr("1 manette"),

                _ =>
                    Tf("{0} manettes", detectedControllerCount)
            };


        string tooltip =
            Tf("InputOS - {0}", controllerText);


        if (!string.IsNullOrWhiteSpace(
                selectedControllerName))
        {
            tooltip +=
                $" - {selectedControllerName}";
        }


        // NotifyIcon limite la longueur de son texte.
        if (tooltip.Length > 63)
        {
            tooltip =
                tooltip[..63];
        }


        trayIcon.Text =
            tooltip;
    }

    // ============================================================================
    // FIN FONCTIONNALITÉ : ZONE DE NOTIFICATION
    // ============================================================================



    // ============================================================================
    // FONCTIONNALITÉ : DÉTECTION DES MANETTES
    // ============================================================================

    // ---------------------------------------------------------------------------
    // CONFIGURATION
    // ---------------------------------------------------------------------------

    // La compatibilité est centralisée dans ControllerCompatibilityService.


    // ---------------------------------------------------------------------------
    // LOGIQUE
    // ---------------------------------------------------------------------------

    private void RefreshControllerList()
    {
        ClearControllerInformation();


        DeviceTreeView.Items.Clear();


        selectedControllerName =
            null;


        TreeViewItem controllersRoot =
            new()
            {
                Header =
                    Tr("Manettes"),

                IsExpanded =
                    true
            };


        detectedControllerCount =
            0;


        foreach (
            RawGameController controller
            in RawGameController.RawGameControllers)
        {
            TreeViewItem controllerItem =
                new()
                {
                    Header =
                        AxisSettingsService.DisplayName(
                            controller),

                    Tag =
                        controller
                };


            SetCardImage(
                controllerItem,
                GetControllerImage(controller));


            controllersRoot.Items.Add(
                controllerItem);

            ControllerEffects.Start(controller);
            MotionDevice.Update(controller, MotionSettingsService.Load(controller.HardwareVendorId,
                controller.HardwareProductId, controller.IsWireless), preview: false);


            detectedControllerCount++;
        }


        if (detectedControllerCount == 0)
        {
            TreeViewItem emptyItem =
                new()
                {
                    Header =
                        Tr("Aucune manette détectée"),

                    IsEnabled =
                        false
                };


            controllersRoot.Items.Add(
                emptyItem);
        }

        DiagnosticReport.LogDevicesIfDebug();
        ArrangeHome();


        DeviceTreeView.Items.Add(
            controllersRoot);


        StatusText.Text =
            detectedControllerCount switch
            {
                0 =>
                    Tr("Aucune manette détectée"),

                1 =>
                    Tr("1 manette détectée"),

                _ =>
                    Tf("{0} manettes détectées", detectedControllerCount)
            };


        UpdateTrayTooltip();
    }


    // ============================================================================
    // FIN FONCTIONNALITÉ : DÉTECTION DES MANETTES
    // ============================================================================



    // ============================================================================
    // FONCTIONNALITÉ : CARTE AGRANDIE AU SURVOL
    // ============================================================================

    // ---------------------------------------------------------------------------
    // LOGIQUE
    // ---------------------------------------------------------------------------

    private static Decorator? DetailsHostOf(TreeViewItem item) =>
        item.Tag is RawGameController ? item.Template?.FindName("DetailsHost", item) as Decorator : null;

    private void Card_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e) =>
        OpenCard((TreeViewItem)sender);

    private void Card_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e) =>
        CloseCard((TreeViewItem)sender);

    // Un clic donne aussi le focus : seul le clavier doit ouvrir la carte par ce chemin.
    private void Card_GotKeyboardFocus(object sender, System.Windows.Input.KeyboardFocusChangedEventArgs e)
    {
        if (System.Windows.Input.InputManager.Current.MostRecentInputDevice is System.Windows.Input.KeyboardDevice)
            OpenCard((TreeViewItem)sender);
    }

    private void Card_LostKeyboardFocus(object sender, System.Windows.Input.KeyboardFocusChangedEventArgs e)
    {
        var item = (TreeViewItem)sender;
        // Après le déplacement du focus, pour savoir s'il est resté dans la carte.
        Dispatcher.BeginInvoke(() =>
        {
            if (!item.IsKeyboardFocusWithin && !item.IsMouseOver)
                CloseCard(item);
        });
    }

    // La sélection remplit les informations ; le panneau unique passe ensuite dans la carte.
    private void OpenCard(TreeViewItem item)
    {
        if (DetailsHostOf(item) is not { } host)
            return;

        item.IsSelected = true;

        if (!ReferenceEquals(host.Child, DetailsPanel))
        {
            if (DetailsPanel.Parent is Decorator previous)
            {
                // La carte quittée finit de se replier avec une image du panneau.
                previous.Child = previous.ActualHeight > 0 ? Snapshot(DetailsPanel) : null;
            }
            host.Child = DetailsPanel;
            DetailsPanel.BeginAnimation(OpacityProperty, null);
            DetailsPanel.Opacity = 0;
        }

        DetailsPanel.Measure(new System.Windows.Size(160, double.PositiveInfinity));
        AnimateCard(item, host, DetailsPanel.DesiredSize.Height, open: true);
    }

    private void CloseCard(TreeViewItem item)
    {
        if (DetailsHostOf(item) is { Child: not null } host)
            AnimateCard(item, host, 0, open: false);
    }

    // Ease In Out ; à la fin de l'ouverture la hauteur redevient libre (la batterie arrive après).
    private static void AnimateCard(TreeViewItem item, Decorator host, double height, bool open)
    {
        DoubleAnimation Smooth(double to, int milliseconds) =>
            new(to, PageMotion.Duration(milliseconds)) { EasingFunction = PageMotion.Ease };

        DoubleAnimation unfold = Smooth(height, 700);
        unfold.From = host.ActualHeight;
        unfold.FillBehavior = FillBehavior.Stop;
        host.MaxHeight = open ? double.PositiveInfinity : 0;
        host.BeginAnimation(MaxHeightProperty, unfold);

        // Les informations apparaissent quand la carte est déjà en partie ouverte.
        DoubleAnimation reveal = Smooth(open ? 1 : 0, open ? 520 : 380);
        if (open) reveal.BeginTime = PageMotion.Duration(180).TimeSpan;
        host.Child.BeginAnimation(OpacityProperty, reveal);

        if (item.Template.FindName("CardLight", item) is UIElement light)
            light.BeginAnimation(OpacityProperty, Smooth(open ? 1 : 0, 450));

        // Seule l'image grossit : agrandir le texte le rendrait flou.
        if (item.Template.FindName("CardImage", item) is FrameworkElement { RenderTransform: ScaleTransform { IsFrozen: false } zoom })
        {
            zoom.BeginAnimation(ScaleTransform.ScaleXProperty, Smooth(open ? 1.07 : 1, 700));
            zoom.BeginAnimation(ScaleTransform.ScaleYProperty, Smooth(open ? 1.07 : 1, 700));
        }
    }

    private static System.Windows.Controls.Image Snapshot(FrameworkElement element)
    {
        DpiScale dpi = VisualTreeHelper.GetDpi(element);
        Rect area = new(element.RenderSize);
        DrawingVisual drawing = new();
        using (DrawingContext context = drawing.RenderOpen())
            context.DrawRectangle(new VisualBrush(element) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = area }, null, area);
        RenderTargetBitmap bitmap = new(
            Math.Max(1, (int)Math.Ceiling(area.Width * dpi.DpiScaleX)), Math.Max(1, (int)Math.Ceiling(area.Height * dpi.DpiScaleY)),
            dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        bitmap.Render(drawing);
        return new System.Windows.Controls.Image { Source = bitmap, Width = area.Width, Height = area.Height, VerticalAlignment = VerticalAlignment.Top };
    }

    // ============================================================================
    // FIN FONCTIONNALITÉ : CARTE AGRANDIE AU SURVOL
    // ============================================================================



    // ============================================================================
    // FONCTIONNALITÉ : CONNEXION ET DÉCONNEXION À CHAUD
    // ============================================================================

    // ---------------------------------------------------------------------------
    // LOGIQUE
    // ---------------------------------------------------------------------------

    private void RawGameController_Added(
        object? sender,
        RawGameController controller)
    {
        Dispatcher.Invoke(
            () =>
            {
                EventJournal.Add("Manette branchée : {0}", ControllerCompatibilityService.GetControllerDisplayName(controller));
                RefreshControllerList();
            });
    }


    private void RawGameController_Removed(
        object? sender,
        RawGameController controller)
    {
        Dispatcher.Invoke(
            () =>
            {
                EventJournal.Add("Manette débranchée : {0}", ControllerCompatibilityService.GetControllerDisplayName(controller));
                ClearControllerInformation();

                selectedControllerName =
                    null;


                RefreshControllerList();
            });
    }

    // ============================================================================
    // FIN FONCTIONNALITÉ : CONNEXION ET DÉCONNEXION À CHAUD
    // ============================================================================



    // ============================================================================
    // FONCTIONNALITÉ : ACTUALISATION MANUELLE
    // ============================================================================

    // ---------------------------------------------------------------------------
    // LOGIQUE
    // ---------------------------------------------------------------------------

    private async void RefreshButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (RefreshProgressBar.Visibility == Visibility.Visible)
            return;


        StatusText.Text =
            Tr("Actualisation des périphériques...");


        RefreshProgressBar.Visibility =
            Visibility.Visible;


        // Laisse WPF afficher la barre avant la lecture (synchrone) des manettes.
        await System.Windows.Threading.Dispatcher.Yield(
            System.Windows.Threading.DispatcherPriority.Render);


        try
        {
            ClearControllerInformation();


            RefreshControllerList();
        }
        finally
        {
            RefreshProgressBar.Visibility =
                Visibility.Collapsed;
        }
    }

    // ============================================================================
    // FIN FONCTIONNALITÉ : ACTUALISATION MANUELLE
    // ============================================================================



    // ============================================================================
    // FONCTIONNALITÉ : SÉLECTION D'UNE MANETTE
    // ============================================================================

    // ---------------------------------------------------------------------------
    // LOGIQUE
    // ---------------------------------------------------------------------------

    private async void DeviceTreeView_SelectedItemChanged(
        object sender,
        RoutedPropertyChangedEventArgs<object> e)
    {
        if (e.NewValue is not TreeViewItem item)
        {
            selectedControllerName =
                null;


            ClearControllerInformation();


            UpdateTrayTooltip();


            return;
        }


        if (item.Tag is not RawGameController controller)
        {
            selectedControllerName =
                null;


            ClearControllerInformation();


            UpdateTrayTooltip();


            return;
        }


        selectedControllerName =
            AxisSettingsService.DisplayName(
                controller);


        await DisplayControllerInformationAsync(
            controller);


        UpdateTrayTooltip();
    }


    private async Task DisplayControllerInformationAsync(
        RawGameController controller)
    {
        var localProfile = ControllerLocalProfileService.Load(controller);
        PersonalizeButton.IsEnabled =
            ControllerCompatibilityService.HasValidatedProfile(controller) || localProfile != null;
        ControllerCompatibilityWarningText.Text = localProfile != null
            ? Tr("Profil local provisoire actif. Un profil officiel prendra la priorité lorsqu’il sera disponible.")
            : Tr("Manette non compatible. Aidez-nous à l’ajouter à InputOS.");


        ControllerCompatibilityWarning.Visibility =
            ControllerCompatibilityService.HasValidatedProfile(controller)
                ? Visibility.Collapsed
                : Visibility.Visible;


        DeviceNameText.Text =
            AxisSettingsService.DisplayName(
                controller);


        UpdateDeviceImage(
            controller);


        DeviceTypeText.Text =
            ControllerCompatibilityService.GetControllerType(
                controller);


        DeviceConnectionText.Text =
            controller.IsWireless
                ? Tr("Sans fil")
                : Tr("Filaire");


        DeviceVidText.Text =
            $"0x{controller.HardwareVendorId:X4}";


        DevicePidText.Text =
            $"0x{controller.HardwareProductId:X4}";


        DeviceButtonsText.Text =
            controller.ButtonCount.ToString();


        DeviceAxesText.Text =
            controller.AxisCount.ToString();


        DeviceFirmwareText.Text =
            Tr("Non disponible");


        DeviceBatteryText.Text =
            Tr("Lecture...");


        DeviceStatusText.Text =
            Tr("Connectée");


        StatusText.Text =
            Tf("{0} sélectionnée", AxisSettingsService.DisplayName(controller));


        string? batteryDisplay =
            await ControllerBatteryService.GetBatteryDisplayAsync(
                controller);


        if (DeviceTreeView.SelectedItem
                is TreeViewItem selectedItem &&
            ReferenceEquals(
                selectedItem.Tag,
                controller))
        {
            DeviceBatteryText.Text =
                batteryDisplay ??
                Tr("Non disponible");
        }



    }


    private void UpdateDeviceImage(
        RawGameController controller)
    {
        DeviceImage.Source =
            GetControllerImage(
                controller);


        if (DeviceImage.Source != null)
            System.Windows.Automation.AutomationProperties.SetName(
                DeviceImage,
                ControllerTypeIllustrationService.GetDescription(
                    ControllerLocalProfileService.Load(controller)?.ControllerType ?? "Gamepad"));


        DeviceImage.Visibility =
            DeviceImage.Source == null
                ? Visibility.Collapsed
                : Visibility.Visible;
    }


    private void ClearControllerInformation()
    {
        DeviceImage.Source =
            null;


        DeviceImage.Visibility =
            Visibility.Collapsed;


        PersonalizeButton.IsEnabled = false;


        ControllerCompatibilityWarning.Visibility =
            Visibility.Collapsed;


        DeviceNameText.Text =
            "-";


        DeviceTypeText.Text =
            "-";


        DeviceConnectionText.Text =
            "-";


        DeviceVidText.Text =
            "-";


        DevicePidText.Text =
            "-";


        DeviceButtonsText.Text =
            "-";


        DeviceAxesText.Text =
            "-";


        DeviceFirmwareText.Text =
            Tr("Non disponible");


        DeviceBatteryText.Text =
            Tr("Non disponible");


        DeviceStatusText.Text =
            Tr("Aucun périphérique sélectionné");
    }

    // ============================================================================
    // FIN FONCTIONNALITÉ : SÉLECTION D'UNE MANETTE
    // ============================================================================



    // ============================================================================
    // FONCTIONNALITÉ : SUGGESTION D'UNE MANETTE
    // ============================================================================

    // ---------------------------------------------------------------------------
    // LOGIQUE
    // ---------------------------------------------------------------------------

    private void SuggestControllerButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (DeviceTreeView.SelectedItem
                is not TreeViewItem selectedItem ||
            selectedItem.Tag
                is not RawGameController controller ||
            ControllerCompatibilityService.HasValidatedProfile(controller))
        {
            return;
        }


        if (!RawGameController.RawGameControllers.Contains(controller))
        {
            MessageBox.Show(
                this,
                Tr("Cette manette n’est plus connectée. Reconnectez-la, puis réessayez."),
                Tr("Manette déconnectée"),
                MessageBoxButton.OK,
                MessageBoxImage.Information);


            return;
        }


        ControllerSuggestionWindow suggestionWindow =
            new(controller)
            {
                Owner =
                    this
            };


        suggestionWindow.ShowDialog();
        _ = DisplayControllerInformationAsync(controller);
    }

    // ============================================================================
    // FIN FONCTIONNALITÉ : SUGGESTION D'UNE MANETTE
    // ============================================================================



    // ============================================================================
    // FONCTIONNALITÉ : OUVERTURE DES PARAMÈTRES
    // ============================================================================

    // ---------------------------------------------------------------------------
    // LOGIQUE
    // ---------------------------------------------------------------------------

    private void PersonalizeButton_Click(object sender, RoutedEventArgs e)
    {
        if (DeviceTreeView.SelectedItem is not TreeViewItem { Tag: RawGameController controller })
            return;

        PageMotion.Leave(HomeContent, () => ShowPersonalization(controller));
    }

    private void ShowPersonalization(RawGameController controller)
    {
        PersonalizationView view = new(controller);
        view.BackRequested += () =>
        {
            ShowHome();

            // Nom personnalisé éventuellement changé (enregistré à la fermeture de la vue).
            Dispatcher.BeginInvoke(() =>
            {
                string name = AxisSettingsService.DisplayName(controller);
                if (DeviceTreeView.SelectedItem is TreeViewItem item && ReferenceEquals(item.Tag, controller))
                    item.Header = DeviceNameText.Text = name;
            }, System.Windows.Threading.DispatcherPriority.ContextIdle);
        };

        view.ResetRequested += () =>
        {
            ShowHome();
            // Après la fermeture de la page, pour qu'elle ne réécrive rien.
            Dispatcher.BeginInvoke(() =>
            {
                PersonalizationReset.Apply(controller);
                RefreshControllerList();
            }, System.Windows.Threading.DispatcherPriority.ContextIdle);
        };

        ShowPage(view);
    }

    // Une page prend la place de l'accueil, dans la même fenêtre.
    private void ShowPage(System.Windows.Controls.UserControl view)
    {
        LocalizationService.Translate(view); // la traduction automatique ne vise que les fenêtres
        PageHost.Content = view;
        HomeContent.Visibility = Visibility.Collapsed;
        PageHost.Visibility = Visibility.Visible;
        PageMotion.Enter(PageHost);
    }

    private void ShowHome()
    {
        PageHost.Content = null;
        PageHost.Visibility = Visibility.Collapsed;
        HomeContent.Visibility = Visibility.Visible;
        PageMotion.Enter(HomeContent);
    }


    private const string DiscordInvite = "https://dsc.gg/input-os";

    private void DiscordButton_Click(object sender, RoutedEventArgs e) =>
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(DiscordInvite) { UseShellExecute = true });

    // Adresse publique de l'invitation permanente du serveur : aucun jeton, aucune donnée envoyée.
    private const string DiscordMembersUrl = "https://discord.com/api/v10/invites/uF2d56auBw?with_counts=true";

    private DateTime nextDiscordCheck;

    // Au plus une demande par demi-heure, et seulement quand la fenêtre est affichée.
    // Sans réponse, le dernier nombre connu reste ; s'il n'y en a pas, rien n'est affiché.
    private async Task UpdateDiscordMembersAsync()
    {
        if (!IsVisible || DateTime.UtcNow < nextDiscordCheck) return;
        nextDiscordCheck = DateTime.UtcNow.AddMinutes(30);
        try
        {
            using var client = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("InputOS/1.0");
            using var json = System.Text.Json.JsonDocument.Parse(await client.GetStringAsync(DiscordMembersUrl));
            // shortcut: un seul bot retiré du total, à revoir si le serveur en accueille d'autres.
            int members = json.RootElement.GetProperty("approximate_member_count").GetInt32() - 1;
            if (members < 1) return;
            DiscordMembersText.Text = members.ToString("N0");
            DiscordMembers.Visibility = Visibility.Visible;
        }
        catch (Exception)
        {
            // Hors ligne, limite de débit ou invitation supprimée : nouvel essai plus tard, sans gêner l'utilisateur.
            nextDiscordCheck = DateTime.UtcNow.AddMinutes(2);
        }
    }


    private void SettingsButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        PageMotion.Leave(HomeContent, () =>
        {
            SettingsView view = new();
            view.BackRequested += ShowHome;
            ShowPage(view);
        });
    }

    // ============================================================================
    // FIN FONCTIONNALITÉ : OUVERTURE DES PARAMÈTRES
    // ============================================================================



    // ============================================================================
    // FONCTIONNALITÉ : FERMER VERS LA ZONE DE NOTIFICATION
    // ============================================================================

    // ---------------------------------------------------------------------------
    // LOGIQUE
    // ---------------------------------------------------------------------------

    private void MainWindow_Closing(
        object? sender,
        CancelEventArgs e)
    {
        if (isExiting)
        {
            return;
        }


        AppSettings settings =
            SettingsService.Load();


        if (!settings.CloseToTray)
        {
            return;
        }


        e.Cancel =
            true;


        SendToTray();
    }

    // ============================================================================
    // FIN FONCTIONNALITÉ : FERMER VERS LA ZONE DE NOTIFICATION
    // ============================================================================



    // ============================================================================
    // FONCTIONNALITÉ : FERMETURE DE L'APPLICATION
    // ============================================================================

    // ---------------------------------------------------------------------------
    // LOGIQUE
    // ---------------------------------------------------------------------------

    private void MainWindow_Closed(
        object? sender,
        EventArgs e)
    {
        RawGameController.RawGameControllerAdded -=
            RawGameController_Added;


        RawGameController.RawGameControllerRemoved -=
            RawGameController_Removed;


        if (trayIcon != null)
        {
            trayIcon.Visible =
                false;


            trayIcon.Dispose();


            trayIcon =
                null;
        }


        if (trayMenu != null)
        {
            trayMenu.Dispose();


            trayMenu =
                null;
        }
    }

    // ============================================================================
    // FIN FONCTIONNALITÉ : FERMETURE DE L'APPLICATION
    // ============================================================================

}
