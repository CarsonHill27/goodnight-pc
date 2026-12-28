using System.Runtime.InteropServices;
using Goodnight.Core;

namespace Goodnight.Hardware;

/// <summary>Windows' own mute button, for each sound output. Microphones are not included.</summary>
public sealed class Speakers : ISpeakers
{
    private const int Outputs = 0, Active = 1, AnyContext = 23;

    public IReadOnlyList<string> Connected()
    {
        All().EnumAudioEndpoints(Outputs, Active, out var found);
        found.GetCount(out var count);
        var ids = new List<string>();
        for (var i = 0; i < count; i++)
        {
            found.Item(i, out var device);
            device.GetId(out var id);
            ids.Add(id);
        }
        return ids;
    }

    public bool IsMuted(string id)
    {
        Volume(id).GetMute(out var muted);
        return muted;
    }

    public void Mute(string id, bool muted)
    {
        var nobody = Guid.Empty;
        Volume(id).SetMute(muted, ref nobody);
    }

    private static IDevices All() => (IDevices)new Devices();

    private static IVolume Volume(string id)
    {
        All().GetDevice(id, out var device);
        var wanted = typeof(IVolume).GUID;
        device.Activate(ref wanted, AnyContext, 0, out var volume);
        return (IVolume)volume;
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] private class Devices;

    // The unused entries only keep the used ones in their place.
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDevices
    {
        void EnumAudioEndpoints(int kind, int state, out IDeviceList found);
        void GetDefaultAudioEndpoint();
        void GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IDevice device);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDeviceList
    {
        void GetCount(out int count);
        void Item(int index, out IDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDevice
    {
        void Activate(ref Guid wanted, int context, nint options, [MarshalAs(UnmanagedType.IUnknown)] out object made);
        void OpenPropertyStore();
        void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IVolume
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
        void SetMute([MarshalAs(UnmanagedType.Bool)] bool muted, ref Guid by);
        void GetMute([MarshalAs(UnmanagedType.Bool)] out bool muted);
    }
}
