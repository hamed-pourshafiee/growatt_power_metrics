namespace PowerMeter.Core;

/// <summary>One validated frame: <c>"WL" | 00 10 | type | length (BE16) | payload | CRC16 (LE)</c>.</summary>
/// <remarks>
/// Equality is structural over the payload. A record holding a <see cref="byte"/> array would
/// compare by reference instead, which would quietly make the frame tests pass for the wrong reason.
/// </remarks>
public sealed class Frame : IEquatable<Frame>
{
    public Frame(byte type, byte[] payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        Type = type;
        Payload = payload;
    }

    public byte Type { get; }

    public byte[] Payload { get; }

    public bool Equals(Frame? other) =>
        other is not null && Type == other.Type && Payload.AsSpan().SequenceEqual(other.Payload);

    public override bool Equals(object? obj) => Equals(obj as Frame);

    public override int GetHashCode()
    {
        HashCode hash = default;
        hash.Add(Type);
        hash.AddBytes(Payload);
        return hash.ToHashCode();
    }

    public override string ToString() =>
        $"Frame(0x{Type:X2}, {Payload.Length} bytes: {Convert.ToHexString(Payload).ToLowerInvariant()})";

    public static bool operator ==(Frame? left, Frame? right) => left?.Equals(right) ?? right is null;

    public static bool operator !=(Frame? left, Frame? right) => !(left == right);
}

/// <summary>Frame types seen on the device. Only power and battery carry decoded fields so far.</summary>
public static class FrameType
{
    public const byte Status = 0x50;
    public const byte Power = 0x51;
    public const byte Flags = 0x52;
    public const byte Battery = 0x53;
}
