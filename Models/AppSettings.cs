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


    // Cache : « Ne plus afficher ce message » avant suppression, une valeur par ligne.
    public bool SkipDeleteProfilesWarning { get; set; }

    public bool SkipDeleteSettingsWarning { get; set; }

    public bool SkipDeleteLogsWarning { get; set; }

    public bool SkipDeleteCustomWarning { get; set; }


    // Mise à jour imposée : dernière version tentée et nombre d'essais (évite une boucle de redémarrage).
    public string? ForcedUpdateVersion { get; set; }

    public int ForcedUpdateAttempts { get; set; }


    // Barre lumineuse : 5 dernières couleurs choisies (#RRGGBB), la plus récente en premier.
    public List<string> RecentLightColors { get; set; } = [];


    // ============================================================================
    // FIN FONCTIONNALITÉ : PARAMÈTRES DE L'APPLICATION
    // ============================================================================

}