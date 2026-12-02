namespace PowerMeter.Core;

/// <summary>
/// Everything the store exposes as text or a colour bucket. Split out so the folding logic and
/// the wording stay separately readable, and so both files stay inside the 300-line house rule.
/// </summary>
public sealed partial class TelemetryStore
{
    /// <summary>"On Battery · 9 h 30 m left", "On Grid", "Charging", or the connection wording.</summary>
    public string StatusLine => PowerSource switch
    {
        PowerSource.Battery => HoursRemaining is { } hours
            ? $"On Battery · {Format.Duration(hours)} left"
            : "On Battery",
        PowerSource.Grid => "On Grid",
        PowerSource.Charging => "Charging",
        _ => Connection == ConnectionState.Connected ? "Checking…" : Connection.Label(),
    };

    /// <summary>"95% · 94 W", or "—" before anything has been read.</summary>
    public string ShortReading
    {
        get
        {
            if (Connection != ConnectionState.Connected || Telemetry.BatteryPercent is not { } percent)
            {
                return Format.Missing;
            }

            return Telemetry.OutputTotalW is { } watts
                ? $"{Format.Percent(percent)} · {Format.Watts(watts)}"
                : Format.Percent(percent);
        }
    }

    /// <summary>The tray tooltip: "95% · 94 W · On Battery".</summary>
    public string TrayTooltip => $"{ShortReading} · {StatusLine}";

    /// <summary>
    /// Mirrors the macOS bar colour, including treating an unknown percentage as critical rather
    /// than inventing a fourth state.
    /// </summary>
    public BatteryLevel Level => (Telemetry.BatteryPercent ?? 0) switch
    {
        <= 10 => BatteryLevel.Critical,
        <= 20 => BatteryLevel.Warning,
        _ => BatteryLevel.Healthy,
    };

    /// <summary>"YIchu:98A3164B29D0" → "INFINITY 1000 29D0", the name the Android app shows.</summary>
    public static string DisplayName(string advertisedName)
    {
        ArgumentNullException.ThrowIfNull(advertisedName);
        return advertisedName.StartsWith("YIchu", StringComparison.Ordinal)
            ? $"INFINITY 1000 {advertisedName[^4..]}"
            : advertisedName;
    }

    private void RaiseDerived()
    {
        Raise(nameof(StatusLine));
        Raise(nameof(ShortReading));
        Raise(nameof(TrayTooltip));
        Raise(nameof(Level));
    }
}
