namespace InputOS.Models;

public class AppSettings
{

    // ============================================================================
    // FONCTIONNALITÉ : PARAMÈTRES DE L'APPLICATION
    // ============================================================================

    // ---------------------------------------------------------------------------
    // CONFIGURATION
    // ---------------------------------------------------------------------------

    public bool CloseToTray { get; set; } = true;


    // Langue de l'interface (code : fr, en…). Lue uniquement au démarrage.
    public string Language { get; set; } = "fr";


    // Mode debug : affiche le rapport de diagnostic et note les périphériques détectés au journal.
    public bool DebugMode { get; set; }


    // Cache : « Ne plus afficher ce message » avant suppression, une valeur par ligne.
    public bool SkipDeleteProfilesWarning { get; set; }

    public bool SkipDeleteSettingsWarning { get; set; }

    public bool SkipDeleteLogsWarning { get; set; }

    public bool SkipDeleteCustomWarning { get; set; }




    // Barre lumineuse : 5 dernières couleurs choisies (#RRGGBB), la plus récente en premier.
    public List<string> RecentLightColors { get; set; } = [];


    // ============================================================================
    // FIN FONCTIONNALITÉ : PARAMÈTRES DE L'APPLICATION
    // ============================================================================

}