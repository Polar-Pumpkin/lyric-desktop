using System.Runtime.InteropServices;
using LyricOverlay.Core.Volume;

namespace LyricOverlay.App.Platform;

internal enum EDataFlow
{
    eRender = 0,
    eCapture = 1,
    eAll = 2,
}

internal enum ERole
{
    eConsole = 0,
    eMultimedia = 1,
    eCommunications = 2,
}

internal enum CLSCTX : uint
{
    CLSCTX_INPROC_SERVER = 0x1,
    CLSCTX_INPROC_HANDLER = 0x2,
    CLSCTX_LOCAL_SERVER = 0x4,
    CLSCTX_REMOTE_SERVER = 0x10,
    CLSCTX_ALL = CLSCTX_INPROC_SERVER | CLSCTX_INPROC_HANDLER | CLSCTX_LOCAL_SERVER | CLSCTX_REMOTE_SERVER,
}

/// <summary>
/// Windows CoreAudio default render endpoint (the system's default playback device). The
/// volume element's data source per ADR 0001: the endpoint's master volume scalar and mute
/// state, unrelated to any player's internal volume. Reads fail as null (no device, device
/// unplugged, COM errors) so the element hides instead of showing stale values.
/// </summary>
public sealed class CoreAudioVolumeProvider : IVolumeProvider, IVolumeController
{
    private readonly MMDeviceEnumerator _enumerator = new();

    public VolumeState? Read() => WithEndpoint(endpoint =>
    {
        endpoint.GetMasterVolumeLevelScalar(out var level);
        endpoint.GetMute(out var muted);
        return (VolumeState?)new VolumeState(level, muted);
    });

    public void SetLevel(double level) => WithEndpoint(endpoint =>
    {
        var context = Guid.Empty;
        endpoint.SetMasterVolumeLevelScalar((float)Math.Clamp(level, 0, 1), ref context);
        return (VolumeState?)null;
    });

    public void SetMuted(bool muted) => WithEndpoint(endpoint =>
    {
        var context = Guid.Empty;
        endpoint.SetMute(muted, ref context);
        return (VolumeState?)null;
    });

    /// <summary>Runs <paramref name="action"/> on the default render endpoint; COM failures yield null.</summary>
    private VolumeState? WithEndpoint(Func<IAudioEndpointVolume, VolumeState?> action)
    {
        IMMDevice? device = null;
        object? endpointObject = null;
        try
        {
            ((IMMDeviceEnumerator)_enumerator).GetDefaultAudioEndpoint(EDataFlow.eRender, ERole.eConsole, out device);
            var iid = typeof(IAudioEndpointVolume).GUID;
            device.Activate(ref iid, CLSCTX.CLSCTX_ALL, IntPtr.Zero, out endpointObject);
            return action((IAudioEndpointVolume)endpointObject);
        }
        catch (Exception e) when (e is COMException or InvalidCastException or NullReferenceException)
        {
            return null;
        }
        finally
        {
            // The endpoint cast shares the endpointObject RCW (RCW identity caching), so
            // releasing both the device and the activation result covers every reference.
            if (endpointObject is not null)
            {
                Marshal.ReleaseComObject(endpointObject);
            }

            if (device is not null)
            {
                Marshal.ReleaseComObject(device);
            }
        }
    }
}

[ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
internal class MMDeviceEnumerator
{
}

[ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMMDeviceEnumerator
{
    void EnumAudioEndpoints(EDataFlow dataFlow, uint dwStateMask, out IMMDeviceCollection ppDevices);
    void GetDefaultAudioEndpoint(EDataFlow dataFlow, ERole role, out IMMDevice ppEndpoint);
    void GetDevice([MarshalAs(UnmanagedType.LPWStr)] string pwstrId, out IMMDevice ppDevice);
    void RegisterEndpointNotificationCallback(IntPtr pClient);
    void UnregisterEndpointNotificationCallback(IntPtr pClient);
}

[ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMMDeviceCollection
{
}

[ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMMDevice
{
    void Activate(
        ref Guid iid,
        CLSCTX dwClsCtx,
        IntPtr pActivationParams,
        [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
    void OpenPropertyStore(uint stgmAccess, out IntPtr ppProperties);
    void GetId(out IntPtr ppstrId);
    void GetState(out uint pdwState);
}

/// <summary>Full IAudioEndpointVolume vtable; the master scalar and mute getters are the only members used.</summary>
[ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioEndpointVolume
{
    void RegisterControlChangeNotify(IntPtr pNotify);
    void UnregisterControlChangeNotify(IntPtr pNotify);
    void GetChannelCount(out uint pnChannelCount);
    void SetMasterVolumeLevel(float fLevelDB, ref Guid pguidEventContext);
    void SetMasterVolumeLevelScalar(float fLevel, ref Guid pguidEventContext);
    void GetMasterVolumeLevel(out float pfLevelDB);
    void GetMasterVolumeLevelScalar(out float pfLevel);
    void SetChannelVolume(uint nChannel, float fLevelDB, ref Guid pguidEventContext);
    void SetChannelVolumeScalar(uint nChannel, float fLevel, ref Guid pguidEventContext);
    void GetChannelVolume(uint nChannel, out float pfLevelDB);
    void GetChannelVolumeScalar(uint nChannel, out float pfLevel);
    void SetMute([MarshalAs(UnmanagedType.Bool)] bool bMute, ref Guid pguidEventContext);
    void GetMute([MarshalAs(UnmanagedType.Bool)] out bool pbMute);
    void QuerySupport(Guid queryGuid, out uint pSupport);
    void QueryHardwareSupport(out uint pdwSupportMask);
    void GetVolumeStepInfo(out uint pnStep, out uint pnStepCount);
}
