using System.Windows.Threading;
using Windows.Gaming.Input;

namespace InputOS.Services;

// ============================================================================
// FONCTIONNALITÉ : EFFETS ENTRETENUS EN ARRIÈRE-PLAN (LUMIÈRE, LED, GÂCHETTES)
// ============================================================================

// Un moteur par manette, actif tant qu'InputOS tourne (fenêtre ouverte ou non).
// À utiliser depuis le fil de l'interface. En cas d'échec d'écriture, il n'insiste pas :
// il reprend au prochain changement ou à la prochaine détection.
public sealed class ControllerEffects
{
    // Index des listes « Mode de la barre lumineuse » et « LED du micro ».
    private const int BarFixed = 0, BarPulse = 1, BarSlowBlink = 2, BarFastBlink = 3, BarRainbow = 4,
        BarFollowSound = 5, BarFollowMute = 6;
    private const int MicPulse = 3, MicSlowBlink = 4, MicFastBlink = 5, MicFollowSound = 6, MicFollowMute = 7;

    private static readonly Dictionary<string, ControllerEffects> running = new();
    private static bool exitHooked;

    private readonly ushort vendor, product;
    private readonly string identity;
    private readonly bool wireless;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(40) };

    private LightSettings light = new();
    private LedCommand pending = new();
    private bool sending, triggersActive;
    private (byte, byte, byte)? lastColor;
    private bool? lastMic;
    private float barLoudest, micLoudest;
    private double barLevel;

    // Message à afficher si la page est ouverte (clé française, à traduire).
    public event Action<string>? Failed;
    public event Action? Succeeded;

    private ControllerEffects(RawGameController controller)
    {
        vendor = controller.HardwareVendorId;
        product = controller.HardwareProductId;
        identity = controller.NonRoamableId;
        wireless = controller.IsWireless;
        timer.Tick += (_, _) => Animate();
    }

    // Moteur de cette manette ; null si ses lumières ne sont pas prises en charge.
    public static ControllerEffects? Get(RawGameController controller)
    {
        if (UpdateGate.Blocked || !PersonalizationSupport.IsAvailable(controller.HardwareVendorId, controller.HardwareProductId, controller.IsWireless)) return null;
        if (running.TryGetValue(controller.NonRoamableId, out ControllerEffects? existing)) return existing;
        if (!exitHooked && System.Windows.Application.Current is { } application)
        {
            exitHooked = true;
            application.Exit += (_, _) => StopAll();
        }
        return running[controller.NonRoamableId] = new ControllerEffects(controller);
    }

    // Manette détectée : renvoyer tout ce qui est enregistré. Sans sauvegarde, rien n'est envoyé.
    public static void Start(RawGameController controller)
    {
        if (Get(controller) is not { } effects) return;
        effects.timer.Stop();
        if (LightSettingsService.Load(effects.vendor, effects.product, effects.wireless) is { } saved)
        {
            EventJournal.Add("Réglages de lumière renvoyés à la manette.");
            effects.ApplyLight(saved);
        }
        if (!ControllerLedService.IsDualSense(effects.vendor, effects.product)) return;
        VibrationSettings vibration = VibrationSettingsService.Load(effects.vendor, effects.product, effects.wireless);
        if (vibration.Left is { Effect: > 0 } || vibration.Right is { Effect: > 0 })
        {
            EventJournal.Add("Effets de gâchettes réappliqués.");
            effects.ApplyTriggers(VibrationSettingsService.Effect(vibration.Left), VibrationSettingsService.Effect(vibration.Right));
        }
    }

    // Fermeture réelle d'InputOS (ou effacement des personnalisations) : remettre au repos ce qu'il animait.
    public static void StopAll()
    {
        foreach (ControllerEffects effects in running.Values) effects.Release();
        running.Clear();
    }

    // Arrêter le moteur de cette manette (ses animations et ses effets).
    public static void Forget(RawGameController controller)
    {
        if (running.Remove(controller.NonRoamableId, out ControllerEffects? effects)) effects.Release();
    }

    public void ApplyLight(LightSettings settings)
    {
        LightSettings previous = light;
        light = settings;
        lastColor = null;
        lastMic = null;

        LedCommand command = LightSettingsService.ToCommand(settings);
        if (settings.BarMode != BarFixed) command = command with { Color = null };
        else if (previous.BarMode != BarFixed && command.Color == null) command = command with { Color = Dimmed(Base(), 1) };
        if (previous.MicMode >= MicSlowBlink && settings.MicMode == 0) command = command with { MicLed = 0 };
        Send(command);

        timer.IsEnabled = settings.BarMode != BarFixed || settings.MicMode >= MicSlowBlink;
    }

    public void ApplyTriggers(byte[] left, byte[] right)
    {
        triggersActive = left[0] != 0x05 || right[0] != 0x05;
        Send(new LedCommand(LeftTrigger: left, RightTrigger: right));
    }

    private void Animate()
    {
        if (sending) return;
        LedCommand command = new();
        if (light.BarMode != BarFixed)
        {
            if (BarColor() is not { } color) { Stop("Aucun périphérique audio disponible pour ce mode."); return; }
            if (color != lastColor) command = command with { Color = lastColor = color };
        }
        if (light.MicMode >= MicSlowBlink)
        {
            if (MicLit() is not bool lit) { Stop("Aucun périphérique audio disponible pour ce mode."); return; }
            if (lit != lastMic) { lastMic = lit; command = command with { MicLed = (byte)(lit ? 1 : 0) }; }
        }
        Send(command); // seulement les changements
    }

    private (byte R, byte G, byte B) Base() =>
        LightSettingsService.TryParseColor(light.Color, out byte r, out byte g, out byte b) ? (r, g, b) : ((byte)0, (byte)0xC2, (byte)0xFF);

    private (byte, byte, byte) Dimmed((byte R, byte G, byte B) color, double factor)
    {
        double level = Math.Clamp(light.Brightness, 0, 100) / 100 * factor;
        return ((byte)(color.R * level), (byte)(color.G * level), (byte)(color.B * level));
    }

    // Couleur à afficher maintenant ; null : périphérique audio indisponible.
    private (byte, byte, byte)? BarColor()
    {
        var color = Base();
        long now = Environment.TickCount64;
        switch (light.BarMode)
        {
            case BarPulse:
                return Dimmed(color, 0.1 + 0.9 * (0.5 - 0.5 * Math.Cos(2 * Math.PI * (now % 3000) / 3000)));
            case BarSlowBlink:
                return Dimmed(color, now / 700 % 2 == 0 ? 1 : 0);
            case BarFastBlink:
                return Dimmed(color, now / 200 % 2 == 0 ? 1 : 0);
            case BarRainbow:
                return Dimmed(PaletteColor(now % 6000 / 6000.0, 1), 1);
            case BarFollowSound:
                if (SystemAudioService.OutputPeak() is not float peak) return null;
                barLoudest = Math.Max(peak, barLoudest * 0.99f);
                double target = peak > 0.01f ? Math.Pow(peak / barLoudest, 2) : 0;
                barLevel = Math.Max(target, barLevel * 0.75); // montée immédiate, descente douce
                return Dimmed(color, 0.05 + 0.95 * barLevel);
            case BarFollowMute:
                if (SystemAudioService.MicrophoneMuted() is not bool muted) return null;
                return Dimmed(muted ? ((byte)255, (byte)0, (byte)0) : color, 1);
            default:
                return Dimmed(color, 1);
        }
    }

    // La LED du micro est tout ou rien.
    private bool? MicLit()
    {
        long now = Environment.TickCount64;
        return light.MicMode switch
        {
            MicSlowBlink => now / 700 % 2 == 0,
            MicFastBlink => now / 200 % 2 == 0,
            MicFollowSound => SystemAudioService.OutputPeak() is float peak
                ? peak > 0.01f && peak > 0.6f * (micLoudest = Math.Max(peak, micLoudest * 0.98f)) : null,
            MicFollowMute => SystemAudioService.MicrophoneMuted(),
            _ => false
        };
    }

    // Teinte 0..1 (rouge → rouge), saturation 0 (blanc) .. 1.
    public static (byte R, byte G, byte B) PaletteColor(double hue, double saturation)
    {
        double h = hue * 6;
        byte Channel(double pure) => (byte)Math.Round(255 * (1 - saturation * (1 - Math.Clamp(pure, 0, 1))));
        return (Channel(Math.Abs(h - 3) - 1), Channel(2 - Math.Abs(h - 2)), Channel(2 - Math.Abs(h - 4)));
    }

    // Un envoi à la fois ; les demandes en attente sont fusionnées, la plus récente l'emporte.
    private async void Send(LedCommand command)
    {
        pending = Merge(pending, command);
        if (sending) return;
        sending = true;
        while (pending != new LedCommand())
        {
            LedCommand next = pending;
            pending = new LedCommand();
            if (!await Task.Run(() => ControllerLedService.TrySend(vendor, product, identity, wireless, next)))
            {
                pending = new LedCommand();
                Stop("Envoi impossible : vérifiez que la manette est connectée, ou fermez le logiciel qui la contrôle.");
                break;
            }
            Succeeded?.Invoke();
            await Task.Delay(30);
        }
        sending = false;
    }

    public static LedCommand Merge(LedCommand older, LedCommand newer) => new(
        newer.Color ?? older.Color, newer.PlayerLeds ?? older.PlayerLeds, newer.MicLed ?? older.MicLed,
        newer.Motors ?? older.Motors, newer.LeftTrigger ?? older.LeftTrigger, newer.RightTrigger ?? older.RightTrigger);

    private void Stop(string reason)
    {
        timer.Stop();
        EventJournal.Add(reason);
        Failed?.Invoke(reason);
    }

    private void Release()
    {
        timer.Stop();
        LedCommand rest = new(
            Color: light.BarMode != BarFixed ? Dimmed(Base(), 1) : null,
            MicLed: light.MicMode >= MicSlowBlink ? (byte)0 : null,
            LeftTrigger: triggersActive ? TriggerEffects.Off() : null,
            RightTrigger: triggersActive ? TriggerEffects.Off() : null);
        triggersActive = false;
        pending = new LedCommand();
        if (rest == new LedCommand()) return;
        bool sent = ControllerLedService.TrySend(vendor, product, identity, wireless, rest);
        EventJournal.Add(sent ? "Effets remis au repos." : "Les effets n’ont pas pu être remis au repos.");
    }
}

// ============================================================================
// FIN FONCTIONNALITÉ : EFFETS EN ARRIÈRE-PLAN
// ============================================================================
