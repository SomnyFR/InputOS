using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security.Principal;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace InputOS.Services;

// ============================================================================
// FONCTIONNALITÉ : FRÉQUENCE D'INTERROGATION (PILOTE HIDUSBF DÉJÀ INSTALLÉ)
// ============================================================================

// InputOS n'installe, n'embarque ni ne télécharge le pilote (aucune licence de redistribution publiée) :
// https://github.com/LordOfMice/hidusbf
// Il change seulement la valeur « bInterval » de la clé de pilote d'une manette que HIDUSBF filtre déjà
// (emplacement constaté avec HIDUSBF 1.2.0.14 ; la mesure réelle sert de preuve après chaque changement).
public static class PollingRateService
{
    public const string DriverPage = "https://github.com/LordOfMice/hidusbf";
    public const string SetArgument = "--set-frequence";
    public const string ResetArgument = "--reset-frequence";

    private const string ValueName = "bInterval";
    private const string UsbRoot = @"SYSTEM\CurrentControlSet\Enum\USB\";

    // Seules ces manettes en USB : jamais un clavier, une souris, un concentrateur ou un autre périphérique.
    private static readonly Regex AllowedInstance = new(
        @"^USB\\(VID_054C&PID_(0CE6|0DF2|05C4|09CC)|VID_045E&PID_0B00)\\[A-Za-z0-9&_]+$", RegexOptions.IgnoreCase);

    public static string BackupDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "InputOS", "frequence");

    private sealed record Backup(int Version, string Instance, int? Original);

    // true : USB High-Speed (DualSense), false : Full-Speed (DualShock 4 ; Elite 2, par prudence),
    // null : non pris en charge.
    public static bool? IsHighSpeed(ushort vendor, ushort product) => vendor == 0x045E && product == 0x0B00 ? false
        : vendor != 0x054C ? null
        : product is 0x0CE6 or 0x0DF2 ? true : product is 0x05C4 or 0x09CC ? false : null;

    // Fréquences proposées et valeur bInterval correspondante.
    public static (int Hz, int Interval)[] Choices(bool highSpeed) => highSpeed
        ? [(250, 6), (500, 5), (1000, 4), (2000, 3), (4000, 2), (8000, 1)]
        : [(250, 4), (500, 2), (1000, 1)];

    // Instance USB de ce modèle actuellement filtrée par HIDUSBF ; null s'il n'y en a pas exactement une.
    public static string? FindFilteredInstance(ushort vendor, ushort product)
    {
        string prefix = $@"USB\VID_{vendor:X4}&PID_{product:X4}\";
        string[] found = FilteredInstances()
            .Where(instance => instance.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToArray();
        return found.Length == 1 && AllowedInstance.IsMatch(found[0]) ? found[0] : null;
    }

    private static IEnumerable<string> FilteredInstances()
    {
        using RegistryKey? list = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\hidusbf\Enum");
        if (list == null) yield break;
        foreach (string name in list.GetValueNames())
            if (int.TryParse(name, out _) && list.GetValue(name) is string instance)
                yield return instance;
    }

    private static RegistryKey? OpenDriverKey(string instance, bool writable)
    {
        if (!AllowedInstance.IsMatch(instance)) return null;
        using RegistryKey? device = Registry.LocalMachine.OpenSubKey(UsbRoot + instance[4..]);
        return device?.GetValue("Driver") is string driver
            ? Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\" + driver, writable) : null;
    }

    public static int? CurrentInterval(string instance)
    {
        try { using RegistryKey? key = OpenDriverKey(instance, false); return key?.GetValue(ValueName) as int?; }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { return null; }
    }

    public static bool HasBackups(string? directory = null) =>
        Directory.Exists(directory ?? BackupDirectory) && Directory.GetFiles(directory ?? BackupDirectory, "*.json").Length > 0;

    private static string BackupFile(string directory, string instance) =>
        Path.Combine(directory, Regex.Replace(instance, "[^A-Za-z0-9]", "_") + ".json");

    // Écrit la valeur après avoir sauvegardé, une seule fois, l'état d'origine.
    public static void Write(RegistryKey driverKey, string instance, int interval, string directory)
    {
        string backup = BackupFile(directory, instance);
        if (!File.Exists(backup))
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(backup, JsonSerializer.Serialize(new Backup(1, instance, driverKey.GetValue(ValueName) as int?)));
        }
        driverKey.SetValue(ValueName, interval, RegistryValueKind.DWord);
    }

    // Remet l'état sauvegardé puis supprime la sauvegarde. La clé est fournie par « open » à partir de
    // l'instance : un fichier modifié à la main ne peut pas désigner une autre clé du registre.
    public static List<string> RestoreAll(string directory, Func<string, RegistryKey?> open, string? onlyInstance = null)
    {
        List<string> restored = [];
        if (!Directory.Exists(directory)) return restored;
        foreach (string file in Directory.GetFiles(directory, "*.json"))
        {
            Backup? backup;
            try { backup = JsonSerializer.Deserialize<Backup>(File.ReadAllText(file)); }
            catch (JsonException) { continue; }
            if (backup is not { Version: 1 } || !AllowedInstance.IsMatch(backup.Instance) ||
                backup.Original is < 0 or > 255 ||
                onlyInstance != null && !backup.Instance.Equals(onlyInstance, StringComparison.OrdinalIgnoreCase)) continue;
            using RegistryKey? key = open(backup.Instance);
            if (key == null) continue;
            if (backup.Original is int value) key.SetValue(ValueName, value, RegistryValueKind.DWord);
            else key.DeleteValue(ValueName, throwOnMissingValue: false);
            File.Delete(file);
            restored.Add(backup.Instance);
        }
        return restored;
    }

    // ---- Actions demandant les droits administrateur : un second InputOS élevé les exécute et se ferme. ----

    public static bool IsCommand(string[] args) => args.Length > 0 && args[0] is SetArgument or ResetArgument;

    // 0 : fait ; 1 : refusé ou échec ; 2 : la manette ne répondait plus, état d'origine remis.
    public static int RunCommand(string[] args)
    {
        if (!new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator))
            return RunElevated(args);
        try
        {
            if (args[0] == ResetArgument)
            {
                foreach (string instance in RestoreAll(BackupDirectory, i => OpenDriverKey(i, true), args.ElementAtOrDefault(1)))
                    Restart(instance);
                return HasBackups() && args.Length == 1 ? 1 : 0;
            }

            if (args.Length != 3 || !AllowedInstance.IsMatch(args[1]) || !int.TryParse(args[2], out int interval) ||
                !FilteredInstances().Contains(args[1], StringComparer.OrdinalIgnoreCase)) return 1;
            ushort Id(string key) => Convert.ToUInt16(args[1].Substring(args[1].IndexOf(key, StringComparison.OrdinalIgnoreCase) + 4, 4), 16);
            ushort vendor = Id("VID_"), product = Id("PID_");
            if (!PersonalizationSupport.CanSetRate(vendor, product, wireless: false) || IsHighSpeed(vendor, product) is not bool highSpeed ||
                Choices(highSpeed).All(choice => choice.Interval != interval)) return 1;

            using (RegistryKey? key = OpenDriverKey(args[1], true))
            {
                if (key == null) return 1;
                Write(key, args[1], interval, BackupDirectory);
            }
            Restart(args[1]);
            if (Responds(vendor, product)) return 0;

            // Retour automatique : la manette n'envoie plus rien après le changement.
            RestoreAll(BackupDirectory, i => OpenDriverKey(i, true), args[1]);
            Restart(args[1]);
            return 2;
        }
        catch (Exception)
        {
            return 1;
        }
    }

    // Lance InputOS en administrateur avec ces arguments et attend son résultat. 1 si l'élévation est refusée.
    public static int RunElevated(params string[] args)
    {
        try
        {
            ProcessStartInfo start = new(Environment.ProcessPath!) { UseShellExecute = true, Verb = "runas" };
            foreach (string argument in args) start.ArgumentList.Add(argument);
            using Process? process = Process.Start(start);
            if (process == null) return 1;
            process.WaitForExit();
            return process.ExitCode;
        }
        catch (Win32Exception)
        {
            return 1;
        }
    }

    private static void Restart(string instance)
    {
        ProcessStartInfo start = new(Path.Combine(Environment.SystemDirectory, "pnputil.exe"))
            { UseShellExecute = false, CreateNoWindow = true };
        start.ArgumentList.Add("/restart-device");
        start.ArgumentList.Add(instance);
        using Process? process = Process.Start(start);
        process?.WaitForExit(15000);
    }

    // La manette revient et envoie des rapports dans les 10 secondes.
    private static bool Responds(ushort vendor, ushort product)
    {
        for (int attempt = 0; attempt < 5; attempt++)
        {
            Thread.Sleep(1000);
            // Xbox au repos : elle n'envoie rien, on vérifie qu'elle est revenue dans XInput.
            if (PersonalizationSupport.IsXbox(vendor))
            {
                if (XInputReader.SingleConnected() != null) return true;
                Thread.Sleep(1000);
                continue;
            }
            using HidPollingRateMeter meter = new(0x054C, product, "");
            Thread.Sleep(1000);
            if (meter.Latest is { Hz: > 0 }) return true;
        }
        return false;
    }
}

// ============================================================================
// FIN FONCTIONNALITÉ : FRÉQUENCE D'INTERROGATION
// ============================================================================
