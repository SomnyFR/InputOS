using System.IO;
using Microsoft.Win32;

namespace InputOS.Services;

// ============================================================================
// FONCTIONNALITÉ : EMPLACEMENTS DES DONNÉES
// ============================================================================
// Choisis dans l'installeur (HKCU\Software\InputOS) ; sinon les dossiers habituels.
// La fréquence d'origine et le refus de mise à jour restent toujours dans %APPDATA%\InputOS.
public static class DataFolders
{
    private static readonly string Documents =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "InputOS");
    private static readonly string Roaming =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "InputOS");

    public static string Profiles { get; } = Chosen("Profiles", Path.Combine(Documents, "profils"));
    public static string Customizations { get; } = Chosen("Customizations", Path.Combine(Documents, "personnalisations"));
    public static string Settings { get; } = Chosen("Settings", Roaming);
    public static string Logs { get; } = Chosen("Logs", Roaming);

    private static string Chosen(string name, string standard)
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(@"Software\InputOS");
        return key?.GetValue(name) is string path && Path.IsPathRooted(path) ? path : standard;
    }
}

// ============================================================================
// FIN FONCTIONNALITÉ : EMPLACEMENTS DES DONNÉES
// ============================================================================
