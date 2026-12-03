using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using HidSharp;
using Windows.Gaming.Input;

namespace InputOS.Services;

// ============================================================================
// FONCTIONNALITÉ : PAVÉ TACTILE ET GYROSCOPE VERS LA SOURIS DE WINDOWS
// ============================================================================

// GyroMode : 0 désactivé, 1 toujours, 2 en maintenant L2, 3 en maintenant R2, 4 en touchant le pavé.
public sealed record MotionSettings(
    int Version = 1, bool TouchMouse = false, double TouchSpeed = 50, bool Tap = true, bool Scroll = true,
    int GyroMode = 0, double GyroSpeed = 50, bool GyroInvertY = false)
{
    public bool Active => TouchMouse || GyroMode != 0;
}

public readonly record struct Finger(bool Down, int Id, int X, int Y);

// Vitesses de rotation en degrés par seconde (approximation sans calibrage d'usine).
public readonly record struct MotionSample(
    Finger First, Finger Second, bool PadClick, double Pitch, double Yaw, double L2, double R2);

public readonly record struct MouseOutput(int Dx, int Dy, int Wheel, bool? Left, bool LeftClick, bool RightClick);

// Positions des champs : pilote Sony du noyau Linux (hid-playstation.c).
public static class MotionReport
{
    public static MotionSample? Parse(byte[] report, int length, bool dualShock4)
    {
        int start, touch;
        if (dualShock4)
        {
            if (length >= 43 && report[0] == 0x01) { start = 1; touch = 35; }
            else if (length >= 45 && report[0] == 0x11) { start = 3; touch = 37; }
            else return null;
        }
        else
        {
            if (length >= 64 && report[0] == 0x01) start = 1;
            else if (length >= 78 && report[0] == 0x31) start = 2;
            else return null;
            touch = start + 32;
        }

        int gyro = start + (dualShock4 ? 12 : 15);
        double Rate(int offset) => BitConverter.ToInt16(report, offset) / 16.4;
        return new MotionSample(
            ReadFinger(report, touch), ReadFinger(report, touch + 4),
            (report[start + (dualShock4 ? 6 : 9)] & 0x02) != 0,
            Rate(gyro), Rate(gyro + 2),
            report[start + (dualShock4 ? 7 : 4)] / 255d, report[start + (dualShock4 ? 8 : 5)] / 255d);
    }

    private static Finger ReadFinger(byte[] report, int offset) => new(
        (report[offset] & 0x80) == 0, report[offset] & 0x7F,
        report[offset + 1] | ((report[offset + 2] & 0x0F) << 8),
        (report[offset + 2] >> 4) | (report[offset + 3] << 4));
}

// Transforme les mesures en actions de souris. Sans accès matériel : testable.
public sealed class MouseTranslator
{
    private const double TapMilliseconds = 250, TapTravel = 40, GyroNoise = 3; // °/s : dérive au repos mesurée jusqu’à ~1,7
    private MotionSample previous;
    private double x, y, wheel, travel, touchStart;
    private int fingers;
    private bool pressed;

    public MouseOutput Process(MotionSample sample, MotionSettings settings, double nowMs, double seconds)
    {
        bool leftClick = false, rightClick = false;
        bool? left = null;
        int count = (sample.First.Down ? 1 : 0) + (sample.Second.Down ? 1 : 0);
        int before = (previous.First.Down ? 1 : 0) + (previous.Second.Down ? 1 : 0);

        if (settings.TouchMouse)
        {
            if (before == 0 && count > 0) { touchStart = nowMs; travel = 0; fingers = 0; }
            fingers = Math.Max(fingers, count);
            if (sample.First.Down && previous.First.Down && sample.First.Id == previous.First.Id)
            {
                int dx = sample.First.X - previous.First.X, dy = sample.First.Y - previous.First.Y;
                travel += Math.Abs(dx) + Math.Abs(dy);
                if (count == 1)
                {
                    double speed = settings.TouchSpeed / 50;
                    x += dx * speed;
                    y += dy * speed;
                }
                else if (settings.Scroll) wheel -= dy * 1.2;
            }
            if (before > 0 && count == 0 && settings.Tap && !pressed &&
                nowMs - touchStart <= TapMilliseconds && travel <= TapTravel)
            {
                leftClick = fingers == 1;
                rightClick = fingers == 2;
            }
            if (sample.PadClick != pressed) { pressed = sample.PadClick; left = pressed; touchStart = double.MinValue; }
        }
        else if (pressed) { pressed = false; left = false; }

        bool gyro = settings.GyroMode switch
        {
            1 => true, 2 => sample.L2 > 0.3, 3 => sample.R2 > 0.3, 4 => sample.First.Down, _ => false
        };
        if (gyro)
        {
            double pixelsPerDegree = settings.GyroSpeed / 50 * 20;
            if (Math.Abs(sample.Yaw) > GyroNoise) x -= sample.Yaw * pixelsPerDegree * seconds;
            if (Math.Abs(sample.Pitch) > GyroNoise)
                y -= sample.Pitch * pixelsPerDegree * seconds * (settings.GyroInvertY ? -1 : 1);
        }

        previous = sample;
        // Les fractions de pixel sont gardées pour les rapports suivants.
        int moveX = (int)x, moveY = (int)y, notches = (int)wheel;
        x -= moveX; y -= moveY; wheel -= notches;
        return new MouseOutput(moveX, moveY, notches, left, leftClick, rightClick);
    }

    // true : le bouton gauche est maintenu par la manette et doit être relâché à l'arrêt.
    public bool HoldingLeft => pressed;
}

public static class MotionSettingsService
{
    private static string FilePath(ushort vendor, ushort product, bool wireless) => Path.Combine(
        LightSettingsService.Directory, $"{vendor:X4}_{product:X4}_{(wireless ? "SansFil" : "USB")}_motion.json");

    public static MotionSettings Load(ushort vendor, ushort product, bool wireless)
    {
        try
        {
            string path = FilePath(vendor, product, wireless);
            if (File.Exists(path) && JsonSerializer.Deserialize<MotionSettings>(File.ReadAllText(path)) is { Version: 1 } saved)
                return saved;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { }
        return new MotionSettings();
    }

    public static void Save(ushort vendor, ushort product, bool wireless, MotionSettings settings)
    {
        try
        {
            Directory.CreateDirectory(LightSettingsService.Directory);
            File.WriteAllText(FilePath(vendor, product, wireless),
                JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

// Lit une manette Sony en arrière-plan et pilote la souris selon ses réglages.
public sealed class MotionDevice : IDisposable
{
    private static readonly Dictionary<string, MotionDevice> running = new();
    private static bool exitHooked;

    private readonly CancellationTokenSource cancellation = new();
    private volatile MotionSettings settings = new();
    private object? latest;
    private volatile bool stopped;
    private bool preview;

    public MotionSample? Latest => (MotionSample?)Volatile.Read(ref latest);

    public static bool IsSupported(ushort vendor, ushort product) => ControllerLedService.IsSupported(vendor, product);

    // Démarre, met à jour ou arrête la lecture d'une manette. preview : la page est ouverte et affiche les mesures.
    // À appeler depuis le fil de l'interface.
    public static MotionDevice? Update(RawGameController controller, MotionSettings wanted, bool preview)
    {
        ushort vendor = controller.HardwareVendorId, product = controller.HardwareProductId;
        if (!IsSupported(vendor, product)) return null;
        string identity = controller.NonRoamableId;
        running.TryGetValue(identity, out MotionDevice? device);
        if (device is { stopped: true }) { running.Remove(identity); device = null; }
        if (!wanted.Active && !preview)
        {
            device?.Dispose();
            running.Remove(identity);
            return null;
        }
        if (!exitHooked && System.Windows.Application.Current is { } application)
        {
            // À la fermeture d'InputOS, laisser le temps de relâcher un bouton de souris maintenu.
            exitHooked = true;
            application.Exit += (_, _) => { StopAll(); Thread.Sleep(150); };
        }
        if (device == null)
        {
            device = running[identity] = new MotionDevice();
            MotionDevice created = device;
            bool wireless = controller.IsWireless;
            _ = Task.Factory.StartNew(() => created.Read(vendor, product, identity, wireless), TaskCreationOptions.LongRunning);
        }
        device.settings = wanted;
        device.preview = preview;
        return device;
    }

    public static void StopAll()
    {
        foreach (MotionDevice device in running.Values) device.Dispose();
        running.Clear();
    }

    private void Read(ushort vendor, ushort product, string identity, bool wireless)
    {
        MouseTranslator translator = new();
        try
        {
            bool dualShock4 = !ControllerLedService.IsDualSense(vendor, product);
            var devices = DeviceList.Local.GetHidDevices(vendor, product)
                .Where(d => d.GetMaxInputReportLength() >= 64).ToArray();
            var matched = devices.Where(d => d.DevicePath.Equals(identity, StringComparison.OrdinalIgnoreCase)).ToArray();
            // Ne jamais lire une autre manette du même modèle à la place.
            var hid = matched.Length == 1 ? matched[0] : devices.Length == 1 ? devices[0] : null;
            if (hid == null || !hid.TryOpen(out HidStream stream)) return;
            using (stream)
            {
                stream.ReadTimeout = 100;
                if (wireless && !dualShock4)
                {
                    stream.WriteTimeout = 100;
                    stream.Write(DualSenseMicrophoneReader.CreateBluetoothEnableReport());
                }
                var report = new byte[hid.GetMaxInputReportLength()];
                long last = Stopwatch.GetTimestamp(), sent = last;
                int dx = 0, dy = 0, wheel = 0;
                while (!cancellation.IsCancellationRequested)
                {
                    int length;
                    try { length = stream.Read(report, 0, report.Length); }
                    catch (TimeoutException) { continue; }
                    if (MotionReport.Parse(report, length, dualShock4) is not { } sample) continue;
                    Volatile.Write(ref latest, sample);

                    long now = Stopwatch.GetTimestamp();
                    double seconds = Math.Min(Stopwatch.GetElapsedTime(last, now).TotalSeconds, 0.05);
                    last = now;
                    MouseOutput output = translator.Process(sample, settings, now * 1000.0 / Stopwatch.Frequency, seconds);
                    dx += output.Dx; dy += output.Dy; wheel += output.Wheel;
                    if (output.Left is bool down) Mouse.Left(down);
                    if (output.LeftClick) { Mouse.Left(true); Mouse.Left(false); }
                    if (output.RightClick) Mouse.RightClick();
                    // Jusqu'à 8000 rapports par seconde : la souris est mise à jour toutes les 4 ms.
                    if ((dx | dy | wheel) != 0 && Stopwatch.GetElapsedTime(sent, now).TotalMilliseconds >= 4)
                    {
                        Mouse.Move(dx, dy, wheel);
                        dx = dy = wheel = 0;
                        sent = now;
                    }
                }
            }
        }
        catch (Exception)
        {
            // Manette débranchée ou accès refusé : la lecture s'arrête, elle reprendra à la prochaine détection.
        }
        finally
        {
            if (translator.HoldingLeft) Mouse.Left(false);
            Volatile.Write(ref latest, null);
            stopped = true;
        }
    }

    public void Dispose() => cancellation.Cancel();

    private static class Mouse
    {
        private const uint MoveFlag = 0x0001, LeftDown = 0x0002, LeftUp = 0x0004, RightDown = 0x0008, RightUp = 0x0010, WheelFlag = 0x0800;

        public static void Move(int dx, int dy, int wheel)
        {
            if ((dx | dy) != 0) Send(MoveFlag, dx, dy, 0);
            if (wheel != 0) Send(WheelFlag, 0, 0, wheel);
        }

        public static void Left(bool down) => Send(down ? LeftDown : LeftUp, 0, 0, 0);

        public static void RightClick() { Send(RightDown, 0, 0, 0); Send(RightUp, 0, 0, 0); }

        private static void Send(uint flags, int dx, int dy, int data)
        {
            var input = new Input { Type = 0, Mouse = new MouseInput { Dx = dx, Dy = dy, Data = data, Flags = flags } };
            SendInput(1, [input], Marshal.SizeOf<Input>());
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Input
        {
            public uint Type;
            public MouseInput Mouse; // aligné comme la structure INPUT de Windows (40 octets en 64 bits)
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MouseInput
        {
            public int Dx, Dy, Data;
            public uint Flags, Time;
            public IntPtr Extra;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint count, Input[] inputs, int size);
    }
}

// ============================================================================
// FIN FONCTIONNALITÉ : PAVÉ TACTILE ET GYROSCOPE
// ============================================================================
