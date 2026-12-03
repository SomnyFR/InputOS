namespace InputOS.Services;

// ============================================================================
// FONCTIONNALITÉ : MANETTES POUR LESQUELLES LA PERSONNALISATION EST PROPOSÉE
// ============================================================================

// Règle d'AGENTS.md : une option n'est publiée que si elle a été essayée sur une vraie manette
// pour la connexion annoncée. Seule la DualSense en USB l'a été. Ajouter ici DualShock 4,
// DualSense Edge ou le sans-fil après leurs essais.
public static class PersonalizationSupport
{
    public static bool IsAvailable(ushort vendor, ushort product, bool wireless) =>
        vendor == 0x054C && product == 0x0CE6 && !wireless;

    // Manettes Xbox : boutons vers clavier et souris, vibrations et nom seulement.
    // A essayer sur une vraie manette avant publication, sinon retirer.
    public static bool IsXbox(ushort vendor) => vendor == 0x045E;
}

// ============================================================================
// FIN FONCTIONNALITÉ : MANETTES PRISES EN CHARGE PAR LA PERSONNALISATION
// ============================================================================
