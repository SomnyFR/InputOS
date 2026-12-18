using System.Runtime.InteropServices;

namespace InputOS.Services;

// ============================================================================
// FONCTIONNALITÉ : LECTURE DES BOUTONS XBOX EN ARRIÈRE-PLAN (XINPUT)
// ============================================================================

// XInput répond même quand InputOS n'est pas au premier plan, contrairement à Windows.Gaming.Input.
// Il n'indique pas à quel modèle correspond chaque emplacement : on ne lit que s'il y a une seule manette.
// Le bouton Xbox, Partage et les palettes ne sont pas transmis.
public static class XInputReader
{
    // Index de la seule manette XInput connectée ; null s'il y en a zéro ou plusieurs.
    public static uint? SingleConnected()
    {
        uint? found = null;
        for (uint index = 0; index < 4; index++)
        {
            if (XInputGetState(index, out _) != 0) continue;
            if (found != null) return null;
            found = index;
        }
        return found;
    }

    public static int ConnectedCount() => Enumerable.Range(0, 4).Count(index => XInputGetState((uint)index, out _) == 0);

    // Numéro qui change à chaque nouvel état reçu de la manette ; null si déconnectée.
    public static uint? PacketNumber(uint index) => XInputGetState(index, out State state) == 0 ? state.Packet : null;

    public static uint? Read(uint index) => XInputGetState(index, out State state) == 0
        ? Translate(state.Gamepad.Buttons, state.Gamepad.LeftTrigger, state.Gamepad.RightTrigger) : null;

    // Bits dans l'ordre de ButtonMappingService.Buttons (A = Cross, B = Circle, View = Create, Menu = Options).
    public static uint Translate(ushort buttons, byte leftTrigger, byte rightTrigger)
    {
        ushort[] masks = [0x1000, 0x2000, 0x4000, 0x8000, 0x0001, 0x0002, 0x0004, 0x0008, 0x0100, 0x0200, 0, 0, 0x0040, 0x0080, 0x0020, 0x0010];
        uint bits = 0;
        for (int i = 0; i < masks.Length; i++)
            if ((buttons & masks[i]) != 0) bits |= 1u << i;
        if (leftTrigger > 30) bits |= 1u << 10; // seuil recommandé par XInput
        if (rightTrigger > 30) bits |= 1u << 11;
        return bits;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct State { public uint Packet; public Pad Gamepad; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Pad { public ushort Buttons; public byte LeftTrigger, RightTrigger; public short LeftX, LeftY, RightX, RightY; }

    [DllImport("xinput1_4.dll")]
    private static extern uint XInputGetState(uint index, out State state);
}

// ============================================================================
// FIN FONCTIONNALITÉ : LECTURE XINPUT
// ============================================================================
