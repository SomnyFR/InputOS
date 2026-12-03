namespace InputOS.Services;

// ============================================================================
// FONCTIONNALITÉ : EFFETS DES GÂCHETTES ADAPTATIVES (DUALSENSE)
// ============================================================================

// Blocs de 11 octets d'après le générateur publié par John « Nielk1 » Klein (licence MIT) :
// https://gist.github.com/Nielk1/6d54cc2c00d2201ccb8c2720ad7538db
// La course est découpée en 10 zones ; la force va de 1 à 8. Les valeurs hors limites sont ramenées dans l'intervalle.
public static class TriggerEffects
{
    public static byte[] Off() { var block = new byte[11]; block[0] = 0x05; return block; }

    // Résistance de la zone « position » jusqu'au fond.
    public static byte[] Feedback(int position, int strength) =>
        Zones(0x21, Math.Clamp(position, 0, 9), Math.Clamp(strength, 1, 8));

    // Point dur entre deux zones, comme une détente.
    public static byte[] Weapon(int start, int strength)
    {
        start = Math.Clamp(start, 2, 7);
        int end = Math.Min(start + 2, 8);
        var block = new byte[11];
        block[0] = 0x25;
        int zones = (1 << start) | (1 << end);
        block[1] = (byte)zones;
        block[2] = (byte)(zones >> 8);
        block[3] = (byte)(Math.Clamp(strength, 1, 8) - 1);
        return block;
    }

    public static byte[] Vibration(int position, int amplitude, int frequency)
    {
        byte[] block = Zones(0x26, Math.Clamp(position, 0, 9), Math.Clamp(amplitude, 1, 8));
        block[9] = (byte)Math.Clamp(frequency, 1, 255);
        return block;
    }

    private static byte[] Zones(byte mode, int position, int strength)
    {
        int active = 0;
        uint forces = 0;
        for (int zone = position; zone < 10; zone++)
        {
            active |= 1 << zone;
            forces |= (uint)(strength - 1) << (3 * zone);
        }
        var block = new byte[11];
        block[0] = mode;
        block[1] = (byte)active;
        block[2] = (byte)(active >> 8);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(block.AsSpan(3), forces);
        return block;
    }
}

// ============================================================================
// FIN FONCTIONNALITÉ : EFFETS DES GÂCHETTES ADAPTATIVES
// ============================================================================
