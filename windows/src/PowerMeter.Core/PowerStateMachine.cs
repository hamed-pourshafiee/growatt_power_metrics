namespace PowerMeter.Core;

public enum PowerSource
{
    Unknown,
    Grid,
    Battery,
    Charging,
}

/// <summary>
/// Works out whether the station runs on grid or battery. AC input, when known, decides grid vs no
/// grid: a heavy load can make the battery discharge with the grid present, and that is not an
/// outage. Without AC input the battery current alone decides. A source must hold for
/// <see cref="Debounce"/> before it is accepted, and the ambiguous cases keep the current source, so
/// a short load spike can't flap the state.
/// </summary>
public sealed class PowerStateMachine
{
    public const double OnBatteryAtOrBelowA = -0.30;
    public const double OnGridAtOrAboveA = -0.10;
    public const double ChargingAtOrAboveA = 0.30;
    public const int GridInputAtLeastW = 5;

    public static readonly TimeSpan Debounce = TimeSpan.FromSeconds(15);

    private (PowerSource Source, DateTimeOffset Since)? pending;

    public PowerSource Source { get; private set; } = PowerSource.Unknown;

    public PowerSource Update(double currentA, int? inputACW, DateTimeOffset date)
    {
        if (Classify(currentA, inputACW) is not { } candidate || candidate == Source)
        {
            pending = null;
            return Source;
        }

        if (pending is { } waiting && waiting.Source == candidate)
        {
            if (date - waiting.Since >= Debounce)
            {
                Source = candidate;
                pending = null;
            }
        }
        else
        {
            pending = (candidate, date);
        }

        return Source;
    }

    /// <summary>Forget the state, e.g. after the connection drops.</summary>
    public void Reset()
    {
        Source = PowerSource.Unknown;
        pending = null;
    }

    /// <summary>Null when the reading is ambiguous, where the current source is kept.</summary>
    internal static PowerSource? Classify(double currentA, int? inputACW)
    {
        if (inputACW is { } inputW)
        {
            if (inputW >= GridInputAtLeastW)
            {
                return currentA >= ChargingAtOrAboveA ? PowerSource.Charging : PowerSource.Grid;
            }

            // No AC input and discharging: an outage. No AC input and not discharging is ambiguous:
            // full and idle on grid reads 0 W too.
            return currentA <= OnBatteryAtOrBelowA ? PowerSource.Battery : null;
        }

        if (currentA <= OnBatteryAtOrBelowA)
        {
            return PowerSource.Battery;
        }

        if (currentA >= ChargingAtOrAboveA)
        {
            return PowerSource.Charging;
        }

        return currentA >= OnGridAtOrAboveA ? PowerSource.Grid : null;
    }
}
