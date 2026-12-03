namespace InputOS.Services;

// ============================================================================
// FONCTIONNALITÉ : FONCTIONS BLOQUÉES TANT QUE LA MISE À JOUR EST REFUSÉE
// ============================================================================

// Seul le testeur reste disponible (avec les paramètres, pour installer la mise à jour,
// et la réinitialisation de fréquence, par sécurité).
public static class UpdateGate
{
    public static bool Blocked { get; private set; }

    public static event Action? Changed;

    // À appeler depuis le fil de l'interface.
    public static void Block(string version)
    {
        if (Blocked) return;
        // Remettre la manette et la souris au repos avant de fermer la porte aux commandes.
        ControllerEffects.StopAll();
        MotionDevice.StopAll();
        Blocked = true;
        EventJournal.Add("Mise à jour {0} non installée : seul le testeur reste disponible.", version);
        Changed?.Invoke();
    }
}

// ============================================================================
// FIN FONCTIONNALITÉ : BLOCAGE
// ============================================================================
