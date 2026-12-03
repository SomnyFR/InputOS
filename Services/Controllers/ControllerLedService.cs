using System.Buffers.Binary;
using HidSharp;

namespace InputOS.Services;

// ============================================================================
// FONCTIONNALITÉ : BARRE LUMINEUSE ET LED (ENVOYÉ À LA MANETTE)
// ============================================================================

// Seuls les champs renseignés sont modifiés : sans Motors ni gâchettes, ni moteurs ni gâchettes ne sont touchés.
public sealed record LedCommand(
    (byte R, byte G, byte B)? Color = null, byte? PlayerLeds = null, byte? MicLed = null, // MicLed : 0 éteinte, 1 allumée, 2 pulsation
    (byte Left, byte Right)? Motors = null,
    byte[]? LeftTrigger = null, byte[]? RightTrigger = null); // blocs TriggerEffects (DualSense)

// Formats de rapports de sortie documentés dans le pilote Sony hid-playstation du noyau Linux :
// https://github.com/torvalds/linux/blob/master/drivers/hid/hid-playstation.c
// Rien n'est écrit dans la mémoire de la manette ; les réglages se perdent à la déconnexion.
public static class ControllerLedService
{
    private const ushort Sony = 0x054C;

    public static bool IsDualSense(ushort vendor, ushort product) =>
        vendor == Sony && product is 0x0CE6 or 0x0DF2;

    public static bool IsSupported(ushort vendor, ushort product) =>
        IsDualSense(vendor, product) || (vendor == Sony && product is 0x05C4 or 0x09CC);

    // Envoie la commande une fois, sans nouvelle tentative. false : manette introuvable ou écriture refusée.
    public static bool TrySend(ushort vendor, ushort product, string identity, bool wireless, LedCommand command)
    {
        if (UpdateGate.Blocked || !PersonalizationSupport.IsAvailable(vendor, product, wireless)) return false;
        bool dualSense = IsDualSense(vendor, product);
        try
        {
            int inputLength = dualSense ? (wireless ? 78 : 64) : 0;
            var devices = DeviceList.Local.GetHidDevices(vendor, product)
                .Where(device => device.GetMaxOutputReportLength() > 0 &&
                    (inputLength == 0 || device.GetMaxInputReportLength() == inputLength)).ToArray();
            var matched = devices.Where(device =>
                device.DevicePath.Equals(identity, StringComparison.OrdinalIgnoreCase)).ToArray();
            // Ne jamais écrire dans une autre manette du même modèle.
            var device = matched.Length == 1 ? matched[0] : devices.Length == 1 ? devices[0] : null;
            if (device == null || !device.TryOpen(out HidStream stream)) return false;
            using (stream)
            {
                stream.WriteTimeout = 500;
                // En Bluetooth, la DualSense joue son animation tant qu'elle n'est pas explicitement arrêtée.
                if (dualSense && wireless && command.Color != null)
                    stream.Write(BuildDualSense(true, new LedCommand(), stopStartupAnimation: true));
                stream.Write(dualSense ? BuildDualSense(wireless, command) : BuildDualShock4(wireless, command));
            }
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    public static byte[] BuildDualSense(bool wireless, LedCommand command, bool stopStartupAnimation = false)
    {
        var report = new byte[wireless ? 78 : 48];
        report[0] = wireless ? (byte)0x31 : (byte)0x02;
        if (wireless) report[2] = 0x10;
        Span<byte> common = report.AsSpan(wireless ? 3 : 1, 47);

        if (command.Motors is var (left, right))
        {
            // Vibration « compatible » : ancien et nouveau drapeau, selon le micrologiciel.
            common[0] |= 0x03; common[38] |= 0x04; common[2] = right; common[3] = left;
        }
        // Positions et drapeaux des gâchettes : ceux du pilote PS5 de SDL (SDL_hidapi_ps5.c).
        if (command.RightTrigger is { Length: 11 } r2) { common[0] |= 0x04; r2.CopyTo(common[10..]); }
        if (command.LeftTrigger is { Length: 11 } l2) { common[0] |= 0x08; l2.CopyTo(common[21..]); }
        if (command.MicLed is byte mic) { common[1] |= 0x01; common[8] = mic; }
        if (command.Color is var (r, g, b)) { common[1] |= 0x04; common[44] = r; common[45] = g; common[46] = b; }
        if (command.PlayerLeds is byte player) { common[1] |= 0x10; common[43] = player; }
        if (stopStartupAnimation) { common[38] |= 0x02; common[41] = 0x02; }

        if (wireless) WriteChecksum(report);
        return report;
    }

    public static byte[] BuildDualShock4(bool wireless, LedCommand command)
    {
        var report = new byte[wireless ? 78 : 32];
        report[0] = wireless ? (byte)0x11 : (byte)0x05;
        // Bluetooth : rapport HID avec CRC, intervalle d'interrogation par défaut (4 ms).
        if (wireless) report[1] = 0xC4;
        Span<byte> common = report.AsSpan(wireless ? 3 : 1, 10);

        if (command.Motors is var (left, right)) { common[0] |= 0x01; common[3] = right; common[4] = left; }
        if (command.Color is var (r, g, b)) { common[0] |= 0x02; common[5] = r; common[6] = g; common[7] = b; }

        if (wireless) WriteChecksum(report);
        return report;
    }

    // CRC32 des rapports de sortie Bluetooth Sony (amorce 0xA2), placé dans les 4 derniers octets.
    private static void WriteChecksum(byte[] report)
    {
        uint crc = uint.MaxValue;
        void Add(byte value)
        {
            crc ^= value;
            for (int bit = 0; bit < 8; bit++) crc = (crc >> 1) ^ ((crc & 1) != 0 ? 0xEDB88320u : 0);
        }
        Add(0xA2);
        for (int i = 0; i < report.Length - 4; i++) Add(report[i]);
        BinaryPrimitives.WriteUInt32LittleEndian(report.AsSpan(report.Length - 4), ~crc);
    }
}

// ============================================================================
// FIN FONCTIONNALITÉ : BARRE LUMINEUSE ET LED
// ============================================================================
