using System.IO;
using System.Text.Json;
using Windows.Gaming.Input;

namespace InputOS.Services;

// ============================================================================
// FONCTIONNALITÉ : RÉGLAGES LOGICIELS DES AXES (SEULEMENT DANS INPUTOS)
// ============================================================================

// Aucun envoi à la manette : les jeux reçoivent toujours les valeurs d'origine.
// Zones mortes et début de course en %. Courbes : 0 linéaire, 1 douce, 2 agressive, 3 personnalisée
// (Points : sorties à 25, 50 et 75 % de la course, entre 0 et 1).
public sealed record AxisSettings(
    int Version = 1, string? Name = null, double LeftDeadzone = 0, double RightDeadzone = 0,
    int LeftCurve = 0, int RightCurve = 0, double TriggerStart = 0, bool InvertLeftY = false, bool InvertRightY = false,
    double[]? LeftPoints = null, double[]? RightPoints = null)
{
    // true : au moins un réglage modifie les valeurs (l'inversion ne change que le dessin).
    public bool Corrects => LeftDeadzone > 0 || RightDeadzone > 0 || LeftCurve != 0 || RightCurve != 0 || TriggerStart > 0;
}

public static class AxisSettingsService
{
    // Zone morte circulaire puis courbe ; x et y entre -1 et 1.
    public const int CustomCurve = 3;

    // Forme de la courbe : course 0..1 -> sortie 0..1.
    public static double Shape(double travel, int curve, double[]? points = null)
    {
        travel = Math.Clamp(travel, 0, 1);
        if (curve != CustomCurve) return Math.Pow(travel, curve switch { 1 => 1.6, 2 => 0.6, _ => 1 });
        if (points is not { Length: 3 }) return travel;
        double[] outputs = [0, points[0], points[1], points[2], 1];
        int segment = Math.Min((int)(travel * 4), 3);
        double part = travel * 4 - segment;
        return Math.Clamp(outputs[segment] + (outputs[segment + 1] - outputs[segment]) * part, 0, 1);
    }

    public static (double X, double Y) Stick(double x, double y, double deadzonePercent, int curve, double[]? points = null)
    {
        if (deadzonePercent <= 0 && curve == 0) return (x, y);
        double length = Math.Sqrt(x * x + y * y);
        double deadzone = Math.Clamp(deadzonePercent, 0, 90) / 100;
        if (length <= deadzone || length == 0) return (0, 0);
        double travel = Math.Clamp((Math.Min(length, 1) - deadzone) / (1 - deadzone), 0, 1);
        double shaped = Shape(travel, curve, points);
        return (x / length * shaped, y / length * shaped);
    }

    public static double Trigger(double value, double startPercent)
    {
        double start = Math.Clamp(startPercent, 0, 90) / 100;
        value = Math.Clamp(value, 0, 1);
        return value <= start ? 0 : (value - start) / (1 - start);
    }

    private static string FilePath(ushort vendor, ushort product, bool wireless) => Path.Combine(
        LightSettingsService.Directory, $"{vendor:X4}_{product:X4}_{(wireless ? "SansFil" : "USB")}_axes.json");

    public static AxisSettings Load(RawGameController controller) =>
        Load(controller.HardwareVendorId, controller.HardwareProductId, controller.IsWireless);

    // Rien d'enregistré ou fichier illisible : aucun réglage.
    public static AxisSettings Load(ushort vendor, ushort product, bool wireless)
    {
        try
        {
            string path = FilePath(vendor, product, wireless);
            if (File.Exists(path) && JsonSerializer.Deserialize<AxisSettings>(File.ReadAllText(path)) is { Version: 1 } saved)
                return saved;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { }
        return new AxisSettings();
    }

    public static void Save(ushort vendor, ushort product, bool wireless, AxisSettings settings)
    {
        AxisSettings before = Load(vendor, product, wireless);
        EventJournal.Changes("Axes", before with
        {
            LeftPoints = before.LeftPoints ?? [0.25, 0.5, 0.75], RightPoints = before.RightPoints ?? [0.25, 0.5, 0.75]
        }, settings);
        try
        {
            Directory.CreateDirectory(LightSettingsService.Directory);
            File.WriteAllText(FilePath(vendor, product, wireless),
                JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    // Nom choisi par l'utilisateur, sinon le nom habituel.
    public static string DisplayName(RawGameController controller) =>
        Load(controller).Name is { Length: > 0 } name
            ? name : ControllerCompatibilityService.GetControllerDisplayName(controller);
}

// ============================================================================
// FIN FONCTIONNALITÉ : RÉGLAGES LOGICIELS DES AXES
// ============================================================================
