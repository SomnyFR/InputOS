using System.IO;
using System.Text.Json;
using Windows.Gaming.Input;

namespace InputOS.Services;

// ============================================================================
// FONCTIONNALITÉ : SAUVEGARDE DES RÉGLAGES DE LUMIÈRE PAR MANETTE
// ============================================================================

// Un fichier par VID/PID et connexion ; aucun numéro de série, chemin ni nom Windows.
// BarMode et MicMode sont les index des listes de la page « Barre lumineuse ».
public sealed record LightSettings(
    int Version = 1, string? Color = null, double Brightness = 100,
    int BarMode = 0, int PlayerLed = 0, int MicMode = 0);

public static class LightSettingsService
{
    // Index de la liste « LED joueur » : inchangées, joueurs 1 à 4, éteintes.
    public static readonly byte?[] PlayerPatterns = [null, 0x04, 0x0A, 0x15, 0x1B, 0x00];

    public static string Directory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "InputOS", "personnalisations");

    private static string FilePath(ushort vendor, ushort product, bool wireless) =>
        Path.Combine(Directory, $"{vendor:X4}_{product:X4}_{(wireless ? "SansFil" : "USB")}.json");

    // null : rien d'enregistré, ou fichier illisible (il est alors ignoré, pas supprimé).
    public static LightSettings? Load(ushort vendor, ushort product, bool wireless)
    {
        try
        {
            string path = FilePath(vendor, product, wireless);
            if (!File.Exists(path)) return null;
            LightSettings? saved = JsonSerializer.Deserialize<LightSettings>(File.ReadAllText(path));
            return saved is { Version: 1 } ? saved : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }

    public static void Save(ushort vendor, ushort product, bool wireless, LightSettings settings)
    {
        try
        {
            System.IO.Directory.CreateDirectory(Directory);
            File.WriteAllText(FilePath(vendor, product, wireless),
                JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    public static long GetSize() => System.IO.Directory.Exists(Directory)
        ? System.IO.Directory.GetFiles(Directory, "*.json").Sum(file => new FileInfo(file).Length) : 0;

    public static void Delete()
    {
        if (!System.IO.Directory.Exists(Directory)) return;
        foreach (string file in System.IO.Directory.GetFiles(Directory, "*.json")) File.Delete(file);
    }

    public static bool TryParseColor(string? hex, out byte r, out byte g, out byte b)
    {
        r = g = b = 0;
        if (hex is not { Length: 7 } || hex[0] != '#' ||
            !int.TryParse(hex.AsSpan(1), System.Globalization.NumberStyles.HexNumber, null, out int value)) return false;
        (r, g, b) = ((byte)(value >> 16), (byte)(value >> 8), (byte)value);
        return true;
    }

    // Réglages fixes à renvoyer quand la manette est détectée ; les modes animés attendent la personnalisation.
    public static LedCommand ToCommand(LightSettings settings)
    {
        double level = Math.Clamp(settings.Brightness, 0, 100) / 100;
        return new LedCommand(
            TryParseColor(settings.Color, out byte r, out byte g, out byte b)
                ? ((byte)(r * level), (byte)(g * level), (byte)(b * level)) : null,
            settings.PlayerLed > 0 && settings.PlayerLed < PlayerPatterns.Length ? PlayerPatterns[settings.PlayerLed] : null,
            settings.MicMode is >= 1 and <= 3 ? (byte)(settings.MicMode == 3 ? 2 : settings.MicMode - 1) : null);
    }

    // Renvoie les réglages enregistrés à la manette, en arrière-plan. Sans sauvegarde, rien n'est envoyé.
    public static void ApplySaved(RawGameController controller)
    {
        ushort vendor = controller.HardwareVendorId, product = controller.HardwareProductId;
        if (!ControllerLedService.IsSupported(vendor, product)) return;
        bool wireless = controller.IsWireless;
        if (Load(vendor, product, wireless) is not { } saved) return;
        LedCommand command = ToCommand(saved);
        if (command == new LedCommand()) return;
        string identity = controller.NonRoamableId;
        _ = Task.Run(() => ControllerLedService.TrySend(vendor, product, identity, wireless, command));
    }
}

// ============================================================================
// FIN FONCTIONNALITÉ : SAUVEGARDE DES RÉGLAGES DE LUMIÈRE
// ============================================================================
