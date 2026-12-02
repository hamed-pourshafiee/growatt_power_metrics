namespace PowerMeter.Core;

/// <summary>The latest readings from the power station. A null field is not (yet) known.</summary>
public sealed record Telemetry
{
    public int? BatteryPercent { get; init; }

    public double? BatteryTemperatureC { get; init; }

    public double? BatteryVoltageV { get; init; }

    /// <summary>Negative while discharging.</summary>
    public double? BatteryCurrentA { get; init; }

    public int? OutputTotalW { get; init; }

    public int? OutputACW { get; init; }

    /// <summary>Output total − AC output, so it is right whichever USB port carries the load (plan §3).</summary>
    public int? OutputUSBW { get; init; }

    /// <summary>
    /// The two input values are equal without solar, so which is total and which is AC is taken by
    /// analogy with the output pair (total first); unconfirmed until solar is connected (plan §3).
    /// </summary>
    public int? InputTotalW { get; init; }

    public int? InputACW { get; init; }

    /// <summary>Input total − AC input.</summary>
    public int? InputSolarW { get; init; }

    public DateTimeOffset? UpdatedAt { get; init; }

    /// <summary>Battery power in watts, negative while discharging.</summary>
    public double? BatteryPowerW =>
        BatteryVoltageV is { } volts && BatteryCurrentA is { } amps ? volts * amps : null;
}

public enum DecodeOutcomeKind
{
    Decoded,

    /// <summary>A frame type with no mapped fields (0x50, 0x52).</summary>
    Ignored,

    Malformed,
}

public readonly record struct DecodeOutcome
{
    private DecodeOutcome(DecodeOutcomeKind kind, string? reason)
    {
        Kind = kind;
        Reason = reason;
    }

    public DecodeOutcomeKind Kind { get; }

    public string? Reason { get; }

    public static DecodeOutcome Decoded { get; } = new(DecodeOutcomeKind.Decoded, null);

    public static DecodeOutcome Ignored { get; } = new(DecodeOutcomeKind.Ignored, null);

    public static DecodeOutcome Malformed(string reason) => new(DecodeOutcomeKind.Malformed, reason);

    public override string ToString() => Reason is null ? Kind.ToString() : $"{Kind}({Reason})";
}
