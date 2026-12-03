using System.Runtime.InteropServices;

namespace InputOS.Services;

// ============================================================================
// FONCTIONNALITÉ : NIVEAU SONORE ET MUET DE WINDOWS (LECTURE SEULE)
// ============================================================================

// API Core Audio de Windows : on lit seulement un niveau et un état, aucun son n'est capturé.
public static class SystemAudioService
{
    private const int Render = 0, Capture = 1, Multimedia = 1, AllContexts = 23;

    // Niveau instantané (0 à 1) de la sortie par défaut ; null si indisponible.
    public static float? OutputPeak() => Query<IAudioMeterInformation, float>(Render,
        meter => meter.GetPeakValue(out float peak) == 0 ? peak : null);

    // true : le micro par défaut est coupé dans Windows ; null : aucun micro.
    public static bool? MicrophoneMuted() => Query<IAudioEndpointVolume, bool>(Capture,
        volume => volume.GetMute(out bool muted) == 0 ? muted : null);

    private static TResult? Query<TInterface, TResult>(int flow, Func<TInterface, TResult?> read)
        where TInterface : class where TResult : struct
    {
        object? enumerator = null, endpoint = null;
        IMMDevice? device = null;
        try
        {
            enumerator = new MMDeviceEnumeratorCom();
            if (((IMMDeviceEnumerator)enumerator).GetDefaultAudioEndpoint(flow, Multimedia, out device) != 0) return null;
            Guid id = typeof(TInterface).GUID;
            if (device.Activate(ref id, AllContexts, IntPtr.Zero, out endpoint) != 0) return null;
            return read((TInterface)endpoint);
        }
        catch (Exception)
        {
            return null;
        }
        finally
        {
            foreach (object? com in new[] { endpoint, device, enumerator })
                if (com != null) Marshal.ReleaseComObject(com);
        }
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumeratorCom { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        void EnumAudioEndpoints();
        [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid id, int context, IntPtr parameters,
            [MarshalAs(UnmanagedType.IUnknown)] out object instance);
    }

    [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioMeterInformation
    {
        [PreserveSig] int GetPeakValue(out float peak);
    }

    // Les méthodes inutilisées ne servent qu'à garder l'ordre de la table COM avant GetMute.
    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        void RegisterControlChangeNotify();
        void UnregisterControlChangeNotify();
        void GetChannelCount();
        void SetMasterVolumeLevel();
        void SetMasterVolumeLevelScalar();
        void GetMasterVolumeLevel();
        void GetMasterVolumeLevelScalar();
        void SetChannelVolumeLevel();
        void SetChannelVolumeLevelScalar();
        void GetChannelVolumeLevel();
        void GetChannelVolumeLevelScalar();
        void SetMute();
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool muted);
    }
}

// ============================================================================
// FIN FONCTIONNALITÉ : NIVEAU SONORE ET MUET DE WINDOWS
// ============================================================================
