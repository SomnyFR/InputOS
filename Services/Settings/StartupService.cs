using Microsoft.Win32;

namespace InputOS.Services;

// ============================================================================
// FONCTIONNALITÉ : DÉMARRAGE AVEC WINDOWS (CHOISI PAR L'UTILISATEUR)
// ============================================================================

// Une seule valeur dans la clé « Run » de l'utilisateur ; aucun droit administrateur.
public static class StartupService
{
    public const string BackgroundArgument = "--arriere-plan";

    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "InputOS";

    private static string Command => $"\"{Environment.ProcessPath}\" {BackgroundArgument}";

    // true seulement si l'entrée lance cette copie d'InputOS.
    public static bool IsEnabled()
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKey);
        return string.Equals(key?.GetValue(ValueName) as string, Command, StringComparison.OrdinalIgnoreCase);
    }

    public static void Set(bool enabled)
    {
        using RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled) key.SetValue(ValueName, Command);
        else key.DeleteValue(ValueName, throwOnMissingValue: false);
    }
}

// ============================================================================
// FIN FONCTIONNALITÉ : DÉMARRAGE AVEC WINDOWS
// ============================================================================
