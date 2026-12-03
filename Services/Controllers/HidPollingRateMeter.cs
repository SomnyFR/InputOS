using System.Diagnostics;
using HidSharp;

namespace InputOS.Services;

// ============================================================================
// FONCTIONNALITÉ : MESURE DE LA FRÉQUENCE DES RAPPORTS HID (LECTURE SEULE)
// ============================================================================

// Compte les rapports d’entrée reçus par fenêtres de 100 ms. Rien n'est envoyé à la manette.
public sealed class HidPollingRateMeter : IDisposable
{
    // Hz = rapports par seconde sur la dernière fenêtre ; WorstGapMs = plus long silence de la fenêtre.
    public sealed record Sample(double Hz, double WorstGapMs);

    private readonly CancellationTokenSource cancellation = new();
    private volatile Sample? latest;
    private volatile bool unavailable;

    // null : première mesure en cours (ou mesure impossible, voir Unavailable).
    public Sample? Latest => latest;
    public bool Unavailable => unavailable;

    public HidPollingRateMeter(ushort vendor, ushort product, string identity)
    {
        _ = Task.Run(() => Measure(vendor, product, identity));
    }

    private HidPollingRateMeter() => _ = Task.Factory.StartNew(MeasureXInput, TaskCreationOptions.LongRunning);

    // Manette Xbox : pas de rapports HID lisibles, on compte les changements d'état XInput.
    // Ils n'arrivent que lorsque la manette change : mesure valable en bougeant un stick sans arrêt.
    // shortcut: vérification environ 1000 fois par seconde, donc 1000 Hz au maximum.
    public static HidPollingRateMeter ForXbox() => new();

    private void MeasureXInput()
    {
        // Minuterie haute résolution : Sleep(1) dure sinon 8 à 15 ms et plafonnait la mesure vers 64 ou 128 Hz.
        IntPtr clock = CreateWaitableTimerEx(IntPtr.Zero, null, HighResolution, TimerAccess);
        try
        {
            if (XInputReader.SingleConnected() is not uint index) return;
            var window = Stopwatch.StartNew();
            uint? previous = XInputReader.PacketNumber(index);
            long last = 0;
            int count = 0;
            double worst = 0;
            while (!cancellation.IsCancellationRequested && XInputReader.PacketNumber(index) is uint packet)
            {
                if (packet != previous)
                {
                    long now = Stopwatch.GetTimestamp();
                    if (last != 0) worst = Math.Max(worst, Stopwatch.GetElapsedTime(last, now).TotalMilliseconds);
                    last = now;
                    previous = packet;
                    count++;
                }
                Pause(clock);
                double seconds = window.Elapsed.TotalSeconds;
                if (seconds < 1) continue; // fenêtre d’une seconde : à 125 Hz, 250 ms ne donnaient que des pas de 4 Hz
                latest = new Sample(count / seconds, worst);
                window.Restart();
                count = 0;
                worst = 0;
            }
        }
        catch (Exception)
        {
            // XInput indisponible : la mesure s'arrête.
        }
        finally
        {
            if (clock != IntPtr.Zero) CloseHandle(clock);
            latest = null;
            unavailable = true;
        }
    }

    private const uint HighResolution = 0x2, TimerAccess = 0x1F0003;

    // Attente d'environ 0,5 ms (Windows 10 1803 ou plus récent), sinon 1 ms au mieux.
    private static void Pause(IntPtr clock)
    {
        long due = -5000; // unités de 100 ns, négatif : délai relatif
        if (clock != IntPtr.Zero && SetWaitableTimer(clock, ref due, 0, IntPtr.Zero, IntPtr.Zero, false))
            WaitForSingleObject(clock, 100);
        else
            Thread.Sleep(1);
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", EntryPoint = "CreateWaitableTimerExW", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern IntPtr CreateWaitableTimerEx(IntPtr security, string? name, uint flags, uint access);

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern bool SetWaitableTimer(IntPtr timer, ref long dueTime, int period, IntPtr routine, IntPtr argument, bool resume);

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);

    private void Measure(ushort vendor, ushort product, string identity)
    {
        try
        {
            var devices = DeviceList.Local.GetHidDevices(vendor, product)
                .Where(device => device.GetMaxInputReportLength() > 0).ToArray();
            var matched = devices.Where(device =>
                device.DevicePath.Equals(identity, StringComparison.OrdinalIgnoreCase)).ToArray();
            // Ne jamais mesurer arbitrairement une autre manette du même modèle.
            var device = matched.Length == 1 ? matched[0] : devices.Length == 1 ? devices[0] : null;
            if (device == null || !device.TryOpen(out HidStream stream)) return;
            using (stream)
            {
                stream.ReadTimeout = 100;
                var report = new byte[device.GetMaxInputReportLength()];
                var window = Stopwatch.StartNew();
                long previous = 0;
                int count = 0;
                double worst = 0;
                while (!cancellation.IsCancellationRequested)
                {
                    try
                    {
                        if (stream.Read(report, 0, report.Length) > 0)
                        {
                            long now = Stopwatch.GetTimestamp();
                            if (previous != 0)
                                worst = Math.Max(worst, Stopwatch.GetElapsedTime(previous, now).TotalMilliseconds);
                            previous = now;
                            count++;
                        }
                    }
                    catch (TimeoutException) { }

                    double seconds = window.Elapsed.TotalSeconds;
                    if (seconds < 0.1) continue; // 10 mesures par seconde
                    latest = new Sample(count / seconds, worst);
                    window.Restart();
                    count = 0;
                    worst = 0;
                }
            }
        }
        catch (Exception)
        {
            // Manette débranchée ou accès HID refusé : la mesure s'arrête, le reste continue.
        }
        finally
        {
            latest = null;
            unavailable = true;
        }
    }

    public void Dispose() => cancellation.Cancel();
}

// ============================================================================
// FIN FONCTIONNALITÉ : MESURE DE LA FRÉQUENCE DES RAPPORTS HID
// ============================================================================
