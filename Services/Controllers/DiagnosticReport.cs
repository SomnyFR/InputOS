using System.Text.RegularExpressions;
using HidSharp;
using HidSharp.Reports;
using Windows.Devices.Enumeration;
using Windows.Gaming.Input;

namespace InputOS.Services;

// ============================================================================
// FONCTIONNALITÉ : RAPPORT DE DIAGNOSTIC MANETTE (MODE DEBUG)
// ============================================================================

// Rien n'est envoyé : le texte est montré à l'utilisateur puis copié à sa demande.
public static class DiagnosticReport
{
    private const int JournalLines = 40;
    private static string? lastSnapshot;
    private static DeviceWatcher? usbWatcher;

    public static string Create() => Clean(string.Join(Environment.NewLine,
    [
        $"InputOS {typeof(DiagnosticReport).Assembly.GetName().Version?.ToString(3)}",
        $"Windows {Environment.OSVersion.Version} ({(Environment.Is64BitOperatingSystem ? "64" : "32")} bits)",
        "",
        Devices(),
        "",
        AllHidDevices(),
        "",
        $"Journal ({JournalLines} dernières lignes, la plus récente en premier) :",
        .. EventJournal.Files()
            .SelectMany(file => EventJournal.Read(file).Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries))
            .Take(JournalLines)
    ]), Environment.UserName, Environment.MachineName);

    // Mode debug : suit les branchements USB et note les périphériques au journal quand la liste change.
    public static void LogDevicesIfDebug()
    {
        bool debug = SettingsService.Load().DebugMode;
        WatchUsb(debug);
        if (!debug) { lastSnapshot = null; return; }
        Task.Run(() =>
        {
            string snapshot = Clean(Devices(), Environment.UserName, Environment.MachineName);
            if (Interlocked.Exchange(ref lastSnapshot, snapshot) == snapshot) return;
            foreach (string line in snapshot.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries))
                EventJournal.Add("Debug — {0}", line.Trim());
        });
    }

    // Tout périphérique USB, même sans interface HID : montre si Windows voit arriver la manette.
    private static void WatchUsb(bool on)
    {
        if (!on)
        {
            if (usbWatcher?.Status is DeviceWatcherStatus.Started or DeviceWatcherStatus.EnumerationCompleted) usbWatcher.Stop();
            usbWatcher = null;
            return;
        }
        if (usbWatcher != null) return;
        try
        {
            bool enumerated = false; // les périphériques déjà branchés ne sont pas des branchements
            usbWatcher = DeviceInformation.CreateWatcher(
                "System.Devices.InterfaceClassGuid:=\"{A5DCBF10-6530-11D2-901F-00C04FB951ED}\" AND System.Devices.InterfaceEnabled:=System.StructuredQueryType.Boolean#True");
            usbWatcher.Added += (_, device) =>
            {
                if (enumerated) EventJournal.Add("USB branché : {0}",
                    Clean($"{device.Name} — {UsbIds(device.Id)}", Environment.UserName, Environment.MachineName));
            };
            usbWatcher.Removed += (_, device) => EventJournal.Add("USB débranché : {0}", UsbIds(device.Id));
            usbWatcher.Updated += (_, _) => { }; // sans abonné, les retraits ne sont pas signalés
            usbWatcher.EnumerationCompleted += (_, _) => enumerated = true;
            usbWatcher.Start();
        }
        catch (Exception e)
        {
            usbWatcher = null;
            EventJournal.Add("Debug — {0}", $"USB : {e.GetType().Name}");
        }
    }

    // Seuls VID et PID sortent de l'identifiant Windows, qui contient le numéro de série.
    public static string UsbIds(string id)
    {
        Match match = Regex.Match(id, "VID_([0-9A-F]{4})&PID_([0-9A-F]{4})", RegexOptions.IgnoreCase);
        return match.Success ? $"{match.Groups[1].Value}:{match.Groups[2].Value}".ToUpperInvariant() : "VID/PID inconnus";
    }

    // Pour la manette qui ne se déclare pas comme manette : modèle et type de chaque interface HID.
    private static string AllHidDevices()
    {
        var lines = new SortedSet<string>(StringComparer.Ordinal);
        try
        {
            foreach (HidDevice device in DeviceList.Local.GetHidDevices())
                lines.Add($"  {device.VendorID:X4}:{device.ProductID:X4} — {Kind(Usages(device))}");
        }
        catch (Exception e) { lines.Add($"  lecture impossible ({e.GetType().Name})"); }
        return string.Join(Environment.NewLine, lines.Prepend("Tous les périphériques HID (modèle — type) :"));
    }

    private static string Kind(uint[] usages) => usages.Length == 0 ? "type illisible" : string.Join(", ", usages.Select(usage => usage switch
    {
        0x00010002 => "souris",
        0x00010004 => "joystick",
        0x00010005 => "manette",
        0x00010006 => "clavier",
        0x00010008 => "contrôleur multi-axes",
        0x000C0001 => "touches multimédia",
        _ => $"autre {usage >> 16:X4}:{usage & 0xFFFF:X4}"
    }).Distinct());

    private static uint[] Usages(HidDevice device)
    {
        try { return device.GetReportDescriptor().DeviceItems.SelectMany(item => item.Usages.GetAllValues()).ToArray(); }
        catch (Exception) { return []; } // descripteur illisible
    }

    private static string Devices()
    {
        var lines = new List<string> { "Manettes vues par Windows.Gaming.Input :" };
        var listed = new HashSet<(int, int)>();
        try
        {
            foreach (RawGameController c in RawGameController.RawGameControllers)
            {
                listed.Add((c.HardwareVendorId, c.HardwareProductId));
                lines.Add($"  {c.DisplayName} — {c.HardwareVendorId:X4}:{c.HardwareProductId:X4}, {(c.IsWireless ? "sans fil" : "filaire")}, " +
                    $"{c.ButtonCount} boutons, {c.AxisCount} axes, {c.SwitchCount} croix");
            }
        }
        catch (Exception e) { lines.Add($"  lecture impossible ({e.GetType().Name})"); }
        if (lines.Count == 1) lines.Add("  aucune");

        lines.Add("Périphériques de jeu HID non listés par InputOS :");
        int before = lines.Count;
        try
        {
            foreach (HidDevice device in DeviceList.Local.GetHidDevices())
            {
                if (listed.Contains((device.VendorID, device.ProductID)) || !IsGameDevice(device)) continue;
                string name;
                try { name = device.GetProductName(); }
                catch (Exception) { name = "nom illisible"; }
                // Le chemin n'est lu que pour repérer la marque « IG_ » des périphériques XInput ; il n'est jamais écrit.
                bool xinput = device.DevicePath.Contains("ig_", StringComparison.OrdinalIgnoreCase);
                lines.Add($"  {name} — {device.VendorID:X4}:{device.ProductID:X4}{(xinput ? " (XInput)" : "")}");
            }
        }
        catch (Exception e) { lines.Add($"  lecture impossible ({e.GetType().Name})"); }
        if (lines.Count == before) lines.Add("  aucun");

        // XInput ne donne ni nom ni VID/PID : seul le nombre permet de repérer une manette absente de la liste.
        try { lines.Add($"Manettes XInput connectées : {XInputReader.ConnectedCount()}"); }
        catch (Exception e) { lines.Add($"Manettes XInput : lecture impossible ({e.GetType().Name})"); }
        return string.Join(Environment.NewLine, lines);
    }

    // Page « Generic Desktop » : joystick (4), manette (5) ou contrôleur multi-axes (8).
    private static bool IsGameDevice(HidDevice device) =>
        Usages(device).Any(usage => usage is 0x00010004 or 0x00010005 or 0x00010008);

    // Dernier filtre avant affichage : un nom de périphérique ou une ligne de journal peut contenir n'importe quoi.
    public static string Clean(string text, string userName, string machineName)
    {
        const RegexOptions options = RegexOptions.IgnoreCase;
        text = Regex.Replace(text, @"(\\\\[?.]\\|\b(HID|USB|BTHENUM|BTHLEDEVICE)\\)[^\r\n]*", "[chemin]", options); // périphérique
        text = Regex.Replace(text, @"(\b[A-Z]:\\|\\\\)[^\r\n]*", "[chemin]", options);                              // fichier ou réseau
        text = Regex.Replace(text, @"\b([0-9A-F]{2}[:-]){5}[0-9A-F]{2}\b", "[adresse]", options);                  // Bluetooth
        text = Regex.Replace(text, @"\b(?=[0-9A-F]*\d)[0-9A-F]{8,}\b", "[numéro]", options);                       // numéro de série
        foreach (string name in new[] { userName, machineName })
            if (name.Length >= 3)
                text = Regex.Replace(text, $@"(?<!\w){Regex.Escape(name)}(?!\w)", "[nom]", options);
        return text;
    }
}

// ============================================================================
// FIN FONCTIONNALITÉ : RAPPORT DE DIAGNOSTIC MANETTE
// ============================================================================
