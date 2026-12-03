namespace InputOS;

public static class Program
{
    // ============================================================================
    // FONCTIONNALITÉ : DÉMARRAGE ET APPLICATION DES MISES À JOUR
    // ============================================================================
    [STAThread]
    public static void Main(string[] args)
    {
        Velopack.VelopackApp.Build()
            // L’utilisateur choisit : une mise à jour refusée ne doit pas s’installer toute seule au lancement suivant.
            .SetAutoApplyOnStartup(false)
            // Désinstallation : remettre la fréquence d'origine si InputOS l'a changée (demande l'accord administrateur).
            .OnBeforeUninstallFastCallback(_ =>
            {
                Services.StartupService.Set(false);
                if (Services.PollingRateService.HasBackups())
                    Services.PollingRateService.RunElevated(Services.PollingRateService.ResetArgument);
            })
            .Run();

        // « InputOS.exe --reset-frequence » fonctionne même si l'interface ne s'ouvre plus.
        if (Services.PollingRateService.IsCommand(args))
        {
            Environment.ExitCode = Services.PollingRateService.RunCommand(args);
            return;
        }

        var app = new App();
        app.InitializeComponent();
        app.Run();
    }
    // ============================================================================
    // FIN FONCTIONNALITÉ : DÉMARRAGE ET APPLICATION DES MISES À JOUR
    // ============================================================================
}
