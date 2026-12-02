using System.Buffers.Binary;

namespace PowerMeter.Core;

/// <summary>Multi-byte reads at a payload offset. Null when the offset runs past the end.</summary>
public static class BigEndian
{
    public static ushort? ReadUInt16(ReadOnlySpan<byte> bytes, int offset) =>
        offset >= 0 && offset + 2 <= bytes.Length ? BinaryPrimitives.ReadUInt16BigEndian(bytes[offset..]) : null;

    public static short? ReadInt16(ReadOnlySpan<byte> bytes, int offset) =>
        offset >= 0 && offset + 2 <= bytes.Length ? BinaryPrimitives.ReadInt16BigEndian(bytes[offset..]) : null;

    public static int? ReadInt32(ReadOnlySpan<byte> bytes, int offset) =>
        offset >= 0 && offset + 4 <= bytes.Length ? BinaryPrimitives.ReadInt32BigEndian(bytes[offset..]) : null;
}
