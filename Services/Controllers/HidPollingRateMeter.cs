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
    // shortcut: vérification toutes les 1 ms, donc 1000 Hz au maximum.
    public static HidPollingRateMeter ForXbox() => new();

    private void MeasureXInput()
    {
        bool fine = TimeBeginPeriod(1) == 0; // sans cela, Sleep(1) durerait environ 15 ms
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
                Thread.Sleep(1);
                double seconds = window.Elapsed.TotalSeconds;
                if (seconds < 0.25) continue;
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
            if (fine) TimeEndPeriod(1);
            latest = null;
            unavailable = true;
        }
    }

    [System.Runtime.InteropServices.DllImport("winmm.dll", EntryPoint = "timeBeginPeriod")]
    private static extern uint TimeBeginPeriod(uint milliseconds);

    [System.Runtime.InteropServices.DllImport("winmm.dll", EntryPoint = "timeEndPeriod")]
    private static extern uint TimeEndPeriod(uint milliseconds);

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
