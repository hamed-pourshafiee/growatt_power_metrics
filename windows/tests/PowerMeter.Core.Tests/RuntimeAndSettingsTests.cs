namespace PowerMeter.Core.Tests;

public class RuntimeEstimatorTests
{
    [Fact]
    public void NinetyFivePercentOfAThousandWhAtOneHundredWattsIsNineAndAHalfHours() =>
        Assert.Equal(9.5, RuntimeEstimator.HoursRemaining(batteryPercent: 95, capacityWh: 1000, dischargeW: 100));

    [Theory]
    [InlineData(0.0)]
    [InlineData(0.5)]
    [InlineData(-50.0)]
    public void GivesNoEstimateWhenNotDischarging(double dischargeW) =>
        Assert.Null(RuntimeEstimator.HoursRemaining(batteryPercent: 95, capacityWh: 1000, dischargeW: dischargeW));

    [Fact]
    public void AveragesTheLastMinute()
    {
        RuntimeEstimator estimator = new();
        DateTimeOffset start = DateTimeOffset.UnixEpoch;
        estimator.Add(-300, start);
        estimator.Add(-100, start.AddSeconds(61));
        estimator.Add(-100, start.AddSeconds(62));
        Assert.Equal(100, estimator.AverageDischargeW);
        Assert.Equal(5, estimator.HoursRemaining(batteryPercent: 50, capacityWh: 1000));
    }

    [Fact]
    public void HasNoEstimateWithoutSamples() =>
        Assert.Null(new RuntimeEstimator().HoursRemaining(batteryPercent: 50, capacityWh: 1000));
}

public class CapacitySettingTests
{
    [Theory]
    [InlineData("100")]
    [InlineData("1000")]
    [InlineData(" 2048 ")]
    [InlineData("10000")]
    public void AcceptsValuesInRange(string text) =>
        Assert.True(CapacitySetting.TryValidate(text, out _, out _));

    [Theory]
    [InlineData("99")]
    [InlineData("0")]
    [InlineData("-1000")]
    [InlineData("10001")]
    public void RejectsValuesOutOfRange(string text)
    {
        Assert.False(CapacitySetting.TryValidate(text, out _, out CapacityValidationError error));
        Assert.Equal(CapacityValidationError.OutOfRange, error);
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("1000Wh")]
    [InlineData("inf")]
    [InlineData("nan")]
    // Not in the Swift suite. .NET parses these where Swift does not, and the user's Windows
    // locale is not guaranteed to be en-US, so they must be rejected explicitly.
    [InlineData("Infinity")]
    [InlineData("NaN")]
    [InlineData("1,000")]
    [InlineData("١٠٠٠")]
    public void RejectsNonNumbers(string text)
    {
        Assert.False(CapacitySetting.TryValidate(text, out _, out CapacityValidationError error));
        Assert.Equal(CapacityValidationError.NotANumber, error);
    }

    [Fact]
    public void ReportsTheSameMessagesAsTheMacApp()
    {
        Assert.Equal("Enter the capacity as a number of watt-hours.",
            CapacitySetting.Message(CapacityValidationError.NotANumber));
        Assert.Equal("Capacity must be between 100 and 10,000 Wh.",
            CapacitySetting.Message(CapacityValidationError.OutOfRange));
    }
}

public class FormatTests
{
    [Fact]
    public void FormatsDurations()
    {
        Assert.Equal("9 h 30 m", Format.Duration(9.5));
        Assert.Equal("45 m", Format.Duration(0.75));
        Assert.Equal("0 m", Format.Duration(-1));
    }

    [Fact]
    public void SaysHowLongAgoTheLastReadingCame()
    {
        DateTimeOffset now = new(2026, 12, 2, 21, 0, 0, TimeSpan.Zero);
        Assert.Equal("No readings yet", Format.Updated(null, now));
        Assert.Equal("Updated 0 s ago", Format.Updated(now.AddSeconds(1), now)); // clock skew clamps to 0
        Assert.Equal("Updated 59 s ago", Format.Updated(now.AddSeconds(-59.9), now));
        Assert.Equal("Updated 1 m ago", Format.Updated(now.AddSeconds(-60), now));
        Assert.Equal("Updated 1 h 5 m ago", Format.Updated(now.AddMinutes(-65), now));
    }

    [Fact]
    public void ShowsADashForUnknownValues()
    {
        Assert.Equal("—", Format.Watts(null));
        Assert.Equal("—", Format.Percent(null));
        Assert.Equal("—", Format.Decimal(null, 1, "°C"));
    }

    [Fact]
    public void FormatsKnownValues()
    {
        Assert.Equal("94 W", Format.Watts(94));
        Assert.Equal("95%", Format.Percent(95));
        Assert.Equal("31.3 °C", Format.Decimal(31.26, 1, "°C"));
        Assert.Equal("-3.03 A", Format.Decimal(-3.034, 2, "A"));
    }
}
