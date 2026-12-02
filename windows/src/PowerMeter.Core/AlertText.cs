namespace PowerMeter.Core;

/// <summary>
/// What each notification says, verbatim from the macOS app (handoff §5.4), and which settings
/// switch governs it. Kept here, away from the toast API, so the wording is tested.
/// </summary>
public static class AlertText
{
    public const string TestTitle = "Test Alert";

    public const string TestBody = "Power Meter notifications are working.";

    /// <summary>The time-left clause is dropped when there is no estimate yet.</summary>
    public static (string Title, string Body) For(PowerAlert alert, double? hoursRemaining)
    {
        ArgumentNullException.ThrowIfNull(alert);
        string left = hoursRemaining is { } hours ? $", about {Format.Duration(hours)} left" : string.Empty;
        return alert switch
        {
            PowerAlert.OutageStarted outage =>
                ("Power Outage", $"Running on battery at {Format.Percent(outage.BatteryPercent)}{left}."),
            PowerAlert.PowerRestored => ("Power Restored", "The power station is back on grid power."),
            PowerAlert.LowBattery low =>
                ($"Battery at {Format.Percent(low.Threshold)}", $"Reduce the load or plug the power station in{left}."),
            _ => throw new ArgumentOutOfRangeException(nameof(alert), alert, "Unknown alert"),
        };
    }

    /// <summary>Outage and restored follow the Outage Alerts switch; both thresholds follow Low Battery Alerts.</summary>
    public static bool IsEnabled(PowerAlert alert, bool outageAlerts, bool lowBatteryAlerts) =>
        alert is PowerAlert.LowBattery ? lowBatteryAlerts : outageAlerts;
}
