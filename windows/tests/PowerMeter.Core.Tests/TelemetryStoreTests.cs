namespace PowerMeter.Core.Tests;

/// <summary>A source the test drives by hand, for the paths a recording can't reach.</summary>
internal sealed class FakeSource : ITelemetrySource
{
    public event EventHandler<TelemetryBytes>? BytesReceived;

    public event EventHandler<ConnectionState>? ConnectionChanged;

    public event EventHandler<string>? DeviceNameChanged;

    public ConnectionState Connection { get; private set; } = ConnectionState.Starting;

    public bool Released { get; private set; }

    public void Start() => SetConnection(ConnectionState.Connected);

    public void Release()
    {
        Released = true;
        SetConnection(ConnectionState.Released);
    }

    public void Reconnect()
    {
        Released = false;
        SetConnection(ConnectionState.Connected);
    }

    public void Send(byte[] bytes, DateTimeOffset at) => BytesReceived?.Invoke(this, new TelemetryBytes(bytes, at));

    public void Name(string name) => DeviceNameChanged?.Invoke(this, name);

    public void SetConnection(ConnectionState state)
    {
        Connection = state;
        ConnectionChanged?.Invoke(this, state);
    }
}

public class TelemetryStoreTests
{
    private static TelemetryStore DrivenBy(string fixture)
    {
        ReplaySource source = new(Fixtures.Path(fixture));
        TelemetryStore store = new(source);
        source.ReplayImmediately();
        return store;
    }

    [Fact]
    public void TheOutageRecordingReadsAsOnBatteryWithAnEstimate()
    {
        using TelemetryStore store = DrivenBy("steady-93w");

        Assert.Equal(PowerSource.Battery, store.PowerSource);
        Assert.Equal(96, store.Telemetry.BatteryPercent);
        Assert.StartsWith("On Battery · ", store.StatusLine, StringComparison.Ordinal);
        Assert.EndsWith(" left", store.StatusLine, StringComparison.Ordinal);

        // ~96 % of 1000 Wh at the recording's ~100 W draw.
        Assert.InRange(Assert.NotNull(store.HoursRemaining), 7.0, 13.0);
    }

    [Fact]
    public void TheGridRecordingReadsAsChargingWithNoEstimate()
    {
        using TelemetryStore store = DrivenBy("grid-charging-usb-phone");

        Assert.Equal(PowerSource.Charging, store.PowerSource);
        Assert.Equal("Charging", store.StatusLine);
        Assert.Null(store.HoursRemaining);
    }

    [Fact]
    public void TheTrayTooltipReadsPercentWattsAndStatus()
    {
        using TelemetryStore store = DrivenBy("steady-93w");

        Assert.Equal($"{store.ShortReading} · {store.StatusLine}", store.TrayTooltip);
        Assert.Matches(@"^\d+% · \d+ W · On Battery", store.TrayTooltip);
    }

    [Fact]
    public void AnOutageIsAnnouncedOnceWhileReplayingIt()
    {
        ReplaySource source = new(Fixtures.Path("steady-93w"));
        using TelemetryStore store = new(source);
        List<PowerAlert> alerts = [];
        store.AlertRaised += (_, alert) => alerts.Add(alert);

        source.ReplayImmediately();

        Assert.Single(alerts);
        PowerAlert.OutageStarted outage = Assert.IsType<PowerAlert.OutageStarted>(alerts[0]);
        Assert.Equal(97, outage.BatteryPercent);
    }

    [Fact]
    public void EveryNotificationIsOfferedToTheRecorder()
    {
        ReplaySource source = new(Fixtures.Path("macbook-charger-step"));
        using TelemetryStore store = new(source);
        int seen = 0;
        store.RawBytesReceived += (_, _) => seen++;

        source.ReplayImmediately();

        Assert.Equal(source.ChunkCount, seen);
        Assert.Equal(349, seen);
    }

    [Fact]
    public void LosingTheConnectionForgetsTheStateButKeepsTheLastReadings()
    {
        FakeSource source = new();
        using TelemetryStore store = new(source);
        source.Start();
        DateTimeOffset start = DateTimeOffset.UnixEpoch;
        for (int second = 0; second <= 20; second++)
        {
            source.Send(Fixtures.BatteryFrame, start.AddSeconds(second));
        }

        Assert.Equal(PowerSource.Battery, store.PowerSource);

        source.SetConnection(ConnectionState.Connecting);

        Assert.Equal(PowerSource.Unknown, store.PowerSource);
        Assert.Null(store.HoursRemaining);
        Assert.Equal(98, store.Telemetry.BatteryPercent);
        Assert.Equal("Waiting for device", store.StatusLine);
    }

    [Fact]
    public void ReleasingAndReconnectingFollowTheSource()
    {
        FakeSource source = new();
        using TelemetryStore store = new(source);
        source.Start();
        Assert.False(store.IsReleased);

        store.ToggleRelease();
        Assert.True(store.IsReleased);
        Assert.True(source.Released);
        Assert.Equal("Released for Android app", store.StatusLine);

        store.ToggleRelease();
        Assert.False(store.IsReleased);
        Assert.False(source.Released);
    }

    [Fact]
    public void ShowsADashBeforeAnythingHasBeenRead()
    {
        FakeSource source = new();
        using TelemetryStore store = new(source);

        Assert.Equal("—", store.ShortReading);
        Assert.Equal("Starting", store.StatusLine);
    }

    [Theory]
    [InlineData(100, BatteryLevel.Healthy)]
    [InlineData(21, BatteryLevel.Healthy)]
    [InlineData(20, BatteryLevel.Warning)]
    [InlineData(11, BatteryLevel.Warning)]
    [InlineData(10, BatteryLevel.Critical)]
    [InlineData(0, BatteryLevel.Critical)]
    public void LevelFollowsTheMacAppsThresholds(int percent, BatteryLevel expected)
    {
        FakeSource source = new();
        using TelemetryStore store = new(source);
        source.Start();
        byte[] payload = new FrameStream().Append(Fixtures.BatteryFrame)[0].Payload;
        payload[0] = (byte)percent;
        source.Send(Rebuild(payload), DateTimeOffset.UnixEpoch);

        Assert.Equal(percent, store.Telemetry.BatteryPercent);
        Assert.Equal(expected, store.Level);
    }

    [Theory]
    [InlineData("YIchu:98A3164B29D0", "INFINITY 1000 29D0")]
    [InlineData("YIchu:AABBCCDD1234", "INFINITY 1000 1234")]
    [InlineData("Something Else", "Something Else")]
    public void TheDeviceNameMatchesWhatTheAndroidAppShows(string advertised, string expected) =>
        Assert.Equal(expected, TelemetryStore.DisplayName(advertised));

    /// <summary>Wraps a payload back into a full frame so the store's FrameStream accepts it.</summary>
    private static byte[] Rebuild(byte[] payload)
    {
        byte[] frame =
        [
            0x57, 0x4C, 0x00, 0x10, FrameType.Battery,
            (byte)(payload.Length >> 8), (byte)(payload.Length & 0xFF),
            .. payload,
        ];
        ushort crc = Crc16Modbus.Compute(frame);
        return [.. frame, (byte)(crc & 0xFF), (byte)(crc >> 8)];
    }
}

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
