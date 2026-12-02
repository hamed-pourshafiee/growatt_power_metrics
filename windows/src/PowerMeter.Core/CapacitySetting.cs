using System.Globalization;

namespace PowerMeter.Core;

public enum CapacityValidationError
{
    NotANumber,
    OutOfRange,
}

/// <summary>
/// Battery capacity in watt-hours, used for the runtime estimate. "INFINITY 1000" suggests 1000 Wh;
/// it stays a setting until it is checked against recorded data (plan §8).
/// </summary>
public static class CapacitySetting
{
    public const double DefaultWh = 1000.0;
    public const double MinimumWh = 100.0;
    public const double MaximumWh = 10_000.0;

    public static string Message(CapacityValidationError error) => error switch
    {
        CapacityValidationError.NotANumber => "Enter the capacity as a number of watt-hours.",
        CapacityValidationError.OutOfRange => "Capacity must be between 100 and 10,000 Wh.",
        _ => throw new ArgumentOutOfRangeException(nameof(error)),
    };

    /// <summary>
    /// Parses invariantly and on purpose. <see cref="NumberStyles.Float"/> excludes thousands
    /// separators, so "1,000" is rejected exactly as Swift's <c>Double(_:)</c> rejects it, and the
    /// finite check rejects "Infinity" and "NaN", which .NET would otherwise parse happily. The
    /// user's Windows locale therefore cannot change what counts as a valid capacity.
    /// </summary>
    public static bool TryValidate(string? text, out double value, out CapacityValidationError error)
    {
        value = 0;
        error = CapacityValidationError.NotANumber;

        string trimmed = (text ?? string.Empty).Trim();
        if (!double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed)
            || !double.IsFinite(parsed))
        {
            return false;
        }

        if (parsed < MinimumWh || parsed > MaximumWh)
        {
            error = CapacityValidationError.OutOfRange;
            return false;
        }

        value = parsed;
        return true;
    }
}
