using System.IO;
using System.Text.Json;

namespace InputOS.Services;

// ============================================================================
// FONCTIONNALITÉ : SAUVEGARDE DES VIBRATIONS ET DES GÂCHETTES
// ============================================================================

// Effect : index de la liste (0 désactivé, 1 résistance, 2 cran, 3 vibration) ; autres valeurs en %.
public sealed record TriggerChoice(int Effect = 0, double Start = 30, double Force = 50, double Speed = 30);

// Les effets de gâchettes sont réappliqués à la détection de la manette ; aucune vibration n'est relancée toute seule.
public sealed record VibrationSettings(
    int Version = 1, double LeftMotor = 50, double RightMotor = 50, TriggerChoice? Left = null, TriggerChoice? Right = null,
    double LeftTriggerMotor = 50, double RightTriggerMotor = 50); // moteurs de gâchettes Xbox

public static class VibrationSettingsService
{
    private static string FilePath(ushort vendor, ushort product, bool wireless) => Path.Combine(
        LightSettingsService.Directory, $"{vendor:X4}_{product:X4}_{(wireless ? "SansFil" : "USB")}_vibration.json");

    // Bloc envoyé à la gâchette pour ce réglage.
    public static byte[] Effect(TriggerChoice? choice)
    {
        if (choice == null) return TriggerEffects.Off();
        int position = (int)Math.Round(Math.Clamp(choice.Start, 0, 100) / 100 * 9);
        int force = (int)Math.Ceiling(Math.Clamp(choice.Force, 0, 100) / 100 * 8);
        return force == 0 ? TriggerEffects.Off() : choice.Effect switch
        {
            1 => TriggerEffects.Feedback(position, force),
            2 => TriggerEffects.Weapon(position, force),
            3 => TriggerEffects.Vibration(position, force, (int)choice.Speed),
            _ => TriggerEffects.Off()
        };
    }

    public static VibrationSettings Load(ushort vendor, ushort product, bool wireless)
    {
        try
        {
            string path = FilePath(vendor, product, wireless);
            if (File.Exists(path) && JsonSerializer.Deserialize<VibrationSettings>(File.ReadAllText(path)) is { Version: 1 } saved)
                return saved;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { }
        return new VibrationSettings();
    }

    public static void Save(ushort vendor, ushort product, bool wireless, VibrationSettings settings)
    {
        // Une gâchette jamais enregistrée a les valeurs de départ : ne noter que ce qui change vraiment.
        VibrationSettings before = Load(vendor, product, wireless);
        EventJournal.Changes("Vibrations", before with { Left = before.Left ?? new(), Right = before.Right ?? new() }, settings);
        try
        {
            Directory.CreateDirectory(LightSettingsService.Directory);
            File.WriteAllText(FilePath(vendor, product, wireless),
                JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

// ============================================================================
// FIN FONCTIONNALITÉ : SAUVEGARDE DES VIBRATIONS ET DES GÂCHETTES
// ============================================================================
