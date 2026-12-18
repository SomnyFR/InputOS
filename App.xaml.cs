using System;

namespace InputOS;

public partial class App : System.Windows.Application
{
    public InputOS.Services.ApplicationUpdateService? Updates { get; private set; }

    // ============================================================================
    // FONCTIONNALITÉ : INITIALISATION DE L'APPLICATION
    // ============================================================================

    // ---------------------------------------------------------------------------
    // LOGIQUE
    // ---------------------------------------------------------------------------

    // Passé par le redémarrage demandé depuis les paramètres : attendre que l'ancienne instance se ferme.
    public const string RestartArgument = "--redemarrage";

    private Mutex? singleInstance;
    private bool singleInstanceOwned;

    // Une seule instance : deux InputOS enverraient deux fois chaque clic et chaque touche.
    private bool TakeSingleInstance(string[] args)
    {
        singleInstance = new Mutex(false, "InputOS.InstanceUnique");
        var show = new EventWaitHandle(false, EventResetMode.AutoReset, "InputOS.Afficher");
        bool owned;
        try { owned = singleInstance.WaitOne(args.Contains(RestartArgument) ? 10000 : 0); }
        catch (AbandonedMutexException) { owned = true; }
        if (!owned)
        {
            show.Set(); // demander à l'instance en cours d'afficher sa fenêtre
            return false;
        }
        singleInstanceOwned = true;
        ThreadPool.RegisterWaitForSingleObject(show,
            (_, _) => Dispatcher.BeginInvoke(() => (MainWindow as MainWindow)?.RestoreFromTray()),
            null, Timeout.Infinite, false);
        return true;
    }

    protected override void OnStartup(
        System.Windows.StartupEventArgs e)
    {
        base.OnStartup(e);

        if (!TakeSingleInstance(e.Args))
        {
            Shutdown();
            return;
        }


        // Correctif silencieux en attente : l'installer maintenant, avant toute fenêtre (seule instance, rien à fermer).
        if (InputOS.Services.ApplicationUpdateService.TryApplySilent(e.Args))
        {
            Shutdown();
            return;
        }

        InputOS.Services.LocalizationService.Apply(
            InputOS.Services.SettingsService.Load().Language);


        // Barre de titre fondue dans le haut du dégradé, sur toutes les fenêtres (Windows 11 ; ignoré si non pris en charge).
        System.Windows.EventManager.RegisterClassHandler(
            typeof(System.Windows.Window),
            System.Windows.FrameworkElement.LoadedEvent,
            new System.Windows.RoutedEventHandler(
                (sender, _) =>
                {
                    ApplyDarkTitleBar((System.Windows.Window)sender);
                    InputOS.Services.LocalizationService.Translate((System.Windows.Window)sender);
                }));


        InputOS.Services.EventJournal.Add("InputOS démarré (version {0}).", typeof(App).Assembly.GetName().Version?.ToString(3));

        // En arrière-plan : pas d'animation, l'application va directement dans la zone de notification.
        if (e.Args.Contains(InputOS.Services.StartupService.BackgroundArgument))
        {
            OpenMainWindow(e.Args);
            return;
        }

        SplashWindow splash = new();
        // Le lancement reste affiché jusqu'au premier rendu de la fenêtre principale : pas d'éclair vide entre les deux,
        // et l'application ne se retrouve jamais sans fenêtre (elle s'arrêterait).
        splash.Finished += () =>
        {
            OpenMainWindow(e.Args);
            if (MainWindow is MainWindow main) main.ContentRendered += (_, _) => splash.Close();
            else splash.Close();
        };
        splash.Show();
    }

    private void OpenMainWindow(string[] args)
    {
        try
        {
            MainWindow mainWindow =
                new();


            MainWindow =
                mainWindow;


            // En arrière-plan, ne pas prendre le premier plan à la fenêtre utilisée (démarrage de Windows).
            mainWindow.ShowActivated = !args.Contains(InputOS.Services.StartupService.BackgroundArgument);
            mainWindow.Show();
            if (args.Contains(InputOS.Services.StartupService.BackgroundArgument))
                mainWindow.SendToTray();
            Updates = new InputOS.Services.ApplicationUpdateService();
            Updates.Start();
        }
        catch (Exception exception)
        {
            System.Windows.MessageBox.Show(
                exception.ToString(),
                InputOS.Services.LocalizationService.Tr("Erreur au démarrage d'InputOS"),
                System.Windows.MessageBoxButton.OK,
                System.Windows.MessageBoxImage.Error);


            Shutdown();
        }
    }

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(
        IntPtr hwnd,
        int attribute,
        ref int value,
        int size);

    // Coins arrondis de Windows 11 pour les fenêtres qui ne les ont pas d'office (ignoré sur Windows 10).
    internal static void RoundCorners(IntPtr handle)
    {
        int round = 2;
        DwmSetWindowAttribute(handle, 33, ref round, sizeof(int));
    }

    private static void ApplyDarkTitleBar(
        System.Windows.Window window)
    {
        IntPtr handle =
            new System.Windows.Interop.WindowInteropHelper(window).Handle;


        int dark = 1;
        int caption = 0x00480D1B;   // #1B0D48 (BGR), comme AppBackgroundBrush et le haut du dégradé
        int text = 0x00FFF5F8;      // #F8F5FF (BGR)

        DwmSetWindowAttribute(handle, 20, ref dark, sizeof(int));     // mode sombre
        DwmSetWindowAttribute(handle, 35, ref caption, sizeof(int));  // couleur de la barre
        DwmSetWindowAttribute(handle, 36, ref text, sizeof(int));     // couleur du titre
    }

    protected override void OnExit(System.Windows.ExitEventArgs e)
    {
        Updates?.Stop();
        if (singleInstanceOwned) InputOS.Services.EventJournal.Add("InputOS fermé.");
        base.OnExit(e);
    }

    // ============================================================================
    // FIN FONCTIONNALITÉ : INITIALISATION DE L'APPLICATION
    // ============================================================================

}
