namespace PowerMeter.Core.Tests;

/// <summary>The notification wording, asserted verbatim against handoff §5.4.</summary>
public class AlertTextTests
{
    [Fact]
    public void OutageSaysThePercentAndTheTimeLeft()
    {
        Assert.Equal(
            ("Power Outage", "Running on battery at 95%, about 9 h 30 m left."),
            AlertText.For(new PowerAlert.OutageStarted(95), 9.5));
    }

    [Fact]
    public void OutageDropsTheTimeWhenThereIsNoEstimateYet()
    {
        Assert.Equal(
            ("Power Outage", "Running on battery at 95%."),
            AlertText.For(new PowerAlert.OutageStarted(95), null));
    }

    [Fact]
    public void RestoredNeverMentionsTime()
    {
        Assert.Equal(
            ("Power Restored", "The power station is back on grid power."),
            AlertText.For(new PowerAlert.PowerRestored(), 3));
    }

    [Theory]
    [InlineData(20, 2 + (10 / 60.0), "Battery at 20%", "Reduce the load or plug the power station in, about 2 h 10 m left.")]
    [InlineData(10, null, "Battery at 10%", "Reduce the load or plug the power station in.")]
    public void LowBatteryNamesTheThreshold(int threshold, double? hours, string title, string body)
    {
        Assert.Equal((title, body), AlertText.For(new PowerAlert.LowBattery(threshold), hours));
    }

    [Fact]
    public void EachAlertFollowsItsOwnSwitch()
    {
        Assert.True(AlertText.IsEnabled(new PowerAlert.OutageStarted(50), outageAlerts: true, lowBatteryAlerts: false));
        Assert.True(AlertText.IsEnabled(new PowerAlert.PowerRestored(), outageAlerts: true, lowBatteryAlerts: false));
        Assert.False(AlertText.IsEnabled(new PowerAlert.LowBattery(20), outageAlerts: true, lowBatteryAlerts: false));
        Assert.True(AlertText.IsEnabled(new PowerAlert.LowBattery(10), outageAlerts: false, lowBatteryAlerts: true));
        Assert.False(AlertText.IsEnabled(new PowerAlert.OutageStarted(50), outageAlerts: false, lowBatteryAlerts: true));
    }
}
