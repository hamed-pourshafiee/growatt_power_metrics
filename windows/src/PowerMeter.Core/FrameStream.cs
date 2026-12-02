using System.Runtime.InteropServices;

namespace PowerMeter.Core;

/// <summary>
/// Turns BLE notification bytes into validated frames. Handles frames split across notifications,
/// several frames in one notification, and garbage or corrupted frames (drop a byte, resync on "WL").
/// </summary>
public sealed class FrameStream
{
    public const int HeaderLength = 7;
    public const int CrcLength = 2;

    /// <summary>The largest payload seen is 73 bytes; anything far larger is a corrupted length field.</summary>
    public const int MaxPayloadLength = 256;

    private const byte MagicW = 0x57;
    private const byte MagicL = 0x4C;

    private readonly List<byte> buffer = [];

    /// <summary>Frames whose checksum or length was invalid.</summary>
    public int RejectedFrames { get; private set; }

    /// <summary>Bytes thrown away while looking for the next "WL".</summary>
    public int SkippedBytes { get; private set; }

    public IReadOnlyList<Frame> Append(ReadOnlySpan<byte> bytes)
    {
        buffer.AddRange(bytes);
        List<Frame> frames = [];
        while (true)
        {
            Step step = NextFrame(out Frame? frame);
            if (step == Step.NeedMoreBytes)
            {
                break;
            }

            if (frame is not null)
            {
                frames.Add(frame);
            }
        }

        return frames;
    }

    private enum Step
    {
        NeedMoreBytes,
        Rejected,
        Parsed,
    }

    private Step NextFrame(out Frame? frame)
    {
        frame = null;
        AlignToMagic();
        if (buffer.Count < HeaderLength)
        {
            return Step.NeedMoreBytes;
        }

        int length = (buffer[5] << 8) | buffer[6];
        if (length > MaxPayloadLength)
        {
            return Reject();
        }

        int total = HeaderLength + length + CrcLength;
        if (buffer.Count < total)
        {
            return Step.NeedMoreBytes;
        }

        Span<byte> span = CollectionsMarshal.AsSpan(buffer);
        ushort expected = (ushort)(span[total - 2] | (span[total - 1] << 8));
        if (Crc16Modbus.Compute(span[..(total - 2)]) != expected)
        {
            return Reject();
        }

        frame = new Frame(span[4], span[HeaderLength..(HeaderLength + length)].ToArray());
        buffer.RemoveRange(0, total);
        return Step.Parsed;
    }

    private Step Reject()
    {
        RejectedFrames++;
        buffer.RemoveRange(0, 1);
        return Step.Rejected;
    }

    /// <summary>Drops bytes until the buffer starts with "WL". Keeps a trailing "W" that may begin a frame.</summary>
    private void AlignToMagic()
    {
        int index = 0;
        while (index < buffer.Count)
        {
            if (buffer[index] == MagicW && (index + 1 == buffer.Count || buffer[index + 1] == MagicL))
            {
                break;
            }

            index++;
        }

        if (index > 0)
        {
            SkippedBytes += index;
            buffer.RemoveRange(0, index);
        }
    }
}
