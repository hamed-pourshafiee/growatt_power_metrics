namespace PowerMeter.Core.Tests;

public class PowerStateTests
{
    private static readonly DateTimeOffset Start = DateTimeOffset.UnixEpoch.AddSeconds(1_000_000);

    /// <summary>Feeds one reading per second for <paramref name="seconds"/> seconds starting at <paramref name="from"/>.</summary>
    private static PowerSource Feed(PowerStateMachine machine, double amps, int? inputW, int seconds, int from)
    {
        PowerSource source = machine.Source;
        for (int second = from; second < from + seconds; second++)
        {
            source = machine.Update(amps, inputW, Start.AddSeconds(second));
        }

        return source;
    }

    /// <summary>Runs a capture through decoder + state machine the way the app does (AC input included).</summary>
    private static (PowerSource Source, double? FirstChange) FinalSource(string fixture)
    {
        FrameStream stream = new();
        TelemetryDecoder decoder = new();
        PowerStateMachine machine = new();
        double? firstChange = null;
        foreach (RecordedChunk chunk in Fixtures.Load(fixture))
        {
            foreach (Frame frame in stream.Append(chunk.Bytes))
            {
                if (decoder.Apply(frame, DateTimeOffset.UnixEpoch) != DecodeOutcome.Decoded)
                {
                    continue;
                }

                if (frame.Type != FrameType.Battery || decoder.Telemetry.BatteryCurrentA is not { } amps)
                {
                    continue;
                }

                PowerSource before = machine.Source;
                machine.Update(amps, decoder.Telemetry.InputACW, DateTimeOffset.UnixEpoch.AddSeconds(chunk.Time));
                if (before == PowerSource.Unknown && machine.Source != PowerSource.Unknown)
                {
                    firstChange ??= chunk.Time;
                }
            }
        }

        return (machine.Source, firstChange);
    }

    [Fact]
    public void GoesOnBatteryAfterFifteenSecondsOfDischarge()
    {
        PowerStateMachine machine = new();
        Assert.Equal(PowerSource.Unknown, Feed(machine, -3.0, null, seconds: 10, from: 0));
        Assert.Equal(PowerSource.Battery, Feed(machine, -3.0, null, seconds: 6, from: 10));
    }

    [Fact]
    public void AFiveSecondSpikeDoesNotLeaveGrid()
    {
        PowerStateMachine machine = new();
        Assert.Equal(PowerSource.Grid, Feed(machine, 0, null, seconds: 16, from: 0));
        Assert.Equal(PowerSource.Grid, Feed(machine, -3.0, null, seconds: 5, from: 16));
        Assert.Equal(PowerSource.Grid, Feed(machine, 0, null, seconds: 30, from: 21));
    }

    [Fact]
    public void ReturnsToGridWhenDischargeStops()
    {
        PowerStateMachine machine = new();
        Feed(machine, -3.0, null, seconds: 16, from: 0);
        Assert.Equal(PowerSource.Grid, Feed(machine, -0.05, null, seconds: 16, from: 16));
    }

    [Fact]
    public void DetectsCharging()
    {
        PowerStateMachine machine = new();
        Assert.Equal(PowerSource.Charging, Feed(machine, 2.5, null, seconds: 16, from: 0));
    }

    [Fact]
    public void TheHysteresisBandKeepsTheCurrentSource()
    {
        PowerStateMachine machine = new();
        Feed(machine, -3.0, null, seconds: 16, from: 0);
        Assert.Equal(PowerSource.Battery, Feed(machine, -0.20, null, seconds: 60, from: 16));
    }

    [Fact]
    public void ResetForgetsTheSource()
    {
        PowerStateMachine machine = new();
        Feed(machine, -3.0, null, seconds: 16, from: 0);
        machine.Reset();
        Assert.Equal(PowerSource.Unknown, machine.Source);
    }

    [Fact]
    public void WithAcInputAHeavyLoadOnGridIsNotAnOutage()
    {
        PowerStateMachine machine = new();
        Assert.Equal(PowerSource.Grid, Feed(machine, -2.0, 441, seconds: 30, from: 0));
    }

    [Fact]
    public void WithAcInputChargingIsDetected()
    {
        PowerStateMachine machine = new();
        Assert.Equal(PowerSource.Charging, Feed(machine, 9.07, 441, seconds: 16, from: 0));
    }

    [Fact]
    public void NoAcInputWhileDischargingIsAnOutage()
    {
        PowerStateMachine machine = new();
        Feed(machine, 9.07, 441, seconds: 16, from: 0);
        Assert.Equal(PowerSource.Battery, Feed(machine, -3.0, 0, seconds: 16, from: 16));
    }

    [Fact]
    public void NoAcInputAndNoDischargeKeepsTheCurrentSource()
    {
        PowerStateMachine onGrid = new();
        Feed(onGrid, 0, 441, seconds: 16, from: 0);
        Assert.Equal(PowerSource.Grid, Feed(onGrid, 0, 0, seconds: 60, from: 16));

        PowerStateMachine onBattery = new();
        Feed(onBattery, -3.0, 0, seconds: 16, from: 0);
        Assert.Equal(PowerSource.Battery, Feed(onBattery, 0, 0, seconds: 60, from: 16));
    }

    [Fact]
    public void TheOutageRecordingIsOnBattery()
    {
        var result = FinalSource("steady-93w");
        Assert.Equal(PowerSource.Battery, result.Source);
        Assert.InRange(Assert.NotNull(result.FirstChange), 15.0, 17.0);
    }

    [Fact]
    public void TheGridRecordingIsCharging() =>
        Assert.Equal(PowerSource.Charging, FinalSource("grid-charging-usb-phone").Source);
}

public class AlertPolicyTests
{
    [Fact]
    public void AnnouncesAnOutageOnceAndThenTheRestore()
    {
        AlertPolicy policy = new();
        Assert.Empty(policy.Evaluate(PowerSource.Grid, 95));
        Assert.Equal<PowerAlert>([new PowerAlert.OutageStarted(95)], policy.Evaluate(PowerSource.Battery, 95));
        Assert.Empty(policy.Evaluate(PowerSource.Battery, 94));
        Assert.Equal<PowerAlert>([new PowerAlert.PowerRestored()], policy.Evaluate(PowerSource.Grid, 94));
        Assert.Empty(policy.Evaluate(PowerSource.Grid, 94));
    }

    [Fact]
    public void AnnouncesAnOutageAlreadyUnderwayAtLaunch()
    {
        AlertPolicy policy = new();
        Assert.Equal<PowerAlert>([new PowerAlert.OutageStarted(92)], policy.Evaluate(PowerSource.Battery, 92));
    }

    [Fact]
    public void ADroppedConnectionDoesNotRepeatTheOutageAlert()
    {
        AlertPolicy policy = new();
        policy.Evaluate(PowerSource.Battery, 90);
        Assert.Empty(policy.Evaluate(PowerSource.Unknown, null));
        Assert.Empty(policy.Evaluate(PowerSource.Battery, 90));
    }

    [Fact]
    public void EachLowBatteryThresholdFiresOnceGoingDown()
    {
        AlertPolicy policy = new();
        policy.Evaluate(PowerSource.Battery, 30);
        Assert.Empty(policy.Evaluate(PowerSource.Battery, 21));
        Assert.Equal<PowerAlert>([new PowerAlert.LowBattery(20)], policy.Evaluate(PowerSource.Battery, 20));
        Assert.Empty(policy.Evaluate(PowerSource.Battery, 19));
        Assert.Equal<PowerAlert>([new PowerAlert.LowBattery(10)], policy.Evaluate(PowerSource.Battery, 10));
        Assert.Empty(policy.Evaluate(PowerSource.Battery, 9));
    }

    [Fact]
    public void ABigDropFiresOnlyTheLowestThreshold()
    {
        AlertPolicy policy = new();
        policy.Evaluate(PowerSource.Battery, 50);
        Assert.Equal<PowerAlert>([new PowerAlert.LowBattery(10)], policy.Evaluate(PowerSource.Battery, 8));
        Assert.Empty(policy.Evaluate(PowerSource.Battery, 7));
    }

    [Fact]
    public void ReArmsOnlyFiveAboveTheThreshold()
    {
        AlertPolicy policy = new();
        policy.Evaluate(PowerSource.Battery, 30);
        policy.Evaluate(PowerSource.Battery, 20);
        policy.Evaluate(PowerSource.Battery, 24);
        Assert.Empty(policy.Evaluate(PowerSource.Battery, 20));
        policy.Evaluate(PowerSource.Battery, 25);
        Assert.Equal<PowerAlert>([new PowerAlert.LowBattery(20)], policy.Evaluate(PowerSource.Battery, 20));
    }

    [Fact]
    public void StaysQuietAboutLowBatteryWhileOnGrid()
    {
        AlertPolicy policy = new();
        Assert.Empty(policy.Evaluate(PowerSource.Charging, 15));
    }
}
