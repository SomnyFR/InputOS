using static InputOS.Services.LocalizationService;
using Windows.Gaming.Input;

namespace InputOS.Services;

public static class ControllerCompatibilityService
{

    // ============================================================================
    // FONCTIONNALITÉ : COMPATIBILITÉ DES MANETTES
    // ============================================================================

    // ---------------------------------------------------------------------------
    // CONFIGURATION
    // ---------------------------------------------------------------------------

    private const ushort SonyVendorId =
        0x054C;


    private const ushort MicrosoftVendorId =
        0x045E;


    // Profils des modèles déjà pris en charge par InputOS.
    // La détection d'un fabricant ne valide pas tous ses modèles ou révisions.
    private static readonly Dictionary<(ushort VendorId, ushort ProductId), string>
        validatedProfiles = new()
        {
            [(SonyVendorId, 0x05C4)] = "DualShock 4",
            [(SonyVendorId, 0x09CC)] = "DualShock 4",
            [(SonyVendorId, 0x0CE6)] = "DualSense",
            [(SonyVendorId, 0x0DF2)] = "DualSense Edge",
            // Même manette, deux identifiants : 0B22 en Bluetooth, 0B00 avec le câble USB.
            [(MicrosoftVendorId, 0x0B22)] = "Xbox Elite Series 2",
            [(MicrosoftVendorId, 0x0B00)] = "Xbox Elite Series 2",
            [(MicrosoftVendorId, 0x0B12)] = "Xbox Series S/X"
        };


    // ---------------------------------------------------------------------------
    // LOGIQUE
    // ---------------------------------------------------------------------------

    public static bool HasValidatedModel(
        string modelName)
    {
        return validatedProfiles.Values.Any(
            profileName => string.Equals(
                profileName,
                modelName,
                StringComparison.OrdinalIgnoreCase));
    }


    public static bool HasValidatedProfile(
        ushort vendorId,
        ushort productId)
    {
        return validatedProfiles.ContainsKey(
            (vendorId, productId));
    }


    public static bool HasValidatedProfile(
        RawGameController controller)
    {
        if (controller.HardwareVendorId == MicrosoftVendorId && controller.HardwareProductId == 0x0B12)
            return HasValidatedProfile(controller.HardwareVendorId, controller.HardwareProductId) &&
                XboxSeriesProfileService.IsSupported(controller.HardwareVendorId, controller.HardwareProductId,
                    controller.IsWireless, controller.ButtonCount, controller.AxisCount, controller.SwitchCount);

        if (controller.HardwareVendorId == SonyVendorId && controller.HardwareProductId == 0x0CE6)
            return HasValidatedProfile(controller.HardwareVendorId, controller.HardwareProductId) &&
                DualSenseProfileService.IsSupported(controller.HardwareVendorId, controller.HardwareProductId,
                controller.IsWireless, controller.ButtonCount, controller.AxisCount, controller.SwitchCount);

        return HasValidatedProfile(
            controller.HardwareVendorId,
            controller.HardwareProductId);
    }


    public static string GetControllerDisplayName(
        RawGameController controller)
    {
        if (validatedProfiles.TryGetValue(
                (controller.HardwareVendorId, controller.HardwareProductId),
                out string? profileName))
        {
            // Le nom Windows est générique en Bluetooth (« Contrôleur de jeu HID »).
            return profileName;
        }


        if (!string.IsNullOrWhiteSpace(controller.DisplayName))
        {
            return controller.DisplayName;
        }


        return controller.HardwareVendorId switch
        {
            SonyVendorId =>
                Tr("Manette PlayStation"),

            MicrosoftVendorId =>
                Tr("Manette Xbox"),

            _ =>
                Tr("Manette")
        };
    }


    public static string GetControllerType(
        RawGameController controller)
    {
        return controller.HardwareVendorId switch
        {
            SonyVendorId =>
                "PlayStation",

            MicrosoftVendorId =>
                "Xbox",

            _ =>
                Tr("Inconnu")
        };
    }

    // ============================================================================
    // FIN FONCTIONNALITÉ : COMPATIBILITÉ DES MANETTES
    // ============================================================================

}
