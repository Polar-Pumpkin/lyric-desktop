using System.Runtime.InteropServices;
using LyricOverlay.Core.SystemStatus;

namespace LyricOverlay.App.Platform;

/// <summary>
/// HWiNFO 数据源 (ADR 0007): copies HWiNFO's <c>Global\HWiNFO_SENS_SM2</c> shared memory read-only and parses it
/// with <see cref="HwinfoParser"/>. The mapping is opened afresh on every read, so a missing or closed HWiNFO
/// (the free build turns shared memory off after 12 hours) reads as unavailable and recovers on its own.
/// Safe to call from any thread.
/// </summary>
public sealed class HwinfoSharedMemorySource : IHwinfoSource
{
    private const string MappingName = @"Global\HWiNFO_SENS_SM2";
    private const uint FileMapRead = 0x0004;
    private const long MaxBytes = 64L * 1024 * 1024;

    private readonly object _gate = new();
    private byte[] _buffer = Array.Empty<byte>();

    public IReadOnlyList<HwinfoReading>? Read()
    {
        lock (_gate)
        {
            var mapping = OpenFileMapping(FileMapRead, false, MappingName);
            if (mapping == IntPtr.Zero)
            {
                return null;
            }

            try
            {
                var view = MapViewOfFile(mapping, FileMapRead, 0, 0, UIntPtr.Zero);
                if (view == IntPtr.Zero)
                {
                    return null;
                }

                try
                {
                    if (VirtualQuery(view, out var info, (UIntPtr)Marshal.SizeOf<MemoryBasicInformation>()) == UIntPtr.Zero)
                    {
                        return null;
                    }

                    var length = (int)Math.Min((long)(ulong)info.RegionSize, MaxBytes);
                    if (_buffer.Length != length)
                    {
                        _buffer = new byte[length];
                    }

                    Marshal.Copy(view, _buffer, 0, length);
                    return HwinfoParser.Parse(_buffer);
                }
                finally
                {
                    UnmapViewOfFile(view);
                }
            }
            finally
            {
                CloseHandle(mapping);
            }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryBasicInformation
    {
        public IntPtr BaseAddress;
        public IntPtr AllocationBase;
        public uint AllocationProtect;
        public UIntPtr RegionSize;
        public uint State;
        public uint Protect;
        public uint Type;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr OpenFileMapping(uint access, bool inherit, string name);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr MapViewOfFile(IntPtr mapping, uint access, uint offsetHigh, uint offsetLow, UIntPtr bytes);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnmapViewOfFile(IntPtr address);

    [DllImport("kernel32.dll")]
    private static extern UIntPtr VirtualQuery(IntPtr address, out MemoryBasicInformation info, UIntPtr length);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);
}
