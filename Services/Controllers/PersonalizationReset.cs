using System.IO;
using Windows.Gaming.Input;

namespace InputOS.Services;

// ============================================================================
// FONCTIONNALITÉ : RÉINITIALISATION DE LA PERSONNALISATION D'UNE MANETTE
// ============================================================================

// Efface les réglages de ce modèle sur cette connexion et remet la manette au repos.
// Ne touche ni aux profils, ni à l'historique des couleurs, ni à la fréquence (pilote HIDUSBF).
public static class PersonalizationReset
{
    // Fichiers « VID_PID_connexion.json » et « VID_PID_connexion_*.json » de cette manette seulement.
    public static void DeleteFiles(ushort vendor, ushort product, bool wireless)
    {
        if (!Directory.Exists(LightSettingsService.Directory)) return;
        string name = $"{vendor:X4}_{product:X4}_{(wireless ? "SansFil" : "USB")}";
        foreach (string file in Directory.GetFiles(LightSettingsService.Directory, name + "*.json"))
            File.Delete(file);
    }

    // À appeler depuis le fil de l'interface, une fois la page de personnalisation fermée.
    public static void Apply(RawGameController controller)
    {
        ushort vendor = controller.HardwareVendorId, product = controller.HardwareProductId;
        bool wireless = controller.IsWireless;
        string identity = controller.NonRoamableId;
        string name = ControllerCompatibilityService.GetControllerDisplayName(controller);

        ControllerEffects.Forget(controller);
        DeleteFiles(vendor, product, wireless);
        MotionDevice.Update(controller, new MotionSettings(), preview: false);

        if (ControllerLedService.IsSupported(vendor, product))
        {
            // Bleu d'origine, LED joueur et micro éteintes, moteurs et gâchettes au repos.
            LedCommand rest = new(Color: ((byte)0, (byte)0, (byte)255), PlayerLeds: 0, MicLed: 0,
                Motors: ((byte)0, (byte)0), LeftTrigger: TriggerEffects.Off(), RightTrigger: TriggerEffects.Off());
            _ = Task.Run(() => ControllerLedService.TrySend(vendor, product, identity, wireless, rest));
        }
        EventJournal.Add("Personnalisation réinitialisée : {0}", name);
    }
}

// ============================================================================
// FIN FONCTIONNALITÉ : RÉINITIALISATION
// ============================================================================
