namespace PowerMeter.Core;

public abstract record PowerAlert
{
    private PowerAlert()
    {
    }

    public sealed record OutageStarted(int? BatteryPercent) : PowerAlert;

    public sealed record PowerRestored : PowerAlert;

    public sealed record LowBattery(int Threshold) : PowerAlert;
}

/// <summary>
/// Decides which notifications to post. Each alert fires once per transition; a low-battery
/// threshold fires once going down and re-arms only after the battery is <see cref="RearmMargin"/>
/// above it.
/// </summary>
public sealed class AlertPolicy
{
    public const int RearmMargin = 5;

    public static readonly int[] LowBatteryThresholds = [20, 10];

    private readonly HashSet<int> armed = [.. LowBatteryThresholds];

    /// <summary>The last source other than Unknown, so a dropped connection can't repeat an alert.</summary>
    private PowerSource? lastKnownSource;

    public IReadOnlyList<PowerAlert> Evaluate(PowerSource source, int? batteryPercent)
    {
        List<PowerAlert> alerts = [.. SourceAlerts(source, batteryPercent)];
        if (batteryPercent is { } percent)
        {
            alerts.AddRange(BatteryAlerts(percent, source == PowerSource.Battery));
        }

        return alerts;
    }

    private IReadOnlyList<PowerAlert> SourceAlerts(PowerSource source, int? batteryPercent)
    {
        if (source == PowerSource.Unknown)
        {
            return [];
        }

        PowerSource? previous = lastKnownSource;
        lastKnownSource = source;

        if (source == PowerSource.Battery && previous != PowerSource.Battery)
        {
            return [new PowerAlert.OutageStarted(batteryPercent)];
        }

        if (source != PowerSource.Battery && previous == PowerSource.Battery)
        {
            return [new PowerAlert.PowerRestored()];
        }

        return [];
    }

    private IReadOnlyList<PowerAlert> BatteryAlerts(int percent, bool onBattery)
    {
        foreach (int threshold in LowBatteryThresholds)
        {
            if (!armed.Contains(threshold) && percent >= threshold + RearmMargin)
            {
                armed.Add(threshold);
            }
        }

        if (!onBattery)
        {
            return [];
        }

        List<int> crossed = [.. armed.Where(threshold => percent <= threshold)];
        if (crossed.Count == 0)
        {
            return [];
        }

        armed.ExceptWith(crossed);
        return [new PowerAlert.LowBattery(crossed.Min())];
    }
}
