using InputOS.Models;
using Windows.Gaming.Input;

namespace InputOS.Services;

// ============================================================================
// FONCTIONNALITÉ : PROFILS DE BOUTONS DES AUTRES MANETTES COMPATIBLES
// ============================================================================

// DualShock 4 et DualSense Edge reprennent l'ordre HID Sony du profil DualSense (même descripteur :
// boutons 0-13, axes X/Y/Z/Rx/Ry/Rz). La Xbox Elite Series 2 reprend l’ordre du profil Xbox Series
// (confirmé en USB par les noms de boutons que Windows annonce ; les axes restent à vérifier).
// Les boutons supplémentaires (palettes, Fn) sont nommés par Windows (GetButtonLabel) quand il le peut.
// shortcut: ordres déduits des profils validés et de la documentation, pas encore relevés sur ces modèles ;
// à confirmer par un diagnostic réel de chaque manette avant de les déclarer validés.
public static class CompatibleProfileService
{
    public static ControllerLocalProfile? Load(RawGameController controller)
    {
        ushort vendor = controller.HardwareVendorId, product = controller.HardwareProductId;
        if (!ControllerCompatibilityService.HasValidatedProfile(vendor, product)) return null;

        ControllerLocalProfile? baseProfile = (vendor, product) switch
        {
            (0x054C, 0x05C4 or 0x09CC) when controller.AxisCount == 6 && controller.SwitchCount == 1 &&
                controller.ButtonCount >= 14 => FromSony(controller, "DualShock 4", "Share"),
            (0x054C, 0x0DF2) when controller.AxisCount == 6 && controller.SwitchCount == 1 &&
                controller.ButtonCount >= 14 => FromSony(controller, "DualSense Edge", "Create"),
            (0x045E, 0x0B22 or 0x0B00) when controller.AxisCount == 6 && controller.ButtonCount >= 14 =>
                XboxSeriesProfileService.CreateProfile() with { Model = "Xbox Elite Series 2", ProductId = product },
            _ => null
        };
        if (baseProfile == null) return null;

        return baseProfile with
        {
            Connection = controller.IsWireless ? "Bluetooth" : "USB",
            ButtonCount = controller.ButtonCount,
            Buttons = baseProfile.Buttons with
            {
                Mappings = [.. baseProfile.Buttons.Mappings, .. ExtraButtons(controller, baseProfile)]
            }
        };
    }

    private static ControllerLocalProfile FromSony(RawGameController controller, string model, string shareName)
    {
        ControllerLocalProfile dualSense = DualSenseProfileService.CreateProfile();
        return dualSense with
        {
            Model = model,
            ProductId = controller.HardwareProductId,
            Buttons = dualSense.Buttons with
            {
                // Pas de bouton micro sur DualShock 4 ; sur Edge, sa lecture HID n'est pas encore vérifiée.
                Mappings = dualSense.Buttons.Mappings
                    .Where(m => m.Id != "Microphone")
                    .Select(m => m.Id == "MenuLeft" ? m with { Name = shareName } : m)
                    .ToArray()
            }
        };
    }

    // Boutons au-delà de ceux du profil de base : palettes (Elite), Fn et palettes arrière (Edge)…
    private static IEnumerable<ControllerButtonMapping> ExtraButtons(RawGameController controller, ControllerLocalProfile profile)
    {
        HashSet<int> used = profile.Buttons.Mappings.Where(m => m.InputType == "Button").Select(m => m.InputIndex).ToHashSet();
        int paddle = 0;
        for (int i = 0; i < controller.ButtonCount; i++)
        {
            if (used.Contains(i)) continue;
            GameControllerButtonLabel label = controller.GetButtonLabel(i);
            bool isPaddle = label is GameControllerButtonLabel.XboxPaddle1 or GameControllerButtonLabel.XboxPaddle2
                or GameControllerButtonLabel.XboxPaddle3 or GameControllerButtonLabel.XboxPaddle4
                or GameControllerButtonLabel.Paddle1 or GameControllerButtonLabel.Paddle2
                or GameControllerButtonLabel.Paddle3 or GameControllerButtonLabel.Paddle4;
            string id = isPaddle ? ++paddle switch { 1 => "BackLeft", 2 => "BackRight", _ => $"Extra{i}" } : $"Extra{i}";
            string name = isPaddle ? $"Palette {paddle}" : label == GameControllerButtonLabel.None ? $"Bouton {i}" : label.ToString();
            yield return new ControllerButtonMapping(id, name, "Button", i);
        }
    }
}

// ============================================================================
// FIN FONCTIONNALITÉ : PROFILS DE BOUTONS DES AUTRES MANETTES COMPATIBLES
// ============================================================================
