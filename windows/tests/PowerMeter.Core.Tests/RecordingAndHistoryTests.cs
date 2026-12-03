namespace PowerMeter.Core.Tests;

// The frame log format, replaying a capture, and the half-hour history the chart draws.
public class FrameLogTests
{
    [Fact]
    public void FormatsALineTheWayTheCapturesAreWritten()
    {
        string line = FrameLog.FormatLine([0x57, 0x4C, 0xAB], DateTimeOffset.UnixEpoch.AddSeconds(1_764_324_013.032));
        Assert.Equal("1764324013.032\t574cab\n", line);
    }

    [Fact]
    public void RoundTripsThroughItsOwnParser()
    {
        byte[] bytes = Fixtures.PowerFrame;
        DateTimeOffset at = DateTimeOffset.UnixEpoch.AddSeconds(1_764_324_013.032);

        Assert.True(FrameLog.TryParseLine(FrameLog.FormatLine(bytes, at), out DateTimeOffset parsedAt, out byte[] parsed));

        Assert.Equal(bytes, parsed);
        Assert.Equal(at, parsedAt);
    }

    [Fact]
    public void ToleratesACarriageReturnFromACrlfCheckout() =>
        Assert.True(FrameLog.TryParseLine("1764324013.032\t574cab\r\n", out _, out byte[] bytes)
            && bytes.Length == 3);

    [Theory]
    [InlineData("")]
    [InlineData("no tab here")]
    [InlineData("notanumber\t574cab")]
    [InlineData("1764324013.032\tnothex")]
    public void RejectsMalformedLines(string line) =>
        Assert.False(FrameLog.TryParseLine(line, out _, out _));
}

public class ReplaySourceTests
{
    [Theory]
    [InlineData("steady-93w", 463)]
    [InlineData("macbook-charger-step", 349)]
    [InlineData("grid-charging-usb-phone", 405)]
    public void ReadsEveryNotificationFromTheCapture(string fixture, int expected)
    {
        using ReplaySource source = new(Fixtures.Path(fixture));
        Assert.Equal(expected, source.ChunkCount);
        Assert.InRange(source.Duration.TotalSeconds, 80, 130);
    }

    [Fact]
    public void AnnouncesItselfAsAReplaySoItIsNeverMistakenForLiveData()
    {
        using ReplaySource source = new(Fixtures.Path("steady-93w"));
        string? name = null;
        source.DeviceNameChanged += (_, value) => name = value;

        source.ReplayImmediately();

        Assert.Equal("Replay: steady-93w", name);
        Assert.Equal(ConnectionState.Connected, source.Connection);
    }
}

public class HistoryTests
{
    [Fact]
    public void KeepsAtMostOneSampleASecondOverTheRecording()
    {
        ReplaySource source = new(Fixtures.Path("steady-93w"));
        using TelemetryStore store = new(source);
        List<HistoryPoint> appended = [];
        store.HistoryAppended += (_, point) => appended.Add(point);

        source.ReplayImmediately();

        // The capture is ~120 s of four-frames-a-second data: ~460 notifications, ~120 samples.
        Assert.InRange(store.History.Count, 100, 130);
        Assert.Equal(store.History.Count, appended.Count);
        Assert.All(store.History, point => Assert.NotNull(point.OutputW));

        IReadOnlyList<HistoryPoint> points = store.History;
        for (int index = 1; index < points.Count; index++)
        {
            Assert.True(points[index].At - points[index - 1].At >= TimeSpan.FromSeconds(1));
        }
    }

    [Fact]
    public void DropsSamplesOlderThanTheWindow()
    {
        FakeSource source = new();
        using TelemetryStore store = new(source);
        source.Start();
        DateTimeOffset start = DateTimeOffset.UnixEpoch;

        // One sample a second for 45 minutes, well past the 30-minute window.
        for (int second = 0; second < 45 * 60; second++)
        {
            source.Send(Fixtures.BatteryFrame, start.AddSeconds(second));
        }

        Assert.InRange(store.History.Count, 1790, 1801);
        Assert.True(store.History[0].At >= start.AddSeconds((45 * 60) - 1).Subtract(TelemetryStore.HistoryWindow));
    }
}
