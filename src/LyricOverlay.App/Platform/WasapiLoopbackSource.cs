using System.Diagnostics;
using System.Runtime.InteropServices;
using LyricOverlay.Core.Spectrum;

namespace LyricOverlay.App.Platform;

/// <summary>A disposable capture-session handle; the seam that keeps CaptureLoop's
/// session lifecycle testable without WASAPI (substituted by the test assembly).</summary>
internal interface ICaptureSession : IDisposable
{
}

/// <summary>
/// Windows WASAPI loopback capture of the default render endpoint's system mix — the
/// spectrum element's data source per ADR 0002. Hand-written COM interop (zero NuGet
/// dependencies), following the <see cref="CoreAudioVolumeProvider"/> precedent. A
/// dedicated background thread reads capture packets, mixes to mono, and feeds the
/// <see cref="SpectrumAnalyzer"/> at the FFT hop rate, publishing immutable frames by
/// volatile reference swap. The thread watches the default device id every 500 ms and
/// reopens the capture when it changes; a failed reopen marks the source not running so
/// the <see cref="SpectrumMonitor"/> backoff takes over until the device returns.
/// </summary>
public sealed class WasapiLoopbackSource : ISpectrumSource
{
    private const uint AudclntShareModeShared = 0;
    private const uint AudclntStreamFlagsLoopback = 0x00020000;
    private const uint AudclntBufferFlagsDiscontinuity = 0x1;
    private const uint AudclntBufferFlagsSilent = 0x2;

    private const ushort WaveFormatPcm = 1;
    private const ushort WaveFormatIeeeFloat = 3;
    private const ushort WaveFormatExtensible = 0xFFFE;
    private static readonly Guid SubFormatPcm = new("00000001-0000-0010-8000-00AA00389B71");
    private static readonly Guid SubFormatIeeeFloat = new("00000003-0000-0010-8000-00AA00389B71");

    private static readonly Guid IidAudioClient = new("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2");
    private static readonly Guid IidAudioCaptureClient = new("C8ADBD64-E71E-48A0-A4DE-185C395CD317");

    private readonly object _gate = new();
    private readonly MMDeviceEnumerator _enumerator = new();
    private readonly float[] _ring = new float[SpectrumAnalyzer.FftSize];
    private readonly float[] _scratch = new float[SpectrumAnalyzer.FftSize];
    private float[] _packetSamples = new float[4096];
    private float[] _packetFloats = new float[4096];
    private short[] _packetShorts = new short[4096];
    private Thread? _thread;
    private SpectrumFrame? _latest;
    private bool _stopRequested;
    private bool _running;
    private int _ringPos;
    private long _appendedTotal;
    private long _lastFftTotal;

    // Test seams (null in production): the test assembly substitutes the device-open
    // and packet-drain steps so CaptureLoop's lifecycle runs without WASAPI.
    internal Func<ICaptureSession?>? OpenDeviceOverride;
    internal Action<ICaptureSession>? RunSessionOverride;

    public SpectrumFrame? Latest => Volatile.Read(ref _latest);

    public bool IsRunning => Volatile.Read(ref _running);

    public bool TryStart()
    {
        lock (_gate)
        {
            if (_running)
            {
                return true;
            }

            // A previous Stop() may still be draining its thread; never run two at once.
            if (_thread is { IsAlive: true })
            {
                _thread.Join(500);
                if (_thread.IsAlive)
                {
                    return false;
                }
            }

            var session = TryOpenDevice();
            if (session is null)
            {
                return false;
            }

            _stopRequested = false;
            _running = true;
            ResetBuffer();
            _thread = new Thread(CaptureLoop)
            {
                IsBackground = true,
                Priority = ThreadPriority.Lowest,
                Name = "SpectrumLoopbackCapture",
            };
            _thread.Start(session);
            return true;
        }
    }

    public void Stop()
    {
        lock (_gate)
        {
            _stopRequested = true;
            _running = false;
            Volatile.Write(ref _latest, null);
            _thread?.Join(500);
        }
    }

    /// <summary>
    /// Opens the default render endpoint for loopback capture on the calling thread.
    /// Null when no usable device; the caller must treat null as "session disposed".
    /// </summary>
    private ICaptureSession? TryOpenDevice()
    {
        if (OpenDeviceOverride is not null)
        {
            return OpenDeviceOverride();
        }

        IMMDevice? device = null;
        object? clientObject = null;
        object? captureObject = null;
        IntPtr formatPointer = IntPtr.Zero;
        try
        {
            ((IMMDeviceEnumerator)_enumerator).GetDefaultAudioEndpoint(EDataFlow.eRender, ERole.eConsole, out device);
            device.GetId(out var idPointer);
            var deviceId = Marshal.PtrToStringUni(idPointer) ?? "";
            Marshal.FreeCoTaskMem(idPointer);

            var audioClientIid = IidAudioClient;
            device.Activate(ref audioClientIid, CLSCTX.CLSCTX_ALL, IntPtr.Zero, out clientObject);
            var client = (IAudioClient)clientObject;

            client.GetMixFormat(out formatPointer);
            var format = Marshal.PtrToStructure<WAVEFORMATEX>(formatPointer);
            if (!IsSupportedFormat(format, formatPointer, out var isFloat))
            {
                return null;
            }

            var sessionGuid = Guid.Empty;
            client.Initialize(
                AudclntShareModeShared,
                AudclntStreamFlagsLoopback,
                hnsBufferDuration: 200_000, // 20 ms units: 200 ms of slack against scheduling hiccups
                hnsPeriodicity: 0,
                formatPointer,
                ref sessionGuid);

            var captureIid = IidAudioCaptureClient;
            client.GetService(ref captureIid, out captureObject);
            var capture = (IAudioCaptureClient)captureObject;
            client.Start();

            // Ownership of the client/capture RCWs transfers to the session, which
            // releases them in Dispose. Releasing here (the volume provider's pattern)
            // would disconnect the RCWs the capture thread keeps using all session long.
            var session = new CaptureSession(deviceId, clientObject, captureObject, format.nChannels, (int)format.nSamplesPerSec, isFloat);
            clientObject = null;
            captureObject = null;
            return session;
        }
        catch (Exception e) when (e is COMException or InvalidCastException or NullReferenceException)
        {
            return null;
        }
        finally
        {
            if (formatPointer != IntPtr.Zero)
            {
                Marshal.FreeCoTaskMem(formatPointer);
            }

            // Failure path only: on success these are null (the session owns them).
            if (captureObject is not null)
            {
                Marshal.ReleaseComObject(captureObject);
            }

            if (clientObject is not null)
            {
                Marshal.ReleaseComObject(clientObject);
            }

            if (device is not null)
            {
                Marshal.ReleaseComObject(device);
            }
        }
    }

    private static bool IsSupportedFormat(WAVEFORMATEX format, IntPtr formatPointer, out bool isFloat)
    {
        if (format.wFormatTag is WaveFormatIeeeFloat or WaveFormatPcm)
        {
            isFloat = format.wFormatTag == WaveFormatIeeeFloat;
            return format.wBitsPerSample is 32 or 16;
        }

        if (format.wFormatTag != WaveFormatExtensible)
        {
            isFloat = false;
            return false;
        }

        // WAVEFORMATEXTENSIBLE: WAVEFORMATEX (18 bytes), valid bits (2), channel mask (4), SubFormat GUID.
        var subFormat = (Guid)Marshal.PtrToStructure(formatPointer + 24, typeof(Guid))!;
        var bits = (ushort)Marshal.ReadInt16(formatPointer, 14);
        if (subFormat.Equals(SubFormatIeeeFloat) && bits == 32)
        {
            isFloat = true;
            return true;
        }

        if (subFormat.Equals(SubFormatPcm) && bits == 16)
        {
            isFloat = false;
            return true;
        }

        isFloat = false;
        return false;
    }

    /// <summary>
    /// Test entry: runs the real capture loop against a substitute session. Sets the
    /// running flag the way <see cref="TryStart"/> does, so the assertion that the loop
    /// clears it on exit is meaningful rather than vacuously true.
    /// </summary>
    internal void RunCaptureLoopForTests(ICaptureSession session)
    {
        Volatile.Write(ref _running, true);
        CaptureLoop(session);
    }

    private void CaptureLoop(object? state)
    {
        var session = (ICaptureSession)state!;
        try
        {
            while (!Volatile.Read(ref _stopRequested))
            {
                if (RunSessionOverride is not null)
                {
                    RunSessionOverride(session);
                }
                else
                {
                    RunSession((CaptureSession)session);
                }

                if (Volatile.Read(ref _stopRequested))
                {
                    break;
                }

                // The device changed (or the session died): reopen on the new default.
                session.Dispose();
                ResetBuffer();
                session = TryOpenDevice();
                if (session is null)
                {
                    // No usable device; surface as not-running so the monitor's
                    // backoff retries until one shows up.
                    Volatile.Write(ref _latest, null);
                    return;
                }
            }
        }
        catch (Exception e)
        {
            // An exception escaping the capture thread is fatal to the process — an
            // unhandled exception terminates the app on any thread (crash dump 58668).
            // Surface it as not-running so the monitor's backoff retries instead.
            Debug.WriteLine($"Spectrum capture loop failed: {e}");
            Volatile.Write(ref _latest, null);
        }
        finally
        {
            // Null when the reopen failed: the old session was already disposed
            // above, and TryOpenDevice left nothing behind.
            session?.Dispose();
            Volatile.Write(ref _running, false);
        }
    }

    /// <summary>Drains capture packets until stopped, the device changed, or COM fails.</summary>
    private void RunSession(CaptureSession session)
    {
        var nextDeviceCheckTicks = 0L;
        while (!Volatile.Read(ref _stopRequested))
        {
            if (Environment.TickCount64 - nextDeviceCheckTicks >= 0)
            {
                nextDeviceCheckTicks = Environment.TickCount64 + 500;
                if (DefaultDeviceId() is { } currentId && currentId != session.DeviceId)
                {
                    return;
                }
            }

            uint packetFrames;
            try
            {
                session.Capture.GetNextPacketSize(out packetFrames);
                if (packetFrames == 0)
                {
                    Thread.Sleep(5);
                    continue;
                }

                session.Capture.GetBuffer(
                    out var dataPointer,
                    out packetFrames,
                    out var flags,
                    out _,
                    out _);
                try
                {
                    AppendPacket(session, dataPointer, (int)packetFrames, flags);
                }
                finally
                {
                    session.Capture.ReleaseBuffer(packetFrames);
                }
            }
            catch (Exception e) when (e is COMException or InvalidOperationException or InvalidComObjectException)
            {
                return;
            }

            if (_appendedTotal - _lastFftTotal >= SpectrumAnalyzer.HopSize)
            {
                PublishFrame(session);
            }
        }
    }

    private string? DefaultDeviceId()
    {
        try
        {
            ((IMMDeviceEnumerator)_enumerator).GetDefaultAudioEndpoint(EDataFlow.eRender, ERole.eConsole, out var device);
            try
            {
                device.GetId(out var idPointer);
                var id = Marshal.PtrToStringUni(idPointer);
                Marshal.FreeCoTaskMem(idPointer);
                return id;
            }
            finally
            {
                Marshal.ReleaseComObject(device);
            }
        }
        catch (COMException)
        {
            return null;
        }
    }

    /// <summary>Mixes one capture packet to mono into the ring buffer; silent packets append zeros.</summary>
    private void AppendPacket(CaptureSession session, IntPtr dataPointer, int frames, uint flags)
    {
        var channels = session.Channels;
        var isDiscontinuous = (flags & AudclntBufferFlagsDiscontinuity) != 0;
        if (isDiscontinuous)
        {
            ResetBuffer();
        }

        if ((flags & AudclntBufferFlagsSilent) != 0)
        {
            AppendSilence(frames);
            return;
        }

        if (session.IsFloat)
        {
            var needed = frames * channels;
            if (_packetSamples.Length < needed)
            {
                _packetSamples = new float[needed];
            }

            Marshal.Copy(dataPointer, _packetSamples, 0, needed);
            AppendMono(_packetSamples, frames, channels);
        }
        else
        {
            var needed = frames * channels;
            if (_packetShorts.Length < needed)
            {
                _packetShorts = new short[needed];
            }

            if (_packetFloats.Length < needed)
            {
                _packetFloats = new float[needed];
            }

            Marshal.Copy(dataPointer, _packetShorts, 0, needed);
            for (var i = 0; i < needed; i++)
            {
                _packetFloats[i] = _packetShorts[i] / 32768f;
            }

            AppendMono(_packetFloats, frames, channels);
        }
    }

    /// <summary>Averages all channels of one packet into mono samples in the ring buffer.</summary>
    private void AppendMono(float[] samples, int frames, int channels)
    {
        for (var frame = 0; frame < frames; frame++)
        {
            float sum = 0;
            for (var channel = 0; channel < channels; channel++)
            {
                sum += samples[frame * channels + channel];
            }

            AppendSample(sum / channels);
        }
    }

    private void AppendSilence(int frames)
    {
        for (var i = 0; i < frames; i++)
        {
            AppendSample(0f);
        }
    }

    private void AppendSample(float sample)
    {
        _ring[_ringPos] = sample;
        _ringPos = (_ringPos + 1) % SpectrumAnalyzer.FftSize;
        _appendedTotal++;
    }

    private void ResetBuffer()
    {
        _ringPos = 0;
        _appendedTotal = 0;
        _lastFftTotal = 0;
    }

    private void PublishFrame(CaptureSession session)
    {
        for (var i = 0; i < SpectrumAnalyzer.FftSize; i++)
        {
            _scratch[i] = _ring[(_ringPos + i) % SpectrumAnalyzer.FftSize];
        }

        var magnitudes = SpectrumAnalyzer.Transform(_scratch);
        Volatile.Write(ref _latest, new SpectrumFrame(magnitudes, session.SampleRate, Environment.TickCount64));
        _lastFftTotal = _appendedTotal;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WAVEFORMATEX
    {
        public ushort wFormatTag;
        public ushort nChannels;
        public uint nSamplesPerSec;
        public uint nAvgBytesPerSec;
        public ushort nBlockAlign;
        public ushort wBitsPerSample;
        public ushort cbSize;
    }

    /// <summary>
    /// One open capture against one device; owns the client/capture RCWs and disposes
    /// them whenever the loop reopens or exits.
    /// </summary>
    private sealed class CaptureSession : ICaptureSession
    {
        private readonly object _clientObject;
        private readonly object _captureObject;
        private bool _disposed;

        public CaptureSession(string deviceId, object clientObject, object captureObject, int channels, int sampleRate, bool isFloat)
        {
            DeviceId = deviceId;
            _clientObject = clientObject;
            _captureObject = captureObject;
            Client = (IAudioClient)clientObject;
            Capture = (IAudioCaptureClient)captureObject;
            Channels = Math.Max(1, channels);
            SampleRate = sampleRate;
            IsFloat = isFloat;
        }

        public string DeviceId { get; }
        public IAudioClient Client { get; }
        public IAudioCaptureClient Capture { get; }
        public int Channels { get; }
        public int SampleRate { get; }
        public bool IsFloat { get; }

        public void Dispose()
        {
            // Idempotent: the loop disposes the old session explicitly on reopen, and
            // the finally may dispose it again if TryOpenDevice throws (not just null).
            if (_disposed)
            {
                return;
            }

            _disposed = true;

            try
            {
                Client.Stop();
            }
            catch (Exception e) when (e is COMException or InvalidComObjectException)
            {
                // The device may already be gone; nothing left to stop cleanly.
            }

            try
            {
                Marshal.ReleaseComObject(_captureObject);
                Marshal.ReleaseComObject(_clientObject);
            }
            catch (Exception e) when (e is COMException or InvalidComObjectException)
            {
                // A disconnected RCW refuses the release; the COM ref dies with it.
            }
        }
    }

    /// <summary>IAudioClient vtable; shared-mode loopback needs Initialize, GetMixFormat, Start/Stop, GetService.</summary>
    [ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioClient
    {
        void Initialize(
            uint shareMode,
            uint streamFlags,
            long hnsBufferDuration,
            long hnsPeriodicity,
            IntPtr format,
            ref Guid audioSessionGuid);
        void GetBufferSize(out uint bufferFrames);
        void GetStreamLatency(out long latency);
        void GetCurrentPadding(out uint padding);
        void IsFormatSupported(uint shareMode, IntPtr format, IntPtr closestMatch);
        void GetMixFormat(out IntPtr format);
        void GetDevicePeriod(out long defaultPeriod, out long minimumPeriod);
        void Start();
        void Stop();
        void Reset();
        void SetEventHandle(IntPtr eventHandle);
        void GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object service);
    }

    /// <summary>IAudioCaptureClient vtable; GetBuffer/ReleaseBuffer/GetNextPacketSize only.</summary>
    [ComImport, Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioCaptureClient
    {
        void GetBuffer(
            out IntPtr dataBuffer,
            out uint framesToRead,
            out uint flags,
            out long devicePosition,
            out long qpcPosition);
        void ReleaseBuffer(uint framesRead);
        void GetNextPacketSize(out uint framesInNextPacket);
    }
}
