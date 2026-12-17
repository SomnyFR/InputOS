using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace InputOS.Services;

// ============================================================================
// FONCTIONNALITÉ : ASSOCIATION DES BOUTONS (CLAVIER, SOURIS, MACROS, LANCEMENTS)
// ============================================================================

public enum ButtonActionType { None, Keys, MouseLeft, MouseRight, MouseMiddle, WheelUp, WheelDown, Macro, Launch }

// Value : touches « 17+67 » (codes Windows), macro « 17+67,17+86 », ou chemin du programme à lancer.
public sealed record ButtonAction(ButtonActionType Type, string Value = "");

public enum MapKind { KeysDown, KeysUp, MouseDown, MouseUp, Wheel, Macro, Launch }

public readonly record struct MapEvent(MapKind Kind, string Value);

public static class ButtonMappingService
{
    // Ordre des bits de MotionSample.Buttons.
    public static readonly string[] Buttons =
    [
        "Cross", "Circle", "Square", "Triangle", "Up", "Down", "Left", "Right",
        "L1", "R1", "L2", "R2", "L3", "R3", "Create", "Options", "PS", "Touchpad", "Mic"
    ];

    // Page « Boutons » ouverte : un appui y choisit le bouton à régler et n'envoie rien (un « Entrée » ou un clic
    // agirait sur la page). La page renouvelle la pause sans cesse : fermée, les actions reprennent d'elles-mêmes.
    private static long pausedUntil;

    public static bool Paused => Environment.TickCount64 < Volatile.Read(ref pausedUntil);

    public static void Pause() => Volatile.Write(ref pausedUntil, Environment.TickCount64 + 500);

    private static readonly Dictionary<string, ButtonAction> NoActions = [];

    public static Dictionary<string, ButtonAction> Effective(Dictionary<string, ButtonAction> actions) => Paused ? NoActions : actions;

    private static string FilePath(ushort vendor, ushort product, bool wireless) => Path.Combine(
        LightSettingsService.Directory, $"{vendor:X4}_{product:X4}_{(wireless ? "SansFil" : "USB")}_buttons.json");

    private sealed record Saved(int Version, Dictionary<string, ButtonAction> Actions);

    public static Dictionary<string, ButtonAction> Load(ushort vendor, ushort product, bool wireless)
    {
        try
        {
            string path = FilePath(vendor, product, wireless);
            if (File.Exists(path) && JsonSerializer.Deserialize<Saved>(File.ReadAllText(path)) is { Version: 1, Actions: { } actions })
                return actions.Where(a => Buttons.Contains(a.Key) && a.Value is { Type: not ButtonActionType.None, Value: not null })
                    .ToDictionary(a => a.Key, a => a.Value);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { }
        return [];
    }

    public static void Save(ushort vendor, ushort product, bool wireless, Dictionary<string, ButtonAction> actions)
    {
        LogChanges(Load(vendor, product, wireless), actions);
        try
        {
            Directory.CreateDirectory(LightSettingsService.Directory);
            File.WriteAllText(FilePath(vendor, product, wireless), JsonSerializer.Serialize(
                new Saved(1, actions.Where(a => a.Value.Type != ButtonActionType.None).ToDictionary(a => a.Key, a => a.Value)),
                new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    // Journal : le type d'action et le nom d'un programme, jamais les touches choisies.
    private static void LogChanges(Dictionary<string, ButtonAction> before, Dictionary<string, ButtonAction> after)
    {
        string[] names = ["Aucune", "Touche ou raccourci", "Clic gauche", "Clic droit", "Clic molette",
            "Molette vers le haut", "Molette vers le bas", "Macro (suite de touches)", "Lancer un programme"];
        foreach (string button in Buttons)
        {
            ButtonAction old = before.GetValueOrDefault(button) ?? new(ButtonActionType.None);
            ButtonAction now = after.GetValueOrDefault(button) ?? new(ButtonActionType.None);
            if (old == now) continue;
            string action = LocalizationService.Tr(names[(int)now.Type]);
            if (now is { Type: ButtonActionType.Launch, Value.Length: > 0 }) action += " (" + Path.GetFileName(now.Value) + ")";
            string shown = button switch
            {
                "Cross" => "✕", "Circle" => "○", "Square" => "□", "Triangle" => "△",
                "Up" => "↑", "Down" => "↓", "Left" => "←", "Right" => "→",
                "Touchpad" => LocalizationService.Tr("Appui sur le pavé"), "Mic" => LocalizationService.Tr("Micro"),
                _ => button
            };
            EventJournal.Add("Boutons — {0} : {1}", shown, action);
        }
    }

    // « 17+67,17+86 » -> suites de codes de touches ; les valeurs invalides sont ignorées.
    public static List<ushort[]> Chords(string value) => value.Split(',', StringSplitOptions.RemoveEmptyEntries)
        .Select(chord => chord.Split('+').Select(code => ushort.TryParse(code, out ushort key) && key is > 0 and < 255 ? key : (ushort)0)
            .Where(key => key != 0).ToArray())
        .Where(chord => chord.Length > 0).Take(50).ToList();
}

// Transforme les appuis et relâchements en événements. Sans accès matériel : testable.
public sealed class ButtonMapper
{
    private uint previous;
    private bool started;
    private readonly Dictionary<int, MapEvent> held = new();

    public List<MapEvent> Process(uint buttons, IReadOnlyDictionary<string, ButtonAction> actions)
    {
        List<MapEvent> events = [];
        // Un bouton déjà enfoncé au démarrage ne déclenche rien.
        if (!started) { started = true; previous = buttons; return events; }
        for (int i = 0; i < ButtonMappingService.Buttons.Length; i++)
        {
            bool now = (buttons & (1u << i)) != 0, before = (previous & (1u << i)) != 0;
            if (now == before) continue;
            if (!now)
            {
                if (held.Remove(i, out MapEvent release)) events.Add(release);
                continue;
            }
            if (!actions.TryGetValue(ButtonMappingService.Buttons[i], out ButtonAction? action)) continue;
            switch (action.Type)
            {
                case ButtonActionType.Keys when action.Value.Length > 0:
                    events.Add(new(MapKind.KeysDown, action.Value));
                    held[i] = new(MapKind.KeysUp, action.Value);
                    break;
                case ButtonActionType.MouseLeft or ButtonActionType.MouseRight or ButtonActionType.MouseMiddle:
                    string button = action.Type.ToString();
                    events.Add(new(MapKind.MouseDown, button));
                    held[i] = new(MapKind.MouseUp, button);
                    break;
                case ButtonActionType.WheelUp: events.Add(new(MapKind.Wheel, "120")); break;
                case ButtonActionType.WheelDown: events.Add(new(MapKind.Wheel, "-120")); break;
                case ButtonActionType.Macro when action.Value.Length > 0: events.Add(new(MapKind.Macro, action.Value)); break;
                case ButtonActionType.Launch when action.Value.Length > 0: events.Add(new(MapKind.Launch, action.Value)); break;
            }
        }
        previous = buttons;
        return events;
    }

    // Tout ce qui est encore maintenu doit être relâché à l'arrêt.
    public List<MapEvent> ReleaseAll()
    {
        List<MapEvent> events = held.Values.ToList();
        held.Clear();
        return events;
    }
}

// Envoi au clavier et à la souris de Windows.
public static class InputSender
{
    private const uint MoveFlag = 0x0001, LeftDown = 0x0002, LeftUp = 0x0004, RightDown = 0x0008, RightUp = 0x0010,
        MiddleDown = 0x0020, MiddleUp = 0x0040, WheelFlag = 0x0800, ExtendedKey = 0x0001, KeyUp = 0x0002;

    public static void Execute(MapEvent e)
    {
        switch (e.Kind)
        {
            case MapKind.KeysDown:
            case MapKind.KeysUp:
                foreach (ushort[] chord in ButtonMappingService.Chords(e.Value).Take(1)) Keys(chord, e.Kind == MapKind.KeysDown);
                break;
            case MapKind.MouseDown:
            case MapKind.MouseUp:
                bool down = e.Kind == MapKind.MouseDown;
                MouseEvent(e.Value switch
                {
                    "MouseRight" => down ? RightDown : RightUp,
                    "MouseMiddle" => down ? MiddleDown : MiddleUp,
                    _ => down ? LeftDown : LeftUp
                }, 0, 0, 0);
                break;
            case MapKind.Wheel:
                if (int.TryParse(e.Value, out int amount)) MouseEvent(WheelFlag, 0, 0, amount);
                break;
            case MapKind.Macro:
                // En arrière-plan pour ne pas retarder la lecture de la manette.
                _ = Task.Run(() =>
                {
                    foreach (ushort[] chord in ButtonMappingService.Chords(e.Value))
                    {
                        Keys(chord, true);
                        Thread.Sleep(30);
                        Keys(chord, false);
                        Thread.Sleep(40);
                    }
                });
                break;
            case MapKind.Launch:
                _ = Task.Run(() =>
                {
                    try
                    {
                        if (File.Exists(e.Value)) Process.Start(new ProcessStartInfo(e.Value)
                            { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(e.Value)! });
                    }
                    catch (Exception) { }
                });
                break;
        }
    }

    public static void Move(int dx, int dy, int wheel)
    {
        if ((dx | dy) != 0) MouseEvent(MoveFlag, dx, dy, 0);
        if (wheel != 0) MouseEvent(WheelFlag, 0, 0, wheel);
    }

    public static void Left(bool down) => MouseEvent(down ? LeftDown : LeftUp, 0, 0, 0);

    public static void RightClick() { MouseEvent(RightDown, 0, 0, 0); MouseEvent(RightUp, 0, 0, 0); }

    private static void Keys(ushort[] chord, bool down)
    {
        foreach (ushort key in down ? chord : chord.Reverse().ToArray())
        {
            uint flags = down ? 0 : KeyUp;
            // Flèches, navigation, touches Windows, Ctrl et Alt de droite.
            if (key is >= 0x21 and <= 0x2E or 0x5B or 0x5C or 0xA3 or 0xA5) flags |= ExtendedKey;
            Send(new Input { Type = 1, Data = new Union { Keyboard = new KeyboardInput { Key = key, Scan = (ushort)MapVirtualKey(key, 0), Flags = flags } } });
        }
    }

    private static void MouseEvent(uint flags, int dx, int dy, int data) =>
        Send(new Input { Type = 0, Data = new Union { Mouse = new MouseInput { Dx = dx, Dy = dy, Data = data, Flags = flags } } });

    private static void Send(Input input) => SendInput(1, [input], Marshal.SizeOf<Input>());

    // Structure INPUT de Windows (40 octets en 64 bits).
    [StructLayout(LayoutKind.Sequential)]
    private struct Input { public uint Type; public Union Data; }

    [StructLayout(LayoutKind.Explicit)]
    private struct Union
    {
        [FieldOffset(0)] public MouseInput Mouse;
        [FieldOffset(0)] public KeyboardInput Keyboard;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput { public int Dx, Dy, Data; public uint Flags, Time; public IntPtr Extra; }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInput { public ushort Key, Scan; public uint Flags, Time; public IntPtr Extra; }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, Input[] inputs, int size);

    [DllImport("user32.dll")]
    private static extern uint MapVirtualKey(uint code, uint type);
}

// ============================================================================
// FIN FONCTIONNALITÉ : ASSOCIATION DES BOUTONS
// ============================================================================
