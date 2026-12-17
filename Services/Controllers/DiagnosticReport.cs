using System.Text.RegularExpressions;
using HidSharp;
using HidSharp.Reports;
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

    public static string Create() => Clean(string.Join(Environment.NewLine,
    [
        $"InputOS {typeof(DiagnosticReport).Assembly.GetName().Version?.ToString(3)}",
        $"Windows {Environment.OSVersion.Version} ({(Environment.Is64BitOperatingSystem ? "64" : "32")} bits)",
        "",
        Devices(),
        "",
        $"Journal ({JournalLines} dernières lignes, la plus récente en premier) :",
        .. EventJournal.Files()
            .SelectMany(file => EventJournal.Read(file).Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries))
            .Take(JournalLines)
    ]), Environment.UserName, Environment.MachineName);

    // Mode debug : note les périphériques au journal quand la liste change. Hors du fil de l'interface.
    public static void LogDevicesIfDebug()
    {
        if (!SettingsService.Load().DebugMode) { lastSnapshot = null; return; }
        Task.Run(() =>
        {
            string snapshot = Clean(Devices(), Environment.UserName, Environment.MachineName);
            if (Interlocked.Exchange(ref lastSnapshot, snapshot) == snapshot) return;
            foreach (string line in snapshot.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries))
                EventJournal.Add("Debug — {0}", line.Trim());
        });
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
    private static bool IsGameDevice(HidDevice device)
    {
        try
        {
            return device.GetReportDescriptor().DeviceItems.Any(item =>
                item.Usages.GetAllValues().Any(usage => usage is 0x00010004 or 0x00010005 or 0x00010008));
        }
        catch (Exception) { return false; } // clavier et souris protégés par Windows, ou descripteur illisible
    }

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
