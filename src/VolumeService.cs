using System.Runtime.InteropServices;

namespace SensorWidget;

/// <summary>Master volume from 0 to 100, as in the Windows taskbar.</summary>
public sealed record VolumeReading(double Percent, bool Muted);

/// <summary>Reads and changes the volume of the default playback device. The device is looked up each time, because it changes when headphones are plugged in.</summary>
public static class VolumeService
{
    /// <summary>Null when the PC has no playback device.</summary>
    public static VolumeReading? Read()
    {
        VolumeReading? reading = null;
        Use(v =>
        {
            if (v.GetMasterVolumeLevelScalar(out float level) >= 0 && v.GetMute(out bool muted) >= 0)
                reading = new VolumeReading(Math.Round(level * 100), muted);
        });
        return reading;
    }

    public static void SetPercent(double percent) =>
        Use(v => v.SetMasterVolumeLevelScalar((float)(Math.Clamp(percent, 0, 100) / 100), IntPtr.Zero));

    public static void SetMuted(bool muted) => Use(v => v.SetMute(muted, IntPtr.Zero));

    private static void Use(Action<IAudioEndpointVolume> action)
    {
        object? enumerator = null, volume = null;
        IMMDevice? device = null;
        try
        {
            enumerator = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"))!);
            if (((IMMDeviceEnumerator)enumerator!).GetDefaultAudioEndpoint(Render, Multimedia, out device) < 0 || device == null) return;
            Guid id = typeof(IAudioEndpointVolume).GUID;
            if (device.Activate(ref id, ClsCtxAll, IntPtr.Zero, out volume) >= 0 && volume != null) action((IAudioEndpointVolume)volume);
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException)
        {
            // No audio on this PC, or the audio service is stopped.
        }
        finally
        {
            foreach (object? o in new[] { volume, device, enumerator })
                if (o != null) Marshal.ReleaseComObject(o);
        }
    }

    private const int Render = 0, Multimedia = 1, ClsCtxAll = 23;

    // Methods must stay in this order, also the unused ones. The order is how Windows finds them.
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int flow, int states, out IntPtr devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice? device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid id, int context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object? result);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int UnregisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int GetChannelCount(out int count);
        [PreserveSig] int SetMasterVolumeLevel(float decibels, IntPtr context);
        [PreserveSig] int SetMasterVolumeLevelScalar(float level, IntPtr context);
        [PreserveSig] int GetMasterVolumeLevel(out float decibels);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
        [PreserveSig] int SetChannelVolumeLevel(int channel, float decibels, IntPtr context);
        [PreserveSig] int SetChannelVolumeLevelScalar(int channel, float level, IntPtr context);
        [PreserveSig] int GetChannelVolumeLevel(int channel, out float decibels);
        [PreserveSig] int GetChannelVolumeLevelScalar(int channel, out float level);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool muted, IntPtr context);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool muted);
    }
}
