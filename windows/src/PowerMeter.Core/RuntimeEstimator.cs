namespace PowerMeter.Core;

/// <summary>
/// Time left on battery: stored energy (battery % × capacity) ÷ discharge power averaged over a
/// short window, so one noisy reading doesn't swing the estimate.
/// </summary>
public sealed class RuntimeEstimator
{
    /// <summary>Below this the station is effectively idle and any estimate would be meaningless.</summary>
    public const double MinimumDischargeW = 1.0;

    public static readonly TimeSpan Window = TimeSpan.FromSeconds(60);

    private readonly List<(DateTimeOffset Date, double DischargeW)> samples = [];

    public double? AverageDischargeW =>
        samples.Count == 0 ? null : samples.Sum(sample => sample.DischargeW) / samples.Count;

    /// <summary><paramref name="batteryPowerW"/> is negative while discharging, as Telemetry reports it.</summary>
    public void Add(double batteryPowerW, DateTimeOffset date)
    {
        samples.Add((date, -batteryPowerW));
        samples.RemoveAll(sample => date - sample.Date > Window);
    }

    public void Reset() => samples.Clear();

    public double? HoursRemaining(int batteryPercent, double capacityWh) =>
        AverageDischargeW is { } average ? HoursRemaining(batteryPercent, capacityWh, average) : null;

    public static double? HoursRemaining(int batteryPercent, double capacityWh, double dischargeW) =>
        dischargeW >= MinimumDischargeW && capacityWh > 0 && batteryPercent is >= 0 and <= 100
            ? (batteryPercent / 100.0 * capacityWh / dischargeW)
            : null;
}
