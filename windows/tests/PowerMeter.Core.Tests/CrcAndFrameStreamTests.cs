namespace PowerMeter.Core.Tests;

public class Crc16Tests
{
    [Fact]
    public void MatchesTheStandardCheckValue() =>
        Assert.Equal((ushort)0x4B37, Crc16Modbus.Compute("123456789"u8));

    [Theory]
    [InlineData(Fixtures.StatusFrameHex)]
    [InlineData(Fixtures.FlagsFrameHex)]
    [InlineData(Fixtures.BatteryFrameHex)]
    [InlineData(Fixtures.PowerFrameHex)]
    public void VerifiesFramesRecordedFromTheDevice(string frameHex)
    {
        byte[] frame = Fixtures.Hex(frameHex);
        ushort expected = (ushort)(frame[^2] | (frame[^1] << 8));
        Assert.Equal(expected, Crc16Modbus.Compute(frame.AsSpan(0, frame.Length - 2)));
    }

    [Fact]
    public void ASingleFlippedBitChangesTheChecksum()
    {
        byte[] body = Fixtures.BatteryFrame[..^2];
        ushort original = Crc16Modbus.Compute(body);
        foreach (int index in (int[])[0, 7, 30, body.Length - 1])
        {
            byte[] corrupted = [.. body];
            corrupted[index] ^= 0x01;
            Assert.True(Crc16Modbus.Compute(corrupted) != original, $"bit flip at {index} went unnoticed");
        }
    }
}

public class FrameTests
{
    /// <summary>
    /// Not in the Swift suite: there, Equatable on [UInt8] compares elementwise for free. In C# a
    /// record holding a byte[] would compare by reference, so without this the FrameStream tests
    /// could pass for the wrong reason.
    /// </summary>
    [Fact]
    public void EqualityIsStructuralOverThePayload()
    {
        Frame first = new(0x53, [1, 2, 3]);
        Assert.Equal(first, new Frame(0x53, [1, 2, 3]));
        Assert.Equal(first.GetHashCode(), new Frame(0x53, [1, 2, 3]).GetHashCode());
        Assert.NotEqual(first, new Frame(0x53, [1, 2, 4]));
        Assert.NotEqual(first, new Frame(0x51, [1, 2, 3]));
        Assert.NotEqual(first, new Frame(0x53, [1, 2]));
    }
}

public class FrameStreamTests
{
    [Fact]
    public void ParsesAValidFrame()
    {
        FrameStream stream = new();
        IReadOnlyList<Frame> frames = stream.Append(Fixtures.StatusFrame);
        Frame expected = new(0x50, [0x00, 0x00, 0x00, 0x2A]);
        Assert.Equal(expected, Assert.Single(frames));
        Assert.Equal(0, stream.RejectedFrames);
    }

    [Fact]
    public void RejectsABadChecksum()
    {
        FrameStream stream = new();
        byte[] corrupted = Fixtures.StatusFrame;
        corrupted[^1] ^= 0xFF;
        Assert.Empty(stream.Append(corrupted));
        Assert.Equal(1, stream.RejectedFrames);
    }

    [Fact]
    public void RejectsTheWrongMagic()
    {
        FrameStream stream = new();
        byte[] corrupted = Fixtures.StatusFrame;
        corrupted[1] = (byte)'X';
        Assert.Empty(stream.Append(corrupted));
        Assert.True(stream.SkippedBytes > 0);
    }

    [Fact]
    public void WaitsForTheRestOfATruncatedFrame()
    {
        FrameStream stream = new();
        byte[] frame = Fixtures.BatteryFrame;
        Assert.Empty(stream.Append(frame.AsSpan(0, 10)));
        Assert.Single(stream.Append(frame.AsSpan(10)));
        Assert.Equal(0, stream.RejectedFrames);
    }

    [Fact]
    public void WaitsWhenOnlyTheHeaderHasArrived()
    {
        FrameStream stream = new();
        byte[] frame = Fixtures.PowerFrame;
        Assert.Empty(stream.Append(frame.AsSpan(0, FrameStream.HeaderLength)));
        Assert.Equal(0, stream.RejectedFrames);
        Assert.Single(stream.Append(frame.AsSpan(FrameStream.HeaderLength)));
    }

    [Fact]
    public void ParsesTwoFramesFromOneChunk()
    {
        FrameStream stream = new();
        IReadOnlyList<Frame> frames = stream.Append([.. Fixtures.StatusFrame, .. Fixtures.FlagsFrame]);
        Assert.Equal<byte>([0x50, 0x52], [.. frames.Select(frame => frame.Type)]);
    }

    [Fact]
    public void JoinsAFrameSplitAcrossTwoChunks()
    {
        FrameStream stream = new();
        byte[] frame = Fixtures.PowerFrame;
        Assert.Empty(stream.Append(frame.AsSpan(0, 40)));
        IReadOnlyList<Frame> frames = stream.Append(frame.AsSpan(40));
        Assert.Equal<byte>([0x51], [.. frames.Select(parsed => parsed.Type)]);
        Assert.Equal(73, frames[0].Payload.Length);
    }

    [Fact]
    public void SkipsGarbageBeforeTheMagic()
    {
        FrameStream stream = new();
        IReadOnlyList<Frame> frames = stream.Append([0x00, (byte)'W', 0x13, .. Fixtures.StatusFrame]);
        Assert.Equal<byte>([0x50], [.. frames.Select(frame => frame.Type)]);
        Assert.Equal(3, stream.SkippedBytes);
    }

    [Fact]
    public void ResyncsAfterAnImpossibleLength()
    {
        FrameStream stream = new();
        byte[] fakeHeader = [0x57, 0x4C, 0x00, 0x10, 0x51, 0xFF, 0xFF];
        IReadOnlyList<Frame> frames = stream.Append([.. fakeHeader, .. Fixtures.StatusFrame]);
        Assert.Equal<byte>([0x50], [.. frames.Select(frame => frame.Type)]);
        Assert.Equal(1, stream.RejectedFrames);
    }
}

public class TlvTests
{
    [Fact]
    public void ParsesThePowerFrameBlocks()
    {
        byte[] frame = Fixtures.PowerFrame;
        ReadOnlySpan<byte> payload = frame.AsSpan(FrameStream.HeaderLength, frame.Length - FrameStream.HeaderLength - 2);
        IReadOnlyDictionary<byte, byte[]> blocks = Assert.IsAssignableFrom<IReadOnlyDictionary<byte, byte[]>>(Tlv.Parse(payload));
        Assert.Equal(
            new Dictionary<byte, int> { [0xAA] = 24, [0xAB] = 26, [0xAC] = 10, [0xBA] = 5 },
            blocks.ToDictionary(block => block.Key, block => block.Value.Length));
    }

    [Fact]
    public void RejectsABlockThatOverrunsThePayload() =>
        Assert.Null(Tlv.Parse([0xAA, 0x05, 0x01, 0x02]));

    [Fact]
    public void RejectsADanglingTag() => Assert.Null(Tlv.Parse([0xAA, 0x01, 0x07, 0xAB]));

    [Fact]
    public void ParsesAnEmptyPayload() => Assert.Empty(Tlv.Parse([])!);
}
