using System.Buffers.Binary;
using System.Text;

namespace LyricOverlay.Core.SystemStatus;

/// <summary>One HWiNFO sensor reading: the sensor's name, the reading's label and unit, and its current value.</summary>
public sealed record HwinfoReading(string Sensor, string Label, string Unit, double Value);

/// <summary>Reads the HWiNFO 数据源 (ADR 0007).</summary>
public interface IHwinfoSource
{
    /// <summary>Current readings, or null when the shared memory is unavailable (HWiNFO not running, sharing off or expired).</summary>
    IReadOnlyList<HwinfoReading>? Read();
}

/// <summary>
/// Parses the <c>HWiNFO_SENS_SM2</c> shared memory layout: a 44-byte header (signature "HWiS", version,
/// revision, poll time, then offset/element size/count of the sensor and reading tables) followed by the
/// two tables. Element sizes come from the header, so versions with extra trailing fields still parse.
/// </summary>
public static class HwinfoParser
{
    public const uint Signature = 0x53695748;
    public const int HeaderSize = 44;
    public const int SensorElementSize = 264;
    public const int ReadingElementSize = 316;

    private const int NameLength = 128;
    private const int UnitLength = 16;
    private const int MaxElements = 65536;

    // Optional UTF-8 copies of the user name/label and unit appended by newer HWiNFO versions.
    private const int Utf8SensorElementSize = SensorElementSize + NameLength;
    private const int Utf8ReadingElementSize = ReadingElementSize + NameLength + UnitLength;

    /// <summary>The readings, or null when the signature, version or table bounds are invalid.</summary>
    public static IReadOnlyList<HwinfoReading>? Parse(ReadOnlySpan<byte> buffer)
    {
        if (buffer.Length < HeaderSize || U32(buffer, 0) != Signature || U32(buffer, 4) < 1)
        {
            return null;
        }

        var sensorOffset = U32(buffer, 20);
        var sensorSize = U32(buffer, 24);
        var sensorCount = U32(buffer, 28);
        var readingOffset = U32(buffer, 32);
        var readingSize = U32(buffer, 36);
        var readingCount = U32(buffer, 40);
        if (sensorSize < SensorElementSize || readingSize < ReadingElementSize
            || sensorCount > MaxElements || readingCount > MaxElements
            || !Fits(buffer, sensorOffset, sensorSize, sensorCount)
            || !Fits(buffer, readingOffset, readingSize, readingCount))
        {
            return null;
        }

        var sensors = new string[sensorCount];
        for (var i = 0; i < sensorCount; i++)
        {
            var element = buffer.Slice((int)(sensorOffset + i * sensorSize), (int)sensorSize);
            var utf8 = sensorSize >= Utf8SensorElementSize ? SensorElementSize : -1;
            sensors[i] = Name(element, 136, utf8, NameLength, 8);
        }

        var readings = new List<HwinfoReading>((int)readingCount);
        for (var i = 0; i < readingCount; i++)
        {
            var element = buffer.Slice((int)(readingOffset + i * readingSize), (int)readingSize);
            var sensorIndex = U32(element, 4);
            var utf8 = readingSize >= Utf8ReadingElementSize;
            var label = Name(element, 140, utf8 ? ReadingElementSize : -1, NameLength, 12);
            var unit = Name(element, 268, utf8 ? ReadingElementSize + NameLength : -1, UnitLength, -1);
            var value = BinaryPrimitives.ReadDoubleLittleEndian(element[284..]);
            readings.Add(new HwinfoReading(sensorIndex < sensors.Length ? sensors[sensorIndex] : "", label, unit, value));
        }

        return readings;
    }

    /// <summary>
    /// The reading whose label equals <paramref name="match"/>, else the first whose label contains it,
    /// both case-insensitive; null for a blank match, no readings or no hit.
    /// </summary>
    public static HwinfoReading? Find(IReadOnlyList<HwinfoReading>? readings, string? match)
    {
        var text = match?.Trim();
        if (readings is null || string.IsNullOrEmpty(text))
        {
            return null;
        }

        return readings.FirstOrDefault(r => string.Equals(r.Label, text, StringComparison.OrdinalIgnoreCase))
            ?? readings.FirstOrDefault(r => r.Label.Contains(text, StringComparison.OrdinalIgnoreCase));
    }

    private static uint U32(ReadOnlySpan<byte> buffer, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(buffer[offset..]);

    private static bool Fits(ReadOnlySpan<byte> buffer, uint offset, uint size, uint count)
        => count == 0 || (offset >= HeaderSize && (long)offset + (long)size * count <= buffer.Length);

    /// <summary>The user-edited name (UTF-8 copy when present, else ANSI), falling back to the original name.</summary>
    private static string Name(ReadOnlySpan<byte> element, int userOffset, int utf8Offset, int length, int originalOffset)
    {
        var name = utf8Offset >= 0 ? Text(element.Slice(utf8Offset, length), Encoding.UTF8) : "";
        if (name.Length == 0)
        {
            name = Text(element.Slice(userOffset, length), Encoding.Latin1);
        }

        if (name.Length == 0 && originalOffset >= 0)
        {
            name = Text(element.Slice(originalOffset, length), Encoding.Latin1);
        }

        return name;
    }

    private static string Text(ReadOnlySpan<byte> bytes, Encoding encoding)
    {
        var end = bytes.IndexOf((byte)0);
        return encoding.GetString(end >= 0 ? bytes[..end] : bytes).Trim();
    }
}
