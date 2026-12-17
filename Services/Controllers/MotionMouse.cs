using System.Diagnostics;
using System.IO;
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
    Finger First, Finger Second, bool PadClick, double Pitch, double Yaw, double L2, double R2, uint Buttons = 0);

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
            report[start + (dualShock4 ? 7 : 4)] / 255d, report[start + (dualShock4 ? 8 : 5)] / 255d,
            ReadButtons(report, start + (dualShock4 ? 4 : 7), dualShock4));
    }

    // Bits dans l'ordre de ButtonMappingService.Buttons.
    private static uint ReadButtons(byte[] report, int offset, bool dualShock4)
    {
        byte face = report[offset], shoulder = report[offset + 1], other = report[offset + 2];
        int hat = face & 15; // 0 haut, puis dans le sens des aiguilles ; 8 relâchée
        uint bits = 0;
        void Set(int index, bool on) { if (on) bits |= 1u << index; }
        Set(0, (face & 0x20) != 0); Set(1, (face & 0x40) != 0); Set(2, (face & 0x10) != 0); Set(3, (face & 0x80) != 0);
        Set(4, hat is 7 or 0 or 1); Set(5, hat is 3 or 4 or 5); Set(6, hat is 5 or 6 or 7); Set(7, hat is 1 or 2 or 3);
        for (int i = 0; i < 8; i++) Set(8 + i, (shoulder & (1 << i)) != 0);
        Set(16, (other & 0x01) != 0); Set(17, (other & 0x02) != 0); Set(18, !dualShock4 && (other & 0x04) != 0);
        return bits;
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
        EventJournal.Changes("Pavé tactile", Load(vendor, product, wireless), settings);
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
    private volatile Dictionary<string, ButtonAction> actions = [];
    private bool preview;

    public MotionSample? Latest => (MotionSample?)Volatile.Read(ref latest);

    // Démarre, met à jour ou arrête la lecture d'une manette. preview : la page est ouverte et affiche les mesures.
    // À appeler depuis le fil de l'interface.
    public static MotionDevice? Update(RawGameController controller, MotionSettings wanted, bool preview)
    {
        ushort vendor = controller.HardwareVendorId, product = controller.HardwareProductId;
        if (UpdateGate.Blocked) return null;
        bool xbox = PersonalizationSupport.IsXbox(vendor);
        if (!xbox && !PersonalizationSupport.IsAvailable(vendor, product, controller.IsWireless)) return null;
        string identity = controller.NonRoamableId;
        running.TryGetValue(identity, out MotionDevice? device);
        if (device is { stopped: true }) { running.Remove(identity); device = null; }
        bool wireless = controller.IsWireless;
        Dictionary<string, ButtonAction> mapped = ButtonMappingService.Load(vendor, product, wireless);
        if (!wanted.Active && mapped.Count == 0 && !preview)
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
            _ = Task.Factory.StartNew(() => { if (xbox) created.ReadXbox(); else created.Read(vendor, product, identity, wireless); },
                TaskCreationOptions.LongRunning);
        }
        device.settings = wanted;
        device.actions = mapped;
        device.preview = preview;
        return device;
    }

    // Les associations de boutons viennent d'être enregistrées : les reprendre sans relancer la lecture.
    public static void ReloadMappings(RawGameController controller)
    {
        if (running.TryGetValue(controller.NonRoamableId, out MotionDevice? device))
            device.actions = ButtonMappingService.Load(controller.HardwareVendorId, controller.HardwareProductId, controller.IsWireless);
    }

    public static MotionDevice? Current(RawGameController controller) => running.GetValueOrDefault(controller.NonRoamableId);

    public static void StopAll()
    {
        foreach (MotionDevice device in running.Values) device.Dispose();
        running.Clear();
    }

    // Manette Xbox : boutons seulement, lus par XInput toutes les 4 ms.
    private void ReadXbox()
    {
        ButtonMapper mapper = new();
        try
        {
            if (XInputReader.SingleConnected() is not uint index)
            {
                EventJournal.Add("Boutons Xbox impossibles : il faut une seule manette Xbox connectée.");
                return;
            }
            EventJournal.Add("Lecture souris et boutons démarrée.");
            while (!cancellation.IsCancellationRequested && XInputReader.Read(index) is uint buttons)
            {
                Volatile.Write(ref latest, new MotionSample(default, default, false, 0, 0, 0, 0, buttons));
                foreach (MapEvent e in mapper.Process(buttons, ButtonMappingService.Effective(actions))) Execute(e);
                Thread.Sleep(4);
            }
        }
        catch (Exception)
        {
            // XInput indisponible : la lecture s'arrête, elle reprendra à la prochaine détection.
        }
        finally
        {
            foreach (MapEvent e in mapper.ReleaseAll()) InputSender.Execute(e);
            Volatile.Write(ref latest, null);
            stopped = true;
        }
    }

    private static void Execute(MapEvent e)
    {
        // Jamais les touches envoyées : seulement les macros et les programmes lancés.
        if (e.Kind == MapKind.Macro) EventJournal.Add("Macro jouée.");
        if (e.Kind == MapKind.Launch) EventJournal.Add("Programme lancé : {0}", Path.GetFileName(e.Value));
        InputSender.Execute(e);
    }

    private void Read(ushort vendor, ushort product, string identity, bool wireless)
    {
        MouseTranslator translator = new();
        ButtonMapper mapper = new();
        try
        {
            bool dualShock4 = !ControllerLedService.IsDualSense(vendor, product);
            var devices = DeviceList.Local.GetHidDevices(vendor, product)
                .Where(d => d.GetMaxInputReportLength() >= 64).ToArray();
            var matched = devices.Where(d => d.DevicePath.Equals(identity, StringComparison.OrdinalIgnoreCase)).ToArray();
            // Ne jamais lire une autre manette du même modèle à la place.
            var hid = matched.Length == 1 ? matched[0] : devices.Length == 1 ? devices[0] : null;
            if (hid == null || !hid.TryOpen(out HidStream stream))
            {
                EventJournal.Add("Lecture souris et boutons impossible : manette introuvable ou occupée.");
                return;
            }
            EventJournal.Add("Lecture souris et boutons démarrée.");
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
                    if (output.Left is bool down) InputSender.Left(down);
                    if (output.LeftClick) { InputSender.Left(true); InputSender.Left(false); }
                    if (output.RightClick) InputSender.RightClick();
                    foreach (MapEvent e in mapper.Process(sample.Buttons, ButtonMappingService.Effective(actions))) Execute(e);
                    // Jusqu'à 8000 rapports par seconde : la souris est mise à jour toutes les 4 ms.
                    if ((dx | dy | wheel) != 0 && Stopwatch.GetElapsedTime(sent, now).TotalMilliseconds >= 4)
                    {
                        InputSender.Move(dx, dy, wheel);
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
            if (translator.HoldingLeft) InputSender.Left(false);
            foreach (MapEvent e in mapper.ReleaseAll()) InputSender.Execute(e);
            Volatile.Write(ref latest, null);
            stopped = true;
            EventJournal.Add("Lecture souris et boutons arrêtée.");
        }
    }

    public void Dispose() => cancellation.Cancel();
}

// ============================================================================
// FIN FONCTIONNALITÉ : PAVÉ TACTILE ET GYROSCOPE
// ============================================================================
