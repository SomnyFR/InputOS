using System.IO;
using System.Text.Json;

namespace InputOS.Services;

// ============================================================================
// FONCTIONNALITÉ : SAUVEGARDE DES VIBRATIONS ET DES GÂCHETTES
// ============================================================================

// Effect : index de la liste (0 désactivé, 1 résistance, 2 cran, 3 vibration) ; autres valeurs en %.
public sealed record TriggerChoice(int Effect = 0, double Start = 30, double Force = 50, double Speed = 30);

// Seules les valeurs sont gardées : les effets ne sont appliqués que pendant la personnalisation,
// et aucune vibration n'est relancée toute seule.
public sealed record VibrationSettings(
    int Version = 1, double LeftMotor = 50, double RightMotor = 50, TriggerChoice? Left = null, TriggerChoice? Right = null);

public static class VibrationSettingsService
{
    private static string FilePath(ushort vendor, ushort product, bool wireless) => Path.Combine(
        LightSettingsService.Directory, $"{vendor:X4}_{product:X4}_{(wireless ? "SansFil" : "USB")}_vibration.json");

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
