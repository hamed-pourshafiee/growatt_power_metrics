namespace PowerMeter.Core.Tests;

public class TelemetryDecoderTests
{
    /// <summary>Decodes every chunk of a capture, returning the telemetry after each chunk with its time.</summary>
    private static (int Frames, int Rejected, List<(double Time, Telemetry Telemetry)> States) Replay(
        IReadOnlyList<RecordedChunk> chunks)
    {
        FrameStream stream = new();
        TelemetryDecoder decoder = new();
        int frames = 0;
        List<(double, Telemetry)> states = [];
        foreach (RecordedChunk chunk in chunks)
        {
            foreach (Frame frame in stream.Append(chunk.Bytes))
            {
                frames++;
                decoder.Apply(frame, At(chunk.Time));
            }

            states.Add((chunk.Time, decoder.Telemetry));
        }

        return (frames, stream.RejectedFrames, states);
    }

    private static DateTimeOffset At(double secondsSinceEpoch) =>
        DateTimeOffset.UnixEpoch.AddSeconds(secondsSinceEpoch);

    private static Frame SingleFrame(byte[] bytes)
    {
        FrameStream stream = new();
        return Assert.Single(stream.Append(bytes));
    }

    [Fact]
    public void DecodesTheBatteryFrame()
    {
        TelemetryDecoder decoder = new();
        DateTimeOffset now = At(1_764_324_013.032);
        Assert.Equal(DecodeOutcome.Decoded, decoder.Apply(SingleFrame(Fixtures.BatteryFrame), now));

        Telemetry telemetry = decoder.Telemetry;
        Assert.Equal(98, telemetry.BatteryPercent);
        Assert.Equal(-3.50, telemetry.BatteryCurrentA);
        Assert.Equal(32.3, telemetry.BatteryTemperatureC);
        Assert.Equal(33.14, telemetry.BatteryVoltageV);
        Assert.Equal(now, telemetry.UpdatedAt);
    }

    [Fact]
    public void DecodesThePowerFrame()
    {
        TelemetryDecoder decoder = new();
        Assert.Equal(DecodeOutcome.Decoded, decoder.Apply(SingleFrame(Fixtures.PowerFrame), At(0)));

        // Recorded during the outage: no input, nothing on USB.
        Assert.Equal(107, decoder.Telemetry.OutputTotalW);
        Assert.Equal(107, decoder.Telemetry.OutputACW);
        Assert.Equal(0, decoder.Telemetry.OutputUSBW);
        Assert.Equal(0, decoder.Telemetry.InputTotalW);
        Assert.Equal(0, decoder.Telemetry.InputACW);
        Assert.Equal(0, decoder.Telemetry.InputSolarW);
    }

    /// <summary>Grid back, charging; a phone on USB from t ≈ 42 s to 80 s (recorded by the app, 12:56).</summary>
    [Fact]
    public void ReplaysTheGridChargingRecordingWithAPhoneOnUsb()
    {
        var result = Replay(Fixtures.Load("grid-charging-usb-phone"));
        Assert.Equal(405, result.Frames);
        Assert.Equal(0, result.Rejected);

        var decoded = result.States.Where(state => state.Telemetry.OutputTotalW is not null).ToList();
        Assert.All(decoded, state => Assert.InRange(state.Telemetry.InputACW!.Value, 437, 445));
        Assert.All(decoded, state =>
        {
            Assert.Equal(state.Telemetry.InputACW, state.Telemetry.InputTotalW);
            Assert.Equal(0, state.Telemetry.InputSolarW);
        });
        Assert.All(decoded, state =>
            Assert.Equal(state.Telemetry.OutputACW!.Value + state.Telemetry.OutputUSBW!.Value, state.Telemetry.OutputTotalW));

        var phoneOn = decoded.Where(state => state.Time is >= 45.0 and <= 78.0)
            .Select(state => state.Telemetry.OutputUSBW!.Value).ToList();
        var phoneOff = decoded.Where(state => state.Time < 41 || state.Time > 81)
            .Select(state => state.Telemetry.OutputUSBW!.Value).ToList();
        Assert.NotEmpty(phoneOn);
        Assert.All(phoneOn, watts => Assert.InRange(watts, 20, 23));
        Assert.NotEmpty(phoneOff);
        Assert.All(phoneOff, watts => Assert.Equal(0, watts));
    }

    /// <summary>Total − AC must agree with the USB value the device also reports alone at 0xAA v[20..21].</summary>
    [Fact]
    public void DerivedUsbMatchesTheDevicesOwnUsbValue()
    {
        FrameStream stream = new();
        TelemetryDecoder decoder = new();
        int checked_ = 0;
        foreach (RecordedChunk chunk in Fixtures.Load("grid-charging-usb-phone"))
        {
            foreach (Frame frame in stream.Append(chunk.Bytes).Where(frame => frame.Type == FrameType.Power))
            {
                decoder.Apply(frame, At(0));
                byte[] block = Tlv.Parse(frame.Payload)![0xAA];
                Assert.Equal(BigEndian.ReadUInt16(block, 20)!.Value, decoder.Telemetry.OutputUSBW);
                checked_++;
            }
        }

        Assert.True(checked_ > 90, $"only {checked_} power frames checked");
    }

    [Fact]
    public void IgnoresFramesWithNoMappedFields()
    {
        TelemetryDecoder decoder = new();
        Assert.Equal(DecodeOutcome.Ignored, decoder.Apply(SingleFrame(Fixtures.StatusFrame), At(0)));
        Assert.Equal(DecodeOutcome.Ignored, decoder.Apply(SingleFrame(Fixtures.FlagsFrame), At(0)));
        Assert.Equal(new Telemetry(), decoder.Telemetry);
    }

    [Fact]
    public void RejectsAShortBatteryFrame()
    {
        TelemetryDecoder decoder = new();
        DecodeOutcome outcome = decoder.Apply(new Frame(FrameType.Battery, [0x61, 0x64]), At(0));
        Assert.Equal(DecodeOutcome.Malformed("battery frame has 2 bytes, expected 53"), outcome);
        Assert.Null(decoder.Telemetry.BatteryPercent);
    }

    [Fact]
    public void RejectsABatteryPercentOver100()
    {
        byte[] payload = SingleFrame(Fixtures.BatteryFrame).Payload;
        payload[0] = 101;
        TelemetryDecoder decoder = new();
        Assert.NotEqual(DecodeOutcome.Decoded, decoder.Apply(new Frame(FrameType.Battery, payload), At(0)));
        Assert.Null(decoder.Telemetry.BatteryPercent);
    }

    [Fact]
    public void RejectsAPowerFrameWithoutAnOutputBlock()
    {
        TelemetryDecoder decoder = new();
        byte[] payload = [0xAB, 0x02, 0x00, 0x00];
        Assert.NotEqual(DecodeOutcome.Decoded, decoder.Apply(new Frame(FrameType.Power, payload), At(0)));
    }

    [Fact]
    public void BatteryPowerIsVoltageTimesCurrent()
    {
        TelemetryDecoder decoder = new();
        decoder.Apply(SingleFrame(Fixtures.BatteryFrame), At(0));
        double watts = Assert.NotNull(decoder.Telemetry.BatteryPowerW);
        Assert.True(Math.Abs(watts - -115.99) < 0.01, $"battery power was {watts}");
    }

    [Fact]
    public void ReplaysTheSteadyRecording()
    {
        var result = Replay(Fixtures.Load("steady-93w"));
        Assert.Equal(463, result.Frames);
        Assert.Equal(0, result.Rejected);

        var decoded = result.States.Select(state => state.Telemetry)
            .Where(telemetry => telemetry.OutputTotalW is not null && telemetry.BatteryPercent is not null)
            .ToList();
        Assert.All(decoded, telemetry => Assert.InRange(telemetry.OutputTotalW!.Value, 90, 96));

        // Discharging: 97 % until t ≈ 101 s, then 96 %, never rising.
        var percents = decoded.Select(telemetry => telemetry.BatteryPercent!.Value).ToList();
        Assert.Equal(97, percents[0]);
        Assert.Equal(96, percents[^1]);
        Assert.All(percents.Zip(percents.Skip(1)), pair => Assert.True(pair.First >= pair.Second));
    }

    /// <summary>The MacBook charger was plugged into AC at 11:01:12 and unplugged at 11:01:27 (t ≈ 31–46 s).</summary>
    [Fact]
    public void ReplaysTheMacBookChargerStep()
    {
        var result = Replay(Fixtures.Load("macbook-charger-step"));
        Assert.Equal(349, result.Frames);
        Assert.Equal(0, result.Rejected);

        var outputs = result.States
            .Where(state => state.Telemetry.OutputTotalW is not null)
            .Select(state => (state.Time, Watts: state.Telemetry.OutputTotalW!.Value))
            .ToList();
        var duringCharge = outputs.Where(point => point.Time is >= 30.0 and <= 47.0).Select(point => point.Watts).ToList();
        var outside = outputs.Where(point => point.Time < 29 || point.Time > 48).Select(point => point.Watts).ToList();
        Assert.Equal(165, duringCharge.Max());
        Assert.All(outside, watts => Assert.InRange(watts, 90, 96));
    }
}
